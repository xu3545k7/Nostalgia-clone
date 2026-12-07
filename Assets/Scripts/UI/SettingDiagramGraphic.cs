using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The picture on a setting's tile: the thing this setting changes, drawn.
/// </summary>
/// <remarks>
/// **Why a scene and not a meter.** The first version drew the value -- a pill
/// that slid, a ruler that filled. It was redundant: the tile already prints the
/// value underneath in words, and the words are exact where a drawn ruler is a
/// guess. What the tile could not say was *what the number does*, which is the
/// question somebody scanning a wall of settings is actually asking.
///
/// **Two inks, and that is the whole idea.** Everything is drawn in the muted
/// ink except the one part this setting moves, which is gold. "Judgment line
/// height" is a dim track with a gold line across it; "note thickness" is the
/// same dim track with a gold note on it. The subject of the sentence is the
/// gold. Without that rule a schematic of the track would mean "something about
/// the track" and nothing more -- and half the settings are about the track.
///
/// **Why motifs are shared.** Twenty-odd pictures cover sixty-six settings,
/// because the settings come in families: five of them move something about the
/// arc, four about the piano keys. Within a family the name separates them. A
/// unique emblem each would be sixty-six things to learn and most of them would
/// be the same drawing with a different accent anyway.
/// </remarks>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class SettingDiagramGraphic : MaskableGraphic
{
    public enum Motif
    {
        /// <summary>沒有指定的時候：三條帶鈕的線，「一個可以調的東西」。</summary>
        Generic,
        Plug, Speaker, Piano, Keys,
        Track, Note, NoteArc, Speed, JudgeLine, Offset, Hold, Pedal,
        Burst, Combo, Popup, Camera,
        Screen, Gauge, Glow, Books, Globe, Hourglass, Sparkle,
    }

    [SerializeField] private Motif motif = Motif.Generic;
    [SerializeField] private Color ink = new Color(0.66f, 0.58f, 0.47f, 1f);
    [SerializeField] private Color lit = new Color(1.00f, 0.84f, 0.50f, 1f);

    public void Set(Motif kind)
    {
        if (motif == kind) return;
        motif = kind;
        SetVerticesDirty();
    }

    public void Paint(Color inkColour, Color litColour)
    {
        ink = inkColour;
        lit = litColour;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Rect r = GetPixelAdjustedRect();
        if (r.width < 12f || r.height < 12f) return;
        Vector2 c = r.center;
        float u = Mathf.Min(r.width, r.height);
        Color dim = Fade(ink, 0.62f);

        switch (motif)
        {
            case Motif.Plug: Plug(vh, c, u); break;
            case Motif.Speaker: Speaker(vh, c, u, dim); break;
            case Motif.Piano: Piano(vh, c, u, dim); break;
            case Motif.Keys: Keys(vh, c, u, dim); break;

            case Motif.Track: Track(vh, c, u, lit); break;
            case Motif.Note: Track(vh, c, u, dim); NoteBar(vh, c, u, -0.06f, lit); break;
            case Motif.NoteArc: Arc(vh, c, u, dim); break;
            case Motif.Speed: Speed(vh, c, u, dim); break;
            case Motif.JudgeLine: Track(vh, c, u, dim); JudgeLine(vh, c, u); break;
            case Motif.Offset: Offset(vh, c, u, dim); break;
            case Motif.Hold: Hold(vh, c, u, dim); break;
            case Motif.Pedal: Pedal(vh, c, u, dim); break;

            case Motif.Burst: Burst(vh, c, u, dim); break;
            case Motif.Combo: Combo(vh, c, u, dim); break;
            case Motif.Popup: Popup(vh, c, u, dim); break;
            case Motif.Camera: Camera(vh, c, u, dim); break;

            case Motif.Screen: Screen(vh, c, u, dim); break;
            case Motif.Gauge: Gauge(vh, c, u, dim); break;
            case Motif.Glow: Glow(vh, c, u); break;
            case Motif.Books: Books(vh, c, u, dim); break;
            case Motif.Globe: Globe(vh, c, u, dim); break;
            case Motif.Hourglass: Hourglass(vh, c, u, dim); break;
            case Motif.Sparkle: Sparkle(vh, c, u, dim); break;
            default: Generic(vh, c, u, dim); break;
        }
    }

    // ── 軌道那一家 ──────────────────────────────────────────────────────

    /// <summary>往遠處收的三條軌。好幾個設定都站在它上面，所以它得先畫得出來。</summary>
    private void Track(VertexHelper vh, Vector2 c, float u, Color colour)
    {
        float near = u * 0.44f, far = u * 0.17f;
        float bottom = c.y - u * 0.34f, top = c.y + u * 0.34f;
        float w = u * 0.028f;
        for (int i = -1; i <= 1; i++)
        {
            float k = i * 0.5f;
            Taper(vh, new Vector2(c.x + near * 2f * k, bottom), new Vector2(c.x + far * 2f * k, top),
                w, w * 0.6f, i == 0 ? Fade(colour, 0.5f) : colour);
        }
    }

    /// <summary>一顆橫躺的音符。y 是在圖裡的高度（-0.5 ~ 0.5）。</summary>
    private void NoteBar(VertexHelper vh, Vector2 c, float u, float y, Color colour)
    {
        float half = u * 0.26f;
        float thick = u * 0.075f;
        var at = new Vector2(c.x, c.y + u * y);
        Quad(vh, new Vector2(at.x - half, at.y - thick), new Vector2(at.x + half, at.y + thick), colour);
        Disc(vh, new Vector2(at.x - half, at.y), thick, colour);
        Disc(vh, new Vector2(at.x + half, at.y), thick, colour);
    }

    private void JudgeLine(VertexHelper vh, Vector2 c, float u)
    {
        float y = c.y - u * 0.26f;
        Quad(vh, new Vector2(c.x - u * 0.46f, y - u * 0.022f),
            new Vector2(c.x + u * 0.46f, y + u * 0.022f), lit);
        // 一支往上的箭頭：這一項調的是它的**高度**。
        Arrow(vh, new Vector2(c.x - u * 0.40f, y), new Vector2(c.x - u * 0.40f, c.y + u * 0.22f),
            u * 0.022f, u * 0.07f, lit);
    }

    /// <summary>音符和判定線之間的那一段：補償調的就是它。</summary>
    private void Offset(VertexHelper vh, Vector2 c, float u, Color dim)
    {
        float line = c.y - u * 0.24f;
        Quad(vh, new Vector2(c.x - u * 0.44f, line - u * 0.02f),
            new Vector2(c.x + u * 0.44f, line + u * 0.02f), dim);
        NoteBar(vh, c, u, 0.10f, dim);
        Arrow(vh, new Vector2(c.x, c.y + u * 0.055f), new Vector2(c.x, line + u * 0.03f),
            u * 0.024f, u * 0.075f, lit);
        Arrow(vh, new Vector2(c.x, line - u * 0.03f), new Vector2(c.x, c.y + u * 0.04f),
            u * 0.024f, u * 0.075f, lit);
    }

    private void Speed(VertexHelper vh, Vector2 c, float u, Color dim)
    {
        Track(vh, c, u, dim);
        NoteBar(vh, c, u, -0.12f, lit);
        for (int i = 0; i < 3; i++)
        {
            float y = c.y + u * (0.04f + i * 0.09f);
            float half = u * (0.22f - i * 0.05f);
            Quad(vh, new Vector2(c.x - half, y - u * 0.018f),
                new Vector2(c.x + half, y + u * 0.018f), Fade(lit, 0.62f - i * 0.17f));
        }
    }

    /// <summary>一條弧線加上落在尾端的音符。</summary>
    private void Arc(VertexHelper vh, Vector2 c, float u, Color dim)
    {
        Track(vh, c, u, dim);
        const int steps = 9;
        for (int i = 0; i <= steps; i++)
        {
            float t = i / (float)steps;
            float x = Mathf.Lerp(-0.36f, 0.02f, t);
            float y = Mathf.Lerp(0.34f, -0.14f, t) - 0.26f * Mathf.Sin(t * Mathf.PI);
            Disc(vh, new Vector2(c.x + u * x, c.y + u * y), u * 0.028f, Fade(lit, 0.35f + t * 0.65f));
        }
        NoteBar(vh, c, u, -0.14f, lit);
    }

    private void Hold(VertexHelper vh, Vector2 c, float u, Color dim)
    {
        Track(vh, c, u, dim);
        float half = u * 0.085f;
        Quad(vh, new Vector2(c.x - half, c.y - u * 0.18f), new Vector2(c.x + half, c.y + u * 0.30f), lit);
        Disc(vh, new Vector2(c.x, c.y + u * 0.30f), half, lit);
        Ring(vh, new Vector2(c.x, c.y - u * 0.20f), u * 0.20f, u * 0.035f, lit);
        Ring(vh, new Vector2(c.x, c.y - u * 0.20f), u * 0.30f, u * 0.020f, Fade(lit, 0.45f));
    }

    private void Pedal(VertexHelper vh, Vector2 c, float u, Color dim)
    {
        // 踏板是一塊斜的板子加一根柱子。
        Quad4(vh, new Vector2(c.x - u * 0.30f, c.y - u * 0.02f),
            new Vector2(c.x + u * 0.26f, c.y + u * 0.16f),
            new Vector2(c.x + u * 0.30f, c.y + u * 0.04f),
            new Vector2(c.x - u * 0.26f, c.y - u * 0.14f), lit);
        Quad(vh, new Vector2(c.x + u * 0.22f, c.y - u * 0.34f),
            new Vector2(c.x + u * 0.32f, c.y + u * 0.06f), dim);
        Quad(vh, new Vector2(c.x - u * 0.40f, c.y - u * 0.38f),
            new Vector2(c.x + u * 0.40f, c.y - u * 0.33f), dim);
    }

    private void Burst(VertexHelper vh, Vector2 c, float u, Color dim)
    {
        Quad(vh, new Vector2(c.x - u * 0.44f, c.y - u * 0.30f),
            new Vector2(c.x + u * 0.44f, c.y - u * 0.27f), dim);
        var at = new Vector2(c.x, c.y + u * 0.02f);
        for (int i = 0; i < 8; i++)
        {
            float a = i * Mathf.PI * 0.25f;
            var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            float len = u * (i % 2 == 0 ? 0.30f : 0.19f);
            Taper(vh, at + dir * (u * 0.07f), at + dir * len, u * 0.030f, u * 0.008f, lit);
        }
        Disc(vh, at, u * 0.065f, lit);
    }

    private void Combo(VertexHelper vh, Vector2 c, float u, Color dim)
    {
        Frame(vh, c, u * 0.88f, u * 0.62f, u * 0.028f, dim);
        for (int i = 0; i < 3; i++)
        {
            float x = c.x + u * (-0.14f + i * 0.14f);
            Quad(vh, new Vector2(x - u * 0.035f, c.y - u * 0.10f),
                new Vector2(x + u * 0.035f, c.y + u * 0.12f), lit);
        }
    }

    private void Popup(VertexHelper vh, Vector2 c, float u, Color dim)
    {
        // 一張判定的標籤：左端收成尖的，底下一條線。
        float top = c.y + u * 0.16f, bottom = c.y - u * 0.04f;
        Quad(vh, new Vector2(c.x - u * 0.22f, bottom), new Vector2(c.x + u * 0.34f, top), lit);
        Triangle(vh, new Vector2(c.x - u * 0.22f, top), new Vector2(c.x - u * 0.22f, bottom),
            new Vector2(c.x - u * 0.36f, (top + bottom) * 0.5f), lit);
        Quad(vh, new Vector2(c.x - u * 0.44f, c.y - u * 0.30f),
            new Vector2(c.x + u * 0.44f, c.y - u * 0.27f), dim);
    }

    private void Camera(VertexHelper vh, Vector2 c, float u, Color dim)
    {
        // 從斜上方看一片地面：視錐 ＋ 地平線。
        Quad(vh, new Vector2(c.x - u * 0.44f, c.y - u * 0.30f),
            new Vector2(c.x + u * 0.44f, c.y - u * 0.27f), dim);
        var eye = new Vector2(c.x - u * 0.26f, c.y + u * 0.30f);
        Disc(vh, eye, u * 0.075f, dim);
        Taper(vh, eye, new Vector2(c.x + u * 0.02f, c.y - u * 0.28f), u * 0.022f, u * 0.012f, lit);
        Taper(vh, eye, new Vector2(c.x + u * 0.36f, c.y - u * 0.28f), u * 0.022f, u * 0.012f, lit);
        for (int i = 0; i < 7; i++)
        {
            float t = i / 6f;
            Disc(vh, Vector2.Lerp(new Vector2(c.x + u * 0.04f, c.y - u * 0.26f),
                new Vector2(c.x + u * 0.34f, c.y - u * 0.26f), t), u * 0.016f, Fade(lit, 0.7f));
        }
    }

    // ── 聲音與輸入 ──────────────────────────────────────────────────────

    private void Speaker(VertexHelper vh, Vector2 c, float u, Color dim)
    {
        Quad(vh, new Vector2(c.x - u * 0.38f, c.y - u * 0.11f),
            new Vector2(c.x - u * 0.22f, c.y + u * 0.11f), lit);
        Quad4(vh, new Vector2(c.x - u * 0.22f, c.y - u * 0.11f),
            new Vector2(c.x - u * 0.22f, c.y + u * 0.11f),
            new Vector2(c.x - u * 0.02f, c.y + u * 0.30f),
            new Vector2(c.x - u * 0.02f, c.y - u * 0.30f), lit);
        for (int i = 0; i < 3; i++)
        {
            float rad = u * (0.14f + i * 0.11f);
            RingArc(vh, new Vector2(c.x - u * 0.02f, c.y), rad, u * 0.028f, -50f, 50f,
                Fade(lit, 0.85f - i * 0.22f));
        }
    }

    private void Piano(VertexHelper vh, Vector2 c, float u, Color dim)
    {
        // 從上面看的一台平台鋼琴：琴身一塊、鍵盤一條。
        Quad4(vh, new Vector2(c.x - u * 0.30f, c.y - u * 0.06f),
            new Vector2(c.x - u * 0.30f, c.y + u * 0.22f),
            new Vector2(c.x + u * 0.16f, c.y + u * 0.34f),
            new Vector2(c.x + u * 0.34f, c.y - u * 0.02f), dim);
        Quad(vh, new Vector2(c.x - u * 0.34f, c.y - u * 0.26f),
            new Vector2(c.x + u * 0.34f, c.y - u * 0.06f), lit);
        for (int i = 1; i < 6; i++)
        {
            float x = c.x - u * 0.34f + u * 0.68f * i / 6f;
            Quad(vh, new Vector2(x - u * 0.012f, c.y - u * 0.26f),
                new Vector2(x + u * 0.012f, c.y - u * 0.06f), Fade(dim, 0.9f));
        }
    }

    private void Keys(VertexHelper vh, Vector2 c, float u, Color dim)
    {
        float left = c.x - u * 0.40f, right = c.x + u * 0.40f;
        float bottom = c.y - u * 0.26f, top = c.y + u * 0.26f;
        const int white = 5;
        float pitch = (right - left) / white;
        for (int i = 0; i < white; i++)
        {
            float x0 = left + pitch * i;
            Quad(vh, new Vector2(x0 + u * 0.008f, bottom), new Vector2(x0 + pitch - u * 0.008f, top),
                i == 2 ? lit : dim);
        }
        for (int i = 0; i < white - 1; i++)
        {
            if (i == 1) continue;   // 兩黑三黑之間那個缺口
            float x = left + pitch * (i + 1);
            Quad(vh, new Vector2(x - u * 0.035f, c.y - u * 0.02f),
                new Vector2(x + u * 0.035f, top), Fade(ink, 0.95f));
        }
    }

    private void Plug(VertexHelper vh, Vector2 c, float u)
    {
        // 五針的 DIN 接頭：這個遊戲的輸入就是這個東西。
        Ring(vh, c, u * 0.34f, u * 0.045f, lit);
        for (int i = 0; i < 5; i++)
        {
            float a = Mathf.PI * (0.18f + i * 0.16f);
            Disc(vh, c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (u * 0.20f), u * 0.045f, lit);
        }
        Quad(vh, new Vector2(c.x - u * 0.09f, c.y - u * 0.40f),
            new Vector2(c.x + u * 0.09f, c.y - u * 0.30f), Fade(ink, 0.8f));
    }

    // ── 系統 ────────────────────────────────────────────────────────────

    private void Screen(VertexHelper vh, Vector2 c, float u, Color dim)
    {
        Frame(vh, new Vector2(c.x, c.y + u * 0.06f), u * 0.80f, u * 0.52f, u * 0.035f, lit);
        Quad(vh, new Vector2(c.x - u * 0.05f, c.y - u * 0.28f),
            new Vector2(c.x + u * 0.05f, c.y - u * 0.20f), dim);
        Quad(vh, new Vector2(c.x - u * 0.20f, c.y - u * 0.33f),
            new Vector2(c.x + u * 0.20f, c.y - u * 0.28f), dim);
    }

    private void Gauge(VertexHelper vh, Vector2 c, float u, Color dim)
    {
        var at = new Vector2(c.x, c.y - u * 0.14f);
        RingArc(vh, at, u * 0.34f, u * 0.05f, 20f, 160f, dim);
        for (int i = 0; i <= 4; i++)
        {
            float a = Mathf.Deg2Rad * Mathf.Lerp(160f, 20f, i / 4f);
            var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            Taper(vh, at + dir * (u * 0.26f), at + dir * (u * 0.33f), u * 0.022f, u * 0.022f, dim);
        }
        float needle = Mathf.Deg2Rad * 58f;
        Taper(vh, at, at + new Vector2(Mathf.Cos(needle), Mathf.Sin(needle)) * (u * 0.30f),
            u * 0.045f, u * 0.012f, lit);
        Disc(vh, at, u * 0.055f, lit);
    }

    private void Glow(VertexHelper vh, Vector2 c, float u)
    {
        Disc(vh, c, u * 0.11f, lit);
        for (int i = 0; i < 3; i++)
            Ring(vh, c, u * (0.19f + i * 0.09f), u * 0.030f, Fade(lit, 0.55f - i * 0.15f));
    }

    private void Books(VertexHelper vh, Vector2 c, float u, Color dim)
    {
        float bottom = c.y - u * 0.30f;
        float[] heights = { 0.46f, 0.56f, 0.38f, 0.50f };
        float left = c.x - u * 0.34f;
        for (int i = 0; i < heights.Length; i++)
        {
            float x = left + u * 0.19f * i;
            Quad(vh, new Vector2(x, bottom), new Vector2(x + u * 0.13f, bottom + u * heights[i]),
                i == 1 ? lit : dim);
        }
        Quad(vh, new Vector2(c.x - u * 0.42f, bottom - u * 0.05f),
            new Vector2(c.x + u * 0.42f, bottom), dim);
    }

    private void Globe(VertexHelper vh, Vector2 c, float u, Color dim)
    {
        Ring(vh, c, u * 0.34f, u * 0.04f, lit);
        Quad(vh, new Vector2(c.x - u * 0.34f, c.y - u * 0.018f),
            new Vector2(c.x + u * 0.34f, c.y + u * 0.018f), Fade(lit, 0.8f));
        // 一條經線：用細長的橢圓環逼近。
        for (int i = 0; i < 24; i++)
        {
            float a0 = i / 24f * Mathf.PI * 2f;
            float a1 = (i + 1) / 24f * Mathf.PI * 2f;
            var p0 = new Vector2(c.x + Mathf.Cos(a0) * u * 0.15f, c.y + Mathf.Sin(a0) * u * 0.34f);
            var p1 = new Vector2(c.x + Mathf.Cos(a1) * u * 0.15f, c.y + Mathf.Sin(a1) * u * 0.34f);
            Taper(vh, p0, p1, u * 0.018f, u * 0.018f, Fade(lit, 0.65f));
        }
    }

    private void Hourglass(VertexHelper vh, Vector2 c, float u, Color dim)
    {
        float half = u * 0.26f;
        Triangle(vh, new Vector2(c.x - half, c.y + u * 0.28f), new Vector2(c.x + half, c.y + u * 0.28f),
            c, lit);
        Triangle(vh, new Vector2(c.x - half, c.y - u * 0.28f), new Vector2(c.x + half, c.y - u * 0.28f),
            c, Fade(lit, 0.55f));
        Quad(vh, new Vector2(c.x - u * 0.32f, c.y + u * 0.28f),
            new Vector2(c.x + u * 0.32f, c.y + u * 0.33f), dim);
        Quad(vh, new Vector2(c.x - u * 0.32f, c.y - u * 0.33f),
            new Vector2(c.x + u * 0.32f, c.y - u * 0.28f), dim);
    }

    private void Sparkle(VertexHelper vh, Vector2 c, float u, Color dim)
    {
        Track(vh, c, u, dim);
        NoteBar(vh, c, u, -0.10f, dim);
        var at = new Vector2(c.x + u * 0.22f, c.y + u * 0.20f);
        for (int i = 0; i < 4; i++)
        {
            float a = i * Mathf.PI * 0.5f;
            var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            Taper(vh, at, at + dir * (u * 0.20f), u * 0.045f, u * 0.006f, lit);
        }
    }

    private void Generic(VertexHelper vh, Vector2 c, float u, Color dim)
    {
        for (int i = 0; i < 3; i++)
        {
            float y = c.y + u * (0.20f - i * 0.20f);
            Quad(vh, new Vector2(c.x - u * 0.36f, y - u * 0.018f),
                new Vector2(c.x + u * 0.36f, y + u * 0.018f), dim);
            Disc(vh, new Vector2(c.x + u * (-0.18f + i * 0.20f), y), u * 0.065f, lit);
        }
    }

    // ── 零件 ────────────────────────────────────────────────────────────

    private static Color Fade(Color colour, float k) =>
        new Color(colour.r, colour.g, colour.b, colour.a * k);

    private static void Quad(VertexHelper vh, Vector2 min, Vector2 max, Color colour)
    {
        Quad4(vh, new Vector2(min.x, min.y), new Vector2(min.x, max.y),
            new Vector2(max.x, max.y), new Vector2(max.x, min.y), colour);
    }

    private static void Quad4(VertexHelper vh, Vector2 a, Vector2 b, Vector2 d, Vector2 e, Color colour)
    {
        if (colour.a <= 0.002f) return;
        int start = vh.currentVertCount;
        Add(vh, a, colour);
        Add(vh, b, colour);
        Add(vh, d, colour);
        Add(vh, e, colour);
        vh.AddTriangle(start, start + 1, start + 2);
        vh.AddTriangle(start, start + 2, start + 3);
    }

    private static void Triangle(VertexHelper vh, Vector2 a, Vector2 b, Vector2 d, Color colour)
    {
        if (colour.a <= 0.002f) return;
        int start = vh.currentVertCount;
        Add(vh, a, colour);
        Add(vh, b, colour);
        Add(vh, d, colour);
        vh.AddTriangle(start, start + 1, start + 2);
    }

    /// <summary>一段會收窄的線：兩端的寬度各自給。</summary>
    private static void Taper(VertexHelper vh, Vector2 from, Vector2 to, float fromWidth,
        float toWidth, Color colour)
    {
        Vector2 span = to - from;
        if (span.sqrMagnitude < 1e-5f || colour.a <= 0.002f) return;
        Vector2 n = new Vector2(-span.y, span.x).normalized;
        Quad4(vh, from + n * fromWidth, to + n * toWidth, to - n * toWidth, from - n * fromWidth, colour);
    }

    private static void Arrow(VertexHelper vh, Vector2 from, Vector2 to, float width, float head,
        Color colour)
    {
        Vector2 span = to - from;
        if (span.sqrMagnitude < 1e-5f) return;
        Vector2 dir = span.normalized;
        Vector2 n = new Vector2(-dir.y, dir.x);
        Vector2 neck = to - dir * head;
        Taper(vh, from, neck, width, width, colour);
        Triangle(vh, to, neck + n * (head * 0.52f), neck - n * (head * 0.52f), colour);
    }

    private static void Disc(VertexHelper vh, Vector2 centre, float radius, Color colour)
    {
        if (radius < 0.4f || colour.a <= 0.002f) return;
        const int points = 14;
        int start = vh.currentVertCount;
        Add(vh, centre, colour);
        for (int i = 0; i < points; i++)
        {
            float a = i / (float)points * Mathf.PI * 2f;
            Add(vh, centre + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius, colour);
        }
        for (int i = 0; i < points; i++)
            vh.AddTriangle(start, start + 1 + i, start + 1 + (i + 1) % points);
    }

    private static void Ring(VertexHelper vh, Vector2 centre, float radius, float width, Color colour)
    {
        RingArc(vh, centre, radius, width, 0f, 360f, colour);
    }

    private static void RingArc(VertexHelper vh, Vector2 centre, float radius, float width,
        float fromDegrees, float toDegrees, Color colour)
    {
        if (radius < 1f || width < 0.3f || colour.a <= 0.002f) return;
        int points = Mathf.Clamp(Mathf.RoundToInt(Mathf.Abs(toDegrees - fromDegrees) / 14f), 3, 30);
        float inner = Mathf.Max(0.2f, radius - width);
        int start = vh.currentVertCount;
        for (int i = 0; i <= points; i++)
        {
            float a = Mathf.Deg2Rad * Mathf.Lerp(fromDegrees, toDegrees, i / (float)points);
            var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            Add(vh, centre + dir * inner, colour);
            Add(vh, centre + dir * radius, colour);
        }
        for (int i = 0; i < points; i++)
        {
            int a = start + i * 2;
            int b = a + 2;
            vh.AddTriangle(a, a + 1, b + 1);
            vh.AddTriangle(a, b + 1, b);
        }
    }

    /// <summary>一個空心的方框。</summary>
    private static void Frame(VertexHelper vh, Vector2 centre, float width, float height,
        float stroke, Color colour)
    {
        float hw = width * 0.5f, hh = height * 0.5f;
        Quad(vh, new Vector2(centre.x - hw, centre.y + hh - stroke),
            new Vector2(centre.x + hw, centre.y + hh), colour);
        Quad(vh, new Vector2(centre.x - hw, centre.y - hh),
            new Vector2(centre.x + hw, centre.y - hh + stroke), colour);
        Quad(vh, new Vector2(centre.x - hw, centre.y - hh),
            new Vector2(centre.x - hw + stroke, centre.y + hh), colour);
        Quad(vh, new Vector2(centre.x + hw - stroke, centre.y - hh),
            new Vector2(centre.x + hw, centre.y + hh), colour);
    }

    private static void Add(VertexHelper vh, Vector2 position, Color colour)
    {
        UIVertex vertex = UIVertex.simpleVert;
        vertex.position = position;
        vertex.color = colour;
        vh.AddVert(vertex);
    }
}
