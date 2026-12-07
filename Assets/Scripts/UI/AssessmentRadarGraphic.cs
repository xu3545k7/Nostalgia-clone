using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The examiner's four marks as one figure: a four-pointed plate with the pass
/// drawn on it as a dashed ring.
/// </summary>
/// <remarks>
/// **Why a figure and not four bars.** Four bars in a column are four separate
/// instruments; the only way to compare them is to measure four left-to-right
/// distances against each other, which is work. Four marks on one closed shape
/// are a single silhouette, and a silhouette is read at a glance -- a dent on
/// one side is the answer to "what do I need to work on", which is the only
/// question this panel exists to answer.
///
/// **Why the pass is a ring and not a tick on each axis.** Drawn once, closed,
/// and dashed, it is obviously a reference rather than a result, and the whole
/// of it can be read in one move: anything of yours inside the ring is short.
/// Four separate pass ticks say the same thing four times and never say it
/// about the shape as a whole.
///
/// **Why dashed.** The ring and the mark are both closed quadrilaterals of
/// similar size, so they need to differ in *kind*, not in weight. A heavier
/// solid ring reads as a second score. A broken line is a printed rule -- an
/// engraver's convention for "this is the grid, not the data".
///
/// **Why the fill is weak and the edge is strong.** The area carries the shape
/// and the edge carries the value. A strong fill would bury the inner rings
/// (which are the only way to judge *how far* short a dent is) and would fight
/// the paper; a strong edge keeps the four vertices locatable to the pixel.
///
/// **What it does not do.** It cannot be read to the point: the number beside
/// each criterion in the list is what tells you 64 rather than "about two
/// thirds". The figure answers shape, the list answers value, and neither is
/// asked to do the other's job.
/// </remarks>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class AssessmentRadarGraphic : MaskableGraphic
{
    /// <summary>四個方向的成績（0..1），順序是上、右、下、左。</summary>
    [SerializeField] private float[] marks = new float[4];
    /// <summary>每一個頂點的顏色 —— 達標是金，沒達標是暖紅。</summary>
    [SerializeField] private Color[] vertexInks =
    {
        new Color(0.64f, 0.46f, 0.17f, 1f), new Color(0.64f, 0.46f, 0.17f, 1f),
        new Color(0.64f, 0.46f, 0.17f, 1f), new Color(0.64f, 0.46f, 0.17f, 1f),
    };
    [SerializeField] private Color gilt = new Color(0.64f, 0.46f, 0.17f, 1f);
    [SerializeField] private Color ink = new Color(0.24f, 0.17f, 0.09f, 1f);
    [SerializeField, Range(0f, 1f)] private float pass01 = 0.75f;
    [SerializeField] private int seed = 5;

    private readonly List<Vector2> scratch = new List<Vector2> { Vector2.zero, Vector2.zero };
    private readonly List<Vector2> outline = new List<Vector2>(6);

    /// <summary>Sets the four marks (0..1, clockwise from the top) and their colours.</summary>
    public void Set(float[] values01, Color[] colours)
    {
        if (values01 == null) return;
        for (int i = 0; i < 4 && i < values01.Length; i++)
            marks[i] = Mathf.Clamp01(values01[i]);
        // 顏色只換頂點 —— 形狀本身永遠是金的。拿第一項的顏色去染整塊面的話，
        // 「完整度沒過」會讓整個圖形變紅，而那不是它的意思。
        if (colours != null)
            for (int i = 0; i < 4 && i < colours.Length; i++) vertexInks[i] = colours[i];
        SetVerticesDirty();
    }

    public void Engrave(Color inkColour, int inkSeed)
    {
        ink = inkColour;
        seed = inkSeed;
        SetVerticesDirty();
    }

    /// <summary>The colour the figure itself is drawn in.</summary>
    public void Gild(Color colour)
    {
        gilt = colour;
        SetVerticesDirty();
    }

    /// <summary>Where the pass ring sits, as a fraction of the full radius.</summary>
    public void MarkPass(float fraction)
    {
        float wanted = Mathf.Clamp01(fraction);
        if (Mathf.Abs(wanted - pass01) < 0.0005f) return;
        pass01 = wanted;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Rect r = GetPixelAdjustedRect();
        float radius = Mathf.Min(r.width, r.height) * 0.5f;
        if (radius < 18f) return;

        OrnamentPen pen = OrnamentPen.Default;
        Vector2 c = r.center;

        // 底。很淡的一塊，讓圖形有地可站 —— 沒有它，四條格線是懸空的。
        Fan(vh, c, radius, 1f, 1f, 1f, 1f, new Color(ink.r, ink.g, ink.b, ink.a * 0.07f));

        // 格線。四分之一一圈，外圈最實。
        Ring(vh, pen, c, radius, 0.25f, new Color(ink.r, ink.g, ink.b, ink.a * 0.24f), 1.2f, 11);
        Ring(vh, pen, c, radius, 0.50f, new Color(ink.r, ink.g, ink.b, ink.a * 0.24f), 1.2f, 23);
        Ring(vh, pen, c, radius, 1.00f, new Color(ink.r, ink.g, ink.b, ink.a * 0.42f), 1.4f, 37);

        // 軸。
        Color axis = new Color(ink.r, ink.g, ink.b, ink.a * 0.26f);
        for (int a = 0; a < 4; a++)
        {
            Vector2 tip = Point(c, radius, a, 1f);
            pen.WornLine(vh, c, Heading(a), (tip - c).magnitude, 1.2f, axis, seed + 53 + a, 0.18f);
        }

        // 及格圈。虛線 —— 見類別說明。
        DashedRing(vh, pen, c, radius, Mathf.Clamp01(pass01),
            new Color(ink.r, ink.g, ink.b, ink.a * 0.70f), 1.7f);

        float biggest = Mathf.Max(Mathf.Max(marks[0], marks[1]), Mathf.Max(marks[2], marks[3]));
        if (biggest < 0.02f) return;

        // 成績：先鋪面，再描一圈金邊。
        Color face = new Color(gilt.r, gilt.g, gilt.b, gilt.a * 0.30f);
        Fan(vh, c, radius, marks[0], marks[1], marks[2], marks[3], face);

        outline.Clear();
        Vector2 seam = Vector2.Lerp(Point(c, radius, 3, marks[3]), Point(c, radius, 0, marks[0]), 0.5f);
        // 起點擺在最後一條邊的中點，而不是某個頂點：Ribbon 的頭尾是兩個各自算
        // 法線的端點，接在角上會留一個缺口，接在邊中間則兩端的切線一致。
        outline.Add(seam);
        for (int a = 0; a < 4; a++) outline.Add(Point(c, radius, a, marks[a]));
        outline.Add(seam);
        pen.Ribbon(vh, outline, radius * 0.030f, gilt, 0.6f);

        // 頂點。達標和沒達標在這裡分色 —— 形狀告訴你哪一邊凹，顏色告訴你它凹到
        // 線裡面去了。
        float size = radius * 0.155f;
        for (int a = 0; a < 4; a++)
        {
            Color vertex = vertexInks[a];
            OrnamentPen.Lozenge(vh, Point(c, radius, a, marks[a]), size, 1f, vertex, ink);
            pen.Bead(vh, Point(c, radius, a, marks[a]) + new Vector2(-size * 0.14f, size * 0.17f),
                size * 0.17f, Color.Lerp(vertex, Color.white, 0.78f));
        }
    }

    /// <summary>上、右、下、左。</summary>
    private static Vector2 Direction(int axis)
    {
        switch (axis)
        {
            case 0: return Vector2.up;
            case 1: return Vector2.right;
            case 2: return Vector2.down;
            default: return Vector2.left;
        }
    }

    private static float Heading(int axis) => 90f - axis * 90f;

    private static Vector2 Point(Vector2 centre, float radius, int axis, float k)
    {
        return centre + Direction(axis) * (radius * Mathf.Clamp01(k));
    }

    /// <summary>The quadrilateral as four triangles off the centre.</summary>
    private static void Fan(VertexHelper vh, Vector2 c, float radius,
        float k0, float k1, float k2, float k3, Color colour)
    {
        if (colour.a <= 0.003f) return;
        int start = vh.currentVertCount;
        // 中心略濃、邊緣略淡：平坦的一塊顏色在這個尺寸會像色紙。
        Color core = new Color(colour.r, colour.g, colour.b, Mathf.Min(1f, colour.a * 1.30f));
        Color rim = new Color(colour.r, colour.g, colour.b, colour.a * 0.84f);
        OrnamentPen.AddVertex(vh, c, core);
        float[] k = { k0, k1, k2, k3 };
        for (int a = 0; a < 4; a++) OrnamentPen.AddVertex(vh, Point(c, radius, a, k[a]), rim);
        for (int a = 0; a < 4; a++)
            vh.AddTriangle(start, start + 1 + a, start + 1 + (a + 1) % 4);
    }

    private void Ring(VertexHelper vh, OrnamentPen pen, Vector2 c, float radius, float k,
        Color colour, float width, int salt)
    {
        for (int a = 0; a < 4; a++)
        {
            Vector2 p0 = Point(c, radius, a, k);
            Vector2 p1 = Point(c, radius, (a + 1) % 4, k);
            Vector2 span = p1 - p0;
            pen.WornLine(vh, p0, Mathf.Atan2(span.y, span.x) * Mathf.Rad2Deg, span.magnitude,
                width, colour, seed + salt + a, 0.12f);
        }
    }

    private void DashedRing(VertexHelper vh, OrnamentPen pen, Vector2 c, float radius, float k,
        Color colour, float width)
    {
        float dash = radius * 0.085f;
        float gap = radius * 0.062f;
        if (dash < 1f) return;
        for (int a = 0; a < 4; a++)
        {
            Vector2 p0 = Point(c, radius, a, k);
            Vector2 p1 = Point(c, radius, (a + 1) % 4, k);
            float length = Vector2.Distance(p0, p1);
            if (length < 2f) continue;
            Vector2 step = (p1 - p0) / length;
            for (float t = 0f; t < length - 0.5f; t += dash + gap)
            {
                scratch[0] = p0 + step * t;
                scratch[1] = p0 + step * Mathf.Min(length, t + dash);
                pen.Ribbon(vh, scratch, width, colour, 0f);
            }
        }
    }
}
