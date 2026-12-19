using System;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using Photon.Pun;
using TMPro;
using UnityEngine;
using Zorro.Core;
using Status = CharacterAfflictions.STATUSTYPE;

namespace ClimbersHud;

/// <summary>Read-only, client-side HUD. It never changes game state or sends network messages.</summary>
[BepInPlugin(Guid, "Climber's HUD", "1.0.0")]
public class Plugin : BaseUnityPlugin
{
    public const string Guid = "peak.climbershud";

    public enum Corner { TopLeft, TopRight, BottomLeft, BottomRight }

    private const float RefreshInterval = 0.2f;

    private static readonly Status[] AllStatuses = (Status[])Enum.GetValues(typeof(Status));

    private ConfigEntry<bool> _visible = null!;
    private ConfigEntry<KeyboardShortcut> _toggleKey = null!;
    private ConfigEntry<Corner> _corner = null!;
    private ConfigEntry<Vector2> _margin = null!;
    private ConfigEntry<float> _fontSize = null!;
    private ConfigEntry<bool> _showAltitude = null!;
    private ConfigEntry<bool> _showCampfire = null!;
    private ConfigEntry<bool> _showStamina = null!;
    private ConfigEntry<bool> _showStatuses = null!;
    private ConfigEntry<bool> _showClock = null!;
    private ConfigEntry<bool> _showFog = null!;

    private readonly StringBuilder _sb = new();
    private TextMeshProUGUI? _label;
    private float _nextRefresh;
    private bool _loggedError;

    private void Awake()
    {
        _visible = Config.Bind("General", "Visible", true, "Show the HUD.");
        _toggleKey = Config.Bind("General", "ToggleKey", new KeyboardShortcut(KeyCode.F8), "Key that shows or hides the HUD.");
        _corner = Config.Bind("Layout", "Corner", Corner.TopLeft, "Screen corner the HUD is attached to.");
        _margin = Config.Bind("Layout", "Margin", new Vector2(30f, 30f), "Distance from the corner, in canvas units.");
        _fontSize = Config.Bind("Layout", "FontSize", 24f,
            new ConfigDescription("Text size.", new AcceptableValueRange<float>(8f, 72f)));
        _showAltitude = Config.Bind("Show", "Altitude", true, "Height in meters.");
        _showCampfire = Config.Bind("Show", "Campfire", true, "Distance and climb to the next campfire.");
        _showStamina = Config.Bind("Show", "Stamina", true, "Current / maximum stamina, plus bonus stamina.");
        _showStatuses = Config.Bind("Show", "Statuses", true, "Percentage of each active status effect.");
        _showClock = Config.Bind("Show", "Clock", true, "Day number and time of day.");
        _showFog = Config.Bind("Show", "Fog", true, "Fog countdown and rising warning.");

        Logger.LogInfo("Climber's HUD loaded");
    }

    private void Update()
    {
        if (_toggleKey.Value.IsDown())
        {
            _visible.Value = !_visible.Value;
            _nextRefresh = 0f;
        }

        if (Time.unscaledTime < _nextRefresh) return;
        _nextRefresh = Time.unscaledTime + RefreshInterval;

        try
        {
            Refresh();
        }
        catch (Exception e)
        {
            // Most likely a game update; log once rather than five times a second.
            if (!_loggedError) Logger.LogError(e);
            _loggedError = true;
            if (_label != null) _label.enabled = false;
        }
    }

    private void Refresh()
    {
        Character? character = Character.observedCharacter;
        bool show = _visible.Value && character != null && MapHandler.ExistsAndInitialized && GUIManager.instance != null;
        if (!show)
        {
            if (_label != null) _label.enabled = false;
            return;
        }

        // The label lives on the game's HUD canvas, so it is destroyed on scene change and rebuilt here.
        if (_label == null) _label = CreateLabel(GUIManager.instance!);

        ApplyLayout(_label);
        _sb.Clear();
        AppendLines(character!);
        _label.text = _sb.ToString();
        _label.enabled = true;
    }

    private static TextMeshProUGUI CreateLabel(GUIManager gui)
    {
        var go = new GameObject("ClimbersHud", typeof(RectTransform));
        go.transform.SetParent(gui.hudCanvas.transform, false);
        var label = go.AddComponent<TextMeshProUGUI>();
        label.font = gui.interactNameText.font;
        label.fontSharedMaterial = gui.interactNameText.fontSharedMaterial;
        label.raycastTarget = false;
        label.richText = true;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.overflowMode = TextOverflowModes.Overflow;
        return label;
    }

