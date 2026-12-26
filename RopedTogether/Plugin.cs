using System;
using System.Collections.Generic;
using BepInEx;
using BepInEx.Configuration;
using Photon.Pun;
using TMPro;
using UnityEngine;

namespace RopedTogether;

/// <summary>Ties players together. The weight of a falling player is shared between the players who hold them.</summary>
[BepInPlugin(Guid, "Roped Together", "1.0.0")]
public class Plugin : BaseUnityPlugin
{
    public const string Guid = "peak.ropedtogether";

    private const float RefreshInterval = 0.2f;
    private const float TieRange = 3f;
    private const float TieAngle = 45f;
    private const float UntieAllSeconds = 1f;
    private const float MessageSeconds = 3f;

    private ConfigEntry<KeyCode> _key = null!;
    private ConfigEntry<float> _length = null!;
    private ConfigEntry<float> _climberStaminaCost = null!;
    private ConfigEntry<float> _restStamina = null!;
    private ConfigEntry<float> _groundPull = null!;

    private readonly RopePhysics _physics = new();
    private readonly HashSet<int> _partners = new();
    private readonly HashSet<int> _currentPartners = new();
    private RopeView _view = null!;
    private TextMeshProUGUI? _label;
    private float _nextRefresh;
    private float _hideMessageAt;
    private float _pressedAt = -1f;
    private bool _loggedError;

    private void Awake()
    {
        // A KeyCode and not a KeyboardShortcut, which ignores the key while others (such as the movement keys) are held.
        _key = Config.Bind("General", "Key", KeyCode.X,
            "Press: tie yourself to the player in front of you, or untie them. Hold: untie yourself from everyone.");
        _length = Config.Bind("Rope", "Length", 12f,
            new ConfigDescription("Length in meters of the ropes you tie.", new AcceptableValueRange<float>(5f, 50f)));
        _climberStaminaCost = Config.Bind("Rope", "ClimberStaminaCost", 0.06f,
            new ConfigDescription("Part of the full stamina bar you lose each second while climbing with the whole weight of a player on you.",
                new AcceptableValueRange<float>(0f, 1f)));
        _restStamina = Config.Bind("Rope", "RestStamina", 0.05f,
            new ConfigDescription("Part of the full stamina bar you regain each second while hanging from a rope.",
                new AcceptableValueRange<float>(0f, 1f)));
        _groundPull = Config.Bind("Rope", "GroundPull", 10f,
            new ConfigDescription("How strongly the whole weight of a player drags those who stand on the ground.",
                new AcceptableValueRange<float>(0f, 60f)));

        _view = new RopeView(transform);
        Logger.LogInfo("Roped Together loaded");
    }

    private void Update() => Guard(() =>
    {
        if (Time.unscaledTime >= _nextRefresh)
        {
            _nextRefresh = Time.unscaledTime + RefreshInterval;
            RopeState.Refresh();
            AnnounceChanges();
            UntieWhenDead();
        }
        if (_label != null && Time.unscaledTime >= _hideMessageAt) _label.enabled = false;

        Character? me = Character.localCharacter;
        if (me == null || !PhotonNetwork.InRoom) return;
        HandleKey(me);
    });

    private void FixedUpdate() =>
        Guard(() => _physics.Step(_climberStaminaCost.Value, _restStamina.Value, _groundPull.Value));

    private void LateUpdate() => Guard(_view.Draw);

    // A failure is most likely due to a game update: log it once rather than at every frame.
    private void Guard(Action action)
    {
        try
        {
            action();
        }
        catch (Exception e)
        {
            if (!_loggedError) Logger.LogError(e);
            _loggedError = true;
        }
    }

