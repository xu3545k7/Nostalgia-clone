using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The gilt tooling on a song card: fillets round the board, ornament in the
/// corners, and as much more of it as the chosen difficulty earns.
/// </summary>
/// <remarks>
/// **Why the binding carries the difficulty.** The card is a bound volume, and
/// a library binds its books to match what is inside -- a study copy gets a
/// plain fillet, the presentation copy gets corner cartouches and a crest. So
/// the difficulty a player picked decides both the colour of the gold and how
/// much of it there is, and the shelf reads at a glance without a single word.
///
/// **Why it is drawn and not authored.** Five ranks at a card size decided at
/// runtime would be five sets of nine-slices, and a nine-slice cannot grow its
/// tooling with the rank. Everything here is laid with <see cref="OrnamentPen"/>
/// -- the same brush the selection frame uses, so the two read as one hand.
///
/// **Why each rank adds to the last rather than replacing it.** A binder does
/// not throw away the fillet to add a fleuron. Stacking means the five ranks
/// look like one series instead of five different books.
///
/// **Why rules and dots rather than scrollwork.** This was corner cartouches
/// and S-scrolls once. A carousel card is six hundred layout units across and
/// lands on screen between three hundred and six hundred pixels wide, which
/// puts the ornament unit at eight to fifteen pixels and every stroke in it
/// under one pixel of solid core. At that size a scroll is not a scroll, it is
/// a bent hair -- and four of them in a corner is a hook somebody scratched
/// into the cover. What survives at this size is a filled shape and a
/// continuous line, so the ranks are told in how many rules there are, what
/// colour they are, and how many studs sit along them. See
/// <see cref="OrnamentPen.Bead"/> and <see cref="OrnamentPen.BookRule"/>.
/// </remarks>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class SongBookGildingGraphic : MaskableGraphic
{
    /// <summary>Ornament scale, as a fraction of the card's short side.</summary>
    private const float Unit = 0.030f;

    /// <summary>How wide a rule has to be on screen before it reads as a rule.</summary>
    /// <remarks>
    /// <see cref="OrnamentPen.Ribbon"/> keeps the middle 55% of the width solid
    /// and feathers the rest, so a rule needs roughly two pixels before one
    /// whole pixel of it is opaque. The design widths (0.155 of the unit for
    /// the outer fillet, down to 0.055) give 1.3 pixels and 0.5 pixels on the
    /// card -- which is why the gilding used to arrive as a faint pink scratch
    /// rather than a line.
    /// </remarks>
    private const float MinRulePixels = 1.8f;

    private Color tint = ClassicalBookUITheme.Gold;
    private int rank = -1;
    private bool blank = true;

    /// <summary>The difficulty colour the gold is mixed towards.</summary>
    public Color Tint
    {
        get => tint;
        set
        {
            if (tint == value) return;
            tint = value;
            SetVerticesDirty();
        }
    }

    /// <summary>0 Normal … 4 Special. Decides how much ornament is drawn.</summary>
    public int Rank
    {
        get => rank;
        set
        {
            value = Mathf.Clamp(value, 0, 4);
            if (rank == value) return;
            rank = value;
            SetVerticesDirty();
        }
    }

    /// <summary>Nothing to show (an empty carousel slot): draw no binding at all.</summary>
    public bool Blank
    {
        get => blank;
        set
        {
            if (blank == value) return;
            blank = value;
            SetVerticesDirty();
        }
    }

    /// <remarks>
    /// 不投影。投影是 <see cref="OrnamentPen.Paint"/> 的事，而這裡畫的是帶子和
    /// 珠 —— 兩者都是自己橫向受光。而且在這個尺寸上，一條 1.4 單位（不到一個
    /// 像素）的位移只會在線旁邊放一條幾乎同寬的近黑色雙胞胎：讀起來不是浮起
    /// 來，是髒了。立體感交給 relief 的橫向明暗。
    /// </remarks>
    private OrnamentPen Pen => new OrnamentPen
    {
        shadowOffset = 0f,
        shadowStrength = 0f,
        relief = 0.5f,
    };

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        if (blank || rank < 0) return;

        Rect panel = rectTransform.rect;
        if (panel.width <= 60f || panel.height <= 60f) return;

        // 金線畫在封面上，不是畫在格子上：書芯的餘裕要先扣掉，兩條弧線才平行。
        Rect r = BookShape.Body(panel, BookShape.Profile.Volume);

        float unit = Mathf.Min(r.width, r.height) * Unit;
        BookShape.Profile profile = BookShape.Profile.Volume;
        // 內縮改用單位方形的比例來講：金線和板子的弧線是同一個場算出來的，
        // 兩者才會永遠平行。外圈剛好落在書口的紙塊內側。
        float mu = 0.088f;
        float mv = 0.076f;

        // 前兩階是印刷的：一張練習曲集的封面上，框是印上去的墨，不是燙上去
        // 的金。金子從 Expert 才出現 —— 這樣「越難越華麗」講的就不只是線變多，
        // 而是連材質都升了一級。
        Color printed = Color.Lerp(new Color(0.90f, 0.86f, 0.76f, 1f), tint, 0.48f);
        printed.a = 0.88f;
        Color gilt = rank >= 2 ? Color.Lerp(ClassicalBookUITheme.Gold, tint, 0.42f) : printed;
        gilt.a = rank >= 2 ? 0.92f : 0.88f;
        Color bright = Color.Lerp(gilt, new Color(1f, 0.96f, 0.84f, 1f), 0.42f);
        bright.a = 0.95f;
        // 盲壓的線：不上金，只有壓進皮面的暗痕。它是襯托，不是裝飾。
        Color blind = new Color(tint.r * 0.30f, tint.g * 0.26f, tint.b * 0.24f, 0.85f);

        // ── 邊線。每一階多一條，線腳就厚一層 ────────────────────────────
        // 外面那條磨得最兇：它就是書拿在手上會擦到的地方。
        float stepU = unit * 0.52f / r.width;
        float stepV = unit * 0.52f / r.height;
        float rule = RuleWidth(unit);
        Fillet(vh, r, mu, mv, rule, gilt, 11, 0.62f);
        if (rank >= 1)
            Fillet(vh, r, mu + stepU, mv + stepV, rule, bright, 27, 0.42f);
        if (rank >= 2)
            Fillet(vh, r, mu - stepU * 0.8f, mv - stepV * 0.8f, rule, blind, 43, 0.75f);
        if (rank >= 4)
            Fillet(vh, r, mu + stepU * 1.85f, mv + stepV * 1.85f, rule, blind, 59, 0.5f);

        // 八個半邊：每個角由兩個半邊共用，角上的飾件只由水平那一個畫。角的位置
        // 也要走書的弧線，否則飾件會浮在板子外面。
        Vector2 topLeft = BookShape.Map(r, mu, 1f - mv, profile);
        Vector2 topRight = BookShape.Map(r, 1f - mu, 1f - mv, profile);
        Vector2 bottomLeft = BookShape.Map(r, mu, mv, profile);
        Vector2 bottomRight = BookShape.Map(r, 1f - mu, mv, profile);

        OrnamentEdge[] edges =
        {
            new OrnamentEdge(topLeft, Vector2.right, Vector2.down),
            new OrnamentEdge(topRight, Vector2.left, Vector2.down),
            new OrnamentEdge(bottomLeft, Vector2.right, Vector2.up),
            new OrnamentEdge(bottomRight, Vector2.left, Vector2.up),
            new OrnamentEdge(topLeft, Vector2.down, Vector2.right),
            new OrnamentEdge(bottomLeft, Vector2.up, Vector2.right),
            new OrnamentEdge(topRight, Vector2.down, Vector2.left),
            new OrnamentEdge(bottomRight, Vector2.up, Vector2.left),
        };

        float halfWidth = (topRight.x - topLeft.x) * 0.5f;
        float halfHeight = (topLeft.y - bottomLeft.y) * 0.5f;

        for (int i = 0; i < edges.Length; i++)
        {
            bool horizontal = i < 4;
            if (horizontal) Corner(vh, edges[i], unit, rule, bright, i);

            // 邊上的母題：Expert 起頭尾兩邊有，Real 起連左右也有。
            int wanted = rank >= 4 ? 3 : rank >= 3 ? 2 : rank >= 2 ? 1 : 0;
            if (wanted > 0 && (horizontal || rank >= 3))
                Band(vh, edges[i], unit, rule, horizontal ? halfWidth : halfHeight, wanted,
                    bright, i);
        }

        // 天頭正中的小冠。只有最上面兩階才配得上，也只有它們需要再多一個記號。
        if (rank >= 3)
            Crest(vh, BookShape.Map(r, 0.5f, 1f - mv, profile) + Vector2.down * (unit * 0.15f),
                unit, rule, bright);
    }

    /// <summary>How wide one rule is, never thinner than it can be drawn.</summary>
    /// <remarks>
    /// <c>lossyScale</c> on an overlay canvas already carries the scaler's
    /// factor and the carousel slot's own scale, so it is the number of screen
    /// pixels one layout unit covers. A side card sits at 0.8, and gets a
    /// proportionally wider rule in layout units so that both cards show the
    /// same line on screen.
    ///
    /// The slot's scale is animated while the carousel turns, and a rebuild
    /// that lands mid-turn reads an in-between value. The error is bounded by
    /// the 1.0-to-0.8 range and the card is rebuilt again when it settles, so
    /// it is not worth watching the scale for.
    /// </remarks>
    private float RuleWidth(float unit)
    {
        float pixels = Mathf.Abs(rectTransform.lossyScale.x);
        if (pixels < 0.0001f) pixels = 1f;
        return Mathf.Max(unit * 0.155f, MinRulePixels / pixels);
    }

    /// <summary>How big one stud is. Tied to the rule so the two stay a set.</summary>
    private float BeadRadius(float unit, float rule) => Mathf.Max(unit * 0.24f, rule * 0.62f);

    /// <summary>One rule all the way round, at a fixed inset from the board edge.</summary>
    /// <remarks>
    /// Bent rather than square: a rule pressed into a board follows the swell of
    /// the board, and a straight one inside a bowed cover crosses its own edge,
    /// which reads worse than having no rule at all.
    ///
    /// Worn rather than even -- but worn by fading, not by breaking. See
    /// <see cref="OrnamentPen.BookRule"/> for why the broken version could not
    /// survive at this size.
    /// </remarks>
    private void Fillet(VertexHelper vh, Rect r, float insetU, float insetV, float width,
        Color colour, int seed, float wear)
    {
        Pen.BookRule(vh, r, BookShape.Profile.Volume, insetU, insetV, width, colour, seed, wear);
    }

    /// <summary>The stud pinning one corner of the rule. Nothing else.</summary>
    /// <remarks>
    /// 角上原本是一組卷飾，從一朵四瓣小花一路長到五支卷。在這張卡上整組只有十
    /// 幾個像素寬、每一筆實心的部分不到一個像素 —— 畫出來是一根彎掉的別針勾在
    /// 封面的角上，比不畫還糟。
    ///
    /// **角上不要有斜的東西。** 舊版高階會在角上放一支 45 度的卷，改版時我把
    /// 它留成一道乾淨的斜切（倒角）—— 兩個版本使用者都說不好看，而且是同一個
    /// 理由：那道斜線和兩條規線圍出一個三角形，讀起來是**封面的角被折到**，
    /// 不是壓花。一本書的角折了就是壞了，所以不管畫得多乾淨都不會好看。角上
    /// 現在只有規線自己轉的那個角，加一顆實心的珠。
    ///
    /// 階數靠別的地方講：幾條規線、什麼顏色、邊上幾顆珠、天頭有沒有冠。
    /// </remarks>
    private void Corner(VertexHelper vh, OrnamentEdge edge, float unit, float rule,
        Color bright, int seed)
    {
        // 每一階都留著前一階的東西，只往上加：珠跟著階數長大一點。
        Pen.Bead(vh, edge.origin, BeadRadius(unit, rule) * (1f + 0.10f * rank),
            Vary(bright, seed * 5));
    }

    /// <summary>The studs spaced along one half-edge, between corner and centre.</summary>
    /// <remarks>
    /// 本來是一串 S 形的卷。間距是夠的（一邊只排一到三組），但每一組只有十個
    /// 像素寬、線不到一個像素，排出來是一行毛邊。改成等距的珠 —— 壓花本來就有
    /// pointillé 這種做法，而且珠靠的是面積，縮到三個像素還讀得出來。
    /// </remarks>
    private void Band(VertexHelper vh, OrnamentEdge edge, float unit, float rule, float half,
        int count, Color colour, int seed)
    {
        float start = unit * 2.2f;
        float finish = half - unit * 0.8f;
        if (finish <= start) return;

        float pitch = (finish - start) / count;
        float radius = BeadRadius(unit, rule) * 0.82f;
        for (int i = 0; i < count; i++)
            Pen.Bead(vh, edge.At(start + pitch * (i + 0.5f), 0f), radius,
                Vary(colour, seed * 29 + i));
    }

    /// <summary>The mark at the centre of the head edge: one stud flanked by two.</summary>
    private void Crest(VertexHelper vh, Vector2 root, float unit, float rule, Color colour)
    {
        float radius = BeadRadius(unit, rule);
        Pen.Bead(vh, root + Vector2.down * (radius * 0.2f), radius * 1.45f, colour);
        for (int side = -1; side <= 1; side += 2)
            Pen.Bead(vh, root + new Vector2(side * radius * 3f, -radius * 0.2f), radius * 0.78f,
                Vary(colour, side));
    }

    /// <summary>
    /// Nudges one piece's gold towards the difficulty colour or away from it.
    /// </summary>
    /// <remarks>
    /// Gilding tarnishes unevenly. One flat gold over a whole card reads as a
    /// decal; a small drift from stud to stud makes it metal. Small on purpose
    /// -- give every piece its own hue and the tooling turns into confetti.
    /// </remarks>
    private Color Vary(Color colour, int seed)
    {
        Color drifted = Color.Lerp(colour, tint, OrnamentPen.Wobble(seed, 23) * 0.42f);
        drifted = Color.Lerp(drifted, new Color(1f, 0.94f, 0.80f, 1f),
            OrnamentPen.Wobble(seed, 91) * 0.22f);
        drifted.a = colour.a;
        return drifted;
    }
}
