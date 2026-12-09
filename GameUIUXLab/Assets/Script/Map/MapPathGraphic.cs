using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(CanvasRenderer))]
internal sealed class MapPathGraphic : MaskableGraphic
{
    private struct Stroke
    {
        public Vector2 Start;
        public Vector2 End;
        public int DashCount;
        public Vector2 DashSize;
        public Color32 Color;
    }

    private readonly List<Stroke> strokes = new();

    public void AddRoute(Vector2 start, Vector2 end, Vector2 dashSize, Color32 color)
    {
        strokes.Add(new Stroke
        {
            Start = start,
            End = end,
            DashCount = Mathf.Max(2, Mathf.CeilToInt(Vector2.Distance(start, end) / 18f)),
            DashSize = dashSize,
            Color = color
        });
    }

    public void SetRouteStyle(int index, Vector2 dashSize, Color32 color)
    {
        Stroke stroke = strokes[index];
        stroke.DashSize = dashSize;
        stroke.Color = color;
        strokes[index] = stroke;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        foreach (Stroke stroke in strokes)
        {
            Vector2 direction = (stroke.End - stroke.Start).normalized;
            Vector2 halfLength = direction * (stroke.DashSize.x * .5f);
            Vector2 halfWidth = Vector2.Perpendicular(direction) * (stroke.DashSize.y * .5f);
            for (int i = 0; i < stroke.DashCount; i++)
            {
                Vector2 center = Vector2.Lerp(stroke.Start, stroke.End, (i + .5f) / stroke.DashCount);
                int start = mesh.currentVertCount;
                mesh.AddVert(center - halfLength - halfWidth, stroke.Color, Vector2.zero);
                mesh.AddVert(center - halfLength + halfWidth, stroke.Color, Vector2.zero);
                mesh.AddVert(center + halfLength + halfWidth, stroke.Color, Vector2.zero);
                mesh.AddVert(center + halfLength - halfWidth, stroke.Color, Vector2.zero);
                mesh.AddTriangle(start, start + 1, start + 2);
                mesh.AddTriangle(start, start + 2, start + 3);
            }
        }
    }
}

