using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Binds one carousel card as a volume in the colours of the difficulty the
/// player has chosen for that song: leather, gilding, spine bands and paper.
/// </summary>
/// <remarks>
/// **Why the card and not a label.** The card is already a bound volume, so the
/// difficulty has somewhere to live that is not another caption. A player
/// scrolling the shelf reads the colour of the binding before any text has time
/// to land, and the gem plaque underneath says which chart that colour is.
///
/// **Why the old parts are switched off rather than re-tinted.** The card used
/// to be built from eight straight rectangles -- a spine, a page block, three
/// page edges, two rails and an inner border. Every one of them is a quad with
/// square corners, so on a book whose edges curve they are eight things sticking
/// out through the boards. <see cref="BookBoardGraphic"/> draws all of them as
/// regions of one curved mesh instead; these are hidden, not deleted, because
/// <see cref="ClassicalBookUITheme.StyleCard"/> still expects to find them.
///
/// **Why a component and not a static helper.** Each of the three carousel
/// slots keeps its own card and its own cached parts, and a slot hands its card
/// to a different song as it scrolls.
/// </remarks>
[DisallowMultipleComponent]
public sealed class SongBookDressing : MonoBehaviour
{
    private const string GildingName = "~BookGilding";
    private const string BandName = "~SpineBand";
    private const string ShadowName = "~BookShadow";
    private const int MaxBands = 6;

    /// <summary>字盤比外框暗幾成。</summary>
    /// <remarks>
    /// 字盤是**壓進去**的一塊，所以它接到的光比外框少。原本的 <c>BareField</c>
    /// 反而比 <c>BareLeather</c> **亮**（那是凸出來的板子，不是凹進去的字盤），
    /// 而且兩個都要往同一個洗過的難度色靠 —— 洗完之後兩者差不到三個色階，中央
    /// 那一塊根本沉不下去，整張封面就是一塊平的色塊，只剩一圈三像素的壓痕。
    /// </remarks>
    private const float FieldSink = 0.86f;

    /// <summary>接觸陰影的柔邊有多寬（版面單位）。</summary>
    private const float ShadowSoftness = 30f;

    /// <summary>The straight-edged pieces the curved board takes over from.</summary>
    private static readonly string[] Superseded =
    {
        "CardScoreBackground", "ClosedBookSpine", "ClosedBookSpineGold",
        "ClosedBookRightPages", "ClosedBookPageEdge_0", "ClosedBookPageEdge_1",
        "ClosedBookPageEdge_2", "ArcadeCardTopRail", "ArcadeCardBottomRail",
        "BookInnerBorder",
    };

    /// <summary>The board colour before any difficulty is put on it.</summary>
    private static readonly Color BareLeather = new Color(0.235f, 0.175f, 0.145f, 1f);
    private static readonly Color BarePaper = new Color(0.84f, 0.78f, 0.62f, 1f);

    private SongBookGildingGraphic gilding;
    private BookBoardGraphic board;
    private readonly List<Image> spineBands = new List<Image>(MaxBands);
    private bool wired;
    private bool measured;

    public static SongBookDressing Attach(RectTransform card)
    {
        if (card == null) return null;
        SongBookDressing dressing = card.GetComponent<SongBookDressing>();
        if (dressing == null) dressing = card.gameObject.AddComponent<SongBookDressing>();
        dressing.Wire(card);
        return dressing;
    }

    private void Wire(RectTransform card)
    {
        if (wired) return;
        wired = true;

        for (int i = 0; i < Superseded.Length; i++)
        {
            Transform part = card.Find(Superseded[i]);
            if (part != null) part.gameObject.SetActive(false);
        }

        BuildSpineBands(card);
        BuildBoard(card);
        // 順序有意義：磨損要插在板子**後面**一個位置（AgedPaperGraphic.Attach
        // 的 behindIndex = 1），影子則要排到最前面。先放影子的話，磨損就會被插
        // 到影子和板子中間，整層畫在板子底下、完全看不到。
        BuildWear(card);
        BuildShadow(card);
        BuildGilding(card);
    }

