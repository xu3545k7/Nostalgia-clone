using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The rating breakdown, opened from the strip in the bottom right of song
/// selection: what the player's recital rating is made of, and the attempts
/// that built it.
/// </summary>
/// <remarks>
/// **Why a book and not a panel.** Every other page the player can open from
/// this screen is a volume off the same shelf -- the score book, the syllabus.
/// A flat panel here would be the one piece of furniture that came from a
/// different room.
///
/// **Why the two pages are split the way they are.** The left page is
/// *accumulated*: four best-ever marks that only ever go up, and the volume
/// they average out to. The right page is *episodic*: the last eight attempts,
/// newest first. Mixing them puts a single night's score next to a lifetime
/// best and invites the player to read them as the same kind of number. This
/// is the same cut <see cref="RecitalSidePlaques"/> makes with a gold rule; a
/// book just happens to come with the rule already drawn down the middle.
///
/// **Why it reads the recital band.** The strip that opens it shows
/// <c>PlayerRating.Current(true)</c>. A page that explained a different number
/// from the one the player clicked would be worse than no page.
/// </remarks>
public sealed class RatingDetailOverlay : MonoBehaviour
{
    private static RatingDetailOverlay instance;

    /// <summary>
    /// 書開著的時候，底下的畫面不該再吃鍵盤或滾輪。
    /// </summary>
    /// <remarks>
    /// 和曲譜書、檢定書同一個約定：選曲畫面的 <c>AcceptsKeyboardNavigation</c>
    /// 會看這個旗標。不擋的話，在書上按 Esc 會同時關掉書又把底下的畫面切走。
    /// </remarks>
    public static bool IsOpen => instance != null;

    /// <summary>演奏會那一段刻度。桿上那個數字讀的也是它。</summary>
    private const bool Recital = true;

    private const int Rows = 8;

    private static readonly Color Ink = new Color(0.22f, 0.125f, 0.055f, 0.95f);
    private static readonly Color InkDim = new Color(0.30f, 0.20f, 0.11f, 0.78f);
    private static readonly Color Shortfall = new Color(0.56f, 0.21f, 0.14f, 0.95f);

    private CanvasGroup canvasGroup;
    private RectTransform book;
    private RectTransform leftPage;
    private RectTransform rightPage;
    private Button backButton;
    private bool leaving;

    public static void Open()
    {
        if (instance != null) return;
        var root = new GameObject("RatingDetailOverlay");
        instance = root.AddComponent<RatingDetailOverlay>();
        instance.Build();
    }

    private void Build()
    {
        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        // 曲譜書是 26000。兩本不會同時開，但萬一開了，後開的那本要在上面。
        canvas.sortingOrder = 26050;
        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        gameObject.AddComponent<GraphicRaycaster>();
        canvasGroup = gameObject.AddComponent<CanvasGroup>();

        Image shade = AddImage(transform, "RoomShade", new Color(0.008f, 0.006f, 0.008f, 0.92f));
        Stretch(shade.rectTransform);
        // 點書外面也關得掉。鍵盤有 Esc，滑鼠得有等價的動作。
        shade.raycastTarget = true;
        Button shadeButton = shade.gameObject.AddComponent<Button>();
        shadeButton.transition = Selectable.Transition.None;
        shadeButton.onClick.AddListener(Close);

        RectTransform shadow = AddRect(transform, "BookShadow", new Vector2(1710f, 920f),
            new Vector2(12f, -16f));
        Image shadowImage = shadow.gameObject.AddComponent<Image>();
        shadowImage.color = new Color(0f, 0f, 0f, 0.72f);
        shadowImage.raycastTarget = false;

        book = AddRect(transform, "RatingBook", new Vector2(1680f, 900f), Vector2.zero);
        Image leather = book.gameObject.AddComponent<Image>();
        ClassicalBookUITheme.ApplyDarkSurface(leather,
            new Color(0.105f, 0.038f, 0.025f, 1f), ClassicalBookUITheme.Surface.Leather, 2.5f);
        // 書身要吃掉點擊，否則點在書上會穿到底下的遮罩、把書關掉。
        leather.raycastTarget = true;

        BookBoardGraphic boards = BookBoardGraphic.Attach(book, 7);
        if (boards != null)
        {
            boards.Profile = BookShape.Profile.Volume;
            boards.Set(new Color(0.115f, 0.045f, 0.028f, 1f),
                new Color(0.135f, 0.055f, 0.033f, 1f),
                new Color(0.84f, 0.78f, 0.62f, 1f), ClassicalBookUITheme.Gold);
            Sprite boardGrain = ClassicalBookUITheme.GetBoardTextureSprite();
            if (boardGrain != null) boards.Grain(boardGrain.texture, boardGrain.texture.width);
        }

        AgedPaperGraphic boardWear = AgedPaperGraphic.Attach(book, 7);
        if (boardWear != null)
        {
            boardWear.Shape(BookShape.Profile.Volume);
            boardWear.Stain = new Color(0.36f, 0.22f, 0.13f, 1f);
            boardWear.Strength = 0.62f;
            boardWear.EdgeDepth = 0.055f;
            boardWear.Mottle = 0.32f;
            boardWear.Foxing = 0;
        }

        leftPage = AddPage("LeftPage", new Vector2(0.034f, 0.052f), new Vector2(0.489f, 0.948f));
        rightPage = AddPage("RightPage", new Vector2(0.511f, 0.052f), new Vector2(0.966f, 0.948f));
        Image spine = AddImage(book, "BookSpine", new Color(0.28f, 0.15f, 0.065f, 0.78f));
        spine.rectTransform.anchorMin = new Vector2(0.497f, 0.045f);
        spine.rectTransform.anchorMax = new Vector2(0.503f, 0.955f);
        spine.rectTransform.offsetMin = spine.rectTransform.offsetMax = Vector2.zero;

        BuildRatingPage();
        BuildHistoryPage();
        BuildBackButton();
        StartCoroutine(OpenAnimation());
    }

