using System;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using Photon.Pun;
using UnityEngine;

namespace PlayerPush;

/// <summary>Pushes the player in front of you, using only the game's own network messages: the others do not need the mod.</summary>
[BepInPlugin(Guid, "Player Push", "1.0.0")]
public class Plugin : BaseUnityPlugin
{
    public const string Guid = "peak.playerpush";

    // Half-angle of the cone a target must be in, around the look direction.
    private const float MaxAngle = 45f;

    // Upward part of a push, relative to its strength: lifts the feet so that friction does not stop the push.
    private const float Lift = 0.35f;

    // The game applies an acceleration for one step of 1/60 s, whatever the physics rate (see Bodypart.ApplyForces).
    private const float SpeedToAcceleration = 60f;

    // Not public in the game.
    private static readonly Func<Character, float, bool, bool, bool> UseStamina =
        AccessTools.MethodDelegate<Func<Character, float, bool, bool, bool>>(AccessTools.Method(typeof(Character), "UseStamina"));

    private ConfigEntry<KeyCode> _key = null!;
    private ConfigEntry<float> _strength = null!;
    private ConfigEntry<float> _fallSeconds = null!;
    private ConfigEntry<float> _range = null!;
    private ConfigEntry<float> _cooldown = null!;
    private ConfigEntry<float> _staminaCost = null!;

    private float _nextPush;

    private void Awake()
    {
        // A KeyCode and not a KeyboardShortcut, which ignores the key while others (such as the movement keys) are held.
        _key = Config.Bind("General", "Key", KeyCode.F, "Key that pushes the player in front of you.");
        _strength = Config.Bind("Push", "Strength", 8f,
            new ConfigDescription("Speed given to the pushed player.", new AcceptableValueRange<float>(1f, 30f)));
        _fallSeconds = Config.Bind("Push", "FallSeconds", 1f,
            new ConfigDescription("How long the pushed player stays down, in seconds.", new AcceptableValueRange<float>(0.1f, 5f)));
        _range = Config.Bind("Push", "Range", 2.5f,
            new ConfigDescription("How close the other player must be.", new AcceptableValueRange<float>(1f, 6f)));
        _cooldown = Config.Bind("Push", "Cooldown", 1f,
            new ConfigDescription("Seconds between two pushes.", new AcceptableValueRange<float>(0.2f, 30f)));
        _staminaCost = Config.Bind("Push", "StaminaCost", 0.1f,
            new ConfigDescription("Part of the full stamina bar used by a push that hits (0 = free).", new AcceptableValueRange<float>(0f, 1f)));

        Logger.LogInfo("Player Push loaded");
    }

    private void Update()
    {
        if (!Input.GetKeyDown(_key.Value) || Time.time < _nextPush) return;

        Character? me = Character.localCharacter;
        if (me == null || !CanPush(me)) return;

        _nextPush = Time.time + _cooldown.Value;
        PlayReachAnimation(me);

        Character? target = FindTarget(me);
        if (target == null) return;

        if (_staminaCost.Value > 0f) UseStamina(me, _staminaCost.Value, true, false);
        Push(me, target);
    }

    private bool CanPush(Character me)
    {
        GUIManager? gui = GUIManager.instance;
        if (gui == null || gui.windowBlockingInput || gui.wheelActive) return false;

        CharacterData data = me.data;
        return data.fullyConscious && data.fallSeconds <= 0f && !data.isClimbingAnything && data.carrier == null
            && (_staminaCost.Value <= 0f || data.TotalStamina >= _staminaCost.Value);
    }

    // The closest player in front, with no wall in between.
    private Character? FindTarget(Character me)
    {
        Character? closest = null;
        float closestDistance = _range.Value;
        foreach (Character other in Character.AllCharacters)
        {
            if (other == null || other == me || !other.IsPlayerControlled) continue;
            if (other.data.dead || other.data.carrier != null) continue;

            Vector3 offset = other.Center - me.Center;
            if (offset.magnitude > closestDistance || Vector3.Angle(me.data.lookDirection, offset) > MaxAngle) continue;
            if (HelperFunctions.LineCheck(me.Center, other.Center, HelperFunctions.LayerType.TerrainMap).transform != null) continue;

            closest = other;
            closestDistance = offset.magnitude;
        }
        return closest;
    }

    // Same messages as the game's own kick, except for the force: this one does not depend on the body's mass.
    private void Push(Character me, Character target)
    {
        Vector3 direction = me.data.lookDirection;
        direction.y = 0f;
        // Looking straight up or down leaves no usable direction.
        if (direction.sqrMagnitude < 0.01f)
        {
            direction = target.Center - me.Center;
            direction.y = 0f;
        }
        Vector3 velocity = (direction.normalized + Vector3.up * Lift) * _strength.Value;

        // The fall comes first: a standing character's drag would absorb the push.
        target.photonView.RPC("RPCA_Fall", RpcTarget.All, _fallSeconds.Value, 0f);
        target.photonView.RPC("RPCA_AddForceToBodyPart", RpcTarget.All, BodypartType.Hip, Vector3.zero, velocity * SpeedToAcceleration);
        me.photonView.RPC("RPCA_KickImpact", RpcTarget.All, target.Center);
    }

    // Acts as a short press of the reach button, which the game shows to everyone. It does so only with empty hands.
    private static void PlayReachAnimation(Character me)
    {
        // In this game mode the reach button kicks instead.
        if (RunSettings.GetValue(RunSettings.SETTINGTYPE.HelpingHand) == 1) return;
        // With the toggle option, the arms would stay out until the next press.
        if (me.data.debugToggleReach) return;
        me.data.sincePressReach = 0f;
    }
}