    /// <summary>
    /// The body of the volume, in place of the card's flat rectangle.
    /// </summary>
    private void BuildBoard(RectTransform card)
    {
        board = BookBoardGraphic.Attach(card, (card.GetEntityId().GetHashCode() & 0x7fffffff) % 89);
        if (board == null) return;
        board.Profile = BookShape.Profile.Volume;
        // 這個曲庫裝的是練習曲集，不是皮裝全集：一張硬紙折過來釘住，封面是
        // 啞面的、有龜裂的紙，不是打了蠟的皮。
        board.Wrapper = true;
        Sprite cover = ClassicalBookUITheme.GetCoverTextureSprite();
        if (cover != null) board.Grain(cover.texture, cover.texture.width);
    }

    /// <summary>
    /// The raised bands across the spine of a bound volume. How many there are
    /// is how much the binder was asked to do, so the count follows the rank.
    /// </summary>
    private void BuildSpineBands(RectTransform card)
    {
        for (int i = 0; i < MaxBands; i++)
        {
            var bandObject = new GameObject($"{BandName}_{i}", typeof(RectTransform),
                typeof(CanvasRenderer), typeof(Image));
            bandObject.layer = card.gameObject.layer;
            RectTransform rect = bandObject.GetComponent<RectTransform>();
            rect.SetParent(card, false);
            // 書背在卡片最左邊那一小條上。左端從 1.2% 起算，因為圓背在頭尾會
            // 往內收，貼齊 0 的書帶會凸出板子外面。
            rect.anchorMin = new Vector2(0.014f, 0.5f);
            rect.anchorMax = new Vector2(0.050f, 0.5f);
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.offsetMin = new Vector2(0f, -3f);
            rect.offsetMax = new Vector2(0f, 3f);
            Image image = bandObject.GetComponent<Image>();
            image.raycastTarget = false;
            bandObject.SetActive(false);
            spineBands.Add(image);
        }
    }

    /// <summary>
    /// The rubbing on the boards. Fixed per card slot, not per song.
    /// </summary>
    /// <remarks>
    /// 三張卡各磨各的，但同一張卡不會因為換一首歌就換一套磨痕 —— 每捲一格就
    /// 重建三張上千個頂點的網格，代價是滾動時的頓挫，換來的是沒有人看得出來
    /// 的差別。
    /// </remarks>
    private void BuildWear(RectTransform card)
    {
        AgedPaperGraphic wear = AgedPaperGraphic.Attach(card, (card.GetEntityId().GetHashCode() & 0x7fffffff) % 89, 1);
        if (wear == null) return;
        // 磨損跟著板子的弧線，不然最外圈那道黑會在角落切過書的輪廓。
        wear.Shape(BookShape.Profile.Volume);
        // 髒色一定要比封面暗。之前用的是「皮磨亮」的淺色，但封面換成染過色的
        // 紙以後那個顏色比封面還亮 —— 四邊等於各描了一圈光暈，書口那條紙就
        // 淹沒在裡面，看起來像紙長在書背那一側、又沒接上。紙封面的髒是灰塵和
        // 手汗，那是暗的。
        //
        // 但也不能是黑的。這個值本來是 (0.10, 0.075, 0.065)，而當時
        // `AgedPaperGraphic` 會再把它往鏽紅色拉最多 55% —— 畫出來的平均是
        // (0.196, 0.120, 0.075)。現在色相由「它是怎麼髒的」決定，純邊角拿到的
        // 就是這個顏色本身，於是邊角一口氣暗了 39%，左上角變成一塊黑斑。這裡
        // 直接寫成當年實際畫出來的那個顏色。
        wear.Stain = new Color(0.19f, 0.125f, 0.085f, 1f);
        wear.Strength = 0.62f;
        wear.EdgeDepth = 0.05f;
        wear.Mottle = 0.30f;
        wear.Foxing = 0;
    }