    // A short press acts on release, so that holding the key does not tie or untie someone first.
    private void HandleKey(Character me)
    {
        GUIManager? gui = GUIManager.instance;
        if (gui == null || gui.windowBlockingInput || gui.wheelActive || !me.data.fullyConscious)
        {
            _pressedAt = -1f;
            return;
        }

        if (Input.GetKeyDown(_key.Value)) _pressedAt = Time.unscaledTime;
        if (_pressedAt < 0f) return;

        if (Time.unscaledTime - _pressedAt >= UntieAllSeconds)
        {
            _pressedAt = -1f;
            RopeState.UntieAll(me.photonView.OwnerActorNr);
        }
        else if (Input.GetKeyUp(_key.Value))
        {
            _pressedAt = -1f;
            ToggleRope(me);
        }
    }

    private void ToggleRope(Character me)
    {
        Character? target = FindTarget(me);
        if (target == null)
        {
            ShowMessage("No player close enough to tie");
            return;
        }

        int actor = me.photonView.OwnerActorNr;
        int other = target.photonView.OwnerActorNr;
        if (RopeState.AreTied(actor, other))
            RopeState.Untie(actor, other);
        else if (RopeState.HasMod(target))
            RopeState.Tie(actor, other, _length.Value / CharacterStats.unitsToMeters);
        else
            ShowMessage($"{target.characterName} does not have the Roped Together mod");
    }

    // The closest player in front, with no wall in between.
    private static Character? FindTarget(Character me)
    {
        Character? closest = null;
        float closestDistance = TieRange;
        foreach (Character other in Character.AllCharacters)
        {
            if (other == null || other == me || !other.IsPlayerControlled || other.data.dead) continue;

            Vector3 offset = other.Center - me.Center;
            if (offset.magnitude > closestDistance || Vector3.Angle(me.data.lookDirection, offset) > TieAngle) continue;
            if (HelperFunctions.LineCheck(me.Center, other.Center, HelperFunctions.LayerType.TerrainMap).transform != null) continue;

            closest = other;
            closestDistance = offset.magnitude;
        }
        return closest;
    }

    // Otherwise the rope would pull on the player when they are revived far away.
    private void UntieWhenDead()
    {
        Character? me = Character.localCharacter;
        if (me != null && me.data.dead && _partners.Count > 0) RopeState.UntieAll(me.photonView.OwnerActorNr);
    }

    // Tells the player who they are tied to, whoever did it.
    private void AnnounceChanges()
    {
        _currentPartners.Clear();
        if (PhotonNetwork.InRoom)
        {
            int actor = PhotonNetwork.LocalPlayer.ActorNumber;
            foreach (RopeLink link in RopeState.Links)
                if (link.Has(actor)) _currentPartners.Add(link.Other(actor));
        }

        foreach (int partner in _currentPartners)
            if (!_partners.Contains(partner)) ShowMessage($"Tied to {NameOf(partner)}");
        foreach (int partner in _partners)
            if (!_currentPartners.Contains(partner)) ShowMessage($"Untied from {NameOf(partner)}");

        _partners.Clear();
        _partners.UnionWith(_currentPartners);
    }

    private static string NameOf(int actor) =>
        PlayerHandler.TryGetCharacter(actor, out Character character) && character != null ? character.characterName : "a player";

    private void ShowMessage(string message)
    {
        GUIManager? gui = GUIManager.instance;
        if (gui == null) return;
        // The label lives on the game's HUD canvas, so it is destroyed on scene change and rebuilt here.
        if (_label == null) _label = CreateLabel(gui);
        _label.text = message;
        _label.enabled = true;
        _hideMessageAt = Time.unscaledTime + MessageSeconds;
    }

    private static TextMeshProUGUI CreateLabel(GUIManager gui)
    {
        var go = new GameObject("RopedTogether", typeof(RectTransform));
        go.transform.SetParent(gui.hudCanvas.transform, false);
        var label = go.AddComponent<TextMeshProUGUI>();
        label.font = gui.interactNameText.font;
        label.fontSharedMaterial = gui.interactNameText.fontSharedMaterial;
        label.fontSize = 28f;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        label.richText = false; // player names are shown as they are

        RectTransform rect = label.rectTransform;
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.3f);
        rect.sizeDelta = new Vector2(900f, 60f);
        return label;
    }
}
