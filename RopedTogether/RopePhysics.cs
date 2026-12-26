using System;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace RopedTogether;

/// <summary>
/// Forces and stamina costs of the ropes. Like the game's own physics, it runs for every player on every computer:
/// a player's own game decides where they really are, the others only predict it. Stamina is handled by its owner only.
/// </summary>
public class RopePhysics
{
    // Pull of a stretched rope: per unit of stretch, and per unit of speed at which its ends move apart.
    private const float Stiffness = 80f;
    private const float Damping = 20f;
    private const float MaxPull = 200f;

    // Speed at which a climber at the end of the rope is brought back, per unit of stretch.
    private const float ClimberPullBack = 5f;

    // Further apart than this many rope lengths, the players were teleported or are loading: the rope does nothing.
    private const float MaxStretch = 2.5f;

    // Under the 1.5 s of fall from which the game deals fall damage.
    private const float MaxFallTime = 0.5f;

    // Not public in the game.
    private static readonly Func<Character, float, bool, bool, bool> UseStamina =
        AccessTools.MethodDelegate<Func<Character, float, bool, bool, bool>>(AccessTools.Method(typeof(Character), "UseStamina"));

    private sealed class Rope
    {
        public Character A = null!;
        public Character B = null!;
        public float Stretch;
        public Vector3 AToB;

        public bool Has(Character character) => A == character || B == character;

        public Character Other(Character character) => A == character ? B : A;

        public Vector3 DirectionFrom(Character character) => A == character ? AToB : -AToB;
    }

    // Only the ropes under tension: a slack one has no effect.
    private readonly List<Rope> _tautRopes = new();
    private readonly HashSet<Character> _tied = new();
    private readonly Dictionary<Character, float> _loads = new();
    private readonly HashSet<Character> _held = new();
    private readonly HashSet<Character> _holders = new();
    private readonly HashSet<Character> _visited = new();
    private readonly Stack<Character> _toVisit = new();

    public void Step(float climberStaminaCost, float restStamina, float groundPull)
    {
        FindTautRopes();
        if (_tautRopes.Count == 0) return;
        ShareLoads();

        foreach (Rope rope in _tautRopes)
        {
            Pull(rope, rope.A);
            Pull(rope, rope.B);
        }
        foreach (Character character in _held)
            Hold(character, restStamina);
        foreach (KeyValuePair<Character, float> load in _loads)
            Carry(load.Key, load.Value, climberStaminaCost, groundPull);
    }

    /// <summary>Whether the rope of these two players is in use: both alive, not carried and not teleported apart.</summary>
    public static bool TryGetEnds(RopeLink link, out Character a, out Character b)
    {
        b = null!;
        return PlayerHandler.TryGetCharacter(link.A, out a) && PlayerHandler.TryGetCharacter(link.B, out b)
            && IsUsable(a) && IsUsable(b)
            && Vector3.Distance(a.Center, b.Center) < link.Length * MaxStretch;
    }

    private static bool IsUsable(Character? character) =>
        character != null && !character.data.dead && !character.warping && character.data.carrier == null;

    private static bool IsHanging(Character character) =>
        !character.data.isGrounded && !character.data.isClimbingAnything && character.data.currentClimbHandle == null;

    private void FindTautRopes()
    {
        _tautRopes.Clear();
        _tied.Clear();
        foreach (RopeLink link in RopeState.Links)
        {
            if (!TryGetEnds(link, out Character a, out Character b)) continue;
            Vector3 offset = b.Center - a.Center;
            float stretch = offset.magnitude - link.Length;
            if (stretch <= 0f) continue;
            _tautRopes.Add(new Rope { A = a, B = b, Stretch = stretch, AToB = offset.normalized });
            _tied.Add(a);
            _tied.Add(b);
        }
    }

    // The weight of each hanging player (1) is split equally between the players who hold them, directly or
    // through other hanging players. When a holder falls too, the others get their part.
    private void ShareLoads()
    {
        _loads.Clear();
        _held.Clear();
        foreach (Character character in _tied)
        {
            if (!IsHanging(character)) continue;
            FindHolders(character);
            if (_holders.Count == 0) continue;

            _held.Add(character);
            foreach (Character holder in _holders)
                _loads[holder] = _loads.GetValueOrDefault(holder) + 1f / _holders.Count;
        }
    }

    private void FindHolders(Character hanging)
    {
        _holders.Clear();
        _visited.Clear();
        _toVisit.Clear();
        _visited.Add(hanging);
        _toVisit.Push(hanging);
        while (_toVisit.Count > 0)
        {
            Character current = _toVisit.Pop();
            foreach (Rope rope in _tautRopes)
            {
                if (!rope.Has(current)) continue;
                Character other = rope.Other(current);
                if (!_visited.Add(other)) continue;
                if (IsHanging(other)) _toVisit.Push(other);
                else _holders.Add(other);
            }
        }
    }

    // Keeps a player within the length of the rope.
    private static void Pull(Rope rope, Character character)
    {
        Character other = rope.Other(character);
        bool hanging = IsHanging(character);
        bool otherHanging = IsHanging(other);
        // Holding someone is handled by Carry.
        if (!hanging && otherHanging) return;

        Vector3 direction = rope.DirectionFrom(character);
        float separation = Vector3.Dot(other.data.avarageVelocity - character.data.avarageVelocity, direction);
        float pull = Mathf.Clamp(Stiffness * rope.Stretch + Damping * separation, 0f, MaxPull);
        if (hanging == otherHanging) pull *= 0.5f;

        if (hanging)
        {
            AddForce(character, direction * pull);
        }
        else if (character.data.isGrounded)
        {
            direction.y = 0f;
            AddForce(character, direction * pull);
        }
        else if (character.data.isClimbing && character.data.currentClimbHandle == null && character.IsLocal)
        {
            // Climbers follow a point of the wall: forces hardly move them.
            character.data.climbPos += direction * (Mathf.Min(rope.Stretch, 1f) * ClimberPullBack * Time.fixedDeltaTime);
        }
    }

    // Hanging from a rope is not falling, and lets the player catch their breath.
    private static void Hold(Character character, float restStamina)
    {
        character.data.sinceGrounded = Mathf.Min(character.data.sinceGrounded, MaxFallTime);
        character.data.sinceJump = Mathf.Min(character.data.sinceJump, MaxFallTime);
        if (character.IsLocal && restStamina > 0f) character.AddStamina(restStamina * Time.fixedDeltaTime);
    }

    // The effect of the weight on a player who holds others.
    private void Carry(Character holder, float load, float climberStaminaCost, float groundPull)
    {
        // Hanging from a piton: it takes the weight.
        if (holder.data.currentClimbHandle != null) return;

        if (holder.data.isClimbingAnything)
        {
            if (holder.IsLocal && climberStaminaCost > 0f)
                UseStamina(holder, load * climberStaminaCost * Time.fixedDeltaTime, true, false);
            return;
        }

        Vector3 direction = Vector3.zero;
        foreach (Rope rope in _tautRopes)
            if (rope.Has(holder) && IsHanging(rope.Other(holder))) direction += rope.DirectionFrom(holder);
        direction.y = 0f;
        AddForce(holder, direction.normalized * (load * groundPull));
    }

    private static void AddForce(Character character, Vector3 acceleration)
    {
        foreach (Bodypart part in character.refs.ragdoll.partList)
            part.AddForce(acceleration, ForceMode.Acceleration);
    }
}
