using System.Collections.Generic;
using UnityEngine;

namespace RopedTogether;

/// <summary>Draws the ropes: straight when taut, hanging and resting on the ground when slack.</summary>
public class RopeView
{
    private const int Points = 20;
    private const float Width = 0.06f;
    private static readonly Color RopeColor = new(0.78f, 0.62f, 0.38f);

    private readonly Transform _parent;
    private readonly List<LineRenderer> _lines = new();
    private Material? _material;

    public RopeView(Transform parent) => _parent = parent;

    public void Draw()
    {
        int used = 0;
        foreach (RopeLink link in RopeState.Links)
        {
            if (!RopePhysics.TryGetEnds(link, out Character a, out Character b)) continue;
            if (used == _lines.Count) _lines.Add(CreateLine());
            LineRenderer line = _lines[used++];
            line.enabled = true;
            SetPoints(line, a.refs.hip.transform.position, b.refs.hip.transform.position, link.Length);
        }
        for (int i = used; i < _lines.Count; i++) _lines[i].enabled = false;
    }

    private static void SetPoints(LineRenderer line, Vector3 from, Vector3 to, float length)
    {
        float distance = Vector3.Distance(from, to);
        // Depth of a parabola of that length (approximation), at most the rope folded in two.
        float slack = Mathf.Max(0f, length - distance);
        float sag = Mathf.Min(Mathf.Sqrt(3f / 8f * distance * slack), length * 0.5f);

        for (int i = 0; i < Points; i++)
        {
            float t = i / (Points - 1f);
            Vector3 straight = Vector3.Lerp(from, to, t);
            Vector3 point = straight + Vector3.down * (4f * sag * t * (1f - t));
            if (sag > 0.05f && i > 0 && i < Points - 1)
            {
                RaycastHit ground = HelperFunctions.LineCheck(straight, point, HelperFunctions.LayerType.TerrainMap);
                if (ground.transform != null) point = ground.point + Vector3.up * Width;
            }
            line.SetPosition(i, point);
        }
    }

    private LineRenderer CreateLine()
    {
        if (_material == null)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            _material = new Material(shader) { color = RopeColor };
            if (_material.HasProperty("_Smoothness")) _material.SetFloat("_Smoothness", 0f);
        }

        var go = new GameObject("Rope");
        go.transform.SetParent(_parent, false);
        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = _material;
        line.useWorldSpace = true;
        line.positionCount = Points;
        line.startWidth = line.endWidth = Width;
        line.numCapVertices = 2;
        line.generateLightingData = true;
        return line;
    }
}
