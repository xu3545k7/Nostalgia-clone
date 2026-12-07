using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// One examiner's mark, drawn as a graduated scale rather than a progress bar.
/// </summary>
/// <remarks>
/// **Why a scale and not a bar.** A filled rectangle in a hollow rectangle is the
/// one shape on this page that could only have come from a piece of software.
/// Everything around it -- the rules, the page frame, the grade's border -- is
/// printed, worn and lit; a flat block of colour beside them reads as a sticker.
/// A ruled scale with an inked hairline, graduations at the quarters and a gilt
/// index says the same number and belongs to the paper.
///
/// **Why the graduations are not decoration.** A bare bar answers "how full" but
/// never "how full out of what" -- you cannot see 75 on it, and 75 is the mark
/// that matters here, because it is the pass. The tick at the halfway point and
/// the taller ones at the ends give the eye something to measure against, so a
/// mark can be read as *nearly there* or *well past* without reading the number.
///
/// **Why the index lozenge.** The band alone ends in a butt edge whose exact
/// position is hard to fix against a busy ground. A small diamond sitting on the
/// end is a point, and a point can be located precisely -- the same reason an
/// instrument has a needle and not just a coloured column.
///
/// **Why the scale is sunk into a channel.** A hairline and five ticks on bare
/// paper have no body: the eye reads "a line with a gold dash on it", and the
/// unearned part of the mark is not part of anything -- it is the paper. The
/// channel is one soft band laid along the axis, dark at its upper edge and
/// light at its lower one, which is where a groove in paper catches the light;
/// it is what turns the row into a vessel with a level in it. It is drawn by a
/// ribbon running right to left, because that flips the lit side and a flipped
/// ribbon is a concave one.
///
/// **Why one band and not a ruled frame.** The first version drew the channel's
/// two lips as rules. Two long parallel lines with the band between them read as
/// a box with something in it, not as a groove -- the eye takes any pair of
/// matched lines as a frame. A single soft band and a shadow seated under the
/// gilt say the same thing and add no edges.
///
/// **Why the gilt is uneven.** A band of one alpha from end to end is the last
/// machine-made thing left on the row. Gilding goes first off the high points,
/// so the band is laid with a per-point fade on a fixed hash of the seed: it
/// stays one continuous ribbon (breaking it would read as a dashed line, which
/// means something else) but it is thin here and full there, and its start is
/// faded rather than cut square. The polish line and the seated shadow follow
/// the same fade, so the three move together instead of sliding against it.
///
/// **Why the pass line shows through the gilt.** The pass is the one number on
/// the scale worth marking, and marking it *over* the band would be a scratch
/// across the gold. It is ruled on the bed instead, full height, and the gilt
/// laid over it opens a hairline there -- so one mark reads as a datum while you
/// are short of it and as a seam in the gold once you are past it. Where the
/// pass falls on a graduation (the examiner's panel passes at 75, which is the
/// three-quarter tick) the graduation gives way to it rather than doubling up.
/// </remarks>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class CriterionBarGraphic : MaskableGraphic
{
    [SerializeField, Range(0f, 1f)] private float value01;
    [SerializeField, Range(0f, 1f)] private float pass01 = 0.75f;
    [SerializeField] private Color fill = new Color(0.76f, 0.57f, 0.25f, 1f);
    [SerializeField] private Color ink = new Color(0.24f, 0.17f, 0.09f, 1f);
    [SerializeField] private int seed = 3;

    /// <summary>Sets the mark (0..1) and the colour it is earned in.</summary>
    public void Set(float value, Color colour)
    {
        value01 = Mathf.Clamp01(value);
        fill = colour;
        SetVerticesDirty();
    }

    public void Engrave(Color inkColour, int inkSeed)
    {
        ink = inkColour;
        seed = inkSeed;
        SetVerticesDirty();
    }

    /// <summary>
    /// Where the pass falls on this scale, as a fraction of its length.
    /// </summary>
    /// <remarks>
    /// 每一處的及格線都不在同一個位置：評審講評是百分制的 75，實力評分那兩頁
    /// 是「普通」除以滿分（演奏會 4000/7000、練習 3000/6000）。所以這個數字得
    /// 由叫的人給，不能寫死 —— 一條指著錯地方的及格線比不畫更糟。
    /// </remarks>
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
        if (r.width < 12f || r.height < 5f) return;

        OrnamentPen pen = OrnamentPen.Default;
        float mid = r.center.y;
        float left = r.xMin;
        float right = r.xMax;
        float span = r.width;
        float band = r.height * 0.46f;

        Color rule = new Color(ink.r, ink.g, ink.b, ink.a * 0.74f);

        // 槽。路徑是**從右畫到左**的 —— Ribbon 的亮面跟著法線走，反過來畫就
        // 把暗的一緣換到上面、亮的一緣換到下面，而那正是凹下去的那種受光。
        var bed = new List<Vector2>
        {
            new Vector2(right - 0.8f, mid),
            new Vector2(left + 0.8f, mid),
        };
        pen.Ribbon(vh, bed, band * 1.45f, new Color(ink.r, ink.g, ink.b, ink.a * 0.17f), 1f);

        // 尺身。比成績的帶子細，而且是墨色不是金色 —— 刻度是紙上印好的，
        // 成績是後來填上去的，兩者不該是同一種東西。
        pen.WornLine(vh, new Vector2(left, mid), 0f, span, 1.4f, rule, seed, 0.20f);

        float passX = left + span * Mathf.Clamp01(pass01);
        bool passInside = pass01 > 0.02f && pass01 < 0.98f;

        for (int i = 0; i <= 4; i++)
        {
            float x = Mathf.Lerp(left, right, i * 0.25f);
            // 及格線就站在這一格上的時候，讓位給它：同一個位置兩筆墨會變粗一倍。
            if (passInside && Mathf.Abs(x - passX) < 1.6f) continue;
            // 兩端最長、中間次之、四分之一處最短：這樣不用數也知道哪一格是一半。
            float height = r.height * (i == 0 || i == 4 ? 0.90f : i == 2 ? 0.62f : 0.38f);
            pen.WornLine(vh, new Vector2(x, mid - height * 0.5f), 90f, height, 1.4f, rule,
                seed + 7 * (i + 1), 0.12f);
        }

        // 及格線先刻在槽底，金箔隨後蓋上去 —— 見類別說明。
        if (passInside)
            pen.WornLine(vh, new Vector2(passX, mid - r.height * 0.45f), 90f, r.height * 0.90f,
                1.5f, new Color(ink.r, ink.g, ink.b, ink.a * 0.66f), seed + 101, 0.06f);

        if (value01 <= 0.001f) return;

        float end = left + span * value01;
        if (end - left > band * 0.5f)
        {
            var path = new List<Vector2>();
            var fade = new List<float>();
            int steps = Mathf.Clamp(Mathf.RoundToInt((end - left) / 14f), 3, 20);
            for (int i = 0; i <= steps; i++)
            {
                path.Add(new Vector2(Mathf.Lerp(left, end, i / (float)steps), mid));
                float worn = 0.82f + 0.18f * OrnamentPen.Wobble(seed * 17 + i, 41);
                // 起點淡一階，帶子的頭才不是切齊的一刀。
                fade.Add(i == 0 ? worn * 0.55f : worn);
            }
            if (passInside && passX > left + 2.5f && passX < end - 2.5f)
                Seam(path, fade, passX);

            pen.Ribbon(vh, path, band, fill, 0.9f, fade);

            // 拋光的那一條：帶子上半再一道窄的亮帶。金和黃銅的差別就在這裡。
            Color polish = Color.Lerp(fill, Color.white, 0.55f);
            polish.a = fill.a * 0.46f;
            Raise(path, band * 0.19f);
            pen.Ribbon(vh, path, band * 0.30f, polish, 0f, fade);

            // 座影：金箔踩在槽底上的那一條。沒有它，帶子是浮在紙上的。
            Raise(path, -(band * 0.19f + band * 0.52f));
            pen.Ribbon(vh, path, 1.7f, new Color(0.04f, 0.025f, 0.015f, fill.a * 0.34f), 0f, fade);
        }

        // 指針自己的影子，再一次把它從紙上抬起來。
        float size = r.height * 0.86f;
        pen.Bead(vh, new Vector2(end + 1.1f, mid - 1.1f), size * 0.42f,
            new Color(0.05f, 0.03f, 0.02f, 0.26f));
        OrnamentPen.Lozenge(vh, new Vector2(end, mid), size, 0.58f, fill, ink);
        // 指針上的一點高光。拋光過的金屬是從這一點被認出來的 —— 沒有它，菱形
        // 只是一塊和帶子同色的三角形。
        pen.Bead(vh, new Vector2(end - r.height * 0.085f, mid + r.height * 0.17f),
            r.height * 0.12f, Color.Lerp(fill, Color.white, 0.78f));
    }

    /// <summary>Moves a path bodily up or down, so three bands share one fade.</summary>
    private static void Raise(List<Vector2> path, float dy)
    {
        for (int i = 0; i < path.Count; i++) path[i] = new Vector2(path[i].x, path[i].y + dy);
    }

    /// <summary>Opens a hairline in the gilt where the pass line runs under it.</summary>
    private static void Seam(List<Vector2> path, List<float> fade, float x)
    {
        const float half = 1.15f;
        float y = path[0].y;
        // 窗口裡原有的取樣點要先清掉，不然帶子會在這兩單位內倒車。
        for (int i = path.Count - 1; i >= 0; i--)
        {
            if (Mathf.Abs(path[i].x - x) >= half) continue;
            path.RemoveAt(i);
            fade.RemoveAt(i);
        }

        int at = path.Count;
        for (int i = 0; i < path.Count; i++)
        {
            if (path[i].x <= x) continue;
            at = i;
            break;
        }

        float worn = fade[Mathf.Clamp(at, 0, fade.Count - 1)] * 0.92f;
        path.Insert(at, new Vector2(x + half, y));
        fade.Insert(at, worn);
        path.Insert(at, new Vector2(x, y));
        fade.Insert(at, 0.14f);
        path.Insert(at, new Vector2(x - half, y));
        fade.Insert(at, worn);
    }
}