    // ── 左頁：這個數字是怎麼來的 ────────────────────────────────────────

    /// <remarks>
    /// 版面由上往下：抬頭、一個大數字和它的評語、滿分、四條尺、撐起它的那一首。
    /// 四項各一條尺的理由和側牌一樣 —— 四個數字排成一欄會被讀成統計，四條高度
    /// 才會被拿來互相比較，而「哪一項拖住了總分」正是點進來要問的問題。
    /// </remarks>
    private void BuildRatingPage()
    {
        float rating = 0f;
        float ceiling = 1f;
        float[] marks = null;
        string bestSong = null;
        try
        {
            rating = PlayerRating.Current(Recital);
            ceiling = Mathf.Max(1f, PlayerRating.Ceiling(Recital));
            marks = PlayerRating.Criteria(Recital);
            bestSong = PlayerRating.BestSong(Recital);
        }
        catch { }

        Heading(leftPage, Localize.S("評分明細"));

        TextMeshProUGUI number = AddText(leftPage, rating > 0.5f ? $"{rating:N0}" : "—", 108f,
            Ink, FontStyles.Bold, TextAlignmentOptions.Center);
        SetAnchored(number.rectTransform, new Vector2(0.5f, 1f), new Vector2(620f, 122f),
            new Vector2(0f, -96f));

        string title = string.Empty;
        try { title = PlayerRating.Title(rating, Recital); } catch { }
        TextMeshProUGUI verdict = AddText(leftPage, title, 30f, InkDim,
            FontStyles.Bold | FontStyles.SmallCaps, TextAlignmentOptions.Center);
        verdict.characterSpacing = ClassicalType.Tracking;
        SetAnchored(verdict.rectTransform, new Vector2(0.5f, 1f), new Vector2(620f, 38f),
            new Vector2(0f, -224f));

        // 滿分寫出來：尺上沒有刻度的話，「4,280」是高是低只能用猜的。
        TextMeshProUGUI ceilingLabel = AddText(leftPage, Localize.SF("滿分 {0:N0}", ceiling), 20f,
            InkDim, FontStyles.Normal, TextAlignmentOptions.Center);
        SetAnchored(ceilingLabel.rectTransform, new Vector2(0.5f, 1f), new Vector2(620f, 28f),
            new Vector2(0f, -266f));

        Rule(leftPage, -302f);

        float pass = PlayerRating.Ordinary + (Recital ? PlayerRating.RecitalBand : 0f);
        for (int i = 0; i < 4; i++)
        {
            float top = -330f - i * 62f;
            float earned = marks != null && i < marks.Length ? Mathf.Max(0f, marks[i]) : 0f;

            TextMeshProUGUI name = AddText(leftPage, PlayerRating.CriterionName(i), 24f, Ink,
                FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
            SetAnchored(name.rectTransform, new Vector2(0f, 1f), new Vector2(230f, 30f),
                new Vector2(54f, top));

            // 達標和沒達標自己說出來，和結算畫面同一條規則：金色是過了普通那條
            // 線，暖紅是還沒。
            TextMeshProUGUI value = AddText(leftPage, earned > 0.5f ? $"{earned:N0}" : "—", 26f,
                earned > 0.5f ? Ink : InkDim, FontStyles.Bold, TextAlignmentOptions.MidlineRight);
            SetAnchored(value.rectTransform, new Vector2(1f, 1f), new Vector2(180f, 30f),
                new Vector2(-54f, top));

            var barObject = new GameObject("Bar" + i, typeof(RectTransform), typeof(CanvasRenderer),
                typeof(CriterionBarGraphic));
            barObject.layer = leftPage.gameObject.layer;
            RectTransform barRect = barObject.GetComponent<RectTransform>();
            barRect.SetParent(leftPage, false);
            // 尺身兩端釘在頁緣內側，跟著頁寬伸縮 —— 書的寬度會隨畫面比例變。
            barRect.anchorMin = new Vector2(0f, 1f);
            barRect.anchorMax = new Vector2(1f, 1f);
            barRect.pivot = new Vector2(0f, 1f);
            barRect.offsetMin = new Vector2(54f, top - 50f);
            barRect.offsetMax = new Vector2(-54f, top - 32f);
            var bar = barObject.GetComponent<CriterionBarGraphic>();
            bar.raycastTarget = false;
            // 這一頁是紙，用紙上讀得到的墨 —— 側牌那組是對著近黑的銅牌調的。
            bar.Engrave(new Color(0.30f, 0.185f, 0.085f, 0.55f), 3 + i * 13);
            bar.Set(earned / ceiling,
                earned >= pass ? ClassicalBookUITheme.Gold : Shortfall);
            bar.MarkPass(pass / ceiling);
        }

        // 撐起這個數字的是哪一首。四項都是最佳值，所以「最好的一局」是這一頁唯
        // 一能回答「我該再打哪一首」的線索。
        string foot = string.IsNullOrWhiteSpace(bestSong)
            ? Localize.S("打一局就會記下來")
            : Localize.SF("目前由《{0}》撐著", OneLine(bestSong));
        TextMeshProUGUI footLabel = AddText(leftPage, foot, 21f, InkDim, FontStyles.Italic,
            TextAlignmentOptions.Center);
        ClassicalBookUITheme.ApplyContentFont(footLabel);
        SetAnchored(footLabel.rectTransform, new Vector2(0.5f, 0f), new Vector2(660f, 30f),
            new Vector2(0f, 40f));
    }

    // ── 右頁：最近打過什麼 ──────────────────────────────────────────────

    /// <remarks>
    /// 一列一局，新的在上。每一列：等第、曲名和階層、分數、多久以前。
    /// <c>PlayerRating.History</c> 只留八局，所以這一頁不需要捲動 —— 要捲的清單
    /// 會變成第二個選曲畫面，而這裡要回答的只是「我剛剛在做什麼」。
    /// </remarks>
    private void BuildHistoryPage()
    {
        Heading(rightPage, Localize.S("最近的挑戰"));

        System.Collections.Generic.IReadOnlyList<PlayerRating.Attempt> history = null;
        try { history = PlayerRating.History; } catch { }

        if (history == null || history.Count == 0)
        {
            TextMeshProUGUI empty = AddText(rightPage, Localize.S("尚無挑戰紀錄"), 26f, InkDim,
                FontStyles.Italic, TextAlignmentOptions.Center);
            SetAnchored(empty.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(620f, 40f),
                Vector2.zero);
            return;
        }

        int count = Mathf.Min(Rows, history.Count);
        for (int i = 0; i < count; i++)
        {
            PlayerRating.Attempt attempt = history[i];
            if (attempt == null) continue;
            float top = -112f - i * 78f;

            // 等第貼在左邊當索引：掃這一欄就知道哪幾局值得再看。
            string grade = string.Empty;
            try { grade = LocalScoreRecords.GetRank(attempt.score); } catch { }
            TextMeshProUGUI gradeLabel = AddText(rightPage, grade, 34f,
                ClassicalBookUITheme.Gold, FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
            SetAnchored(gradeLabel.rectTransform, new Vector2(0f, 1f), new Vector2(90f, 40f),
                new Vector2(54f, top));

            // 曲名是使用者曲庫裡的字，可能是日文 —— 走 ApplyContentFont，不跟著
            // 介面語言換字型，否則會出現一排空框。
            TextMeshProUGUI song = AddText(rightPage, OneLine(attempt.song), 25f, Ink,
                FontStyles.Bold, TextAlignmentOptions.MidlineLeft);
            ClassicalBookUITheme.ApplyContentFont(song);
            // 曲名是這一頁唯一長度不受控的欄位，所以只有它截斷。框高要給到字級
            // 的 1.6 倍 —— TMP 的截斷模式在框高不足字級 1.5 倍時會**整行不畫**，
            // 而那種壞法看起來像資料沒讀到。
            song.overflowMode = TextOverflowModes.Ellipsis;
            SetAnchored(song.rectTransform, new Vector2(0f, 1f), new Vector2(430f, 40f),
                new Vector2(148f, top + 14f));

            TextMeshProUGUI tier = AddText(rightPage, TierLine(attempt), 19f, InkDim,
                FontStyles.Normal, TextAlignmentOptions.MidlineLeft);
            SetAnchored(tier.rectTransform, new Vector2(0f, 1f), new Vector2(430f, 26f),
                new Vector2(148f, top - 17f));

            TextMeshProUGUI score = AddText(rightPage, $"{attempt.score:N0}", 27f, Ink,
                FontStyles.Bold, TextAlignmentOptions.MidlineRight);
            SetAnchored(score.rectTransform, new Vector2(1f, 1f), new Vector2(260f, 30f),
                new Vector2(-54f, top + 9f));

            TextMeshProUGUI when = AddText(rightPage, Ago(attempt.atUtcTicks), 18f, InkDim,
                FontStyles.Normal, TextAlignmentOptions.MidlineRight);
            SetAnchored(when.rectTransform, new Vector2(1f, 1f), new Vector2(260f, 26f),
                new Vector2(-54f, top - 17f));

            if (i < count - 1) Rule(rightPage, top - 40f, 0.22f);
        }
    }

    // ── 零件 ────────────────────────────────────────────────────────────

    private void Heading(RectTransform page, string caption)
    {
        TextMeshProUGUI heading = AddText(page, caption, 30f, ClassicalBookUITheme.Gold,
            FontStyles.Bold | FontStyles.SmallCaps, TextAlignmentOptions.Center);
        heading.characterSpacing = ClassicalType.Tracking;
        SetAnchored(heading.rectTransform, new Vector2(0.5f, 1f), new Vector2(620f, 36f),
            new Vector2(0f, -46f));
        Rule(page, -72f);
    }

    /// <summary>頁上的一道分隔線。</summary>
    private void Rule(RectTransform page, float top, float alpha = 0.45f)
    {
        Image rule = AddImage(page, "Rule", new Color(0.30f, 0.175f, 0.075f, alpha));
        RectTransform rect = rule.rectTransform;
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(1f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.offsetMin = new Vector2(54f, top - 1.5f);
        rect.offsetMax = new Vector2(-54f, top);
    }

    /// <summary>那一局打的是什麼，以及它有沒有算進評分。</summary>
    /// <remarks>
    /// **差多少照實寫。** 評分只加不減 —— 打得比目前實力差不會把它拉下來，否則
    /// 沒有人敢挑戰難的曲子。但「沒有變化」和「沒有發生」是兩件事：不寫差距的
    /// 話，這一列看起來就像那一局沒有被記錄。所以寫成一個**距離**（差 240 分，
    /// 未計入），不是一句評語 —— 是資訊，不是責備。和側牌同一條規則。
    /// </remarks>
    private static string TierLine(PlayerRating.Attempt attempt)
    {
        string tier = string.IsNullOrWhiteSpace(attempt.tier)
            ? string.Empty : attempt.tier.ToUpperInvariant();
        if (attempt.level > 0)
            tier = tier.Length > 0 ? $"{tier}　Lv.{attempt.level}" : $"Lv.{attempt.level}";

        // 練習模式那一局的分數和差距是**練習那一段刻度**的，不標的話會被讀成演奏
        // 會的數字，而兩段刻度差一千。
        if (!attempt.recital) tier = Join(tier, Localize.S("練習"));

        if (attempt.gap > 0.5f)
        {
            string hex = ColorUtility.ToHtmlStringRGB(Shortfall);
            return Join(tier, $"<color=#{hex}>"
                + Localize.SF("差 {0:N0} 分，未計入", attempt.gap) + "</color>");
        }
        // gap = 0 有兩種：真的推高了，或者剛好打平。對玩家來說結論一樣 —— 這一局
        // 沒有任何東西被丟掉。
        return Join(tier, Localize.S("已計入評分"));
    }

    private static string Join(string head, string tail) =>
        string.IsNullOrEmpty(head) ? tail : head + "　·　" + tail;

    private static string OneLine(string value)
    {
        if (string.IsNullOrEmpty(value)) return Localize.S("（不知名的曲子）");
        int cut = value.IndexOfAny(new[] { '\r', '\n' });
        return cut >= 0 ? value.Substring(0, cut) : value;
    }

    private static string Ago(long utcTicks)
    {
        if (utcTicks <= 0) return Localize.S("剛剛");
        try
        {
            TimeSpan gap = DateTime.UtcNow - new DateTime(utcTicks, DateTimeKind.Utc);
            if (gap.TotalMinutes < 90) return Localize.S("剛剛");
            if (gap.TotalHours < 24) return Localize.SF("{0} 小時前", (int)gap.TotalHours);
            if (gap.TotalDays < 30) return Localize.SF("{0} 天前", (int)gap.TotalDays);
            if (gap.TotalDays < 365) return Localize.SF("{0} 個月前", (int)(gap.TotalDays / 30));
            return Localize.SF("{0} 年前", (int)(gap.TotalDays / 365));
        }
        catch { return string.Empty; }
    }

    private RectTransform AddPage(string name, Vector2 min, Vector2 max)
    {
        Image page = AddImage(book, name, new Color(0.93f, 0.89f, 0.74f, 1f));
        page.sprite = ClassicalBookUITheme.GetPaperTextureSprite();
        page.type = Image.Type.Tiled;
        page.rectTransform.anchorMin = min;
        page.rectTransform.anchorMax = max;
        page.rectTransform.offsetMin = Vector2.zero;
        page.rectTransform.offsetMax = Vector2.zero;
        page.raycastTarget = true;

        // 兩頁各給一個不一樣的種子：同一本書的兩頁磨得一模一樣是唯一會露餡的地方。
        int seed = name == "LeftPage" ? 23 : 61;
        BookShape.Profile sheetShape = name == "LeftPage"
            ? BookShape.Profile.Page.Mirrored()
            : BookShape.Profile.Page;

        BookBoardGraphic leaf = BookBoardGraphic.Attach(page.rectTransform, seed);
        if (leaf != null)
        {
            leaf.Bound = false;
            leaf.Profile = sheetShape;
            Color sheet = new Color(0.93f, 0.89f, 0.74f, 1f);
            leaf.Set(sheet, sheet, sheet, ClassicalBookUITheme.Gold);
            Sprite fibre = ClassicalBookUITheme.GetPaperTextureSprite();
            if (fibre != null) leaf.Grain(fibre.texture, fibre.texture.width);
        }

        AgedPaperGraphic wear = AgedPaperGraphic.Attach(page.rectTransform, seed, 1);
        if (wear != null)
        {
            wear.Shape(sheetShape);
            // 訂口那一側摸不到也曬不到，磨損要收乾；四邊一樣深的話，攤開的兩頁
            // 會各描一圈黑框，讀起來是並排的兩張卡而不是一本書。
            wear.Gutter = name == "LeftPage" ? 1 : -1;
            wear.Stain = new Color(0.30f, 0.175f, 0.085f, 1f);
            wear.Strength = 0.88f;
            wear.EdgeDepth = 0.075f;
            wear.Mottle = 0.24f;
            wear.Foxing = 12;
        }

        PageRuleGraphic rule = PageRuleGraphic.Attach(page.rectTransform, seed,
            new Color(0.22f, 0.115f, 0.05f, 0.90f), 0.040f, 4.4f, true, 2);
        if (rule != null)
        {
            rule.Wear = 0.26f;
            rule.Shape(sheetShape);
        }

        return page.rectTransform;
    }

    private void BuildBackButton()
    {
        Image plate = AddImage(leftPage, "BackToSelection", new Color(0.36f, 0.22f, 0.10f, 0.55f));
        SetAnchored(plate.rectTransform, new Vector2(0f, 1f), new Vector2(210f, 48f),
            new Vector2(26f, -24f));
        plate.raycastTarget = true;
        backButton = plate.gameObject.AddComponent<Button>();
        backButton.targetGraphic = plate;

        ColorBlock colours = backButton.colors;
        colours.normalColor = new Color(1f, 1f, 1f, 0.42f);
        colours.highlightedColor = new Color(1f, 0.94f, 0.82f, 0.58f);
        colours.pressedColor = new Color(0.82f, 0.70f, 0.52f, 0.85f);
        colours.selectedColor = colours.highlightedColor;
        colours.fadeDuration = 0.10f;
        backButton.colors = colours;

        PageRuleGraphic box = PageRuleGraphic.Attach(plate.rectTransform, 91, Ink, 0.055f, 2.0f,
            false);
        if (box != null)
        {
            box.Shape(BookShape.Profile.Slip);
            box.Wear = 0.30f;
        }

        TextMeshProUGUI label = AddText(plate.transform,
            Localize.T("[  返回選曲  ]", "[  返回选曲  ]", "[  SONG SELECT  ]"), 19f,
            Ink, FontStyles.Bold, TextAlignmentOptions.Center);
        Stretch(label.rectTransform, 3f);
        ClassicalBookUITheme.ApplyContentFont(label);
        backButton.onClick.AddListener(Close);
    }

    private void Update()
    {
        UnityEngine.InputSystem.Keyboard keyboard = UnityEngine.InputSystem.Keyboard.current;
        if (keyboard != null && keyboard.escapeKey.wasPressedThisFrame) Close();
    }

    private void Close()
    {
        if (leaving) return;
        leaving = true;
        UiSfx.Close();
        StartCoroutine(CloseAnimation());
    }

    private IEnumerator OpenAnimation()
    {
        canvasGroup.alpha = 0f;
        book.localScale = new Vector3(0.08f, 0.94f, 1f);
        float elapsed = 0f;
        while (elapsed < 0.32f)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / 0.32f);
            float eased = 1f - Mathf.Pow(1f - t, 3f);
            canvasGroup.alpha = t;
            book.localScale = new Vector3(Mathf.Lerp(0.08f, 1f, eased),
                Mathf.Lerp(0.94f, 1f, eased), 1f);
            yield return null;
        }
        book.localScale = Vector3.one;
    }

    private IEnumerator CloseAnimation()
    {
        float elapsed = 0f;
        while (elapsed < 0.24f)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / 0.24f);
            canvasGroup.alpha = 1f - t;
            book.localScale = new Vector3(Mathf.Lerp(1f, 0.08f, t), 1f, 1f);
            yield return null;
        }
        Destroy(gameObject);
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    // ── 版面小工具（和曲譜書同一組，刻意複製而不是共用：那一支是為它自己的
    //    版面長出來的，抽成共用的會變成一個誰都不好改的基底類別）────────────