    /// <summary>卡片底下的接觸陰影。</summary>
    /// <remarks>
    /// 這張卡本來**沒有影子**。<see cref="ClassicalBookUITheme.StyleCard"/> 給過
    /// 一個 uGUI 的 <c>Shadow</c>，但 <see cref="BookBoardGraphic.Attach"/> 會把
    /// 它關掉 —— 那個元件複製的是面板那張四方形的 quad，擺在一本有弧度的書後面
    /// 就是一塊露出來的直角。關掉是對的，但沒有人把影子補回來，於是架上那三本
    /// 書是浮著的。一個東西沒有影子，眼睛讀到的就是「貼上去的」。
    ///
    /// 柔邊九宮格沒有這個問題：形狀本身圓角、邊是漸層的，書的輪廓藏得進去。
    /// rect 要比卡片大「柔邊寬度」各一份，形狀的邊才會落在卡片邊上（見
    /// <see cref="SettingsUiKit.ApplySoftEdge"/>）；這裡再往內收 5，讓影子的硬
    /// 芯稍微躲在書底下。
    ///
    /// 用錨點拉伸而不是寫死 sizeDelta：卡片的尺寸是場景給的，而且
    /// <c>SongSelectionManager</c> 會把三個卡槽對齊成同一個大小。
    /// </remarks>
    private void BuildShadow(RectTransform card)
    {
        if (card.Find(ShadowName) != null) return;

        var shadowObject = new GameObject(ShadowName, typeof(RectTransform),
            typeof(CanvasRenderer), typeof(Image));
        shadowObject.layer = card.gameObject.layer;
        RectTransform rect = shadowObject.GetComponent<RectTransform>();
        rect.SetParent(card, false);
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        // 光從左上來，所以影子往右下落。外擴量裡已經把位移算進去了。
        const float spread = ShadowSoftness - 5f;
        rect.offsetMin = new Vector2(-spread + 12f, -spread - 16f);
        rect.offsetMax = new Vector2(spread + 12f, spread - 16f);

        Image image = shadowObject.GetComponent<Image>();
        image.color = new Color(0f, 0f, 0f, 0.5f);
        SettingsUiKit.ApplySoftEdge(image, SettingsUiKit.SoftBlobSprite(), ShadowSoftness);
        rect.SetAsFirstSibling();
    }

    private void BuildGilding(RectTransform card)
    {
        Transform existing = card.Find(GildingName);
        if (existing != null)
        {
            gilding = existing.GetComponent<SongBookGildingGraphic>();
            return;
        }

        // CanvasRenderer 要自己列出來：用 new GameObject(types...) 建的時候
        // [RequireComponent] 不會被套用，少了它 Graphic 第一次重建就會炸。
        var gildingObject = new GameObject(GildingName, typeof(RectTransform),
            typeof(CanvasRenderer), typeof(SongBookGildingGraphic));
        gildingObject.layer = card.gameObject.layer;
        RectTransform rect = gildingObject.GetComponent<RectTransform>();
        rect.SetParent(card, false);
        // 和板子同一個矩形。金線的弧度是從這個矩形算出來的，差一個像素兩條
        // 弧線就不平行了。
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
        rect.SetAsLastSibling();

        gilding = gildingObject.GetComponent<SongBookGildingGraphic>();
        gilding.raycastTarget = false;
    }

    /// <summary>
    /// 一次性回報：這張卡上有哪些該關的東西是開著的。
    /// </summary>
    /// <remarks>
    /// 留著是因為 <see cref="Suppress"/> 補的是一個**順序**問題，而順序很容易
    /// 在別人改初始化流程時再壞一次。印出來的清單應該是空的；不是空的就表示
    /// StyleCard 又跑在裝幀後面了。
    /// </remarks>
    private void Report(string hidden)
    {
        if (measured) return;
        measured = true;
        if (string.IsNullOrEmpty(hidden)) return;
        Debug.Log("[SongBookDressing] " + name + " 關掉了後來才被建出來的舊部件：" + hidden);
    }

