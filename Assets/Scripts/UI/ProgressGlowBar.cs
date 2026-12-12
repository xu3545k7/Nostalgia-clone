using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 歌曲進度：一個光點從左往右走，走過的地方留著光。
/// </summary>
/// <remarks>
/// 2026-12-12 使用者：「進度條改成光效的，一個光點移動，經過的地方發亮」。
/// 取代原本的「一條金線 ＋ 一顆藍色圓鈕」。
///
/// **為什麼是程序網格而不是兩張 Image。** 要的是「亮度沿著長度變化」，而
/// Image 只有一個顏色；用好幾張疊出漸層會在每一張的邊界上留一條硬邊，而
/// uGUI 沒有抗鋸齒，那條邊就是看得見的（見 UI 的硬邊那一則）。這裡整條是
/// 一片網格，明暗全在頂點色上。
///
/// **取樣是不等距的。** 光點本身只有 3 個單位寬（<see cref="HeadWidth"/>
/// 乘上條長），用 6 個單位一欄的均勻取樣會整個漏掉它，而為了光點把整條都
/// 切成 1.5 一欄是白花 四倍的三角形。所以靠近光點的地方才加密。
///
/// **不是每一幀都重建。** 進度每一幀都在動，但半個像素以內的位移看不出來。
/// 網格重建是真的成本（見選曲畫面的每幀成本那一則），所以走到下一個像素才
/// 重畫。光點本身也刻意不做呼吸，不然那個守衛就白寫了。
/// </remarks>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class ProgressGlowBar : MaskableGraphic
{
    /// <summary>還沒走到的那一段留多少底色，讓人看得出條子通到哪裡。</summary>
    private const float RailAlpha = 0.26f;

    /// <summary>已經走過的那一段的底光。</summary>
    private const float PassedAlpha = 0.46f;

    /// <summary>靠近光點的尾巴還能再加多少。</summary>
    private const float TrailAlpha = 0.52f;

    /// <summary>尾巴的長度，整條的幾分之幾。</summary>
    private const float TrailReach = 0.20f;

    /// <summary>光點本體的半徑，整條的幾分之幾。</summary>
    private const float HeadWidth = 0.013f;

    /// <summary>光點外面那一圈暈的半徑。</summary>
    private const float BloomWidth = 0.05f;

    /// <summary>那一圈暈的強度。只有本體的話，光點在遠一點看就只是一個白點。</summary>
    private const float BloomAlpha = 0.34f;

    /// <summary>中央那條實心的半高。</summary>
    private const float CoreHalf = 1.8f;

    /// <summary>暈開的最大半高。</summary>
    private const float HaloHalf = 8f;

    /// <summary>暈的外緣透明、內緣這個比例，兩段合起來就是衰減。</summary>
    private const float CoreFade = 0.80f;

    /// <summary>還沒走到的那一段。**比紙暗**，不是比紙亮 —— 米色紙上的淡金
    /// 幾乎看不見，而這一段的工作只是指出路在哪裡。</summary>
    private static readonly Color DimInk = new Color(0.42f, 0.30f, 0.15f, 1f);

    /// <summary>已經走過的那一段。</summary>
    private static readonly Color LitInk = new Color(0.86f, 0.66f, 0.28f, 1f);

    /// <summary>光點。</summary>
    private static readonly Color HeadInk = new Color(1f, 0.97f, 0.88f, 1f);

    private float progress;
    private float builtProgress = -1f;

    public float Progress
    {
        get => progress;
        set
        {
            float next = Mathf.Clamp01(value);
            if (Mathf.Approximately(next, progress)) return;
            progress = next;
            float width = rectTransform != null ? rectTransform.rect.width : 0f;
            if (builtProgress >= 0f && width > 0f &&
                Mathf.Abs(next - builtProgress) * width < 0.5f)
            {
                return;
            }
            SetVerticesDirty();
        }
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Rect r = rectTransform.rect;
        if (r.width <= 2f || r.height <= 1f) return;
        builtProgress = progress;

        float centreY = r.center.y;
        float core = Mathf.Min(CoreHalf, r.height * 0.5f);
        float halo = Mathf.Min(HaloHalf, r.height * 0.5f);
        if (halo <= core + 0.2f) halo = core + 0.2f;

        // 走過的那一段和還沒走到的之間要軟一格，否則那道邊就是一條鋸齒。
        float edge = 1.5f / r.width;
        float headX = progress;

        int previous = -1;
        float x = 0f;
        while (true)
        {
            int at = Column(vh, r, x, centreY, core, halo, edge, headX);
            if (previous >= 0) Band(vh, previous, at);
            previous = at;
            if (x >= 1f - 1e-4f) break;
            float step = (Mathf.Abs(x - headX) < 0.10f ? 1.5f : 8f) / r.width;
            x = Mathf.Min(1f, x + step);
        }
    }

    /// <summary>一欄五個頂點，回傳第一個的索引。</summary>
    private int Column(VertexHelper vh, Rect r, float u, float centreY,
        float core, float halo, float edge, float headX)
    {
        float behind = headX - u;
        float trail = behind >= 0f
            ? Mathf.Exp(-(behind / TrailReach) * (behind / TrailReach))
            : 0f;
        float d = (u - headX) / HeadWidth;
        float b = (u - headX) / BloomWidth;
        float head = Mathf.Exp(-d * d);
        float bloom = BloomAlpha * Mathf.Exp(-b * b);
        float passed = Mathf.Clamp01((headX - u) / edge + 0.5f);

        float body = passed * (PassedAlpha + TrailAlpha * trail);
        float alpha = Mathf.Clamp01(RailAlpha + body + head + bloom);
        Color ink = Color.Lerp(DimInk, LitInk, passed);
        ink = Color.Lerp(ink, HeadInk, Mathf.Clamp01(head * 1.15f + bloom * 0.55f));
        ink *= color;
        ink.a = alpha * color.a;

        int at = vh.currentVertCount;
        float px = r.xMin + u * r.width;
        AddVertex(vh, px, centreY - halo, ink, 0f);
        AddVertex(vh, px, centreY - core, ink, CoreFade);
        AddVertex(vh, px, centreY, ink, 1f);
        AddVertex(vh, px, centreY + core, ink, CoreFade);
        AddVertex(vh, px, centreY + halo, ink, 0f);
        return at;
    }

    private static void AddVertex(VertexHelper vh, float x, float y, Color ink, float weight)
    {
        Color c = ink;
        c.a *= weight;
        vh.AddVert(new Vector3(x, y), c, new Vector2(0.5f, 0.5f));
    }

    private static void Band(VertexHelper vh, int left, int right)
    {
        for (int row = 0; row < 4; row++)
        {
            vh.AddTriangle(left + row, left + row + 1, right + row + 1);
            vh.AddTriangle(left + row, right + row + 1, right + row);
        }
    }
}