    private void ApplyLayout(TextMeshProUGUI label)
    {
        bool right = _corner.Value is Corner.TopRight or Corner.BottomRight;
        bool top = _corner.Value is Corner.TopLeft or Corner.TopRight;
        var anchor = new Vector2(right ? 1f : 0f, top ? 1f : 0f);
        Vector2 margin = _margin.Value;

        RectTransform rect = label.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
        rect.anchoredPosition = new Vector2(right ? -margin.x : margin.x, top ? -margin.y : margin.y);
        rect.sizeDelta = new Vector2(500f, 400f);

        label.fontSize = _fontSize.Value;
        label.alignment = top
            ? (right ? TextAlignmentOptions.TopRight : TextAlignmentOptions.TopLeft)
            : (right ? TextAlignmentOptions.BottomRight : TextAlignmentOptions.BottomLeft);
    }

    private void AppendLines(Character character)
    {
        Vector3 position = character.Center;

        if (_showAltitude.Value)
            _sb.Append("Altitude ").Append(Meters(position.y)).Append("m\n");
        if (_showCampfire.Value)
            AppendCampfire(position);
        if (_showStamina.Value)
            AppendStamina(character);
        if (_showStatuses.Value)
            AppendStatuses(character.refs.afflictions);
        if (_showClock.Value)
            AppendClock();
        if (_showFog.Value)
            AppendFog();
    }

    private void AppendCampfire(Vector3 position)
    {
        // The current segment's campfire is the one at its end; the last segments have none.
        int segment = (int)MapHandler.CurrentSegmentNumber;
        if (segment >= Singleton<MapHandler>.Instance.segments.Length) return;
        GameObject? root = MapHandler.GetCampfireRoot(segment);
        if (root == null) return;
        Campfire? campfire = root.GetComponentInChildren<Campfire>(true);
        if (campfire == null) return;

        Vector3 target = campfire.transform.position;
        int climb = Meters(target.y - position.y);
        _sb.Append("Campfire ").Append(Meters(Vector3.Distance(position, target))).Append("m (")
            .Append(climb > 0 ? "+" : "").Append(climb).Append("m)\n");
    }

    private void AppendStamina(Character character)
    {
        _sb.Append("Stamina ").Append(Percent(character.data.currentStamina))
            .Append(" / ").Append(Percent(character.GetMaxStamina())).Append('%');
        int bonus = Percent(character.data.extraStamina);
        if (bonus > 0) _sb.Append(" <color=#B8F26B>+").Append(bonus).Append("%</color>");
        _sb.Append('\n');
    }

    private void AppendStatuses(CharacterAfflictions afflictions)
    {
        foreach (Status status in AllStatuses)
        {
            int percent = Percent(afflictions.GetCurrentStatus(status));
            if (percent <= 0) continue;
            _sb.Append("<color=").Append(ColorOf(status)).Append('>').Append(status)
                .Append(' ').Append(percent).Append("%</color>\n");
        }
    }

    private void AppendClock()
    {
        DayNightManager? clock = DayNightManager.instance;
        if (clock == null) return;
        int minutes = Mathf.FloorToInt(clock.timeOfDay % 24f * 60f);
        _sb.Append("Day ").Append(clock.dayCount).Append("  ")
            .Append((minutes / 60).ToString("00")).Append(':').Append((minutes % 60).ToString("00")).Append('\n');
    }

    private void AppendFog()
    {
        OrbFogHandler? fog = Singleton<OrbFogHandler>.Instance;
        if (fog == null || !Ascents.fogEnabled || fog.hasArrived) return;

        if (fog.isMoving)
        {
            _sb.Append("<color=#FF6B5E>Fog is rising!</color>\n");
            return;
        }

        // Mirrors OrbFogHandler.TimeToMove: there is no timer in the first area or on Tenderfoot.
        if (fog.currentID <= 0 || Ascents.currentAscent < 0) return;
        int seconds = Mathf.Max(0, Mathf.CeilToInt(fog.maxWaitTime - fog.currentWaitTime));
        // Only the host's timer is authoritative; everyone else runs an unsynced local copy.
        _sb.Append("Fog in ").Append(PhotonNetwork.IsMasterClient ? "" : "~")
            .Append(seconds / 60).Append(':').Append((seconds % 60).ToString("00"));
        if (fog.PlayersAreResting) _sb.Append(" (paused)");
        _sb.Append('\n');
    }

    private static int Meters(float units) => Mathf.RoundToInt(units * CharacterStats.unitsToMeters);

    private static int Percent(float value) => Mathf.RoundToInt(value * 100f);

    private static string ColorOf(Status status) => status switch
    {
        Status.Injury => "#FF6B5E",
        Status.Hunger => "#FFC24D",
        Status.Cold => "#7FD4FF",
        Status.Poison => "#C77DFF",
        Status.Curse => "#A58BD6",
        Status.Drowsy => "#FF9AD5",
        Status.Hot => "#FF8A3D",
        Status.Thorns => "#9CCB5A",
        Status.Spores => "#E08BC0",
        _ => "#D9D2C5",
    };
}