    /// <summary>
    /// Hides the straight-edged pieces the curved board takes over from, and
    /// puts the layers back in drawing order.
    /// </summary>
    /// <remarks>
    /// **Why this runs on every refresh and not once in <see cref="Wire"/>.**
    /// It used to run once, at wiring time -- and found nothing to hide,
    /// because at that moment none of those pieces existed yet.
    /// <c>SongSelectionManager.Start</c> builds the carousel contents (which is
    /// what wires this) about forty lines before it calls
    /// <c>ClassicalBookUITheme.StyleCard</c>, and StyleCard is what creates
    /// <c>CardScoreBackground</c>, the page edges, the rails and the inner
    /// border. So every one of them was created *after* the only pass that
    /// would have switched it off, and most of them were appended after the
    /// gilding -- which in uGUI means drawn on top of the book.
    ///
    /// StyleCard also puts back the three things
    /// <see cref="BookBoardGraphic.Attach"/> had switched off on the card
    /// itself: its flat Image, its Outline and its Shadow. The last two are
    /// mesh effects on that Image, so they are square copies of a square quad
    /// sitting under a book with curved, mitred corners -- which is what the
    /// player was seeing in the top right.
    ///
    /// Re-asserting costs nothing (every branch is guarded on already being in
    /// the wanted state) and it no longer matters who runs first.
    /// </remarks>
    private void Suppress()
    {
        RectTransform card = transform as RectTransform;
        if (card == null) return;

        var found = new System.Text.StringBuilder();
        for (int i = 0; i < Superseded.Length; i++)
        {
            Transform part = card.Find(Superseded[i]);
            if (part == null || !part.gameObject.activeSelf) continue;
            part.gameObject.SetActive(false);
            if (found.Length > 0) found.Append(", ");
            found.Append(Superseded[i]);
        }

        Image quad = card.GetComponent<Image>();
        if (quad != null && quad.color.a > 0f)
        {
            Color hidden = quad.color;
            hidden.a = 0f;
            quad.color = hidden;
            if (found.Length > 0) found.Append(", ");
            found.Append("Image");
        }
        Outline outline = card.GetComponent<Outline>();
        if (outline != null && outline.enabled)
        {
            outline.enabled = false;
            if (found.Length > 0) found.Append(", ");
            found.Append("Outline");
        }
        Shadow[] effects = card.GetComponents<Shadow>();
        for (int i = 0; i < effects.Length; i++)
        {
            if (effects[i] is Outline || !effects[i].enabled) continue;
            effects[i].enabled = false;
            if (found.Length > 0) found.Append(", ");
            found.Append("Shadow");
        }
        Report(found.ToString());

        // 影子在最底下，板子、磨損接著，金線最上面。StyleCard 後來加的那些子
        // 物件會排在金線後面，不重新排一次就會蓋在整本書上面。
        if (board != null) board.rectTransform.SetSiblingIndex(0);
        Transform contact = card.Find(ShadowName);
        if (contact != null) contact.SetAsFirstSibling();
        AgedPaperGraphic wear = GetComponentInChildren<AgedPaperGraphic>(true);
        if (wear != null && board != null)
            wear.rectTransform.SetSiblingIndex(board.rectTransform.GetSiblingIndex() + 1);
        if (gilding != null) gilding.rectTransform.SetAsLastSibling();
    }

