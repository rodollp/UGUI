using UnityEngine;
using UnityEngine.UI;

[RequireComponent(typeof(CanvasRenderer))]
public sealed class CardTargetArrow : MaskableGraphic
{
    private Vector2 start;
    private Vector2 end;

    public void Show(Vector2 origin, Vector2 destination, bool validTarget)
    {
        start = origin;
        end = destination;
        color = validTarget ? new Color(1f, .88f, .22f) : new Color(.93f, .28f, .20f);
        gameObject.SetActive(true);
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        Vector2 delta = end - start;
        float distance = delta.magnitude;
        if (distance < 8f) return;

        Vector2 sideways = new Vector2(-delta.y, delta.x).normalized;
        Vector2 control = (start + end) * .5f + sideways * Mathf.Min(110f, distance * .36f);
        Vector2 direction = (end - control).normalized;
        float headLength = Mathf.Min(36f, distance * .36f);
        Vector2 neck = end - direction * headLength;
        DrawShaft(mesh, control, neck, 10f, new Color(.23f, .045f, .025f));
        DrawHead(mesh, end, neck, direction, headLength * .61f, new Color(.23f, .045f, .025f));
        DrawShaft(mesh, control, neck, 7f, color);
        DrawHead(mesh, end - direction * 4f, neck - direction * 2f, direction, headLength * .46f, color);
    }

    private void DrawShaft(VertexHelper mesh, Vector2 control, Vector2 neck, float thickness, Color tint)
    {
        const int segments = 20;
        int first = mesh.currentVertCount;
        for (int i = 0; i <= segments; i++)
        {
            float t = (float)i / segments;
            Vector2 a = Vector2.Lerp(start, control, t);
            Vector2 b = Vector2.Lerp(control, neck, t);
            Vector2 point = Vector2.Lerp(a, b, t);
            Vector2 tangent = b - a;
            Vector2 normal = new Vector2(-tangent.y, tangent.x).normalized * thickness;
            mesh.AddVert(point + normal, tint, Vector2.zero);
            mesh.AddVert(point - normal, tint, Vector2.zero);
            if (i == 0) continue;
            int index = first + i * 2;
            mesh.AddTriangle(index - 2, index, index - 1);
            mesh.AddTriangle(index, index + 1, index - 1);
        }
    }

    private static void DrawHead(VertexHelper mesh, Vector2 end, Vector2 neck, Vector2 direction,
        float width, Color tint)
    {
        Vector2 wing = new Vector2(-direction.y, direction.x) * width;
        int head = mesh.currentVertCount;
        mesh.AddVert(end, tint, Vector2.zero);
        mesh.AddVert(neck + wing, tint, Vector2.zero);
        mesh.AddVert(neck - wing, tint, Vector2.zero);
        mesh.AddTriangle(head, head + 2, head + 1);
    }
}
