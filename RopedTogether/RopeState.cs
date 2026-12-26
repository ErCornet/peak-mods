using System;
using System.Collections;
using System.Collections.Generic;
using Photon.Pun;
using Hashtable = ExitGames.Client.Photon.Hashtable;

namespace RopedTogether;

/// <summary>A rope between two players, known by their actor numbers (A is always the lowest).</summary>
public readonly struct RopeLink
{
    public readonly int A;
    public readonly int B;
    public readonly float Length;

    public RopeLink(int a, int b, float length)
    {
        A = Math.Min(a, b);
        B = Math.Max(a, b);
        Length = length;
    }

    public bool Has(int actor) => A == actor || B == actor;

    public int Other(int actor) => A == actor ? B : A;
}

/// <summary>
/// The ropes of the room. Each one is a room property, so that Photon gives them to everyone, late joiners included.
/// A player property tells who has the mod.
/// </summary>
public static class RopeState
{
    private const string RopePrefix = "rope:";
    private const string ModProperty = "RopedTogether";

    public static readonly List<RopeLink> Links = new();

    public static void Refresh()
    {
        Links.Clear();
        if (!PhotonNetwork.InRoom) return;

        if (!PhotonNetwork.LocalPlayer.CustomProperties.ContainsKey(ModProperty))
            PhotonNetwork.LocalPlayer.SetCustomProperties(new Hashtable { [ModProperty] = true });

        foreach (DictionaryEntry property in PhotonNetwork.CurrentRoom.CustomProperties)
        {
            if (property.Key is not string key || !key.StartsWith(RopePrefix, StringComparison.Ordinal)) continue;
            string[] actors = key.Substring(RopePrefix.Length).Split('-');
            if (property.Value is float length && actors.Length == 2
                && int.TryParse(actors[0], out int a) && int.TryParse(actors[1], out int b))
                Links.Add(new RopeLink(a, b, length));
        }
    }

    public static bool HasMod(Character character) =>
        character.photonView.Owner?.CustomProperties.ContainsKey(ModProperty) == true;

    public static bool AreTied(int actor, int other)
    {
        foreach (RopeLink link in Links)
            if (link.Has(actor) && link.Has(other)) return true;
        return false;
    }

    public static void Tie(int actor, int other, float length) => Set(new RopeLink(actor, other, length), length);

    public static void Untie(int actor, int other) => Set(new RopeLink(actor, other, 0f), null);

    public static void UntieAll(int actor)
    {
        foreach (RopeLink link in Links)
            if (link.Has(actor)) Set(link, null);
    }

    // A null value removes the property.
    private static void Set(RopeLink link, object? value) =>
        PhotonNetwork.CurrentRoom.SetCustomProperties(new Hashtable { [$"{RopePrefix}{link.A}-{link.B}"] = value });
}
