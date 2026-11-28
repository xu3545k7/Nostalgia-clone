using System.Collections;
using Judgment;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Classical open-book result screen. The UI is built at runtime so the same
/// presentation is used by every gameplay scene that already owns a ResultsScreen.
/// </summary>
public class ResultsScreen : MonoBehaviour
{
    private static ResultsScreen _instance;
    public static ResultsScreen Instance
    {
        get
        {
            if (_instance == null) _instance = FindAnyObjectByType<ResultsScreen>();
            return _instance;
        }
    }

    [Header("Legacy UI References")]
    public GameObject panel;
    public TextMeshProUGUI justText;
    public TextMeshProUGUI greatText;
    public TextMeshProUGUI goodText;
    public TextMeshProUGUI missText;
    public TextMeshProUGUI fastText;
    public TextMeshProUGUI lateText;
    private TextMeshProUGUI centreText;
    private TextMeshProUGUI centreLabelText;
    private TextMeshProUGUI mistouchText;
    private TextMeshProUGUI mistouchLabelText;
    private TextMeshProUGUI preciseText;
    private TextMeshProUGUI preciseLabelText;

    /// <summary>The examiner's panel: four criteria, an average and a grade.</summary>
    private RectTransform assessmentRoot;
    private RectTransform statsRoot;
    private RectTransform scoreRule;
    private RectTransform bottomRule;

    /// <summary>雷達的邊長（＝半徑的兩倍），和它在面板裡的中心。</summary>
    private const float RadarSize = 176f;
    private static readonly Vector2 RadarCentre = new Vector2(-150f, -144f);
    /// <summary>右邊那份清單：第一列的高度、列距，以及三個欄位的 x。</summary>
    private const float CriterionRowTop = -84f;
    private const float CriterionRowPitch = 40f;
    private const float CriterionMarkerX = 318f;
    private const float CriterionNameX = 440f;
    private const float CriterionMarkX = 562f;
    private RectTransform rankMedallion;
    private readonly TextMeshProUGUI[] criterionValues = new TextMeshProUGUI[4];
    private readonly Image[] criterionMarkers = new Image[4];
    private AssessmentRadarGraphic assessmentRadar;
    /// <summary>這一幀畫到哪（0..1 四個）。每幀重配一個陣列是沒必要的垃圾。</summary>
    private readonly float[] shownMarks = new float[4];
    /// <summary>這一局評審給的四個分數，和每一條尺該用的顏色。</summary>
    /// <remarks>
    /// 存下來是因為這四條尺要**長出來**，不是一出現就是滿的（見
    /// <see cref="SetCriterionFill"/>）。畫到哪裡每一幀都要重算，而「給幾分」
    /// 和「這一幀畫幾分」是兩件事。
    /// </remarks>
    private readonly float[] criterionMarks = new float[4];
    private readonly Color[] criterionInks = new Color[4];
    private TextMeshProUGUI averageText;
    private TextMeshProUGUI gradeText;

    /// <summary>
    /// The verdict's colour, highest first.
    /// </summary>
    /// <remarks>
    /// The rank was carried by a drawn border before this. A border says "this
    /// one is more decorated than that one", which is a comparison you can only
    /// make with both in front of you -- and a player sees one. A colour is
    /// recognised on its own, the same way the difficulty colours are, and it
    /// leaves the word itself set in the display face with nothing drawn around
    /// it competing for the same edge.
    /// </remarks>
    private static readonly Color DistinctionInk = new Color(0.48f, 0.24f, 0.70f, 1f);
    private static readonly Color MeritInk = new Color(0.70f, 0.50f, 0.14f, 1f);
    private static readonly Color PassInk = new Color(0.66f, 0.20f, 0.16f, 1f);
    private static readonly Color FailedInk = new Color(0.20f, 0.34f, 0.66f, 1f);
    public TextMeshProUGUI scoreText;
    public Button closeButton;

    private const string RuntimeRootName = "ClassicalResultsBook";

    // 這本書佔滿螢幕。1920x1080 的設計解析度下留一點邊，板子的弧和書口才看得
    // 到 —— 真的滿版到出血的話，看到的就只剩兩張紙，那本書就不見了。
    private const float BookWidth = 1880f;
    private const float BookHeight = 1046f;
    private const float PageWidth = 855f;
    private const float PageHeight = 937f;
    private const float PageOffset = 448f;

    // 版面照舊在 715x780 的框裡排，整塊放大貼上去。理由寫在 CreatePage。
    private const float FieldWidth = 715f;
    private const float FieldHeight = 780f;
    private const float FieldScale = 1.195f;

    /// <summary>書本影子的柔邊有多寬（版面單位）。</summary>
    private const float BookShadowSoftness = 46f;
    /// <summary>曲繪相框影子的柔邊。</summary>
    private const float CoverShadowSoftness = 22f;
    /// <summary>影子的 rect 比相框大多少：柔邊各一份，再加一點讓影子的形狀比框大一圈。</summary>
    private const float CoverShadowSpread = CoverShadowSoftness * 2f + 8f;
    private static readonly Color Backdrop = new Color(0.015f, 0.012f, 0.014f, 0.94f);
    private static readonly Color Leather = new Color(0.105f, 0.058f, 0.035f, 1f);
    private static readonly Color LeatherEdge = new Color(0.255f, 0.135f, 0.065f, 1f);
    // 淡金在米色紙上是這一頁對比最低的組合 —— 抬頭和小標壓暗一階才讀得到。
    private static readonly Color Gold = new Color(0.64f, 0.46f, 0.17f, 1f);
    /// <summary>沒到及格線的那一項用的暖紅。</summary>
    private static readonly Color Shortfall = new Color(0.55f, 0.22f, 0.14f, 1f);
    private static readonly Color PaleGold = new Color(0.93f, 0.79f, 0.47f, 1f);
    private static readonly Color Paper = new Color(0.91f, 0.875f, 0.72f, 1f);
    private static readonly Color PaperLight = new Color(0.985f, 0.972f, 0.86f, 1f);
    private static readonly Color Ink = new Color(0.115f, 0.09f, 0.07f, 1f);
    private static readonly Color MutedInk = new Color(0.31f, 0.25f, 0.18f, 1f);
    /// <summary>
    /// The total: pale green inside, gold all round it.
    /// </summary>
    /// <remarks>
    /// Deliberately the same two colours as the gameplay HUD's score
    /// (<c>StyleScoreNumber</c> in JudgmentManager), so the number a player
    /// watched climbing all song is recognisably the same number here.
    ///
    /// A pale face on cream paper is the one risk in that: it is the gold rim,
    /// not the face, that carries the letterform against this ground. Keep the
    /// rim darker than the paper if either colour is ever retuned -- brightening
    /// it is what would make the total hard to read, not lightening the green.
    /// </remarks>
    /// <summary>
    /// 分數的墨色。深墨綠 —— 舊墨水在奶油色紙上就是這個顏色。
    /// </summary>
    /// <remarks>
    /// 以前是**白字加硬投影**。白色在淺色的紙上沒有東西可以比它更亮，撐不起來，
    /// 只能靠投影把它從背景切出來 —— 而一塊白字加一道 3px 的黑影，就是這一頁最
    /// 像「貼上去的 UI」的東西。深色的墨反過來：它比紙暗，不必借任何東西就看得
    /// 見，而且那正是「印在紙上」的樣子。
    /// </remarks>
    private static readonly Color ScoreInk = new Color(0.075f, 0.145f, 0.098f, 1f);

    /// <summary>壓印：每個字底下墊一道紙色的高光，數字於是壓進紙裡而不是放在紙上。</summary>
    private static readonly Color ScoreEmboss = new Color(0.97f, 0.945f, 0.865f, 0.85f);

    /// <summary>一格多寬、字多大。</summary>
    /// <remarks>
    /// 這個字型 76px 下的數字實際只有 38（`1`）到 45（`0`）像素寬，所以 62 的格子
    /// 等於每個字旁邊各留 9 像素的空 —— 七位數攤開來就是一條鬆散的帶子，讀起來
    /// 不像一個數字，像七個各自站著的字。
    ///
    /// 48 讓最寬的 `0` 兩側各留一點半的空隙：仍然是等寬（位數變了不會抖），但整
    /// 串收成一塊。
    /// </remarks>
    private const float ScoreDigitCell = 48f;
    private const int ScoreDigitSize = 76;
    private const float ScoreRuleY = -172f;

    /// <summary>演奏會模式左欄的中心，和欄裡每一樣東西的高度（版面單位）。</summary>
    /// <remarks>
    /// 這一欄原本是三樣各自站著的東西：最大連擊 -398、分數 -532、紀錄 -602。
    /// 中間空 59、底下空 64，而右邊的判定表是等距排到底的 —— 看起來是「一欄
    /// 排好的表，旁邊散著三個字」。
    ///
    /// 收成一個**置中**的區塊：抬頭、數字、金線、附註，和左頁（NOSTALGIA／
    /// 曲名／作者／金線）是同一個排法。高度對齊右邊那張表的上下緣。
    /// </remarks>
    private const float RecitalColumnX = 170f;
    private const float RecitalKickerY = -404f;
    private const float RecitalDigitsY = -452f;
    private const float RecitalScoreRuleY = -506f;
    private const float RecitalComboY = -548f;
    private const float RecitalRecordY = -598f;

    /// <summary>返回鍵的高度：演奏會模式的判定表有八列，得再低一點才不會被追上。</summary>
    private const float CloseButtonY = 76f;
    private const float RecitalCloseButtonY = 66f;

    /// <summary>這一局是用哪一個排法攤開的。</summary>
    /// <remarks>
    /// 存下來是因為 <see cref="OfferSubmission"/> 在 <see cref="ApplyRecitalLayout"/>
    /// 之後才跑，而它也要排返回鍵 —— 它得知道現在是哪一個版本，否則會把剛排好
    /// 的位置蓋回另一個模式的。
    /// </remarks>
    private bool recitalLayout;

    private static Color ScoreGreen => ClassicalBookUITheme.ScoreFace;
    private static Color ScoreShadow => ClassicalBookUITheme.ScoreShadow;

    private CanvasGroup canvasGroup;
    private TextMeshProUGUI songTitleText;
    private TextMeshProUGUI authorText;
    private RectTransform authorRule;
    private RectTransform difficultyRow;
    private TextMeshProUGUI difficultyLevelText;
    private RectTransform authorRuleLeft;
    private RectTransform authorRuleRight;
    private TextMeshProUGUI difficultyText;
    private TextMeshProUGUI rankText;
    private TextMeshProUGUI achievementText;
    private TextMeshProUGUI maxComboText;
    private TextMeshProUGUI recordText;
    private TextMeshProUGUI recordKickerText;
    private TextMeshProUGUI scoreKickerText;
    private ScoreDigitRow scoreDigits;
    private readonly System.Collections.Generic.List<TextMeshProUGUI> statLabelTexts =
        new System.Collections.Generic.List<TextMeshProUGUI>();
    private Image scorePlate;
    private Canvas scoreFrontCanvas;
    private Image coverImage;
    private RawImage coverRawImage;
    private RectTransform coverFrameRect;
    private RectTransform coverShadowRect;
    private RawImage rankBadgeImage;
    private Image rankGlow;
    private Color rankGlowColour = new Color(1f, 0.86f, 0.52f, 1f);
    private float rankGlowRest;
    /// <summary>評等底下那道光的柔邊有多寬（版面單位）。</summary>
    private const float RankGlowSoftness = 46f;
    private RectTransform bookRect;
    private Coroutine revealRoutine;

