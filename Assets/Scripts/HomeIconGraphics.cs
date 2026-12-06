using UnityEngine;
using UnityEngine.UI;

// Vektorinė "Home" ikonėlė: nereikia sprite ar tekstūros, aštri abiem akims VR.
[RequireComponent(typeof(CanvasRenderer))]
public class HomeIconGraphic : MaskableGraphic
{
    public Color doorColor = new Color(.08f, .13f, .17f); // turi sutapti su mygtuko fonu
    VertexHelper vertices;

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear(); vertices = vh;
        // Kūnas
        Poly(color, new Vector2(.20f, .10f), new Vector2(.20f, .52f), new Vector2(.50f, .78f), new Vector2(.80f, .52f), new Vector2(.80f, .10f));
        // Stogas (su iškyšomis)
        Line(new Vector2(.05f, .50f), new Vector2(.50f, .90f), .10f, color);
        Line(new Vector2(.50f, .90f), new Vector2(.95f, .50f), .10f, color);
        // Kaminas
        Poly(color, new Vector2(.68f, .72f), new Vector2(.68f, .90f), new Vector2(.78f, .90f), new Vector2(.78f, .62f));
        // Durys
        Poly(doorColor, new Vector2(.42f, .10f), new Vector2(.42f, .42f), new Vector2(.58f, .42f), new Vector2(.58f, .10f));
    }

    Vector2 Point(Vector2 p)
    {
        var r = rectTransform.rect;
        float s = Mathf.Min(r.width, r.height); // išlaiko kvadratą
        return new Vector2(r.center.x + (p.x - .5f) * s, r.center.y + (p.y - .5f) * s);
    }
    void Poly(Color c, params Vector2[] p)
    {
        int start = vertices.currentVertCount;
        foreach (var point in p) vertices.AddVert(Point(point), c, Vector2.zero);
        for (int i = 1; i < p.Length - 1; i++) vertices.AddTriangle(start, start + i, start + i + 1);
    }
    void Line(Vector2 a, Vector2 b, float width, Color c)
    {
        var d = b - a; var side = new Vector2(-d.y, d.x).normalized * width * .5f;
        Poly(c, a - side, b - side, b + side, a + side);
    }
}