    /// <summary>
    /// Puts the whole volume into one difficulty's colours and ornament level.
    /// </summary>
    /// <param name="colour">The difficulty's own colour.</param>
    /// <param name="rank">0 Normal … 4 Special.</param>
    /// <param name="present">False for an empty carousel slot: strip it back.</param>
    public void Show(Color colour, int rank, bool present)
    {
        Suppress();

        if (gilding != null)
        {
            gilding.Blank = !present;
            if (present)
            {
                gilding.Tint = colour;
                gilding.Rank = rank;
            }
        }

        if (!present)
        {
            if (board != null) board.Set(BareLeather, BareLeather * FieldSink, BarePaper,
                ClassicalBookUITheme.Gold);
            for (int i = 0; i < spineBands.Count; i++)
                if (spineBands[i] != null) spineBands[i].gameObject.SetActive(false);
            return;
        }

        Color gilt = Color.Lerp(ClassicalBookUITheme.Gold, colour, 0.45f);
        Color bright = Color.Lerp(gilt, new Color(1f, 0.95f, 0.82f, 1f), 0.35f);
        // 封面是「染過色的紙」：吃得進難度的顏色，但要先退掉飽和度 —— 練習曲
        // 集的封面是灰藍、土黃這種顏色，不是原色的色紙。字要壓在上面，所以整
        // 體還是暗的。
        Color washed = Wash(colour);
        Color leather = Color.Lerp(BareLeather, washed, 0.62f);
        // 字盤跟著外框走，只是暗一階（見 FieldSink）—— 另外調一個顏色的話，洗
        // 過的難度色一變，兩塊的關係就跟著變，有的難度看得出凹、有的看不出。
        Color field = leather * FieldSink;
        // 紙不染色。書口是紙，紙就是紙的顏色 —— 這也是整張卡上唯一的亮部。
        if (board != null) board.Set(leather, field, BarePaper, gilt);

        // 紙封面是釘起來的：兩根釘書針，數量不隨難度變 —— 難度是印在封面上，
        // 不是釘出來的。皮裝才用書帶的數量講究竟裝訂得多講究。
        bool stapled = board != null && board.Wrapper;
        LayOutSpineBands(stapled ? 2 : Mathf.Clamp(rank + 2, 2, MaxBands),
            stapled ? new Color(0.44f, 0.42f, 0.39f, 1f) : bright, stapled);
    }

    /// <summary>Spreads the wanted number of bands evenly down the spine.</summary>
    private void LayOutSpineBands(int count, Color colour, bool stapled = false)
    {
        for (int i = 0; i < spineBands.Count; i++)
        {
            Image band = spineBands[i];
            if (band == null) continue;
            bool used = i < count;
            if (band.gameObject.activeSelf != used) band.gameObject.SetActive(used);
            if (!used) continue;

            // 書帶兩端各留 14%；釘書針收得更進來，釘在摺線上。
            float margin = stapled ? 0.28f : 0.14f;
            float t = count == 1 ? 0.5f : margin + (1f - margin * 2f) * (i / (float)(count - 1));
            RectTransform rect = band.rectTransform;
            rect.anchorMin = new Vector2(stapled ? 0.020f : 0.014f, t);
            rect.anchorMax = new Vector2(stapled ? 0.042f : 0.050f, t);
            rect.offsetMin = new Vector2(0f, stapled ? -1.5f : -3f);
            rect.offsetMax = new Vector2(0f, stapled ? 1.5f : 3f);
            band.color = new Color(colour.r, colour.g, colour.b, 0.86f);
        }
    }

    /// <summary>The difficulty colour at a fraction of its brightness.</summary>
    private static Color Dye(Color colour, float level)
    {
        return new Color(colour.r * level, colour.g * level, colour.b * level, 1f);
    }

    /// <summary>
    /// The difficulty colour as a paper would take it: half the saturation, and
    /// dark enough to set pale type on.
    /// </summary>
    private static Color Wash(Color colour)
    {
        Color.RGBToHSV(colour, out float h, out float s, out float v);
        return Color.HSVToRGB(h, s * 0.52f, Mathf.Min(v, 1f) * 0.34f);
    }
}