    /// <summary>這一局的分數。開幕之後要從 0 跑到這個數。</summary>
    private int revealScore;
    /// <summary>這一局的達成率。跟著分數一起從 0 跑上來。</summary>
    private float revealAchievement;
    private bool lastResultWasAuto;
    private int lastLocalPlacement;
    private bool scoreHandledForOpenResult;
    private bool ratingHandledForOpenResult;

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        if (panel == null) panel = gameObject;
        BuildClassicalBook();
        panel.SetActive(false);
    }

    private void BuildClassicalBook()
    {
        if (panel == null) return;

        RectTransform panelRect = panel.GetComponent<RectTransform>();
        if (panelRect == null) panelRect = panel.AddComponent<RectTransform>();
        Stretch(panelRect);

        Canvas frontCanvas = panel.GetComponent<Canvas>();
        if (frontCanvas == null) frontCanvas = panel.AddComponent<Canvas>();
        frontCanvas.overrideSorting = true;
        frontCanvas.sortingOrder = 30000;
        if (panel.GetComponent<GraphicRaycaster>() == null) panel.AddComponent<GraphicRaycaster>();

        Transform oldRuntime = panel.transform.Find(RuntimeRootName);
        if (oldRuntime != null) Destroy(oldRuntime.gameObject);

        // Hide the old one-column layout, but retain serialized references for compatibility.
        for (int i = 0; i < panel.transform.childCount; i++)
        {
            Transform child = panel.transform.GetChild(i);
            if (child != null) child.gameObject.SetActive(false);
        }

        GameObject root = RectObject(RuntimeRootName, panel.transform);
        Stretch(root.GetComponent<RectTransform>());
        canvasGroup = root.AddComponent<CanvasGroup>();

        Image shade = AddImage("Backdrop", root.transform, Backdrop);
        Stretch(shade.rectTransform);

        // 暖光池。本來是一塊錨在 0.08~0.92 的半透明長方形 —— 四條硬邊的矩形貼
        // 在背板上，書一縮小那四條邊就自己現形了。光沒有邊，所以它也不該有。
        Image ambient = AddImage("WarmAmbient", root.transform, new Color(0.26f, 0.145f, 0.062f, 0.34f));
        SettingsUiKit.ApplySoftEdge(ambient, SettingsUiKit.SoftBlobSprite(), 250f);
        SetRect(ambient.rectTransform, new Vector2(0.5f, 0.5f),
            new Vector2(1520f, 980f), new Vector2(0f, -18f));

        // 影子掛在書外面。書板是這本書的第一個子物件，影子要是也在書裡就會
        // 蓋在板子上 —— 陰影畫在自己投影的東西上面，是看得出來的。
        //
        // 而且它是柔的。邊緣銳利的影子等於在書後面再擺一塊比書大一圈的黑色方
        // 牌 —— 這本書的四角是圓的、書口是弧的，那一圈直角一定會露出來。
        Image bookShadow = AddImage("BookShadow", root.transform, new Color(0f, 0f, 0f, 0.62f));
        SettingsUiKit.ApplySoftEdge(bookShadow, SettingsUiKit.SoftBlobSprite(), BookShadowSoftness);
        SetRect(bookShadow.rectTransform, new Vector2(0.5f, 0.5f),
            new Vector2(BookWidth + 10f + BookShadowSoftness * 2f,
                BookHeight + 10f + BookShadowSoftness * 2f), new Vector2(7f, -16f));

        RectTransform book = RectObject("OpenBook", root.transform).GetComponent<RectTransform>();
        bookRect = book;
        book.anchorMin = book.anchorMax = new Vector2(0.5f, 0.5f);
        book.pivot = new Vector2(0.5f, 0.5f);
        book.sizeDelta = new Vector2(BookWidth, BookHeight);
        book.anchoredPosition = Vector2.zero;

        // 這張圖只是墊在底下的顏色和紋理：BookBoardGraphic.Attach 會把它關掉，
        // 並且把它的貼圖接過去當皮紋。
        Image leather = book.gameObject.AddComponent<Image>();
        leather.raycastTarget = false;
        // 0.105 的 tint 把木紋壓成 1.23 級 —— 整本書的皮是一塊平的棕色。gain 2
        // 之後是 4.25 級，而練習室的木牆在更暗的 tint 下本來就有 4.93 級。
        ClassicalBookUITheme.ApplyDarkSurface(leather, Leather,
            ClassicalBookUITheme.Surface.Leather, 2.5f);
        Outline coverOutline = book.gameObject.AddComponent<Outline>();
        coverOutline.effectColor = LeatherEdge;
        coverOutline.effectDistance = new Vector2(5f, -5f);

        // 闔起來的板子：四角圓、書口有弧。矩形的封面是這個畫面最像貼圖的地方。
        BookBoardGraphic boards = BookBoardGraphic.Attach(book, 7);
        if (boards != null)
        {
            boards.Profile = BookShape.Profile.Volume;
            boards.Set(Leather, new Color(0.135f, 0.055f, 0.033f, 1f),
                new Color(0.84f, 0.78f, 0.62f, 1f), Gold);
            // 這裡要的是**沒有**放大過的那一張：BookBoardGraphic 把 grain 當
            // mainTexture 乘到皮、凹面、紙block 和鍍金四種頂點色上，而放大版的均值
            // 是 0.55，鍍金和紙block 會一起暗掉 28%。
            Sprite boardGrain = ClassicalBookUITheme.GetBoardTextureSprite();
            if (boardGrain != null) boards.Grain(boardGrain.texture, boardGrain.texture.width);
        }

        AgedPaperGraphic boardWear = AgedPaperGraphic.Attach(book, 7);
        if (boardWear != null)
        {
            boardWear.Shape(BookShape.Profile.Volume);
            // 皮磨到的地方是變亮不是變暗，所以髒色比皮本身淺。
            boardWear.Stain = new Color(0.36f, 0.22f, 0.13f, 1f);
            boardWear.Strength = 0.62f;
            boardWear.EdgeDepth = 0.055f;
            boardWear.Mottle = 0.32f;
            boardWear.Foxing = 0;
        }

        RectTransform leftPage = CreatePage("LeftPage", book, new Vector2(-PageOffset, 0f));
        RectTransform rightPage = CreatePage("RightPage", book, new Vector2(PageOffset, 0f));

        // 訂口。原本是一條 42 寬的實心色塊，剛好把兩頁之間的縫填滿 —— 它的兩條
        // 邊正好落在兩張紙的邊緣上，看到的是「兩張紙中間夾了一條棕色的帶子」。
        //
        // 真的訂口是暗在中縫、往兩頁**裡面**漸漸收掉的，而那道暗要爬上紙面，這
        // 兩頁才讀得出來是同一本書的兩頁，而不是並排的兩張卡。
        //
        // 兩層的高度刻意不一樣。窄的那層要比紙高一點，紙的上下緣是弧的，切齊的
        // 話角落會漏出一條黑縫；寬的那層反過來要**剛好**和紙一樣高 —— 它有 190
        // 寬，高出去的部分會在皮面上留下一條橫的硬邊，而收在紙緣上的話，那條邊
        // 正好藏在紙和皮本來就有的分界裡。
        Image gutterCore = AddImage("GutterCore", book, new Color(0.082f, 0.046f, 0.023f, 1f));
        SetRect(gutterCore.rectTransform, new Vector2(0.5f, 0.5f),
            new Vector2(46f, PageHeight + 8f), Vector2.zero);
        Image gutterShade = AddImage("GutterShade", book, new Color(0.072f, 0.040f, 0.019f, 0.70f));
        gutterShade.sprite = SettingsUiKit.AxisFalloffSprite();
        SetRect(gutterShade.rectTransform, new Vector2(0.5f, 0.5f),
            new Vector2(190f, PageHeight), Vector2.zero);

        // 紙從訂口翹起來的那一道反光，一頁一條。原本只有中縫上一條 3px 的淡金
        // —— 而中縫是整本書最暗的地方，亮線擺在那裡，書看起來像從中間裂開在發光。
        for (int side = -1; side <= 1; side += 2)
        {
            Image curl = AddImage("GutterCurl", book,
                new Color(PaleGold.r, PaleGold.g, PaleGold.b, 0.30f));
            SetRect(curl.rectTransform, new Vector2(0.5f, 0.5f),
                new Vector2(2f, PageHeight - 54f), new Vector2(side * 25f, 0f));
        }

        BuildLeftPage(leftPage);
        BuildRightPage(rightPage);
    }

    /// <summary>
    /// One leaf of the book: real paper, and a field to lay content out on.
    /// </summary>
    /// <remarks>
    /// **Why the paper is four graphics and not a cream rectangle.** A flat fill
    /// with a straight edge reads as a card, every time -- the eye finds the edge
    /// first and the edge says what the thing is. The board gives the leaf a
    /// curved fore-edge and rounded corners, the wear gives it stain and foxing,
    /// the printed rule turns it into a page of something, and the tiled fibre
    /// underneath keeps it from going flat where the other three do not reach.
    /// This is the recipe the score book on the selection screen already uses,
    /// which is exactly what this screen has to look like it came from.
    ///
    /// **Why the content sits in a fixed 715x780 field that is then scaled.**
    /// The book is full screen now, so the paper is a fifth larger than the page
    /// these two layouts were drawn against. Every coordinate on them was placed
    /// by hand and checked for overlap at the old size; re-deriving a few hundred
    /// numbers would buy nothing. The field keeps the drawing and prints it
    /// larger.
    /// </remarks>
    private RectTransform CreatePage(string name, Transform parent, Vector2 position)
    {
        Image page = AddImage(name, parent, Paper);
        SetRect(page.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(PageWidth, PageHeight), position);
        Sprite fibre = ClassicalBookUITheme.GetPaperTextureSprite();
        if (fibre != null)
        {
            page.sprite = fibre;
            page.type = Image.Type.Tiled;
        }
        page.raycastTarget = false;

        // 兩頁各給一個種子。同一本書的兩頁磨得一模一樣，是唯一會讓這個手法露餡
        // 的地方。左頁釘在右邊、右頁釘在左邊：訂口那側平，翻口那側才有弧。
        bool left = name == "LeftPage";
        int seed = left ? 23 : 61;
        BookShape.Profile sheet = left
            ? BookShape.Profile.Page.Mirrored()
            : BookShape.Profile.Page;

        BookBoardGraphic leaf = BookBoardGraphic.Attach(page.rectTransform, seed);
        if (leaf != null)
        {
            leaf.Bound = false;
            leaf.Profile = sheet;
            leaf.Set(Paper, Paper, Paper, Gold);
            if (fibre != null) leaf.Grain(fibre.texture, fibre.texture.width);
        }

        AgedPaperGraphic wear = AgedPaperGraphic.Attach(page.rectTransform, seed, 1);
        if (wear != null)
        {
            wear.Shape(sheet);
            // 訂口在哪一側。夾在書裡的那一邊摸不到也曬不到，磨損要幾乎收
            // 乾；四邊一樣深的話，攤開的兩頁會各自描一圈黑框，讀起來是並排
            // 的兩張卡不是一本書。
            wear.Gutter = left ? 1 : -1;
            wear.Stain = new Color(0.30f, 0.175f, 0.085f, 1f);
            wear.Strength = 0.88f;
            wear.EdgeDepth = 0.075f;
            wear.Mottle = 0.24f;
            wear.Foxing = 12;
        }

        // 版框。有了它，紙上的東西才是「一頁的內容」而不是浮在紙上的字。
        PageRuleGraphic rule = PageRuleGraphic.Attach(page.rectTransform, seed,
            new Color(0.22f, 0.115f, 0.05f, 0.90f), 0.040f, 4.4f, true, 2);
        if (rule != null)
        {
            rule.Wear = 0.26f;
            rule.Shape(sheet);
        }

        RectTransform field = RectObject("PageField", page.transform).GetComponent<RectTransform>();
        SetRect(field, new Vector2(0.5f, 0.5f), new Vector2(FieldWidth, FieldHeight), Vector2.zero);
        field.localScale = new Vector3(FieldScale, FieldScale, 1f);
        return field;
    }

    private void BuildLeftPage(RectTransform page)
    {
        recordKickerText = AddText("RecordKicker", page, Localize.T(
            "NOSTALGIA  ·  演奏紀錄", "NOSTALGIA  ·  演奏记录", "NOSTALGIA  ·  PERFORMANCE RECORD"), 20f, Gold, FontStyles.SmallCaps);
        SetRect(recordKickerText.rectTransform, new Vector2(0.5f, 1f), new Vector2(610f, 34f), new Vector2(0f, -57f));

        songTitleText = AddText("SongTitle", page, "SONG TITLE", 39f, Ink, FontStyles.Bold);
        SetRect(songTitleText.rectTransform, new Vector2(0.5f, 1f), new Vector2(610f, 72f), new Vector2(0f, -112f));
        songTitleText.enableAutoSizing = true;
        songTitleText.fontSizeMin = 24f;
        songTitleText.fontSizeMax = 39f;
        songTitleText.overflowMode = TextOverflowModes.Ellipsis;

        // 題署坐在金線的缺口裡。
        //
        // 原本是「— 作者 —」加一行底下的金線：破折號在那裡做的是**分隔**和
        // **置中**兩件事，而這一頁已經有專門做這兩件事的東西了。拿字元來畫線，
        // 是把排版的工作丟給文字去做 —— 而且那兩槓的長度、粗細、和線的距離，
        // 沒有一項是版面能控制的，它們是字型決定的。
        //
        // 改成線自己讓開：一條橫過整欄的金線，在名字的位置斷開。斷口由名字的
        // 實際寬度決定（見 FitAuthorRule），所以長名字和短名字都置中、兩邊都
        // 等長，而那正是破折號假裝在做的事。
        //
        // 順便拿掉斜體：Zen Antique 沒有斜體字面，`FontStyles.Italic` 是 TMP 把
        // 字形**剪切**出來的，和假粗體同一類。題署要的是「這是誰」的語氣，字距
        // 拉開就做得到，不必把字壓歪。
        authorRule = AddBrokenRule(page, new Vector2(0f, AuthorY), 575f,
            out authorRuleLeft, out authorRuleRight);
        authorText = AddText("Author", page, "ARTIST", 21f, MutedInk, FontStyles.Normal);
        authorText.characterSpacing = 4f;
        SetRect(authorText.rectTransform, new Vector2(0.5f, 1f), new Vector2(455f, 34f),
            new Vector2(0f, AuthorY));
        // 長名字要縮，不要跑到線上。斷口最寬只到 575-100，所以字框給 455：
        // 兩個數字緁起來才能保證「字永遠在缺口裡面」。
        authorText.enableAutoSizing = true;
        authorText.fontSizeMin = 15f;
        authorText.fontSizeMax = 21f;
        FitAuthorRule();

        // 相框的影子：柔的，而且比框**大**一圈。原本那塊比框小 2px、往右下挪
        // 9px，所以紙上看到的不是影子，是沿著兩條邊露出來的兩道鋒利黑線。
        Image frameShadow = AddImage("CoverShadow", page, new Color(0.055f, 0.035f, 0.022f, 0.46f));
        SettingsUiKit.ApplySoftEdge(frameShadow, SettingsUiKit.SoftBlobSprite(), CoverShadowSoftness);
        SetRect(frameShadow.rectTransform, new Vector2(0.5f, 0.5f),
            new Vector2(CoverFrameLongEdge + CoverShadowSpread,
                CoverFrameLongEdge + CoverShadowSpread), new Vector2(7f, -56f));
        Image frame = AddImage("CoverFrame", page, new Color(0.09f, 0.065f, 0.045f, 1f));
        SetRect(frame.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(465f, 465f), new Vector2(0f, -47f));
        coverFrameRect = frame.rectTransform;
        coverShadowRect = frameShadow.rectTransform;
        frame.gameObject.AddComponent<RectMask2D>();
        AddBorder(frame.transform, Gold, 3f, 8f);

        coverImage = AddImage("CoverSprite", frame.transform, Color.white);
        Stretch(coverImage.rectTransform, 13f);
        coverImage.preserveAspect = true;
        coverImage.raycastTarget = false;
        coverRawImage = RectObject("CoverTexture", frame.transform).AddComponent<RawImage>();
        Stretch(coverRawImage.rectTransform, 13f);
        coverRawImage.color = Color.white;
        coverRawImage.raycastTarget = false;
        coverRawImage.gameObject.SetActive(false);

        // 難度和等級之間不放分隔符號。
        //
        // 「REAL · Lv. 15」裡那個點在做的是分隔，而分隔是**版面**的工作，不是
        // 字元的。點和前後的距離、它的大小、它在哪一條基線上，全由字型決定，
        // 版面一個都碰不到；而且它和旁邊的字同一個顏色、同一個字級，所以它不是
        // 在分開兩樣東西，只是在那兩樣東西中間多放了一個東西。
        //
        // 分開它們的是**字級和留白**：名字小而字距寬（標籤的語氣），等級大一號
        // （它是量值）。兩種角色不同的字放在一起，中間留夠空，眼睛自己會分段。
        //
        // 中間那一版把等級放進一塊難度色的實心牌子裡。那確實分得開，但整頁只有
        // 紙、墨、金三種顏色，一塊飽和色塊落在底部就成了全頁最吵的東西，而它說
        // 的只是一個等級。**分得開和該多大聲是兩件事**，前一版把後面那件事也一
        // 起答了。
        //
        // 「Lv.」拿掉了：旁邊就寫著難度名，這個位置的數字不會是別的東西。
        difficultyRow = RectObject("Difficulty", page).GetComponent<RectTransform>();
        SetRect(difficultyRow, new Vector2(0.5f, 0f), new Vector2(580f, 46f), new Vector2(0f, 50f));

        // 這一行用銅版書寫體，像是演奏者在扉頁上自己註記的一句話。
        //
        // 字級比正文大一階半（25 / 36 而不是 21 / 30）：書寫體的字母本體比正體
        // 矮很多（x 高度小、上下伸得長），同一個點數排出來會小一號；而且它的細
        // 筆真的很細，字級不夠的話那幾筆在紙上只有一個畫素，會斷掉。
        //
        // 字距歸零：這套字的字母帶著入筆和收筆，字距一拉開，筆畫就連不起來了。
        // 也不用粗體：它沒有粗的字重，`FontStyles.Bold` 只會把筆畫抹粗一圈，
        // 而書寫體最不該被抹的就是那些細筆。
        difficultyText = AddText("DifficultyName", difficultyRow, "Normal", 25f, Gold,
            FontStyles.Normal);
        difficultyText.alignment = TextAlignmentOptions.MidlineRight;
        difficultyText.characterSpacing = 0f;

        difficultyLevelText = AddText("Level", difficultyRow, "0", 36f, Gold, FontStyles.Normal);
        difficultyLevelText.alignment = TextAlignmentOptions.MidlineLeft;

        TMP_FontAsset script = ClassicalBookUITheme.GetScriptFont();
        if (script != null)
        {
            difficultyText.font = script;
            difficultyLevelText.font = script;
        }
        LayoutDifficulty();
        AddRule(page, new Vector2(0f, 79f), 575f);
    }

    private void BuildRightPage(RectTransform page)
    {
        // 「SCORE」坐在金線上、對齊數字的左邊緣（見 LayoutScoreBlock）。
        //
        // 以前它獨自浮在右頁的左上角，和它在講的那個數字之間隔著一大片空白 ——
        // 一個標籤離它標的東西那麼遠，就只是另一個飄著的元素。坐到線上之後，
        // 標籤、數字、線是同一個東西的三個部分。
        scoreKickerText = AddText("ScoreKicker", page,
            "SCORE", 17f, Gold, FontStyles.Bold);
        scoreKickerText.alignment = TextAlignmentOptions.MidlineLeft;
        scoreKickerText.characterSpacing = 6f;

        // 底板是透明的：留著這個 rect 只是因為分數的字掛在它裡面。一塊奶油色的
        // 方牌壓在做舊的紙上，就是這個畫面最像「貼上去的 UI」的東西 —— 數字直接
        // 印在紙上就好。
        scorePlate = AddImage("ScorePlate", page, Color.clear);
        SetRect(scorePlate.rectTransform, new Vector2(0.5f, 1f), new Vector2(595f, 82f), new Vector2(0f, -113f));
        // Score digits use the source Font directly instead of TMP's runtime-created
        // dynamic atlas. Some standalone graphics backends produced an empty TMP mesh
        // for this one large line even though the smaller result labels rendered.
        scoreFrontCanvas = null;
        scoreText = null;

        // 一位數一格。
        //
        // 上一版是一行字，帶著三個各自會出事的設定：`FontStyle.Bold`（Zen Antique
        // 沒有粗體字重，Unity 只能把字往外抹，粗細因此不均）、`resizeTextForBestFit`
        // （999,999 和 1,000,000 會印成不同大小）、再加 5 的字距（這個字型的數字
        // 是比例寬度，1 窄 0 寬，加字距等於把不平均的縫拉得更開）。
        //
        // 固定寬度的格子把三個一起解掉：每一位站在自己的格子正中央，所以間距絕
        // 對均勻、位數變了也不會抖，而且將來要做跳字動畫是免費的。
        scoreDigits = RectObject("ScoreDigits", scorePlate.transform)
            .AddComponent<ScoreDigitRow>();
        Stretch(scoreDigits.rectTransform, 0f);
        scoreDigits.Configure(ClassicalBookUITheme.GetScoreSourceFont(), ScoreDigitSize,
            ScoreInk, ScoreEmboss, ScoreDigitCell, PaleGold);
        scoreDigits.SetValue("1000000");

        // 金線收在數字自己的寬度上，而且用的是這一頁本來就在用的那一種（兩端各
        // 一顆菱形）。單純在數字底下畫一條深色的線讀起來是「文字加了底線」；同一
        // 個母題重複出現，整頁才像同一本書裡的東西。
        scoreRule = AddRule(page, new Vector2(0f, ScoreRuleY), scoreDigits.Width);
        LayoutScoreBlock(false);

        rankMedallion = RectObject("RankMedallion", page).GetComponent<RectTransform>();
        RectTransform medal = rankMedallion;
        SetRect(medal, new Vector2(0f, 1f), new Vector2(250f, 290f), new Vector2(165f, -310f));
        // 蓋章那一下的光。章落下來只有縮放的話，看到的是一張圖變小；底下透一
        // 下光，那一下才有重量。光停了還留一點餘光，而餘光的顏色和濃度跟著評等
        // 走（見 SetRankBadge）—— 每一局都一樣亮的光，等於沒有光。
        //
        // 高度刻意比徽章短：光要讀起來是從章**背後**漫出來的，漫過頭就會爬到上
        // 面那條金線和分數上，變成紙上多了一塊不明的亮斑。
        rankGlow = AddImage("RankGlow", medal, new Color(1f, 0.86f, 0.52f, 0f));
        SettingsUiKit.ApplySoftEdge(rankGlow, SettingsUiKit.SoftBlobSprite(), RankGlowSoftness);
        SetRect(rankGlow.rectTransform, new Vector2(0.5f, 0.5f),
            new Vector2(150f + RankGlowSoftness * 2f, 200f + RankGlowSoftness * 2f), Vector2.zero);
        rankBadgeImage = RectObject("RankBadge", medal).AddComponent<RawImage>();
        Stretch(rankBadgeImage.rectTransform);
        rankBadgeImage.color = Color.white;
        rankBadgeImage.raycastTarget = false;
        AspectRatioFitter badgeFitter = rankBadgeImage.gameObject.AddComponent<AspectRatioFitter>();
        badgeFitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
        badgeFitter.aspectRatio = 286f / 445f;
        rankText = AddText("RankFallback", medal, "S", 72f, Gold, FontStyles.Bold);
        Stretch(rankText.rectTransform, 45f);
        rankText.gameObject.SetActive(false);

        achievementText = AddText("Achievement", page, "ACHIEVEMENT  0.00%", 23f, Ink, FontStyles.Bold);
        SetRect(achievementText.rectTransform, new Vector2(1f, 1f), new Vector2(365f, 42f), new Vector2(-224f, -216f));

        RectTransform stats = RectObject("JudgmentTable", page).GetComponent<RectTransform>();
        SetRect(stats, new Vector2(1f, 1f), new Vector2(365f, 298f), new Vector2(-224f, -361f));
        statsRoot = stats;
        statLabelTexts.Clear();
        // 判定的名字不翻譯。JUST、GREAT、PRECISE 是這個遊戲裡判定的**名稱**，
        // 和畫面上跳出來的那幾個字是同一個東西 —— 翻成「精準」「優良」以後，
        // 結算表和遊玩中看到的就對不起來了。
        AddStatRow(stats, "JUST", ref justText, 0, new Color(0.57f, 0.39f, 0.08f, 1f));
        AddStatRow(stats, "GREAT", ref greatText, 1, new Color(0.16f, 0.34f, 0.39f, 1f));
        AddStatRow(stats, "GOOD", ref goodText, 2, MutedInk);
        AddStatRow(stats, "MISS", ref missText, 3, new Color(0.50f, 0.13f, 0.13f, 1f));
        AddStatRow(stats, "FAST / LATE", ref fastText, 4, MutedInk);
        lateText = fastText;
        // 演奏會模式才有的幾列。MULTI-KEY：幾顆音符是被同一幀 3 個以上的鍵按下的
        // （本家的 over3key，扣「旋律」分）。
        AddStatRow(stats, "PRECISE", ref preciseText, 5, new Color(0.40f, 0.22f, 0.55f, 1f));
        preciseLabelText = statLabelTexts[statLabelTexts.Count - 1];
        AddStatRow(stats, "MULTI-KEY", ref centreText, 6, new Color(0.36f, 0.24f, 0.46f, 1f));
        centreLabelText = statLabelTexts[statLabelTexts.Count - 1];
        AddStatRow(stats, "MISTOUCH", ref mistouchText, 7, new Color(0.52f, 0.16f, 0.14f, 1f));
        mistouchLabelText = statLabelTexts[statLabelTexts.Count - 1];
        // 這兩列寫的是「數量 / 總數 (百分比)」，比其他列長得多。AddText 一律
        // NoWrap + Truncate，固定字級塞不下就從**尾巴**切 —— 切掉的正好是百分比，
        // 也就是這一列唯一有意義的部分。讓字級自己縮。
        // 這三列的數字都是「幾分之幾 (百分比)」，比其他列長得多，所以都要能縮。
        //
        // PRECISE 以前只印一個數字，不需要縮 —— 加上分母之後它跟另外兩列一樣長
        // 了，而漏掉的那一列不會變小，它會**溢出去壓在自己的標籤上**。
        //
        // 這種漏掉很難在改的當下發現：改的是「印什麼」，壞的是「怎麼排」，而兩
        // 件事寫在不同的地方。
        FitValue(preciseText);
        FitValue(centreText);
        FitValue(mistouchText);

        bottomRule = AddRule(page, new Vector2(0f, -504f), 575f);
        maxComboText = AddText("MaxCombo", page, "MAX COMBO   0", 29f, Ink, FontStyles.Bold);
        SetRect(maxComboText.rectTransform, new Vector2(0.5f, 0f), new Vector2(570f, 48f), new Vector2(0f, 205f));
        recordText = AddText("RecordMessage", page, "PERFORMANCE COMPLETE", 18f, Gold, FontStyles.Italic);
        SetRect(recordText.rectTransform, new Vector2(0.5f, 0f), new Vector2(570f, 34f), new Vector2(0f, 165f));

        BuildAssessment(page);

        closeButton = CreateButton("Close", page,
            Localize.T("返回選曲", "返回选曲", "Back to Song Select"), new Vector2(0f, 76f));
        closeButton.onClick.AddListener(OnClosePressed);

        // 送審。平常不在，只有這一局剛好是某一級檢定的指定曲時才出現（見
        // OfferSubmission），所以它不是「多一顆按鈕」，是「這一局剛好可以拿去用」。
        submitButton = CreateButton("Submit", page, Localize.S("送審"), new Vector2(152f, 76f));
        submitLabel = submitButton.GetComponentInChildren<TextMeshProUGUI>();
        submitButton.onClick.AddListener(OnSubmitPressed);
        submitButton.gameObject.SetActive(false);
    }

    private Button submitButton;
    private TextMeshProUGUI submitLabel;
    private int submitGrade;
    private string submitChart = string.Empty;
    private float[] submitMarks;
    private int submitScore;
    private bool submitExpression;

    /// <summary>
    /// 這一局能不能填進某一級檢定的某一格。
    /// </summary>
    /// <remarks>
    /// **為什麼是按鈕不是自動收。** 送審永遠覆蓋那一格（玩家按下去就是要<b>這一
    /// 局</b>，不是要系統幫他比大小），所以自動收會靜靜地拿一局壞的換掉一局好的。
    /// 分數就在同一頁上，看完再決定。
    ///
    /// **為什麼不檢查先修階。** 先修不夠時這一格照樣填得進去，只是不會授級 —— 那一
    /// 局是真的彈過的，沒有理由不記；<see cref="SyllabusProgress"/> 判定時才擋。
    ///
    /// **為什麼表情資料要兩個都有。** RecitalAssessment 的力度和踏板各佔情感表情的
    /// 一半，而且<b>各自</b>在沒有資料時退回滿分。七八級要擋的就是這個，所以只有兩
    /// 者都評得到才算數。
    /// </remarks>
    private void OfferSubmission(SongSelectionManager.SongOption song, int score,
        Judgment.RecitalAssessment.Report report, bool expressionMeasured)
    {
        if (submitButton == null) return;
        submitButton.gameObject.SetActive(false);
        PlaceFootButtons(false);

        if (lastResultWasAuto || !report.measured) return;
        bool recitalRun = SettingsManager.Instance == null || SettingsManager.Instance.RecitalMode;
        if (!recitalRun) return;

        SongSelectionManager.SongOption played =
            song != null && song.selectedVariant != null ? song.selectedVariant : song;
        if (played == null || string.IsNullOrWhiteSpace(played.chartFileName)) return;

        SyllabusPaper paper = null;
        int slot = -1;
        for (int i = 1; i <= SyllabusLadder.Grades.Length && paper == null; i++)
        {
            SyllabusPaper candidate = SyllabusProgress.PaperFor(i);
            if (candidate?.charts == null) continue;
            for (int c = 0; c < candidate.charts.Count; c++)
            {
                if (!string.Equals(candidate.charts[c], played.chartFileName,
                        System.StringComparison.OrdinalIgnoreCase)) continue;
                paper = candidate;
                slot = c;
                break;
            }
        }
        // 只收「持有級 +1」以內的：更高的級數還沒輪到，收了那一格會放著等一個玩家
        // 還不知道自己在等的東西。
        if (paper == null || paper.grade > SyllabusProgress.Grade + 1) return;

        submitGrade = paper.grade;
        submitChart = played.chartFileName;
        submitScore = score;
        submitExpression = expressionMeasured;
        submitMarks = new[] { report.completeness, report.melody, report.mistakes, report.expression };

        string role = Localize.S(slot == 0 ? "技巧曲" : "歌唱曲");
        // 已經有更好的一局在那一格時先說出來，玩家才不會以為按了沒反應。
        SyllabusSubmission held = paper.submissions != null && slot < paper.submissions.Count
            ? paper.submissions[slot] : null;
        float mine = (report.completeness + report.melody + report.mistakes + report.expression) * 0.25f;
        bool improves = held == null || mine > held.Average;
        if (submitLabel != null)
            submitLabel.text = improves
                ? Localize.SF("送審　{0}級・{1}", SyllabusProgress.Numeral(paper.grade), role)
                : Localize.SF("已有 {0:0.#}%　本局 {1:0.#}%", held.Average, mine);
        submitButton.interactable = true;
        submitButton.gameObject.SetActive(true);
        PlaceFootButtons(true);
    }

    /// <summary>
    /// 排版面最下面那一兩顆按鈕。
    /// </summary>
    /// <remarks>
    /// 兩個模式的高度不一樣（演奏會的判定表有八列，返回鍵得再低一點），而**排
    /// 版和送審是兩個地方各自決定的**：<see cref="ApplyRecitalLayout"/> 排完之後
    /// <see cref="OfferSubmission"/> 才跑，而它也要動這顆按鈕 —— 它以前寫死 76，
    /// 於是把演奏會版剛排好的 66 蓋回去，返回鍵就貼上判定表最後一列的橫線。
    ///
    /// 兩個呼叫端都走這裡，高度只有一個地方決定。
    /// </remarks>
    private void PlaceFootButtons(bool submitShown)
    {
        float y = recitalLayout ? RecitalCloseButtonY : CloseButtonY;
        if (closeButton != null)
            SetRect(closeButton.GetComponent<RectTransform>(), new Vector2(0.5f, 0f),
                new Vector2(290f, 62f), new Vector2(submitShown ? -152f : 0f, y));
        if (submitShown && submitButton != null)
            SetRect(submitButton.GetComponent<RectTransform>(), new Vector2(0.5f, 0f),
                new Vector2(290f, 62f), new Vector2(152f, y));
    }

    /// <summary>
    /// 這一局如果是技階考場的曲目，自動收進那一格。
    /// </summary>
    /// <remarks>
    /// **為什麼這裡自動收、檢定卻要按鈕。** 檢定的送審永遠覆蓋那一格，自動收會
    /// 靜靜地拿一局壞的換掉一局好的；技階取最好的一次，自動收不可能弄壞已有的
    /// 成績，多一顆按鈕只是多一步。
    ///
    /// 条件和送審一致：自動演奏不算、評不到的不算、練習模式不算。考試要在演奏會
    /// 模式下打 —— 練習可以改速度，那和別人考的不是同一張譜。
    /// </remarks>
    private void RecordStageAttempt(SongSelectionManager.SongOption song, int score,
        Judgment.RecitalAssessment.Report report, bool expressionMeasured)
    {
        if (!SyllabusLadder.ExamHallOpen) return;
        if (lastResultWasAuto || !report.measured) return;
        bool recitalRun = SettingsManager.Instance == null || SettingsManager.Instance.RecitalMode;
        if (!recitalRun) return;

        SongSelectionManager.SongOption played =
            song != null && song.selectedVariant != null ? song.selectedVariant : song;
        if (played == null || string.IsNullOrWhiteSpace(played.chartFileName)) return;

        // 只收「持有階 +1」那一門：更高階的課還沒輪到，而低階的已經凍結了。
        int next = SyllabusProgress.Stage + 1;
        SyllabusProgress.RecordAttempt(next, played.chartFileName,
            new[] { report.completeness, report.melody, report.mistakes, report.expression },
            score, expressionMeasured);
    }

    private void OnSubmitPressed()
    {
        if (string.IsNullOrEmpty(submitChart)) return;
        bool awardedBefore = SyllabusProgress.PaperFor(submitGrade)?.awarded ?? false;
        bool improved = SyllabusProgress.Submit(
            submitGrade, submitChart, submitMarks, submitScore, submitExpression);
        SyllabusPaper paper = SyllabusProgress.PaperFor(submitGrade);
        bool awarded = paper != null && paper.awarded && !awardedBefore;
        float achieved = SyllabusProgress.AchievementOf(paper);
        if (submitLabel != null)
            submitLabel.text = awarded
                ? Localize.SF("已授　{0}級　{1}",
                    SyllabusProgress.Numeral(submitGrade), paper.seal)
                : improved
                    ? Localize.SF("已送審　達成 {0:0.#}%", achieved)
                    // 送審只會往上換，所以「沒換」不是失敗，是那一格本來就比較好。
                    : Localize.SF("保留原成績　達成 {0:0.#}%", achieved);
        submitButton.interactable = false;
        UiSfx.Select();
    }

    /// <summary>
    /// Fills the centre-lane row, or hides it outside recital mode.
    /// </summary>
    /// <remarks>
    /// Hidden rather than zeroed: in normal play every lane of a note counts the
    /// same, so a "centre 0 / 0" line would be reporting on a rule that was not
    /// in force.
    /// </remarks>
    /// <summary>Fills the examiner's panel, or puts the page back to normal.</summary>
    private void SetAssessment(Judgment.RecitalAssessment.Report report)
    {
        ApplyRecitalLayout(report.measured);
        if (!report.measured)
        {
            // 沒評到的時候把上一局的成績清掉。面板是收起來的，所以看不見 ——
            // 但看不見的舊資料遲早會在某一個排法下被看見。
            for (int i = 0; i < criterionMarks.Length; i++) criterionMarks[i] = 0f;
            return;
        }

        float[] marks = { report.completeness, report.melody, report.mistakes, report.expression };
        for (int i = 0; i < marks.Length; i++)
        {
            criterionMarks[i] = Mathf.Clamp(marks[i], 0f, 100f);
            // 沒到門檻的那幾項自己說出來：金色是達標，暗紅是還沒。
            criterionInks[i] = criterionMarks[i] >= Judgment.RecitalAssessment.PassMark
                ? Gold
                : Shortfall;
        }
        SetCriterionFill(1f);

        if (averageText != null)
        {
            averageText.text = Localize.T($"平均  {report.average:0.0}", $"平均  {report.average:0.0}",
                $"AVERAGE  {report.average:0.0}");
            ClassicalBookUITheme.ApplyLocalizedFont(averageText);
        }

        if (gradeText == null) return;
        string grade = report.Grade;
        bool passed = !string.IsNullOrEmpty(grade);
        gradeText.text = passed ? grade : Localize.T("未通過", "未通过", "NOT PASSED");

        // 等第和這一頁其他文字同一支字，差別只在顏色。展示體試過了：它把等第
        // 從「這一頁的一部分」變成「貼在這一頁上的東西」，而且沒有中文字符，
        // 未通過那一行還得走另一條路 —— 為了四個字養兩套規則不划算。
        ClassicalBookUITheme.ApplyLocalizedFont(gradeText);
        // 等第由**顏色**表示。四個都比紙暗，所以在米色上都讀得到。
        gradeText.color =
            report.average >= Judgment.RecitalAssessment.DistinctionMark ? DistinctionInk
            : report.average >= Judgment.RecitalAssessment.MeritMark ? MeritInk
            : passed ? PassInk
            : FailedInk;
    }

    private void SetRecitalRow((int notes, int over3Key, int mistouch, int precise) recital,
        (int earned, int total) precise)
    {
        int total = recital.notes;
        bool show = total > 0;
        foreach (TextMeshProUGUI text in new[]
                 { centreText, centreLabelText, mistouchText, mistouchLabelText,
                   preciseText, preciseLabelText })
            if (text != null) text.gameObject.SetActive(show);
        if (!show) return;

        // PRECISE 也要有分母。旁邊兩列都是「幾分之幾」，只有它是一個孤零零的
        // 數字 —— 而那個數字在 40 顆和 1400 顆的譜上意思完全不同。
        //
        // 分母不是音符總數，是**有機會拿到的那些**：連音和滑音不在裡面，因為它
        // 們本來就不評這件事。拿全部音符當分母會讓一場完美的演奏印出七成。
        if (preciseText != null)
        {
            if (precise.total > 0)
            {
                float share = precise.earned / (float)precise.total;
                preciseText.text =
                    $"{precise.earned:N0}  /  {precise.total:N0}   ({share * 100f:0.0}%)";
            }
            else
            {
                preciseText.text = $"{recital.precise:N0}";
            }
        }
        if (centreText != null)
        {
            float share = recital.over3Key / (float)total;
            centreText.text = $"{recital.over3Key:N0}  /  {total:N0}   ({share * 100f:0.0}%)";
        }
        // 誤觸要對著音符數看才有意義：同樣三次誤觸，在 90 顆的譜上和 1400 顆的
        // 譜上不是同一件事。零也要寫出來 —— 那一局的零是成績，不是沒有資料。
        if (mistouchText != null)
        {
            float rate = recital.mistouch / (float)total;
            mistouchText.text = $"{recital.mistouch:N0}  /  {total:N0}   ({rate * 100f:0.0}%)";
        }
    }

    /// <summary>
    /// The examiner's report: four criteria out of a hundred, then the verdict.
    /// </summary>
    /// <remarks>
    /// **Why it takes the top of the page.** In recital mode this *is* the
    /// result. The seven-digit score is the game's own measure and it stays, but
    /// it goes to the bottom corner where a receipt belongs; what a player came
    /// to find out is which of the four things they need to work on.
    ///
    /// **Why each criterion gets a bar.** Four numbers between 0 and 100 in a
    /// column are read as a list to be added up. A bar is read as a level, and
    /// a row of levels is compared at a glance -- which is the only operation
    /// anybody performs on this panel.
    /// </remarks>
    private void BuildAssessment(RectTransform page)
    {
        // 這一頁是 715 x 780。SetRect 一律把 pivot 放在正中央，所以第三個參數
        // 給的是**中心**的位置，不是上緣 —— 第一版把它當上緣用，面板有一半跑到
        // 紙的外面去了。上緣要在 -42，高 340，中心就是 -212。
        assessmentRoot = RectObject("Assessment", page).GetComponent<RectTransform>();
        SetRect(assessmentRoot, new Vector2(0.5f, 1f), new Vector2(600f, 340f), new Vector2(0f, -212f));

        // 標題。沒有它的話這一區就是四條沒頭沒尾的橫槓 —— 讀者得自己猜這四個
        // 數字是誰打的分數。有了抬頭，下面四列才是「評語」而不是四個統計。
        TextMeshProUGUI heading = AddText("AssessmentTitle", assessmentRoot,
            Localize.T("評審講評", "评审讲评", "EXAMINER'S REPORT"), 22f, Gold, FontStyles.Bold);
        heading.alignment = TextAlignmentOptions.Center;
        SetRect(heading.rectTransform, new Vector2(0.5f, 1f), new Vector2(560f, 36f),
            new Vector2(0f, -20f));
        // 兩端淡出，不是切齊的一段色塊。
        //
        // 這一頁其他的線都有收尾：頁面的版框是磨過的、分隔線兩端各一顆菱形。
        // 只有面板裡這兩條是直接切斷的長方形 —— uGUI 不做抗鋸齒，一條 5 單位
        // 厚、兩端是直角的金色色塊，在做舊的紙上就是一塊貼上去的東西。
        //
        // 順便收薄一階：抬頭底下那條本來比分隔線（2）厚兩倍半，重得像螢光筆。
        Image headingRule = AddImage("AssessmentTitleRule", assessmentRoot,
            new Color(Gold.r, Gold.g, Gold.b, 0.72f));
        headingRule.sprite = SettingsUiKit.RuleSprite(true);
        SetRect(headingRule.rectTransform, new Vector2(0.5f, 1f), new Vector2(330f, 3f),
            new Vector2(0f, -45f));
        // 每個框的高度都給到字級的 1.6 倍以上，見 AddText 裡關於 Truncate 的說明。

        string[] names =
        {
            Localize.T("完整度", "完整度", "COMPLETENESS"),
            Localize.T("旋律（不拍鍵）", "旋律（不拍键）", "MELODY"),
            Localize.T("失誤錯音", "失误错音", "CLEANNESS"),
            Localize.T("情感與表情", "情感与表情", "EXPRESSION"),
        };

        // 左邊是圖、右邊是數字。
        //
        // 四條各自的尺已經走到盡頭了：不管把槽、磨損、座影做得多細，它們還是
        // 四個要分別量一遍的儀表，而這塊面板只被問過一個問題 ——「我該練哪一
        // 項」。四個點連成一個形狀，凹在哪一邊是一眼的事（見
        // <see cref="AssessmentRadarGraphic"/>）；數字則交給右邊那份清單，圖
        // 負責形狀、清單負責值，誰也不去做對方的事。
        assessmentRadar = RectObject("AssessmentRadar", assessmentRoot)
            .AddComponent<AssessmentRadarGraphic>();
        assessmentRadar.raycastTarget = false;
        assessmentRadar.Engrave(new Color(0.24f, 0.17f, 0.09f, 1f), 5);
        assessmentRadar.Gild(Gold);
        assessmentRadar.MarkPass(Judgment.RecitalAssessment.PassMark * 0.01f);
        SetRect(assessmentRadar.rectTransform, new Vector2(0.5f, 1f),
            new Vector2(RadarSize, RadarSize), RadarCentre);

        for (int i = 0; i < names.Length; i++)
        {
            float y = CriterionRowTop - i * CriterionRowPitch;

            // 清單前面的菱形和雷達上的頂點是同一顆 —— 那是「這一列就是那個角」
            // 的唯一線索，而且它順便把達標與否說了第二次。
            Image marker = AddImage("CriterionMark" + i, assessmentRoot, Gold);
            marker.sprite = SettingsUiKit.DiamondSprite();
            SetRect(marker.rectTransform, new Vector2(0f, 1f), new Vector2(13f, 13f),
                new Vector2(CriterionMarkerX, y));
            criterionMarkers[i] = marker;

            TextMeshProUGUI label = AddText("Criterion" + i, assessmentRoot, names[i], 19f, Ink,
                FontStyles.Bold);
            label.alignment = TextAlignmentOptions.MidlineLeft;
            SetRect(label.rectTransform, new Vector2(0f, 1f), new Vector2(200f, 31f),
                new Vector2(CriterionNameX, y));
            statLabelTexts.Add(label);

            TextMeshProUGUI value = AddText("CriterionValue" + i, assessmentRoot, "0", 24f, Ink,
                FontStyles.Bold);
            value.alignment = TextAlignmentOptions.MidlineRight;
            SetRect(value.rectTransform, new Vector2(0f, 1f), new Vector2(96f, 38f),
                new Vector2(CriterionMarkX, y));
            criterionValues[i] = value;

            // 列與列之間一道細線，最後一列不要 —— 它會和底下的結論線疊成兩條。
            if (i >= names.Length - 1) continue;
            Image divider = AddImage("CriterionRule" + i, assessmentRoot,
                new Color(0.24f, 0.17f, 0.09f, 0.22f));
            divider.sprite = SettingsUiKit.RuleSprite(true);
            SetRect(divider.rectTransform, new Vector2(0f, 1f), new Vector2(268f, 2f),
                new Vector2(430f, y - CriterionRowPitch * 0.5f));
        }

        // 平均和等第排成一列，不是上下兩行：這一行是**結論**，橫著讀是
        // 「平均 82.4，所以 MERIT」。分成兩行的話，兩個數字看起來像又兩項成績。
        Image verdictRule = AddImage("VerdictRule", assessmentRoot,
            new Color(Gold.r, Gold.g, Gold.b, 0.60f));
        verdictRule.sprite = SettingsUiKit.RuleSprite(true);
        SetRect(verdictRule.rectTransform, new Vector2(0.5f, 1f), new Vector2(520f, 3f),
            new Vector2(0f, -264f));

        averageText = AddText("Average", assessmentRoot, "AVERAGE  0.0", 19f, MutedInk,
            FontStyles.Bold);
        averageText.alignment = TextAlignmentOptions.MidlineLeft;
        SetRect(averageText.rectTransform, new Vector2(0f, 1f), new Vector2(220f, 31f),
            new Vector2(150f, -292f));

        gradeText = AddText("Grade", assessmentRoot, "PASS", 28f, Ink, FontStyles.Bold);
        gradeText.alignment = TextAlignmentOptions.Center;
        SetRect(gradeText.rectTransform, new Vector2(1f, 1f), new Vector2(300f, 64f),
            new Vector2(-170f, -292f));

        assessmentRoot.gameObject.SetActive(false);
    }

    /// <summary>
    /// Moves the page between its two layouts.
    /// </summary>
    /// <remarks>
    /// The same objects, re-anchored, rather than a second page built in
    /// parallel: everything on it -- the score plate, the tallies, the rank --
    /// means the same thing in both modes and is filled in by the same code.
    /// Only where they sit changes, because in recital mode something else has
    /// the top of the page.
    /// </remarks>
    private void ApplyRecitalLayout(bool recital)
    {
        recitalLayout = recital;
        if (assessmentRoot != null) assessmentRoot.gameObject.SetActive(recital);

        // 一頁 715 x 780。演奏會模式由上往下：
        //   評審面板  y  42..352（滿版）
        //   判定表    y 360..658（靠右，x 342..707）
        //   左欄      x  25..315：MAX COMBO、分數小標、分數牌、紀錄訊息
        //   關閉鍵    y 673..735（沒動）
        //
        // MAX COMBO 和最下面那行紀錄訊息是錨在頁面**底部**的。判定表往下移之後
        // 正好壓在它們身上 —— 那才是整頁爆掉的原因，不是表格自己的位置。它們
        // 兩個一起搬到左欄，那塊本來是勳章的位置，而勳章在這個模式裡是收起來的。
        // 判定表有八列，內容從面板頂端算下去 27..346 —— 比它自己的 298 高。
        // 排這一頁的時候要照**內容**的範圍算，照 rect 算就會壓到關閉鍵。
        if (statsRoot != null)
            SetRect(statsRoot, new Vector2(1f, 1f), new Vector2(365f, 298f),
                recital ? new Vector2(-224f, -474f) : new Vector2(-224f, -361f));
        if (scorePlate != null)
            SetRect(scorePlate.rectTransform,
                recital ? new Vector2(0f, 1f) : new Vector2(0.5f, 1f),
                recital ? new Vector2(260f, 72f) : new Vector2(595f, 82f),
                recital ? new Vector2(RecitalColumnX, RecitalDigitsY)
                    : new Vector2(0f, -113f));
        // 數字、金線、標籤三個一起排。分開排的話，改其中一個的位置就要記得另外
        // 兩個也要跟著改 —— 那種「記得」遲早會忘。
        LayoutScoreBlock(recital);
        if (maxComboText != null)
        {
            SetRect(maxComboText.rectTransform,
                recital ? new Vector2(0f, 1f) : new Vector2(0.5f, 0f),
                recital ? new Vector2(260f, 36f) : new Vector2(570f, 48f),
                recital ? new Vector2(RecitalColumnX, RecitalComboY) : new Vector2(0f, 205f));
            maxComboText.fontSize = recital ? 22f : 29f;
        }
        if (recordText != null)
        {
            SetRect(recordText.rectTransform,
                recital ? new Vector2(0f, 1f) : new Vector2(0.5f, 0f),
                recital ? new Vector2(260f, 34f) : new Vector2(570f, 34f),
                recital ? new Vector2(RecitalColumnX, RecitalRecordY) : new Vector2(0f, 165f));
            recordText.fontSize = recital ? 15f : 18f;
        }
        // 上面那條金線改當評審面板的收尾；下面那條在這個排法裡沒有位置站，收起來。
        // 演奏會版的評審面板自己已經有抬頭線和結論線，再來一條橫貫全頁的金線
        // 就只是把版面切碎。
        // 線的顯示與否在這裡決定，長度和位置歸 LayoutScoreBlock。
        if (bottomRule != null) bottomRule.gameObject.SetActive(!recital);
        // 八列的判定表把整頁往下推，返回鍵得再低一點才不會被追上。
        PlaceFootButtons(false);
        // 兩個版本要一眼分得出來，不能只差在東西擺哪裡。同一本書、同一種紙，
        // 但這一場是評鑑不是練習 —— 抬頭先把話講明白。
        if (recordKickerText != null)
            recordKickerText.text = recital
                ? Localize.T("NOSTALGIA  ·  演奏會評鑑", "NOSTALGIA  ·  演奏会评鉴",
                    "NOSTALGIA  ·  RECITAL ASSESSMENT")
                : Localize.T("NOSTALGIA  ·  演奏紀錄", "NOSTALGIA  ·  演奏记录",
                    "NOSTALGIA  ·  PERFORMANCE RECORD");
        // 勳章和達成率讓位：評級就是演奏會模式的等第，兩個放在一起只會打架。
        if (rankMedallion != null) rankMedallion.gameObject.SetActive(!recital);
        if (achievementText != null)
            achievementText.gameObject.SetActive(!recital);
    }

    /// <summary>Lets a value shrink to fit its box instead of losing its tail.</summary>
    private static void FitValue(TextMeshProUGUI text)
    {
        if (text == null) return;
        text.enableAutoSizing = true;
        // 下限從 13 提到 16：低於這個就不是「小一點」，是「讀不到」。寧可讓極端
        // 的長度去撞版面被發現，也不要讓它安靜地縮成看不見。
        text.fontSizeMin = 16f;
        text.fontSizeMax = 23f;
    }

    private void AddStatRow(RectTransform parent, string label, ref TextMeshProUGUI valueText, int index, Color color)
    {
        // 演奏會模式會用到八列。48 的間距塞不下，40 還是比字高（36）寬。
        float y = 104f - index * 40f;
        TextMeshProUGUI labelText = AddText(label + "Label", parent, label, 21f, color, FontStyles.Bold);
        statLabelTexts.Add(labelText);
        labelText.alignment = TextAlignmentOptions.MidlineLeft;
        // 這一整列住在一個**只有 365 寬**的框裡（JudgmentTable）。兩個欄位的
        // 寬度加上各自的邊距不能超過它，而 SetRect 的第三個參數是**中心**的位
        // 移 —— 偏移給小了，框就會從另一邊凸出去。上一版把值加寬到 215 卻只留
        // 62 的偏移，右緣直接超出 45px，那就是版面爆掉的原因。
        //
        //   標籤  10 .. 162      （寬 152，中心 86）
        //   值   169 .. 361      （寬 192，中心 365-100=265）
        //
        // 中間留 7px，右邊留 4px。
        SetRect(labelText.rectTransform, new Vector2(0f, 0.5f), new Vector2(152f, 36f), new Vector2(86f, y));
        valueText = AddText(label + "Value", parent, "0", 23f, Ink, FontStyles.Bold);
        valueText.alignment = TextAlignmentOptions.MidlineRight;
        // 自動縮放是**保險**不是版面：靠它把「1,304 / 2,278 (57.2%)」擠進 160px
        // 的話，字級會掉到下限，那一列就變成整頁最難讀的東西。先把空間給夠，
        // 縮放才回到它該有的角色 —— 只在極端情況下才作用。
        SetRect(valueText.rectTransform, new Vector2(1f, 0.5f), new Vector2(192f, 36f), new Vector2(-100f, y));
        // 一單位寬的線在這一頁上畫不出來。整個版面套著 1.195 的縮放，一條一單
        // 位的線會落在 1.195 個畫素上 —— 八列各自落在不同的次畫素位置，於是八
        // 條線的深淺全不一樣，看起來像印壞了。兩單位就穩定得多。
        Image line = AddImage(label + "Rule", parent, new Color(Gold.r, Gold.g, Gold.b, 0.17f));
        SetRect(line.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(340f, 2f), new Vector2(0f, y - 21f));
    }

    private Button CreateButton(string name, Transform parent, string label, Vector2 position)
    {
        // 一塊深色皮革方塊壓在做舊的紙上，是整頁唯一不屬於這本書的東西 —— 它
        // 不是「按鈕長得不好看」，是它根本不在同一個材質世界裡。改成印在紙上的
        // 一個框：用畫頁面版框的同一支筆，磨損、抖動都和旁邊的線同一套。
        //
        // 底圖留著而且不是全透明：Button 的 highlighted/pressed 是**乘**在
        // targetGraphic 的顏色上的，全透明就沒有任何回饋可乘。
        Image image = AddImage(name, parent, new Color(0.42f, 0.27f, 0.11f, 0.10f));
        SetRect(image.rectTransform, new Vector2(0.5f, 0f), new Vector2(290f, 62f), position);
        PageRuleGraphic rule = PageRuleGraphic.Attach(image.rectTransform, 41,
            new Color(Gold.r, Gold.g, Gold.b, 0.88f), 0.055f, 2.6f, true, 0);
        if (rule != null) rule.Wear = 0.20f;
        Button button = image.gameObject.AddComponent<Button>();
        image.raycastTarget = true;
        ColorBlock colors = button.colors;
        colors.normalColor = Color.white;
        // 底圖很淡，倍率要拉開一點才看得出來。
        colors.highlightedColor = new Color(2.1f, 1.85f, 1.35f, 1.9f);
        colors.pressedColor = new Color(1.4f, 1.15f, 0.80f, 2.6f);
        button.colors = colors;
        TextMeshProUGUI text = AddText("Label", image.transform, label, 22f, Ink, FontStyles.Bold);
        Stretch(text.rectTransform, 3f);
        return button;
    }

    /// <summary>
    /// 離開結算。回選曲也走幕 —— 進來有轉場、出去沒有的話，出去會顯得像當掉。
    /// </summary>
    private void OnClosePressed()
    {
        StageCurtain.Play(() =>
        {
            Hide();
            SetGameplayHudVisible(true);
            GameManager.Instance?.ReselectSong();
        });
    }

    /// <summary>
    /// 結算開著的時候，把遊玩畫面的 HUD 收起來。
    /// </summary>
    /// <remarks>
    /// COMBO 和分數是**遊玩中**的東西：它們存在的理由是讓玩家在打的時候知道自己
    /// 的狀況。歌結束、結算攤開之後，同一組數字在結算頁上已經有完整的位置（最大
    /// 連擊、分數各有自己的欄），HUD 那一份就只是壓在書頁上的另一層字 —— 而且它
    /// 錨在畫面角落，會跑到書頁外面去。
    ///
    /// `SetClassicalHudVisible` 本來就在那裡，只是從來沒有人從外面叫過它。
    /// </remarks>
    private static void SetGameplayHudVisible(bool visible)
    {
        try
        {
            Judgment.JudgmentManager judge = Judgment.JudgmentManager.Instance;
            if (judge != null) judge.SetClassicalHudVisible(visible);
        }
        catch { }
    }

    private void RefreshLocalization()
    {
        if (recordKickerText != null) recordKickerText.text = Localize.T(
            "NOSTALGIA  ·  演奏紀錄", "NOSTALGIA  ·  演奏记录", "NOSTALGIA  ·  PERFORMANCE RECORD");
        // 標題不翻譯，和判定名一樣的理由：這是數字的名字，不是一句話。
        if (scoreKickerText != null) scoreKickerText.text = "SCORE";

        // 判定的名字不翻譯，而且是**永遠**不翻譯。JUST、GREAT、PRECISE 是這個
        // 遊戲裡判定的名稱，和遊玩中跳出來的那幾個字是同一個東西 —— 翻成「精準」
        // 「優良」以後，結算表和畫面上看到的就對不起來了。這裡本來有一段迴圈，
        // 在 AddStatRow 已經寫好英文名之後又照語系蓋回中文，整張表就這樣被翻掉。

        if (closeButton != null)
        {
            TextMeshProUGUI label = closeButton.GetComponentInChildren<TextMeshProUGUI>(true);
            if (label != null)
            {
                label.text = Localize.T("返回選曲", "返回选曲", "Back to Song Select");
                ClassicalBookUITheme.ApplyLocalizedFont(label);
            }
        }
        // 整頁掃一次，而不是逐一列出要套哪幾個。理由有兩個：
        //   一是字型是照**當下的字串內容**決定的，這個方法上面剛把十幾個欄位
        //     重寫過，建立時套的那一次對它們已經失效；
        //   二是漏掉一個的代價是那一行整段隱形（不是換個字型而已），而「哪些欄位
        //     有中文」會隨翻譯改變 —— 這種清單一定會過期。
        foreach (TextMeshProUGUI text in panel.GetComponentsInChildren<TextMeshProUGUI>(true))
            ClassicalBookUITheme.ApplyLocalizedFont(text);
    }

    /// <summary>
    /// 落幕、攤開這一頁、開幕。
    /// </summary>
    /// <remarks>
    /// **為什麼整頁要搬到回呼裡。** 這一頁要做的事很多：關 HUD、沖掉還沒結算的判
    /// 定、讀本地紀錄、重排版面、量書的縮放。那一整串在畫面上是一連串的跳動 ——
    /// 舊畫面還在，書忽然出現，欄位一格一格填進去。原本用 0.32 秒的 alpha 淡入蓋
    /// 住它，但淡入蓋住的是「過程」，不是「沒有過程」。
    ///
    /// 搬到幕完全合上的那一刻做，這一串就發生在看不見的地方；幕拉開的時候，這一頁
    /// 已經是排好的。
    /// </remarks>
    public void ShowResults()
    {
        if (panel == null) return;
        StageCurtain.Play(PresentResults, BeginBookReveal);
    }

    private void PresentResults()
    {
        if (panel == null) return;
        GameplayEntryPresentation.EndGameplay();
        // 遊玩中的 COMBO 和分數收起來：那兩個數字在這一頁上各自有欄位，HUD 那一
        // 份只會壓在書頁上，而且它錨在畫面角落，會跑到書頁外面去。
        SetGameplayHudVisible(false);
        RefreshLocalization();
        panel.SetActive(true);
        panel.transform.SetAsLastSibling();
        Canvas.ForceUpdateCanvases();
        FitBookToScreen();

        Judgment.JudgmentManager jm = Judgment.JudgmentManager.Instance;
        if (jm != null)
        {
            try { jm.FlushPendingJudgments(); } catch { }
        }

        StatsManager statsManager = StatsManager.Instance;
        if (statsManager != null)
        {
            var stats = statsManager.GetStatsWithCombo();
            var timing = statsManager.GetTimingStats();
            lastResultWasAuto = jm != null
                ? jm.AutoPlayUsedThisRun
                : SettingsManager.Instance != null && SettingsManager.Instance.DebugModeInPlay;
            SongSelectionManager.SongOption selectedSong =
                SongSelectionManager.Instance?.GetSelectedSong();
            if (!scoreHandledForOpenResult)
            {
                // 練習模式不進演奏會的榜，但它有自己的一本：速度可以改、背景音樂
                // 關著，那和別人的分數不是同一件事 —— 可是也不該打完就蒸發。兩本分開存
                // （見 <see cref="LocalScoreRecords"/>），所以演奏會的分數不會再回填到練習室。
                //
                // 自動演奏兩本都不進：那不是人打的。
                bool practising = SettingsManager.Instance != null
                    && SettingsManager.Instance.PracticeMode;
                lastLocalPlacement = lastResultWasAuto
                    ? 0
                    // 全連＝一顆 Miss、一次 Fail 都沒有。
                    : LocalScoreRecords.RecordManualScore(selectedSong, stats.score,
                        stats.miss == 0 && stats.fail == 0, practising);
                // 練習的名次不拿來報「本地第幾」，那一欄講的是演奏會的榜。
                if (practising) lastLocalPlacement = 0;
                scoreHandledForOpenResult = true;
            }
            SetResults(stats.perfect, stats.great, stats.good, stats.miss, stats.fail,
                stats.maxCombo, stats.score, timing.fast, timing.late);
            var recital = statsManager.GetRecitalStats();
            SetRecitalRow(recital, statsManager.GetRecitalPreciseStats());
            var pedal = statsManager.GetRecitalPedalStats();
            var dynamics = statsManager.GetRecitalDynamicStats();
            var recitalChart = GameManager.Instance != null ? GameManager.Instance.CurrentChart : null;
            var recitalNotes = recitalChart != null ? recitalChart.notes : null;
            float melodyAllowance = Judgment.RecitalAssessment.MelodyAllowance(recitalNotes);
            float mistouchAllowance = Judgment.RecitalAssessment.MistouchAllowance(recitalNotes);
            Judgment.RecitalAssessment.Report report = Judgment.RecitalAssessment.Evaluate(
                stats.score, recital.notes,
                recital.over3Key, melodyAllowance, recital.mistouch, mistouchAllowance,
                pedal.correct, pedal.total,
                dynamics.correct, dynamics.total);
            SetAssessment(report);
            OfferSubmission(selectedSong, stats.score, report,
                pedal.total > 0 && dynamics.total > 0);
            RecordStageAttempt(selectedSong, stats.score, report,
                pedal.total > 0 && dynamics.total > 0);

            // 實力評分吃的是**每一局**，包含練習模式 —— 那正是排行榜刻意不收的那
            // 些。自動演奏不算：那不是演奏者打的。
            if (!lastResultWasAuto && !ratingHandledForOpenResult)
            {
                ratingHandledForOpenResult = true;
                bool recitalRun = SettingsManager.Instance == null
                    || SettingsManager.Instance.RecitalMode;
                SongSelectionManager.SongOption playedChart =
                    selectedSong != null && selectedSong.selectedVariant != null
                        ? selectedSong.selectedVariant : selectedSong;
                try { PlayerRating.Record(playedChart, stats.score, report, recitalRun); }
                catch { }
            }
            var rawTiming = statsManager.GetRawTimingOffsetStats();
            var inputTiming = jm != null
                ? jm.GetInputTimingStats()
                : (timed: 0, fallback: 0, averageMs: 0f, minMs: 0f, maxMs: 0f);
            // Keep this one compact line in release Player.log.  BuildLogger.Log is
            // intentionally stripped from release builds, which made real-device timing
            // regressions impossible to distinguish from chart/audio offsets.
            // avg alone cannot tell a shifted distribution from a centred one with a
            // heavy early tail (mistouches can only ever pull a sample earlier, never
            // later). median is robust to that tail; shape shows it directly.
            Debug.Log($"[Timing Result] score={stats.score:N0}, FAST/SLOW={timing.fast}/{timing.late}, " +
                $"samples={rawTiming.count}, avg={rawTiming.averageMs:+0.0;-0.0;0.0}ms, " +
                $"median={statsManager.GetRawTimingOffsetMedianMs():+0.0;-0.0;0.0}ms, " +
                $"shape[-150..150/25]={statsManager.GetRawTimingOffsetShape()}, " +
                $"range={rawTiming.minMs:+0.0;-0.0;0.0}..{rawTiming.maxMs:+0.0;-0.0;0.0}ms, " +
                $"input={inputTiming.timed}/{inputTiming.fallback} " +
                $"projection={inputTiming.averageMs:+0.00;-0.00;0.00}ms " +
                Judgment.EarlyClaimCorrector.Format());
        }
        else
        {
            lastResultWasAuto = false;
            lastLocalPlacement = 0;
            BuildLogger.LogWarning("ResultsScreen: StatsManager not found");
            SetResults(0, 0, 0, 0, 0, 0, 0, 0, 0);
        }

        if (scorePlate != null)
        {
            scorePlate.gameObject.SetActive(true);
            scorePlate.transform.SetAsLastSibling();
        }
        if (scoreText != null)
        {
            scoreText.gameObject.SetActive(true);
            scoreText.enabled = true;
            scoreText.color = Ink;
            scoreText.alpha = 1f;
            scoreText.transform.SetAsLastSibling();
            scoreText.ForceMeshUpdate(true, true);
            scoreText.canvasRenderer.SetAlpha(1f);
            if (scoreFrontCanvas != null)
            {
                scoreFrontCanvas.overrideSorting = true;
                scoreFrontCanvas.sortingOrder = 30020;
                scoreFrontCanvas.enabled = true;
            }
        }
        if (scoreDigits != null)
        {
            scoreDigits.gameObject.SetActive(true);
            scoreDigits.transform.SetAsLastSibling();
        }

        UpdateSongPresentation();

        // 幕後面不需要淡入 —— 被遮住的時候這一頁就該是不透明的，拉開才看得到。
        if (canvasGroup != null) canvasGroup.alpha = 1f;
        PrepareStagedReveal();
    }

    private void SetResults(int just, int great, int good, int miss, int fail, int maxCombo, int score, int fast, int late)
    {
        int totalMiss = miss + fail;
        if (justText != null) justText.text = just.ToString("N0");
        if (greatText != null) greatText.text = great.ToString("N0");
        if (goodText != null) goodText.text = good.ToString("N0");
        if (missText != null) missText.text = totalMiss.ToString("N0");
        if (fastText != null) fastText.text = $"{fast:N0}  /  {late:N0}";
        // 沒有千分位。逗號是試算表的寫法，而這一頁是一本書；等寬的格子已經把
        // 位數分得很清楚，逗號只是在中間插兩個不是數字的東西。
        revealScore = Mathf.Clamp(score, 0, 1000000);
        string formattedScore = revealScore.ToString("0000000");
        if (scoreText != null) scoreText.text = formattedScore;
        if (scoreDigits != null) scoreDigits.SetValue(formattedScore);
        if (maxComboText != null)
        {
            maxComboText.text = Localize.T(
                $"最大連擊   {maxCombo:N0}", $"最大连击   {maxCombo:N0}", $"MAX COMBO   {maxCombo:N0}");
            ClassicalBookUITheme.ApplyLocalizedFont(maxComboText);
        }

        float achievement = Mathf.Clamp01(score / 1000000f) * 100f;
        string rank = LocalScoreRecords.GetRank(score);
        if (rankText != null)
        {
            rankText.text = rank;
            rankText.color = rank == "P" ? Color.white
                : rank == "S" ? Gold
                : rank.StartsWith("A") ? new Color(0.72f, 0.10f, 0.08f)
                : rank.StartsWith("B") ? new Color(0.68f, 0.70f, 0.73f)
                : new Color(0.61f, 0.31f, 0.14f);
        }
        SetRankBadge(rank);
        revealAchievement = achievement;
        SetAchievement(achievement);
        // 字型在這裡套一次就夠：開幕之後跑的是同樣那幾個字，只有數字在變。
        ClassicalBookUITheme.ApplyLocalizedFont(achievementText);

        int judged = just + great + good + totalMiss;
        if (recordText != null)
        {
            recordText.text = judged > 0 && totalMiss == 0
                ? Localize.T("全連擊  ·  完美演奏", "全连击  ·  完美演奏", "FULL COMBO  ·  FLAWLESS PERFORMANCE")
                : Localize.T("演奏完成", "演奏完成", "PERFORMANCE COMPLETE");
            if (lastResultWasAuto)
            {
                recordText.text = Localize.T("自動演奏  ·  不記錄分數", "自动演奏  ·  不记录分数", "AUTO PLAY   ·   SCORE NOT RECORDED");
            }
            else if (lastLocalPlacement > 0)
            {
                string fullCombo = judged > 0 && totalMiss == 0
                    ? Localize.T("   ·   全連擊", "   ·   全连击", "   ·   FULL COMBO")
                    : string.Empty;
                recordText.text = Localize.T(
                    $"本機前三名新紀錄   ·   #{lastLocalPlacement}{fullCombo}",
                    $"本机前三名新纪录   ·   #{lastLocalPlacement}{fullCombo}",
                    $"NEW LOCAL TOP 3   ·   #{lastLocalPlacement}{fullCombo}");
            }
        }
    }

    private void UpdateSongPresentation()
    {
        SongSelectionManager.SongOption song = SongSelectionManager.Instance != null
            ? SongSelectionManager.Instance.GetSelectedSong()
            : null;

        if (songTitleText != null)
            songTitleText.text = song != null && !string.IsNullOrWhiteSpace(song.displayName) ? song.displayName
                : Localize.T("未知曲目", "未知曲目", "UNKNOWN PIECE");
        if (authorText != null)
        {
            authorText.text = song != null && !string.IsNullOrWhiteSpace(song.author)
                ? song.author
                : Localize.T("未知作者", "未知作者", "UNKNOWN ARTIST");
        }
        if (difficultyText != null)
        {
            // **不要全大寫。** 書寫體的大寫是帶卷飾的花體字，一整個詞全用大寫
            // 會糊成一團；而且這一行現在是「寫上去的一句註記」，註記不會用全大寫。
            string difficulty = TitleCase(song != null ? song.difficultyName : null);
            int level = song != null ? song.difficultyLevel : 0;
            difficultyText.text = difficulty;
            if (difficultyLevelText != null)
                difficultyLevelText.text = level > 0 ? level.ToString() : "—";
            // 難度在選歌畫面就有自己的顏色，結算沿用同一份配色 —— 玩家是照顏色
            // 認難度的，到了這一頁全變成金色就等於把那個資訊丟掉。
            string name = song != null ? song.difficultyName : null;
            Color tone = ClassicalBookUITheme.GetDifficultyColour(name, level);
            difficultyText.color = tone;
            if (difficultyLevelText != null) difficultyLevelText.color = tone;
        }
        ClassicalBookUITheme.ApplyContentFont(songTitleText);
        ClassicalBookUITheme.ApplyContentFont(authorText);
        // 難度那兩個不走 ApplyContentFont：它會照字串內容換回正文的字型，把書寫體
        // 覆蓋掉。非拉丁的難度名由書寫體自己的 fallback 接。
        // 量寬度要等字型決定之後。中文的作者名和拉丁的不是同一份字型，
        // 先量再換的話，斷口會是上一份字型的寬度。
        FitAuthorRule();
        LayoutDifficulty();

        Sprite sprite = song != null ? song.coverSprite : null;
        Texture texture = null;
        GameBackgroundManager background = FindAnyObjectByType<GameBackgroundManager>();
        if (background != null && background.songImage != null) texture = background.songImage.texture;

        if (sprite != null)
        {
            coverImage.sprite = sprite;
            coverImage.color = Color.white;
            coverImage.gameObject.SetActive(true);
            coverRawImage.gameObject.SetActive(false);
            ApplyCoverAspect(sprite.rect.width, sprite.rect.height);
        }
        else if (texture != null)
        {
            ApplyCoverAspect(texture.width, texture.height);
            coverRawImage.texture = texture;
            coverRawImage.gameObject.SetActive(true);
            coverImage.gameObject.SetActive(false);
            AspectRatioFitter fitter = coverRawImage.GetComponent<AspectRatioFitter>();
            if (fitter == null) fitter = coverRawImage.gameObject.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.FitInParent;
            fitter.aspectRatio = texture.height > 0 ? (float)texture.width / texture.height : 1f;
        }
        else
        {
            // Nothing to shape the frame around, so it goes back to the square
            // it would have been — otherwise it keeps the last song's shape.
            ApplyCoverAspect(1f, 1f);
            coverImage.sprite = null;
            coverImage.color = new Color(0.15f, 0.12f, 0.09f, 1f);
            coverImage.gameObject.SetActive(true);
            coverRawImage.gameObject.SetActive(false);
        }
    }

    private void SetRankBadge(string rank)
    {
        // 餘光的顏色和濃度跟著評等走。每一局都給同一道金光，等於用光說「這一局
        // 很好」—— 那句話不是每一局都成立。
        if (string.IsNullOrEmpty(rank)) rank = "C";
        rankGlowColour = rank == "P" ? new Color(0.94f, 0.96f, 1f, 1f)
            : rank == "S" ? new Color(1f, 0.86f, 0.52f, 1f)
            : rank.StartsWith("A") ? new Color(1f, 0.66f, 0.52f, 1f)
            : rank.StartsWith("B") ? new Color(0.84f, 0.89f, 0.96f, 1f)
            : new Color(0.90f, 0.74f, 0.54f, 1f);
        rankGlowRest = rank == "P" ? 0.22f
            : rank == "S" ? 0.16f
            : rank.StartsWith("A") ? 0.10f
            : 0.06f;
        if (rankBadgeImage == null) return;
        Texture2D badge = LocalScoreRecords.LoadRankTexture(rank);
        rankBadgeImage.texture = badge;
        rankBadgeImage.gameObject.SetActive(badge != null);
        if (rankText != null) rankText.gameObject.SetActive(badge == null);
    }

    /// <summary>分數從 0 跑到定值要多久。</summary>
    /// <remarks>
    /// 比開幕（0.72）長一點，所以幕完全拉開的時候數字還在跑 —— 玩家的視線跟著幕
    /// 走到中央，正好接上還沒跑完的那一段。等數字停了才開幕的話，看到的是一個靜止
    /// 的結果；這樣看到的是結果**正在成形**。
    /// </remarks>
    private const float ScoreRollSeconds = 0.92f;

    /// <summary>評等蓋下來的那一下。</summary>
    private const float RankStampSeconds = 0.30f;

    /// <summary>蓋章最亮的那一瞬間，光比餘光多出多少。</summary>
    private const float RankStampGlow = 0.40f;

    /// <summary>
    /// 幕還合著的時候，把要分批進場的東西收回起點。
    /// </summary>
    /// <remarks>
    /// 一定要在幕後面做。在開幕之後才把評等縮成 0，會看到它先出現再消失。
    /// </remarks>
    private void PrepareStagedReveal()
    {
        SetRankScale(0f);
        SetRankGlow(0f);
        if (scoreDigits != null) scoreDigits.SetValue("0000000");
        if (scoreText != null) scoreText.text = "0000000";
        SetAchievement(0f);
        SetCriterionFill(0f);
    }

    /// <summary>達成率。</summary>
    /// <remarks>
    /// 它就是分數的另一種寫法（分數除以一百萬），所以它跟著分數一起跑。寫死成
    /// 終值的話，畫面上會同時有一個還在跑的數字、和一個已經跑完的同一個數字。
    /// </remarks>
    private void SetAchievement(float percent)
    {
        if (achievementText == null) return;
        achievementText.text = Localize.T(
            $"達成率  {percent:0.00}%", $"达成率  {percent:0.00}%", $"ACHIEVEMENT  {percent:0.00}%");
    }

    /// <summary>評審給的四個分數長到幾成（1 是這一局真正的成績）。</summary>
    private void SetCriterionFill(float k)
    {
        k = Mathf.Clamp01(k);
        for (int i = 0; i < shownMarks.Length; i++)
        {
            float shown = criterionMarks[i] * k;
            shownMarks[i] = shown * 0.01f;
            if (criterionValues[i] != null)
            {
                criterionValues[i].text = $"{shown:0}";
                // 顏色看的是**這一局的成績**，不是這一幀畫到哪 —— 不然數字會在
                // 長出來的途中由紅翻成金，像是分數改過一樣。
                criterionValues[i].color =
                    criterionMarks[i] >= Judgment.RecitalAssessment.PassMark ? Ink : Shortfall;
            }
            if (criterionMarkers[i] != null) criterionMarkers[i].color = criterionInks[i];
        }
        if (assessmentRadar != null) assessmentRadar.Set(shownMarks, criterionInks);
    }

    /// <summary>評等底下那道光的不透明度。</summary>
    private void SetRankGlow(float alpha)
    {
        if (rankGlow == null) return;
        Color colour = rankGlowColour;
        colour.a = Mathf.Clamp01(alpha);
        rankGlow.color = colour;
    }

    private void BeginBookReveal()
    {
        if (revealRoutine != null) StopCoroutine(revealRoutine);
        revealRoutine = StartCoroutine(Reveal());
    }

    /// <summary>
    /// 開幕之後：分數先跑完，評等才蓋下來。
    /// </summary>
    /// <remarks>
    /// **順序就是這一頁的情緒。** 分數是過程的總和，評等是對它的判語 —— 判語要在
    /// 過程講完之後才出現。兩個同時出現的話，評等會先被看到（它是一塊圖，數字是
    /// 一排小字），那一排數字就白跑了。
    ///
    /// 走 unscaled：練習模式改過 <c>Time.timeScale</c>，結算不該跟著變快變慢。
    /// </remarks>
    private IEnumerator Reveal()
    {
        if (canvasGroup != null) canvasGroup.alpha = 1f;

        float elapsed = 0f;
        while (elapsed < ScoreRollSeconds)
        {
            elapsed += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(elapsed / ScoreRollSeconds);
            // 尾段放慢。等速跑到底會在最後一刻硬停，讀起來像被打斷。
            float eased = 1f - Mathf.Pow(1f - k, 3f);
            string rolling = Mathf.RoundToInt(revealScore * eased).ToString("0000000");
            if (scoreDigits != null) scoreDigits.SetValue(rolling);
            if (scoreText != null) scoreText.text = rolling;
            // 達成率和評審的四條尺走同一條曲線。它們講的是同一場演奏，各跑一次
            // 就變成三件事在同一頁上各自動；一起動才是一件事正在成形。
            SetAchievement(revealAchievement * eased);
            SetCriterionFill(eased);
            yield return null;
        }
        string finalScore = revealScore.ToString("0000000");
        if (scoreDigits != null) scoreDigits.SetValue(finalScore);
        if (scoreText != null) scoreText.text = finalScore;
        SetAchievement(revealAchievement);
        SetCriterionFill(1f);

        elapsed = 0f;
        while (elapsed < RankStampSeconds)
        {
            elapsed += Time.unscaledDeltaTime;
            float k = Mathf.Clamp01(elapsed / RankStampSeconds);
            // 從大縮到正好，尾巴再彈一點點 —— 蓋章的手停住之前會微微回彈。
            float eased = 1f - Mathf.Pow(1f - k, 3f);
            float scale = Mathf.LerpUnclamped(1.9f, 1f, eased)
                        + 0.06f * Mathf.Sin(k * Mathf.PI) * (1f - k);
            SetRankScale(scale);
            // 光在章落下的中途最亮，停住時收成餘光 —— 蓋章的力道在接觸的那一瞬
            // 間最大。兩頭都從 0 起算，所以接得上前面的空白和後面的靜止。
            SetRankGlow(rankGlowRest * k + RankStampGlow * Mathf.Sin(k * Mathf.PI));
            yield return null;
        }
        SetRankScale(1f);
        SetRankGlow(rankGlowRest);
        revealRoutine = null;
    }

    /// <summary>評等那一塊的大小。圖和文字兩種都要動 —— 沒有徽章圖的時候走文字。</summary>
    private void SetRankScale(float scale)
    {
        Vector3 s = Vector3.one * scale;
        if (rankBadgeImage != null) rankBadgeImage.rectTransform.localScale = s;
        if (rankText != null) rankText.rectTransform.localScale = s;
    }

    public void Hide()
    {
        if (revealRoutine != null)
        {
            StopCoroutine(revealRoutine);
            revealRoutine = null;
        }
        if (panel != null) panel.SetActive(false);
        scoreHandledForOpenResult = false;
        ratingHandledForOpenResult = false;
    }

    private void LateUpdate()
    {
        if (panel != null && panel.activeInHierarchy) FitBookToScreen();
    }

    private void FitBookToScreen()
    {
        if (bookRect == null || panel == null) return;
        RectTransform viewport = panel.GetComponent<RectTransform>();
        if (viewport == null || viewport.rect.width <= 1f || viewport.rect.height <= 1f) return;
        float scale = Mathf.Min(1f, viewport.rect.width / 1580f, viewport.rect.height / 900f);
        // Do not force a 0.55 minimum: at 1366x768 and smaller aspect ratios that
        // made the book wider than its viewport and clipped the far-left artwork/text.
        bookRect.localScale = Vector3.one * Mathf.Max(0.1f, scale);
    }

    private static GameObject RectObject(string name, Transform parent)
    {
        GameObject go = new GameObject(name, typeof(RectTransform));
        go.layer = 5;
        go.transform.SetParent(parent, false);
        return go;
    }

    private static Image AddImage(string name, Transform parent, Color color)
    {
        Image image = RectObject(name, parent).AddComponent<Image>();
        image.color = color;
        image.raycastTarget = false;
        return image;
    }

    private static TextMeshProUGUI AddText(string name, Transform parent, string value, float size, Color color, FontStyles style)
    {
        TextMeshProUGUI text = RectObject(name, parent).AddComponent<TextMeshProUGUI>();
        text.text = value;
        ClassicalBookUITheme.StyleText(text, color, size, style);
        text.alignment = TextAlignmentOptions.Center;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        // Truncate 在 TMP 裡不只是「切掉超出的部分」：文字**垂直**塞不進 rect 的
        // 時候，它是整段不畫。框高只要小於字級的約 1.5 倍（TMP 的行高倍率）就會
        // 觸發，而且畫面上什麼都沒有 —— 看起來像元素沒被建立，或是跑到畫面外，
        // 於是就往座標和字型去找。SCORE、評審講評、四個項目名、四個分數全都是
        // 這樣消失的，它們的框高/字級分別是 1.53、1.23、1.43、1.28。
        //
        // 換成 Overflow：塞不下就讓它凸出去。凸出去是**看得見**的錯，量一下就知道
        // 要改哪裡；消失是看不見的錯，得靠猜。
        text.overflowMode = TextOverflowModes.Overflow;
        text.raycastTarget = false;
        text.richText = true;
        return text;
    }

    /// <summary>A gold rule with a lozenge at each end, as one movable object.</summary>
    /// <remarks>
    /// The three pieces used to be parented straight onto the page, each with its
    /// own absolute position. That is fine for a divider that never moves -- and
    /// wrong for these two, which have to shift or step aside when the recital
    /// layout puts something else where they were. Returning the group lets the
    /// caller keep hold of the whole rule instead of three loose graphics.
    /// </remarks>
    /// <summary>
    /// 金線和「SCORE」跟著數字的寬度走。
    /// </summary>
    /// <remarks>
    /// 線的長度、標籤的位置都不是寫死的數字，而是從數字的寬度算出來的：位數變了
    /// 三樣東西一起變，不會出現「線比數字長一截」那種對不齊。
    ///
    /// 標籤壓在線上一點點（+11），看起來是**坐在線上**，不是浮在線的上方。
    /// </remarks>
    private void LayoutScoreBlock(bool recital)
    {
        // 標籤和數字**在 X 軸上不重疊**：一條線底下，左邊是「SCORE」、右邊是數
        // 字，中間留一段空。標籤壓在第一位數底下的話，兩個東西會被讀成疊在一起
        // ——它們是並排的兩件事，不是上下兩層。
        const float labelWidth = 104f;
        const float labelGap = 22f;
        if (scoreDigits != null)
            // 演奏會版的分數牌只有 260 寬，一般版有 595。同一組格子塞不進兩個
            // 寬度，所以字級和格寬跟著模式走 —— 七位數 × 34 = 238，收得進去。
            scoreDigits.Configure(ClassicalBookUITheme.GetScoreSourceFont(),
                recital ? 54 : ScoreDigitSize, ScoreInk, ScoreEmboss,
                recital ? 34f : ScoreDigitCell, PaleGold);

        float digitsWidth = scoreDigits != null ? scoreDigits.Width : ScoreDigitCell * 7f;
        // 線底下站著標籤和數字兩個，所以線的長度是兩個加上中間那段空。
        float width = recital ? digitsWidth : labelWidth + labelGap + digitsWidth;

        // 數字自己的框每次都要重排，**兩個模式都要**。
        //
        // 只排一般版的話，切到演奏會版時上一次那個「往右挪 63 讓出標籤位」的偏移
        // 會留在框上：數字於是整排往右跑，壓到右邊的判定表上。位置是每一次重排都
        // 該重新決定的東西，不是「需要的時候才改」。
        if (scoreDigits != null)
            SetRect(scoreDigits.rectTransform, new Vector2(0.5f, 0.5f),
                new Vector2(digitsWidth, (recital ? 54f : ScoreDigitSize) * 1.6f),
                recital ? Vector2.zero : new Vector2((labelWidth + labelGap) * 0.5f, 0f));

        // 兩個模式**都要**排這條線。
        //
        // 原本只排一般版，於是演奏會版裡它留在上一次的位置（y -172、寬 462）
        // —— 而那個位置正好橫過評審面板的四條尺。紙上於是多出一條帶著兩顆菱形
        // 的金線，從「旋律」和「失誤錯音」中間穿過去。
        //
        // 「需不需要排」和「排在哪裡」一樣，是每一次重排都該重新決定的事。
        if (scoreRule != null)
            SetRect(scoreRule,
                recital ? new Vector2(0f, 1f) : new Vector2(0.5f, 1f),
                new Vector2(width, 8f),
                recital ? new Vector2(RecitalColumnX, RecitalScoreRuleY)
                    : new Vector2(0f, ScoreRuleY));

        if (scoreKickerText == null) return;
        scoreKickerText.fontSize = recital ? 14f : 17f;
        if (recital)
        {
            // 演奏會版：分數牌只有 260 寬，數字就佔了 238，左邊排不下標籤。沒有
            // 線可以坐，就讓它站在數字**上面**一行 —— 而且是置中的，因為這一欄
            // 從抬頭到附註整個是一個置中的區塊。一個靠左的標籤配一排置中的數
            // 字，看起來是兩件各自對齊的東西。
            SetRect(scoreKickerText.rectTransform, new Vector2(0f, 1f),
                new Vector2(160f, 22f), new Vector2(RecitalColumnX, RecitalKickerY));
            scoreKickerText.alignment = TextAlignmentOptions.Center;
            return;
        }
        SetRect(scoreKickerText.rectTransform, new Vector2(0.5f, 1f),
            new Vector2(labelWidth, 24f),
            new Vector2(-width * 0.5f + labelWidth * 0.5f, ScoreRuleY + 11f));
        scoreKickerText.alignment = TextAlignmentOptions.MidlineLeft;
    }

    /// <summary>題署那一行的高度。線和字共用它，因為它們是同一個東西。</summary>
    private const float AuthorY = -186f;

    /// <summary>
    /// A rule that stops either side of a word.
    /// </summary>
    /// <remarks>
    /// 兩段線各自錨在自己那一側，所以改寬度只動**內緣**，外緣和那顆菱形永遠
    /// 貼著欄邊。用一條線加一塊遮罩會簡單一點，但遮罩的那一塊得和紙的磨損對
    /// 得上，而紙是畫出來的。
    /// </remarks>
    private static RectTransform AddBrokenRule(Transform parent, Vector2 position, float width,
        out RectTransform left, out RectTransform right)
    {
        RectTransform root = RectObject("BrokenRule", parent).GetComponent<RectTransform>();
        SetRect(root, new Vector2(0.5f, 1f), new Vector2(width, 12f), position);

        left = MakeHalf(root, "GoldRuleL", true);
        right = MakeHalf(root, "GoldRuleR", false);

        Image dotLeft = AddImage("RuleOrnamentL", root, Gold);
        dotLeft.sprite = SettingsUiKit.DiamondSprite();
        SetRect(dotLeft.rectTransform, new Vector2(0f, 0.5f), new Vector2(11f, 11f), Vector2.zero);
        Image dotRight = AddImage("RuleOrnamentR", root, Gold);
        dotRight.sprite = SettingsUiKit.DiamondSprite();
        SetRect(dotRight.rectTransform, new Vector2(1f, 0.5f), new Vector2(11f, 11f), Vector2.zero);
        return root;
    }

    private static RectTransform MakeHalf(RectTransform parent, string name, bool fromLeft)
    {
        Image line = AddImage(name, parent, new Color(Gold.r, Gold.g, Gold.b, 0.60f));
        // 兩端淡出的那張：斷口那一側自然收掉，不會是切齊的一刀。
        line.sprite = SettingsUiKit.RuleSprite(true);
        RectTransform rect = line.rectTransform;
        float x = fromLeft ? 0f : 1f;
        rect.anchorMin = new Vector2(x, 0.5f);
        rect.anchorMax = new Vector2(x, 0.5f);
        rect.pivot = new Vector2(x, 0.5f);
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = new Vector2(240f, 2f);
        return rect;
    }

    /// <summary>斷口跟著名字的實際寬度走。</summary>
    private void FitAuthorRule()
    {
        if (authorText == null || authorRule == null) return;
        float full = authorRule.sizeDelta.x;
        float text = authorText.GetPreferredValues(authorText.text).x;
        // 字的兩側各留一口氣。留太少的話線看起來是撞上去的，留太多就不像同一行。
        float gap = Mathf.Clamp(text + 44f, 120f, full - 100f);
        float half = (full - gap) * 0.5f;
        if (authorRuleLeft != null) authorRuleLeft.sizeDelta = new Vector2(half, 2f);
        if (authorRuleRight != null) authorRuleRight.sizeDelta = new Vector2(half, 2f);
    }

    /// <summary>
    /// 名字和等級牌並排置中。
    /// </summary>
    /// <remarks>
    /// 兩塊的寬度都是算出來的（名字看字、牌子看位數），所以 NORMAL 和 EXTREME、
    /// Lv.9 和 Lv.15 都會是整組置中，而不是「左邊那塊固定寬、右邊跟著飄」。
    /// 這正是那個點做不到的事：它只能把自己擺在兩段字中間，管不了整組在哪裡。
    /// </remarks>
    /// <summary>首字大寫，其餘小寫。資料裡寫 REAL 或 real 都會成為 Real。</summary>
    private static string TitleCase(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return "Normal";
        value = value.Trim();
        return char.ToUpperInvariant(value[0]) + (value.Length > 1
            ? value.Substring(1).ToLowerInvariant() : string.Empty);
    }

    private void LayoutDifficulty()
    {
        if (difficultyRow == null || difficultyText == null || difficultyLevelText == null) return;
        float nameWidth = difficultyText.GetPreferredValues(difficultyText.text).x + 4f;
        float levelWidth = difficultyLevelText.GetPreferredValues(difficultyLevelText.text).x + 4f;
        // 留白要夠大才讀得出是兩段。小於字級的一半就會開始黏在一起，而這一行的
        // 主角（等級）是 30 級，所以 20 是下限不是品味。
        const float gap = 22f;
        float left = -(nameWidth + gap + levelWidth) * 0.5f;

        SetRect(difficultyText.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(nameWidth, 40f),
            new Vector2(left + nameWidth * 0.5f, 0f));
        SetRect(difficultyLevelText.rectTransform, new Vector2(0.5f, 0.5f),
            new Vector2(levelWidth, 42f), new Vector2(left + nameWidth + gap + levelWidth * 0.5f, 0f));
    }

    private static RectTransform AddRule(Transform parent, Vector2 position, float width)
    {
        RectTransform root = RectObject("Rule", parent).GetComponent<RectTransform>();
        SetRect(root, new Vector2(0.5f, 1f), new Vector2(width, 8f), position);
        // 線身要**跟著框的寬度走**，不能自己記一個寬度。
        //
        // 兩顆菱形錨在 0 和 1，框一改寬就跟著跑；線身原本是固定尺寸的，所以
        // 只要有人重排過這個框，線和菱形就會分家。分數那條線正是這樣：建立時
        // 照數字寬（336）畫，LayoutScoreBlock 隨後把框撐到 462 讓出「SCORE」的
        // 位置，於是線的兩端各有一顆菱形飄在 63 單位（75 畫素）外。
        //
        // 固定尺寸對「從來不動的分隔線」是對的，對「會被重排的那一條」是錯的
        // —— 而同一個函式同時生出這兩種。拉伸是兩種都對的那一個。
        Image line = AddImage("GoldRule", root, new Color(Gold.r, Gold.g, Gold.b, 0.60f));
        RectTransform lineRect = line.rectTransform;
        lineRect.anchorMin = new Vector2(0f, 0.5f);
        lineRect.anchorMax = new Vector2(1f, 0.5f);
        lineRect.pivot = new Vector2(0.5f, 0.5f);
        lineRect.sizeDelta = new Vector2(0f, 2f);
        lineRect.anchoredPosition = Vector2.zero;
        // 菱形是畫出來的，不是把方塊轉 45 度：uGUI 沒有抗鋸齒，一塊轉過的色塊
        // 四條邊都是階梯 —— 而這兩顆只有十一個畫素大，階梯就是它的全部。
        // 轉 45 度的 8x8 對角線長 11.3，所以換成 11 看起來一樣大。
        Image dotLeft = AddImage("RuleOrnamentL", root, Gold);
        dotLeft.sprite = SettingsUiKit.DiamondSprite();
        SetRect(dotLeft.rectTransform, new Vector2(0f, 0.5f), new Vector2(11f, 11f), Vector2.zero);
        Image dotRight = AddImage("RuleOrnamentR", root, Gold);
        dotRight.sprite = SettingsUiKit.DiamondSprite();
        SetRect(dotRight.rectTransform, new Vector2(1f, 0.5f), new Vector2(11f, 11f), Vector2.zero);
        return root;
    }

    private static void AddBorder(Transform parent, Color color, float thickness, float inset)
    {
        Image top = AddImage("BorderTop", parent, color);
        top.rectTransform.anchorMin = new Vector2(0f, 1f);
        top.rectTransform.anchorMax = Vector2.one;
        top.rectTransform.offsetMin = new Vector2(inset, -inset - thickness);
        top.rectTransform.offsetMax = new Vector2(-inset, -inset);
        Image bottom = AddImage("BorderBottom", parent, color);
        bottom.rectTransform.anchorMin = Vector2.zero;
        bottom.rectTransform.anchorMax = new Vector2(1f, 0f);
        bottom.rectTransform.offsetMin = new Vector2(inset, inset);
        bottom.rectTransform.offsetMax = new Vector2(-inset, inset + thickness);
        Image left = AddImage("BorderLeft", parent, color);
        left.rectTransform.anchorMin = Vector2.zero;
        left.rectTransform.anchorMax = new Vector2(0f, 1f);
        left.rectTransform.offsetMin = new Vector2(inset, inset);
        left.rectTransform.offsetMax = new Vector2(inset + thickness, -inset);
        Image right = AddImage("BorderRight", parent, color);
        right.rectTransform.anchorMin = new Vector2(1f, 0f);
        right.rectTransform.anchorMax = Vector2.one;
        right.rectTransform.offsetMin = new Vector2(-inset - thickness, inset);
        right.rectTransform.offsetMax = new Vector2(-inset, -inset);
    }

    /// <summary>Longest edge of the framed artwork, mount included.</summary>
    private const float CoverFrameLongEdge = 465f;

    /// <summary>Paper mount between the gold border and the artwork.</summary>
    private const float CoverMount = 13f;

    /// <summary>
    /// Reshapes the cover frame to the artwork's own proportions.
    /// </summary>
    /// <remarks>
    /// A fixed square frame can only show a non-square cover by padding it, and
    /// the padding reads as a black bar rather than as part of the design. The
    /// frame follows the picture instead: the longer edge keeps the size the
    /// square frame had, the shorter one gives way, and the mount stays an even
    /// width all the way round because it is added after the aspect is applied
    /// rather than cut out of it.
    /// </remarks>
    private void ApplyCoverAspect(float width, float height)
    {
        if (coverFrameRect == null || width <= 0f || height <= 0f) return;

        float inner = CoverFrameLongEdge - CoverMount * 2f;
        float aspect = width / height;
        Vector2 art = aspect >= 1f
            ? new Vector2(inner, inner / aspect)
            : new Vector2(inner * aspect, inner);
        Vector2 size = art + new Vector2(CoverMount * 2f, CoverMount * 2f);

        coverFrameRect.sizeDelta = size;
        if (coverShadowRect != null)
            coverShadowRect.sizeDelta = size + new Vector2(CoverShadowSpread, CoverShadowSpread);
    }

    private static void SetRect(RectTransform rect, Vector2 anchor, Vector2 size, Vector2 position)
    {
        rect.anchorMin = rect.anchorMax = anchor;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
    }

    private static void Stretch(RectTransform rect, float inset = 0f)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.pivot = new Vector2(0.5f, 0.5f);
        rect.offsetMin = new Vector2(inset, inset);
        rect.offsetMax = new Vector2(-inset, -inset);
    }
}