    private static RectTransform AddRect(Transform parent, string name, Vector2 size,
        Vector2 position)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        return rect;
    }

    private static Image AddImage(Transform parent, string name, Color colour)
    {
        RectTransform rect = AddRect(parent, name, Vector2.zero, Vector2.zero);
        Image image = rect.gameObject.AddComponent<Image>();
        image.color = colour;
        image.raycastTarget = false;
        return image;
    }

    private static TextMeshProUGUI AddText(Transform parent, string value, float size,
        Color colour, FontStyles style, TextAlignmentOptions alignment)
    {
        RectTransform rect = AddRect(parent, "Text", Vector2.zero, Vector2.zero);
        var text = rect.gameObject.AddComponent<TextMeshProUGUI>();
        text.text = value;
        text.fontSize = size;
        text.color = colour;
        text.fontStyle = style;
        text.alignment = alignment;
        text.raycastTarget = false;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        ClassicalBookUITheme.ApplyLocalizedFont(text);
        return text;
    }

    private static void Stretch(RectTransform rect, float inset = 0f)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.one * inset;
        rect.offsetMax = Vector2.one * -inset;
    }

    private static void SetAnchored(RectTransform rect, Vector2 anchor, Vector2 size,
        Vector2 position)
    {
        rect.anchorMin = rect.anchorMax = anchor;
        rect.pivot = anchor;
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
    }
}
