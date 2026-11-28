using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The age on a page: edges eaten unevenly dark, heavy wear in the corners,
/// blotchy tone across the field and a few foxing blooms.
/// </summary>
/// <remarks>
/// **Why an overlay and not a texture.** The paper fibre is a small tiled
/// sprite, so anything large drawn into it repeats three or four times across
/// one page -- and repetition is exactly what reads as "made by a machine". The
/// things that make a page look old are all *unique to that page*: this corner
/// is rubbed through, that edge is darker where a thumb held it. So they are
/// drawn per panel, at panel scale, from a seed.
///
/// **Why a vertex field and not shapes.** Stains have no outline. A grid of
/// vertices whose alpha comes from a noise field gives soft, arbitrary shapes
/// for free through interpolation, and one mesh covers edges, corners, mottling
/// and foxing at once -- no masks, no extra draw calls, no shader.
///
/// **Why the edge depth wanders.** A rectangle of even darkness reads as a
/// vignette, which is a photographic effect, not a worn edge. The depth is
/// modulated along each edge, so the dark bites in and retreats the way damp
/// and handling actually damage a page.
///
/// **為什麼四條邊不一樣深。** 它們在書上的位置不一樣：訂口那一側夾在書裡，摸
/// 不到也曬不到；翻口是每次翻頁手指捏的地方；頂邊積灰；底邊什麼事都沒發生。
/// 四邊給一樣的份量，畫出來是一圈**黑框** —— 那是燒過的藏寶圖，不是書頁，而
/// 且攤開的兩頁會各自描一圈，讀起來是並排的兩張卡不是一本書。哪一側是訂口由
/// <see cref="Gutter"/> 說。
///
/// **為什麼紙會變亮。** 髒只有一個方向。真正的老紙是兩頭都走的：曬到的地方纖
/// 維漂白，比新紙還淡。只會變暗的一頁讀起來是「有人在上面抹了東西」，不是
/// 「這張紙放了很久」。頂點的 alpha 因此是**淨值**，負的時候改用
/// <see cref="bleach"/> 的顏色。
/// </remarks>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class AgedPaperGraphic : MaskableGraphic
{
    /// <summary>Roughly how many pixels one grid cell covers.</summary>
    /// <remarks>
    /// 22 改成 15 是為了霉斑。網格撐不起比三格窄的東西 —— 一顆 50 像素的斑在
    /// 22 的格子上只有 2.3 個取樣點，內插出來是一個菱形方塊。
    /// </remarks>
    private const float CellSize = 15f;
    private const int MinCells = 6;
    private const int MaxCells = 52;

    /// <summary>角落磨到的範圍是磨損深度的幾倍。</summary>
    /// <remarks>
    /// 以前寫死成「各軸的 24%」。那是**比例**，所以角落的暈永遠是整塊面板的四
    /// 分之一，和邊上那條磨損帶完全脫鉤 —— 在 600x500 的曲目卡上，邊的帶子是
    /// 25 單位寬，角落的暈卻有 144x120 單位，寬了 5.8 倍，整張封面的左上角因此
    /// 是一塊比什麼都明顯的黑暈。
    ///
    /// 磨到的角和磨到的邊是**同一件事**（手指擦到）在兩個位置，尺寸該是同一個
    /// 數量級。綁上 depth 之後，書頁幾乎沒變（24% → 19%／17%），曲目卡收到
    /// 10%／12%。
    /// </remarks>
    private const float CornerSpan = 2.5f;

    /// <summary>訂口那一側的磨損剩幾成。</summary>
    private const float GutterShelter = 0.16f;
    /// <summary>頂邊（積灰）和底邊的份量。</summary>
    private const float TopWear = 0.80f;
    private const float BottomWear = 0.56f;


    [SerializeField] private int seed = 1;
    [SerializeField] private Color stain = new Color(0.28f, 0.16f, 0.075f, 1f);
    /// <summary>霉斑和水漬的顏色。邊上的手垢是灰的，紙面上長出來的東西是鏽紅的。</summary>
    [SerializeField] private Color rust = new Color(0.46f, 0.235f, 0.085f, 1f);
    /// <summary>曬白的顏色：暖的、比紙本身淡。</summary>
    [SerializeField] private Color bleach = new Color(1f, 0.985f, 0.92f, 1f);
    /// <summary>How far in the edge wear reaches, as a fraction of the short side.</summary>
    [SerializeField, Range(0.01f, 0.35f)] private float edgeDepth = 0.085f;
    [SerializeField, Range(0f, 1f)] private float strength = 0.80f;
    /// <summary>Blotchiness over the whole field, independent of the edges.</summary>
    [SerializeField, Range(0f, 1f)] private float mottle = 0.20f;
    [SerializeField, Range(0, 16)] private int foxing = 5;
    /// <summary>曬白能有多強。封面不適用（見 <see cref="OnPopulateMesh"/>）。</summary>
    [SerializeField, Range(0f, 1f)] private float bleaching = 0.20f;
    /// <summary>訂口在哪一側：-1 左、+1 右、0 沒有裝訂（單張紙）。</summary>
    [SerializeField, Range(-1, 1)] private int gutter;
    [SerializeField] private bool shaped;
    private BookShape.Profile profile = BookShape.Profile.Page;
    /// <summary>這一次重建實際用的曬白量。</summary>
    private float sunned;

    /// <summary>
    /// Bends the wear onto a book's outline instead of the panel's rectangle.
    /// </summary>
    /// <remarks>
    /// 髒是長在紙的邊上的。紙的邊一旦是弧的，這一層還照著矩形算，最外面那圈
    /// 黑就會在角落切過紙的輪廓 —— 一眼就看得出是兩個東西疊在一起。
    /// </remarks>
    public void Shape(BookShape.Profile value)
    {
        shaped = true;
        profile = value;
        SetVerticesDirty();
    }

    public int Seed
    {
        get => seed;
        set { if (seed == value) return; seed = value; SetVerticesDirty(); }
    }

    public Color Stain
    {
        get => stain;
        set { if (stain == value) return; stain = value; SetVerticesDirty(); }
    }

    public float EdgeDepth
    {
        get => edgeDepth;
        set { if (Mathf.Approximately(edgeDepth, value)) return; edgeDepth = value; SetVerticesDirty(); }
    }

    public float Strength
    {
        get => strength;
        set { if (Mathf.Approximately(strength, value)) return; strength = value; SetVerticesDirty(); }
    }

    public float Mottle
    {
        get => mottle;
        set { if (Mathf.Approximately(mottle, value)) return; mottle = value; SetVerticesDirty(); }
    }

    public int Foxing
    {
        get => foxing;
        set { if (foxing == value) return; foxing = value; SetVerticesDirty(); }
    }

    /// <summary>
    /// 哪一側是訂口：-1 左、+1 右、0 單張紙（四邊一樣）。
    /// </summary>
    /// <remarks>
    /// 攤開的一本書要兩頁都設，而且**相反** —— 左頁的訂口在右邊。沒設的那一側
    /// 就是翻口，磨得最兇的地方。
    /// </remarks>
    public int Gutter
    {
        get => gutter;
        set
        {
            int clamped = Mathf.Clamp(value, -1, 1);
            if (gutter == clamped) return;
            gutter = clamped;
            SetVerticesDirty();
        }
    }

    public float Bleaching
    {
        get => bleaching;
        set { if (Mathf.Approximately(bleaching, value)) return; bleaching = value; SetVerticesDirty(); }
    }

    /// <summary>
    /// Lays the wear over one panel, under whatever that panel already carries.
    /// </summary>
    /// <param name="panel">The page or board to age.</param>
    /// <param name="seed">Anything stable and per-panel; two panels sharing a
    /// seed wear identically, which is the one thing that gives the trick away.</param>
    /// <param name="behindIndex">Sibling index to sit at. The wear belongs over
    /// the paper and under the text.</param>
    public static AgedPaperGraphic Attach(RectTransform panel, int seed, int behindIndex = 0)
    {
        if (panel == null) return null;

        Transform existing = panel.Find("~AgedPaper");
        if (existing != null)
        {
            AgedPaperGraphic found = existing.GetComponent<AgedPaperGraphic>();
            if (found != null) found.Seed = seed;
            return found;
        }

        // CanvasRenderer 要自己列出來：用 new GameObject(types...) 建的時候
        // [RequireComponent] 不會被套用，少了它 Graphic 第一次重建就會炸。
        var wearObject = new GameObject("~AgedPaper", typeof(RectTransform),
            typeof(CanvasRenderer), typeof(AgedPaperGraphic));
        wearObject.layer = panel.gameObject.layer;
        RectTransform rect = wearObject.GetComponent<RectTransform>();
        rect.SetParent(panel, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        rect.SetSiblingIndex(Mathf.Clamp(behindIndex, 0, panel.childCount - 1));

        AgedPaperGraphic wear = wearObject.GetComponent<AgedPaperGraphic>();
        wear.raycastTarget = false;
        wear.seed = seed;
        return wear;
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Rect r = rectTransform.rect;
        if (r.width <= 16f || r.height <= 16f) return;
        if (shaped) r = BookShape.Body(r, profile);

        float shortSide = Mathf.Min(r.width, r.height);
        float depth = Mathf.Max(4f, shortSide * edgeDepth);
        float offset = (seed % 97) * 13.7f + 3.1f;
        // 封面不曬白。`block` 是「底下露出來的那疊紙」，只有裝訂好的書才有 ——
        // 皮面曬久了是變深不是變淡，一塊塊的淡斑會讀成掉漆。
        sunned = (!shaped || profile.block <= 0f) ? bleaching : 0f;

        float[] xs = Axis(r.xMin, r.xMax, depth);
        float[] ys = Axis(r.yMin, r.yMax, depth);

        for (int y = 0; y < ys.Length; y++)
        {
            float v = Mathf.InverseLerp(r.yMin, r.yMax, ys[y]);
            for (int x = 0; x < xs.Length; x++)
            {
                float u = Mathf.InverseLerp(r.xMin, r.xMax, xs[x]);
                Vector2 point = shaped
                    ? BookShape.Map(r, u, v, profile)
                    : new Vector2(xs[x], ys[y]);
                float dirty = Wear(point, r, depth, offset, u, v, out float warm, out float lit);
                // 邊上的髒是灰的，紙面上長出來的是鏽紅的 —— 一種顏色的髒看起來
                // 像陰影，兩種才像時間。而且是哪一種由**它是怎麼髒的**決定：原本
                // 另外抽一個和髒量無關的雜訊，所以同一顆霉斑可能出來是灰的。
                Color colour = Color.Lerp(stain, rust, dirty > 0.0001f ? warm / dirty : 0f);

                // 淨值可以是負的 —— 那一塊是曬白的，用淡色畫。
                float net = dirty - lit;
                if (net < 0f) colour = bleach;
                colour.a = Mathf.Abs(net);
                OrnamentPen.AddVertex(vh, point, colour);
            }
        }

        int stride = xs.Length;
        for (int y = 0; y < ys.Length - 1; y++)
        {
            for (int x = 0; x < xs.Length - 1; x++)
            {
                int a = y * stride + x;
                vh.AddTriangle(a, a + 1, a + stride + 1);
                vh.AddTriangle(a + stride + 1, a + stride, a);
            }
        }
    }

    /// <summary>
    /// Sample positions along one axis: packed near the edges, even in the middle.
    /// </summary>
    /// <remarks>
    /// A uniform grid cannot hold this. The dark of a worn edge lives in its
    /// outermost few pixels and is gone within a couple of dozen -- sampled every
    /// 20px, that whole falloff sits between two vertices and interpolation
    /// smears it into a soft vignette, which is exactly the even, photographic
    /// look being avoided. Rows are placed at 0, 2, 5, 9, 15 … of the wear depth
    /// so the edge stays a hard, ragged line, and the interior gets the cheap
    /// even spacing it deserves.
    /// </remarks>
    private static float[] Axis(float min, float max, float depth)
    {
        // 邊上的取樣位置，以磨損深度為單位。
        float[] ramp = { 0f, 0.045f, 0.10f, 0.18f, 0.30f, 0.46f, 0.66f, 0.90f, 1.20f, 1.60f };
        var points = new System.Collections.Generic.List<float>(64);
        for (int i = 0; i < ramp.Length; i++)
        {
            float d = ramp[i] * depth;
            if (d >= (max - min) * 0.5f) break;
            points.Add(min + d);
            points.Add(max - d);
        }

        float inner = min + ramp[ramp.Length - 1] * depth;
        float outer = max - ramp[ramp.Length - 1] * depth;
        if (outer - inner > CellSize)
        {
            int steps = Mathf.Clamp(Mathf.RoundToInt((outer - inner) / CellSize), MinCells, MaxCells);
            for (int i = 1; i < steps; i++)
                points.Add(Mathf.Lerp(inner, outer, i / (float)steps));
        }

        points.Sort();
        // 幾乎重疊的取樣點會生出退化的三角形，先清掉。
        for (int i = points.Count - 1; i > 0; i--)
            if (points[i] - points[i - 1] < 0.4f) points.RemoveAt(i);
        return points.ToArray();
    }

    /// <summary>How dirty this point on the page is, 0 to 1.</summary>
    /// <param name="warm">其中有多少是鏽紅的（霉斑、水漬），其餘是灰的手垢。</param>
    /// <param name="lit">曬白了多少。和髒抵消之後才是這一點的淨值。</param>
    private float Wear(Vector2 point, Rect r, float depth, float offset, float u, float v,
        out float warm, out float lit)
    {
        // ── 四邊。每一邊的吃進來的深度沿著邊自己起伏 ──────────────────
        // 到邊的距離用參數空間量，不是用座標量：紙的輪廓彎掉以後，「離邊多遠」
        // 指的是沿著紙面往內走多遠，不是離某一條直線多遠。
        //
        // 份量按它在書上的位置分（見類別說明）。
        float innerSide = gutter < 0 ? GutterShelter : 1f;
        float outerSide = gutter > 0 ? GutterShelter : 1f;
        float left = Bite(u * r.width, depth * innerSide, Along(point.y, 0.7f, offset));
        float right = Bite((1f - u) * r.width, depth * outerSide, Along(point.y, 4.3f, offset));
        float bottom = Bite(v * r.height, depth * BottomWear, Along(point.x, 8.1f, offset));
        float top = Bite((1f - v) * r.height, depth * TopWear, Along(point.x, 12.9f, offset));
        float edge = Mathf.Max(Mathf.Max(left, right), Mathf.Max(bottom, top));

        // ── 角落。書拿在手上是靠角，磨得最兇的永遠是那四個地方 ──────────
        // 訂口那兩個角翻不到，所以角落也跟著那一側走。範圍用**真實單位**量，
        // 不是各軸的比例（見 CornerSpan）。
        float cornerReach = Mathf.Max(1f, depth * CornerSpan);
        float cornerX = Mathf.Min(u, 1f - u) * r.width;
        float cornerY = Mathf.Min(v, 1f - v) * r.height;
        float corner = Mathf.Clamp01(1f - cornerX / cornerReach)
                       * Mathf.Clamp01(1f - cornerY / cornerReach)
                       * (u < 0.5f ? innerSide : outerSide);
        corner *= 0.55f + 0.75f * Noise(point * 0.02f, offset + 19f);
        edge = Mathf.Clamp01(edge + corner * 0.85f);

        // ── 紙面本身的不勻 ────────────────────────────────────────────
        // 兩層的頻率都收過。原本細的那層是 36 像素一個起伏，而網格 15-22 像素
        // 才取樣一次 —— 在 Nyquist 之下，畫出來的不是雲是取樣的鋸齒。
        float cloud = Noise(point * 0.0055f, offset + 63f);
        float drift = Noise(point * 0.013f, offset + 77f);
        float field = cloud * 0.72f + drift * 0.28f;
        float blotch = Mathf.Clamp01(field - 0.46f) * 1.9f;

        float total = edge * strength + blotch * mottle;
        // 大片的水漬算半個鏽色：它和霉是同一件事的不同階段。
        warm = blotch * mottle * 0.55f;
        // 曬白只長在沒被弄髒的地方 —— 邊上那一圈是壓在書裡的，本來就曬不到。
        lit = Mathf.Clamp01(Mathf.Clamp01(0.44f - field) * 2.2f * sunned * (1f - edge));

        // ── 霉斑。少少幾點，但沒有它就只是一張髒紙，不是一張老紙 ────────
        for (int i = 0; i < foxing; i++)
        {
            FoxingSpot(i, r, out Vector2 centre, out float radius, out float squash,
                out float weight);
            float dx = point.x - centre.x;
            float dy = (point.y - centre.y) / squash;
            float distance = Mathf.Sqrt(dx * dx + dy * dy) + 0.0001f;
            // 外形不規則：半徑隨方向起伏。正圓的斑是蓋上去的印章，不是長出來的。
            float lobe = Noise(new Vector2(dx / distance * 2.3f + i * 5.7f,
                                           dy / distance * 2.3f + i * 5.7f), offset + 7f);
            float reach = radius * (0.66f + 0.68f * lobe);
            if (distance >= reach) continue;
            float bloom = 1f - distance / reach;
            // 邊界比中心深一點，但不是甜甜圈：霉是往外長的，不是咖啡漬的環。
            float ring = bloom * (1f - bloom) * 4f * 0.34f + bloom * bloom * 0.66f;
            float amount = ring * (0.45f + 0.45f * Noise(point * 0.05f, offset + i * 7f))
                           * 0.62f * weight;
            total += amount;
            warm += amount;
        }

        total = Mathf.Clamp01(total);
        warm = Mathf.Min(warm, total);
        return total;
    }

    /// <summary>一顆霉斑的位置、大小、形狀和濃淡。</summary>
    /// <remarks>
    /// **位置是分層抖動的。** 把紙切成格子，一格擺一顆，在格子裡亂放。十幾顆純
    /// 亂數有很高的機率把大半擠在同一個角落，而擠成一堆讀起來是潑到的，不是長
    /// 出來的；而夾在 0-1 之間的做法更糟，好幾顆會一起夾到同一個座標，紙邊就出
    /// 現一排等距的斑。
    ///
    /// **大小是三次方分布**（多數小、偶爾一顆大），下限卡在網格撐得起的尺寸 ——
    /// 見 <see cref="CellSize"/>。**濃淡靠邊的深**：霉跟著濕氣走，而濕氣是從紙
    /// 邊進來的。一頁上每一顆都一樣濃，是蓋出來的不是長出來的。
    /// </remarks>
    private void FoxingSpot(int index, Rect r, out Vector2 centre, out float radius,
        out float squash, out float weight)
    {
        // 格數要**跟著顆數算**，不能寫死。寫死 3 欄 4 列而只放 6 顆的話，那 6
        // 顆全落在前兩列 —— 一頁紙的下半部一顆都沒有。列數照長寬比開根號，剩
        // 下的給欄數，這樣每一格都接近正方形。
        int count = Mathf.Max(1, foxing);
        int rows = Mathf.Max(1, Mathf.RoundToInt(
            Mathf.Sqrt(count * Mathf.Max(0.0001f, r.height) / Mathf.Max(0.0001f, r.width))));
        int columns = Mathf.Max(1, Mathf.CeilToInt(count / (float)rows));

        int key = seed * 31 + index;
        float cu = (index % columns + OrnamentPen.Wobble(key, 11)) / columns;
        float cv = (index / columns % rows + OrnamentPen.Wobble(key, 29)) / rows;
        float u = 0.07f + cu * 0.86f;
        float v = 0.07f + cv * 0.86f;
        centre = new Vector2(Mathf.Lerp(r.xMin, r.xMax, u), Mathf.Lerp(r.yMin, r.yMax, v));

        float t = OrnamentPen.Wobble(key, 53);
        radius = (0.030f + t * t * t * 0.055f) * Mathf.Min(r.width, r.height);
        // 壓扁一點：正圓的斑是印章。
        squash = 0.72f + OrnamentPen.Wobble(key, 71) * 0.56f;

        float damp = 1f - Mathf.Min(Mathf.Min(u, 1f - u), Mathf.Min(v, 1f - v)) * 2f;
        float w = OrnamentPen.Wobble(key, 97);
        weight = (0.26f + w * w * 0.80f) * (0.55f + damp * 0.85f);
    }

    /// <summary>
    /// How deep the damage reaches at one point along an edge.
    /// </summary>
    /// <remarks>
    /// Two frequencies, not one. The slow term is where the page was damp or
    /// held -- broad areas darker than the rest. The fast one is the tear: the
    /// edge of old paper is ragged at a scale of a few millimetres, and with the
    /// slow term alone the border comes out as a soft, even band, which is a
    /// vignette rather than an edge.
    /// </remarks>
    private static float Along(float position, float lane, float offset)
    {
        float slow = Noise(new Vector2(position * 0.013f, lane), offset);
        float fast = Noise(new Vector2(position * 0.075f, lane + 0.5f), offset + 5f);
        return Mathf.Clamp01(slow * 0.62f + fast * 0.55f);
    }

    /// <summary>
    /// The edge term: 1 at the very edge, gone by <paramref name="depth"/>, with
    /// how far it reaches modulated by <paramref name="wander"/>.
    /// </summary>
    /// <remarks>
    /// <paramref name="depth"/> 是**算過這一條邊的份量之後**的深度，不是整個面
    /// 板的那一個 —— 呼叫端先乘好再進來。
    /// </remarks>
    private static float Bite(float distance, float depth, float wander)
    {
        float reach = depth * (0.35f + 1.5f * wander);
        if (distance >= reach || reach <= 0.01f) return 0f;
        float t = 1f - distance / reach;
        // 三次方：最外面一兩公釐幾乎全黑，往內很快就退掉。
        return t * t * t;
    }

    private static float Noise(Vector2 point, float offset)
    {
        return Mathf.PerlinNoise(point.x + offset, point.y + offset * 0.61f);
    }
}
