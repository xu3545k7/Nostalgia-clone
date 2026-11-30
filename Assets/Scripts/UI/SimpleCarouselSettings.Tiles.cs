using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 進到一類之後的方塊版面：一格一項，按下去那一格長大成一張卡片。
/// </summary>
/// <remarks>
/// **為什麼和第一層長得一樣。** 第一層已經教過一次「方塊＝一件可以按進去的事」，
/// 第二層再換一套語言，等於要求玩家學兩次。同一種漆面、同一種圓角、同一種按下去
/// 的手感，差別只在格子小一點、而且格子上有圖。
///
/// **為什麼格子上要有圖而不是只有名字。** 一牆的字是一份目錄，要讀；一牆的圖是一
/// 個狀態，用看的。而且那張圖畫的是**這一項現在設到哪**（見
/// <see cref="SettingDiagramGraphic"/>），所以掃過去就知道哪幾項不是預設值 ——
/// 名字做不到這件事。
///
/// **為什麼是長大，不是跳出一個對話框。** 對話框和被按的那一格沒有關係，它只是
/// 出現在畫面中央；而「這一格長大了」本身就說明了你在改的是剛才按的那一個。動畫
/// 不是裝飾，它是那句話。
///
/// **為什麼還留著清單。** 方塊一格放一項，一頁看得到十二項；清單一頁二十項，而且
/// 改完一項不必收起來就能改下一項。要一次調很多參數的時候清單比較快 —— 所以右上
/// 角那顆「詳細模式」不是退路，是另一種用法。選了哪一種會記住。
/// </remarks>
public partial class SimpleCarouselSettings
{
    private sealed class TileView
    {
        public int Index;
        public RectTransform Root;
        public Button Button;
        public CanvasGroup Group;
        public TextMeshProUGUI Title;
        public TextMeshProUGUI Hint;
        public SettingDiagramGraphic Diagram;
    }

    private const float TileWidth = 384f;
    private const float TileHeight = 268f;
    private const float TileGap = 30f;
    private const int TileColumns = 4;

    /// <summary>展開之後那張卡片的大小。</summary>
    private const float CardOpenWidth = 760f;
    private const float CardOpenHeight = 470f;

    /// <summary>過場的長度。短到不覺得在等，長到看得出它是從哪一格長出來的。</summary>
    private const float TileMoveSeconds = 0.22f;
    private const float TileFadeSeconds = 0.16f;

    /// <summary>記住玩家選的是方塊還是清單。</summary>
    private const string TileModeKey = "settings_tile_mode";

    private GameObject settingsTileHost;
    private RectTransform tileContent;
    private CanvasGroup tileGroup;
    private CanvasGroup listGroup;
    private readonly List<TileView> tiles = new List<TileView>(32);
    private bool tileMode = true;

    private RectTransform openCard;
    private CanvasGroup openCardGroup;
    private Image openScrim;
    private TextMeshProUGUI cardTitle;
    private TextMeshProUGUI cardValue;
    private TextMeshProUGUI cardHint;
    private SettingDiagramGraphic cardDiagram;
    private Button cardMinus;
    private Button cardPlus;
    private Button cardDone;
    private Button cardAction;
    private TextMeshProUGUI cardActionLabel;
    private int openTile = -1;
    private Coroutine tileRoutine;

    // ------------------------------------------------------------------
    // 建構
    // ------------------------------------------------------------------

    private void BuildTileScreen(RectTransform parent, RectTransform listHost)
    {
        tileMode = PlayerPrefs.GetInt(TileModeKey, 1) != 0;

        listGroup = listHost.gameObject.GetComponent<CanvasGroup>();
        if (listGroup == null) listGroup = listHost.gameObject.AddComponent<CanvasGroup>();

        RectTransform host = SettingsUiKit.CreateRect("TileHost", parent);
        host.anchorMin = new Vector2(0f, 0f);
        host.anchorMax = new Vector2(1f, 1f);
        host.pivot = new Vector2(0.5f, 0.5f);
        host.offsetMin = new Vector2(0f, 40f);
        host.offsetMax = new Vector2(0f, -132f);
        tileGroup = host.gameObject.AddComponent<CanvasGroup>();
        settingsTileHost = host.gameObject;

        RectTransform viewport = SettingsUiKit.CreateRect("Viewport", host);
        SettingsUiKit.Stretch(viewport);
        SettingsUiKit.AddImage(viewport.gameObject, null, new Color(0f, 0f, 0f, 0f), true);
        viewport.gameObject.AddComponent<RectMask2D>();

        tileContent = SettingsUiKit.CreateRect("Content", viewport);
        tileContent.anchorMin = new Vector2(0.5f, 1f);
        tileContent.anchorMax = new Vector2(0.5f, 1f);
        tileContent.pivot = new Vector2(0.5f, 1f);
        tileContent.anchoredPosition = Vector2.zero;
        tileContent.sizeDelta = new Vector2(
            TileColumns * TileWidth + (TileColumns - 1) * TileGap, 0f);

        var grid = tileContent.gameObject.AddComponent<GridLayoutGroup>();
        grid.cellSize = new Vector2(TileWidth, TileHeight);
        grid.spacing = new Vector2(TileGap, TileGap);
        grid.constraint = GridLayoutGroup.Constraint.FixedColumnCount;
        grid.constraintCount = TileColumns;
        grid.childAlignment = TextAnchor.UpperCenter;
        grid.padding = new RectOffset(0, 0, 10, 40);

        var fitter = tileContent.gameObject.AddComponent<ContentSizeFitter>();
        fitter.horizontalFit = ContentSizeFitter.FitMode.Unconstrained;
        fitter.verticalFit = ContentSizeFitter.FitMode.PreferredSize;

        var scroll = viewport.gameObject.AddComponent<ScrollRect>();
        scroll.viewport = viewport;
        scroll.content = tileContent;
        scroll.horizontal = false;
        scroll.vertical = true;
        scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.inertia = true;
        scroll.decelerationRate = 0.10f;

        BuildOpenCard(parent);
    }

    /// <summary>
    /// 展開之後那張卡片，和它背後那塊幕。
    /// </summary>
    /// <remarks>
    /// 只建一次、反覆用。每次展開都建一張新的話，動畫第一幀會落在版面還沒算好的
    /// 位置上 —— 看起來就是「閃一下才就位」。
    /// </remarks>
    private void BuildOpenCard(RectTransform parent)
    {
        RectTransform scrim = SettingsUiKit.CreateRect("TileScrim", parent);
        SettingsUiKit.Stretch(scrim);
        openScrim = SettingsUiKit.AddImage(scrim.gameObject, null, new Color(0f, 0f, 0f, 0f), true);
        var scrimButton = scrim.gameObject.AddComponent<Button>();
        scrimButton.transition = Selectable.Transition.None;
        scrimButton.onClick.AddListener(() => CloseTile(true));
        scrim.gameObject.SetActive(false);

        openCard = SettingsUiKit.CreateRect("TileCard", parent);
        openCard.anchorMin = openCard.anchorMax = new Vector2(0.5f, 0.5f);
        openCard.pivot = new Vector2(0.5f, 0.5f);
        openCard.sizeDelta = new Vector2(CardOpenWidth, CardOpenHeight);
        SettingsUiKit.AddImage(openCard.gameObject, SettingsUiKit.ButtonSprite(SettingsUiKit.Tone.Lacquer),
            Color.white, true);
        openCardGroup = openCard.gameObject.AddComponent<CanvasGroup>();
        openCard.gameObject.SetActive(false);

        var diagramRect = SettingsUiKit.CreateRect("Diagram", openCard);
        SettingsUiKit.Place(diagramRect, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -34f), new Vector2(240f, 140f));
        cardDiagram = diagramRect.gameObject.AddComponent<SettingDiagramGraphic>();
        cardDiagram.raycastTarget = false;

        cardTitle = SettingsUiKit.CreateLabel(openCard, "Title", 32f, SettingsUiKit.TextColour,
            TextAlignmentOptions.Center, FontStyles.Bold);
        SettingsUiKit.Place(cardTitle.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -192f), new Vector2(CardOpenWidth - 80f, 52f));

        cardValue = SettingsUiKit.CreateLabel(openCard, "Value", 38f, SettingsUiKit.GoldBright,
            TextAlignmentOptions.Center, FontStyles.Bold);
        SettingsUiKit.Place(cardValue.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -256f), new Vector2(CardOpenWidth - 240f, 60f));

        cardMinus = SettingsUiKit.CreateButton(openCard, "Minus", SettingsUiKit.Tone.Lacquer,
            SettingsGlyph.Shape.ChevronLeft, null, 0f, new Vector2(92f, 92f), out _, out _);
        SettingsUiKit.Place((RectTransform)cardMinus.transform, new Vector2(0f, 1f), new Vector2(0f, 1f),
            new Vector2(44f, -240f), new Vector2(92f, 92f));
        cardMinus.onClick.AddListener(() => StepOpenTile(-1));

        cardPlus = SettingsUiKit.CreateButton(openCard, "Plus", SettingsUiKit.Tone.Lacquer,
            SettingsGlyph.Shape.ChevronRight, null, 0f, new Vector2(92f, 92f), out _, out _);
        SettingsUiKit.Place((RectTransform)cardPlus.transform, new Vector2(1f, 1f), new Vector2(1f, 1f),
            new Vector2(-44f, -240f), new Vector2(92f, 92f));
        cardPlus.onClick.AddListener(() => StepOpenTile(1));

        cardHint = SettingsUiKit.CreateLabel(openCard, "Hint", 20f, SettingsUiKit.MutedText,
            TextAlignmentOptions.Center);
        SettingsUiKit.Place(cardHint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, 96f), new Vector2(CardOpenWidth - 80f, 32f));

        cardDone = SettingsUiKit.CreateButton(openCard, "Done", SettingsUiKit.Tone.Accent,
            null, Localize.T("完成", "完成", "Done"), 22f, new Vector2(200f, 56f), out _, out _);
        SettingsUiKit.Place((RectTransform)cardDone.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, 28f), new Vector2(200f, 56f));
        cardDone.onClick.AddListener(() => CloseTile(true));

        // 動作那一類也走同一張卡片。按格子就直接執行比較少一步，但「刪除曲目」
        // 這種東西不該用一次誤觸就完成 —— 多的那一步是刻意的。
        cardAction = SettingsUiKit.CreateButton(openCard, "Run", SettingsUiKit.Tone.Accent,
            SettingsGlyph.Shape.Play, "", 24f, new Vector2(300f, 72f),
            out cardActionLabel, out _);
        SettingsUiKit.Place((RectTransform)cardAction.transform, new Vector2(0.5f, 1f),
            new Vector2(0.5f, 1f), new Vector2(0f, -248f), new Vector2(300f, 72f));
        cardAction.onClick.AddListener(RunOpenTile);
    }

    private TileView BuildTile(int index)
    {
        SettingData setting = settings[index];
        var view = new TileView { Index = index };

        Button button = SettingsUiKit.CreateButton(tileContent, "Tile_" + index,
            SettingsUiKit.Tone.Lacquer, null, null, 0f, new Vector2(TileWidth, TileHeight),
            out _, out _);
        view.Root = (RectTransform)button.transform;
        view.Button = button;
        view.Group = button.gameObject.AddComponent<CanvasGroup>();

        var diagramRect = SettingsUiKit.CreateRect("Diagram", view.Root);
        SettingsUiKit.Place(diagramRect, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -22f), new Vector2(150f, 104f));
        view.Diagram = diagramRect.gameObject.AddComponent<SettingDiagramGraphic>();
        view.Diagram.raycastTarget = false;

        view.Title = SettingsUiKit.CreateLabel(view.Root, "Title", 24f, SettingsUiKit.TextColour,
            TextAlignmentOptions.Center, FontStyles.Bold);
        view.Title.enableAutoSizing = true;
        view.Title.fontSizeMin = 17f;
        view.Title.fontSizeMax = 24f;
        // 兩行：設定的名字有長有短，而所有格子的名字都該從同一條線開始。
        SettingsUiKit.Place(view.Title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -140f), new Vector2(TileWidth - 44f, 72f));

        view.Hint = SettingsUiKit.CreateLabel(view.Root, "Hint", 21f, SettingsUiKit.MutedText,
            TextAlignmentOptions.Center);
        SettingsUiKit.Place(view.Hint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, 26f), new Vector2(TileWidth - 36f, 34f));

        int captured = index;
        button.onClick.AddListener(() => OpenTile(captured));
        return view;
    }

    // ------------------------------------------------------------------
    // 內容
    // ------------------------------------------------------------------

    /// <summary>換了一類就把格子重排一次。</summary>
    private void RebuildTiles()
    {
        if (tileContent == null) return;
        CloseTile(false);
        // 先脫離父物件再 Destroy。Destroy 要等到這一幀結束才生效，而
        // GridLayoutGroup 這一幀就會重排 —— 舊的還掛在上面的話，新格子會被排到
        // 它們後面，下一幀才跳回正確的位置。那一下就是「換類別時閃一下」。
        for (int i = tileContent.childCount - 1; i >= 0; i--)
        {
            Transform child = tileContent.GetChild(i);
            child.SetParent(null, false);
            Destroy(child.gameObject);
        }
        tiles.Clear();
        if (!openCategory.HasValue) return;
        if (!GroupOrder.TryGetValue(openCategory.Value, out SettingsGroup[] groups)) return;

        for (int g = 0; g < groups.Length; g++)
        {
            if (!groupMembers.TryGetValue(groups[g], out List<int> members)) continue;
            for (int i = 0; i < members.Count; i++)
            {
                int index = members[i];
                if (index < 0 || index >= settings.Length) continue;
                if (settings[index] == null || settings[index].isHidden) continue;
                TileView tile = BuildTile(index);
                if (tile != null) tiles.Add(tile);
            }
        }
        RefreshTiles();
    }

    /// <summary>
    /// 格子一張一張亮起來。
    /// </summary>
    /// <remarks>
    /// 整片同時淡入的話，十二格一起變亮，看起來就是「換了一張圖」；一張一張來，
    /// 看起來是「這一頁正在攤開」。每張差 18 毫秒，整片 0.2 秒出完 —— 比這個慢
    /// 就會開始像在等它。
    /// </remarks>
    private IEnumerator DealTiles()
    {
        var snapshot = new List<TileView>(tiles);
        for (int i = 0; i < snapshot.Count; i++)
            if (snapshot[i].Group != null) snapshot[i].Group.alpha = 0f;
        for (int i = 0; i < snapshot.Count; i++)
        {
            TileView tile = snapshot[i];
            if (tile?.Group == null) continue;
            StartCoroutine(FadeGroup(tile.Group, 1f, TileFadeSeconds));
            if (i % 2 == 1) yield return null;
        }
    }

    private static IEnumerator FadeGroup(CanvasGroup group, float to, float seconds)
    {
        if (group == null) yield break;
        float from = group.alpha;
        float elapsed = 0f;
        while (elapsed < seconds && group != null)
        {
            elapsed += Time.unscaledDeltaTime;
            group.alpha = Mathf.Lerp(from, to, Ease(elapsed / seconds));
            yield return null;
        }
        if (group != null) group.alpha = to;
    }

    private void RefreshTiles()
    {
        for (int i = 0; i < tiles.Count; i++)
        {
            TileView tile = tiles[i];
            if (tile?.Root == null) continue;
            SettingData setting = settings[tile.Index];
            SettingsUiKit.SetText(tile.Title, setting.title);
            SettingsUiKit.SetText(tile.Hint, TileHintText(tile.Index));
            PaintDiagram(tile.Diagram, tile.Index);
        }
        if (openTile >= 0) FillOpenCard(openTile);
    }

    /// <summary>格子下緣那一行：開關寫開／關，數值寫現在幾，動作寫按鈕上的字。</summary>
    private string TileHintText(int index)
    {
        SettingData setting = settings[index];
        switch (ResolveRowKind(setting))
        {
            case RowKind.Switch:
                return setting.value >= (setting.min + setting.max) * 0.5f
                    ? setting.ResolveMaxLabel() : setting.ResolveMinLabel();
            case RowKind.Action:
                return ActionCaption(index);
            default:
                return FormatSettingValue(setting);
        }
    }

    /// <summary>
    /// 每一項配哪一張圖。
    /// </summary>
    /// <remarks>
    /// **照索引配，不能照標題。** `settings[i].title` 在載入時就被換成當前語言的字串
    /// 了（見 ApplyLanguage 那一排），拿它當鍵的話一換語言整牆的圖就全部掉回預設。
    /// 索引本來就是這份陣列的身分 —— 程式裡那一排 `...Index` 常數也是這樣用的。
    ///
    /// 比陣列長的索引會掉回 <see cref="SettingDiagramGraphic.Motif.Generic"/>，所以
    /// 之後新增設定不會壞，只是那一格會畫成三條帶鈕的線，直到有人補上一筆。
    /// </remarks>
    private static readonly SettingDiagramGraphic.Motif[] Motifs =
    {
        SettingDiagramGraphic.Motif.Plug,        //  0 輸入模式
        SettingDiagramGraphic.Motif.Speaker,     //  1 打擊聲音量
        SettingDiagramGraphic.Motif.Speaker,     //  2 音樂音量
        SettingDiagramGraphic.Motif.Piano,       //  3 鋼琴音量
        SettingDiagramGraphic.Motif.Speed,       //  4 預設下落速度
        SettingDiagramGraphic.Motif.Hourglass,   //  5 開始延遲
        SettingDiagramGraphic.Motif.Popup,       //  6 判定結果動畫高度
        SettingDiagramGraphic.Motif.JudgeLine,   //  7 判定線高度
        SettingDiagramGraphic.Motif.Camera,      //  8 譜面角度
        SettingDiagramGraphic.Motif.Sparkle,     //  9 自動演奏
        SettingDiagramGraphic.Motif.Offset,      // 10 判定補償
        SettingDiagramGraphic.Motif.Offset,      // 11 音樂播放補償
        SettingDiagramGraphic.Motif.Piano,       // 12 選歌鋼琴預覽
        SettingDiagramGraphic.Motif.Screen,      // 13 軌道影片遮罩
        SettingDiagramGraphic.Motif.Screen,      // 14 顯示模式
        SettingDiagramGraphic.Motif.Note,        // 15 音符厚度
        SettingDiagramGraphic.Motif.Track,       // 16 軌道線透明度
        SettingDiagramGraphic.Motif.Track,       // 17 軌道材質
        SettingDiagramGraphic.Motif.Burst,       // 18 擊中光柱高度
        SettingDiagramGraphic.Motif.Burst,       // 19 擊中特效位置
        SettingDiagramGraphic.Motif.Keys,        // 20 鍵盤位置
        SettingDiagramGraphic.Motif.Globe,       // 21 語言
        SettingDiagramGraphic.Motif.Combo,       // 22 Combo 顯示位置
        SettingDiagramGraphic.Motif.Combo,       // 23 Combo 字體大小
        SettingDiagramGraphic.Motif.Combo,       // 24 Combo 高度
        SettingDiagramGraphic.Motif.Books,       // 25 加入曲目
        SettingDiagramGraphic.Motif.Books,       // 26 編輯曲目
        SettingDiagramGraphic.Motif.Books,       // 27 刪除曲目
        SettingDiagramGraphic.Motif.Books,       // 28 建立分類
        SettingDiagramGraphic.Motif.Piano,       // 29 鋼琴音源
        SettingDiagramGraphic.Motif.Pedal,       // 30 延音踏板
        SettingDiagramGraphic.Motif.Pedal,       // 31 沒有踏板資料時
        SettingDiagramGraphic.Motif.Piano,       // 32 和弦擴散
        SettingDiagramGraphic.Motif.Offset,      // 33 晚到優先
        SettingDiagramGraphic.Motif.Offset,      // 34 提早預訂上限
        SettingDiagramGraphic.Motif.Offset,      // 35 更好的按壓重新計時
        SettingDiagramGraphic.Motif.Offset,      // 36 演奏時間擴散
        SettingDiagramGraphic.Motif.Track,       // 37 軌道玻璃化
        SettingDiagramGraphic.Motif.Track,       // 38 玻璃透背景
        SettingDiagramGraphic.Motif.Glow,        // 39 背景隨調性變色
        SettingDiagramGraphic.Motif.Keys,        // 40 最小觸鍵力度
        SettingDiagramGraphic.Motif.Keys,        // 41 鄰鍵誤觸過濾
        SettingDiagramGraphic.Motif.Keys,        // 42 按鍵抖動保護
        SettingDiagramGraphic.Motif.Hold,        // 43 長押魔法陣
        SettingDiagramGraphic.Motif.Pedal,       // 44 踏板提示
        SettingDiagramGraphic.Motif.Offset,      // 45 輸入幀
        SettingDiagramGraphic.Motif.Offset,      // 46 判定時機
        SettingDiagramGraphic.Motif.Keys,        // 47 擦碰前瞻
        SettingDiagramGraphic.Motif.Speaker,     // 48 力度動態
        SettingDiagramGraphic.Motif.Burst,       // 49 中央提示
        SettingDiagramGraphic.Motif.Speaker,     // 50 響度對齊
        SettingDiagramGraphic.Motif.Generic,     // 51 判定預設組
        SettingDiagramGraphic.Motif.Keys,        // 52 觸控對齊
        SettingDiagramGraphic.Motif.Burst,       // 53 鍵道提示高度
        SettingDiagramGraphic.Motif.Generic,     // 54 套用街機設定
        SettingDiagramGraphic.Motif.NoteArc,     // 55 音符弧線
        SettingDiagramGraphic.Motif.NoteArc,     // 56 落下方式
        SettingDiagramGraphic.Motif.NoteArc,     // 57 弧線長度
        SettingDiagramGraphic.Motif.NoteArc,     // 58 弧線曲率
        SettingDiagramGraphic.Motif.NoteArc,     // 59 生成距離
        SettingDiagramGraphic.Motif.Gauge,       // 60 幀率上限
        SettingDiagramGraphic.Motif.Screen,      // 61 渲染解析度
        SettingDiagramGraphic.Motif.Glow,        // 62 光暈
        SettingDiagramGraphic.Motif.Piano,       // 63 鋼琴發聲數
        SettingDiagramGraphic.Motif.Burst,       // 64 誤觸提示高度
        SettingDiagramGraphic.Motif.Books,       // 65 連結外部曲庫
        SettingDiagramGraphic.Motif.Piano,       // 66 鋼琴空間感
        SettingDiagramGraphic.Motif.Pedal,       // 67 琴弦共鳴（踏板下才有）
        SettingDiagramGraphic.Motif.Books,       // 68 開發者選項
    };

    /// <summary>
    /// 畫出這一項在調的東西。
    /// </summary>
    /// <remarks>
    /// 兩種墨：場景用暗的，**這一項會動到的那一塊**用亮金。判定線高度是一條暗的
    /// 軌道加一條金色的判定線，音符厚度是同一條暗軌道加一顆金色的音符 —— 金色就是
    /// 這句話的主詞。少了這條規則，一張軌道的示意圖只能說「和軌道有關」，而一半的
    /// 設定都和軌道有關。
    ///
    /// 值不在圖上：格子底下那一行已經寫了，而且寫得比畫出來的刻度準。
    /// </remarks>
    private void PaintDiagram(SettingDiagramGraphic diagram, int index)
    {
        if (diagram == null) return;
        diagram.Set(index >= 0 && index < Motifs.Length
            ? Motifs[index]
            : SettingDiagramGraphic.Motif.Generic);
        diagram.Paint(SettingsUiKit.MutedText, SettingsUiKit.GoldBright);
    }

    // ------------------------------------------------------------------
    // 展開
    // ------------------------------------------------------------------

    private void OpenTile(int index)
    {
        TileView tile = FindTile(index);
        if (tile == null || openCard == null) return;
        UiSfx.Open();
        openTile = index;
        FillOpenCard(index);

        Rect from = LocalRect(tile.Root);
        var to = new Rect(0f, 0f, CardOpenWidth, CardOpenHeight);
        if (tileRoutine != null) StopCoroutine(tileRoutine);
        tileRoutine = StartCoroutine(AnimateCard(from, to, true));
    }

    private void CloseTile(bool animate)
    {
        if (openTile < 0 || openCard == null) return;
        int index = openTile;
        openTile = -1;
        if (tileRoutine != null) StopCoroutine(tileRoutine);

        if (!animate)
        {
            openCard.gameObject.SetActive(false);
            if (openScrim != null) openScrim.gameObject.SetActive(false);
            return;
        }

        UiSfx.Close();
        TileView tile = FindTile(index);
        Rect to = tile != null ? LocalRect(tile.Root) : new Rect(0f, 0f, TileWidth, TileHeight);
        var from = new Rect(openCard.anchoredPosition.x, openCard.anchoredPosition.y,
            openCard.sizeDelta.x, openCard.sizeDelta.y);
        tileRoutine = StartCoroutine(AnimateCard(from, to, false));
    }

    /// <summary>
    /// 從那一格長到卡片的大小，或是縮回去。
    /// </summary>
    /// <remarks>
    /// 位置和大小一起補間，所以它看起來是**同一塊東西**在長大，不是一塊消失、另
    /// 一塊出現。卡片裡的字晚一點才進來（淡入比移動短），不然字會跟著一起拉長，
    /// 那一眼就會讀成「被拉歪的畫面」。
    /// </remarks>
    private IEnumerator AnimateCard(Rect from, Rect to, bool opening)
    {
        if (openScrim != null)
        {
            openScrim.gameObject.SetActive(true);
            openScrim.transform.SetAsLastSibling();
        }
        openCard.gameObject.SetActive(true);
        openCard.transform.SetAsLastSibling();

        float scrimFrom = openScrim != null ? openScrim.color.a : 0f;
        float scrimTo = opening ? 0.62f : 0f;
        openCardGroup.alpha = opening ? 0.2f : 1f;

        float elapsed = 0f;
        while (elapsed < TileMoveSeconds)
        {
            elapsed += Time.unscaledDeltaTime;
            float k = Ease(elapsed / TileMoveSeconds);
            openCard.anchoredPosition = new Vector2(Mathf.Lerp(from.x, to.x, k), Mathf.Lerp(from.y, to.y, k));
            openCard.sizeDelta = new Vector2(Mathf.Lerp(from.width, to.width, k),
                Mathf.Lerp(from.height, to.height, k));
            openCardGroup.alpha = opening ? Mathf.Lerp(0.2f, 1f, Mathf.Clamp01(k * 1.6f))
                : Mathf.Lerp(1f, 0f, Mathf.Clamp01(k * 1.3f));
            if (openScrim != null)
            {
                Color colour = openScrim.color;
                colour.a = Mathf.Lerp(scrimFrom, scrimTo, k);
                openScrim.color = colour;
            }
            yield return null;
        }

        openCard.anchoredPosition = new Vector2(to.x, to.y);
        openCard.sizeDelta = new Vector2(to.width, to.height);
        openCardGroup.alpha = opening ? 1f : 0f;
        if (openScrim != null)
        {
            Color done = openScrim.color;
            done.a = scrimTo;
            openScrim.color = done;
            if (!opening) openScrim.gameObject.SetActive(false);
        }
        if (!opening) openCard.gameObject.SetActive(false);
        tileRoutine = null;
    }

    private void FillOpenCard(int index)
    {
        if (openCard == null || index < 0 || index >= settings.Length) return;
        SettingData setting = settings[index];
        RowKind kind = ResolveRowKind(setting);
        SettingsUiKit.SetText(cardTitle, setting.title);
        SettingsUiKit.SetText(cardValue, TileHintText(index));
        PaintDiagram(cardDiagram, index);

        bool stepper = kind != RowKind.Action;
        if (cardMinus != null) cardMinus.gameObject.SetActive(stepper);
        if (cardPlus != null) cardPlus.gameObject.SetActive(stepper);
        if (cardValue != null) cardValue.gameObject.SetActive(stepper);
        if (cardAction != null) cardAction.gameObject.SetActive(!stepper);
        if (!stepper) SettingsUiKit.SetText(cardActionLabel, ActionCaption(index));
        if (kind == RowKind.Number)
        {
            float epsilon = Mathf.Max(0.0001f, setting.step * 0.25f);
            if (cardMinus != null) cardMinus.interactable = setting.value > setting.min + epsilon;
            if (cardPlus != null) cardPlus.interactable = setting.value < setting.max - epsilon;
        }
        else
        {
            if (cardMinus != null) cardMinus.interactable = true;
            if (cardPlus != null) cardPlus.interactable = true;
        }

        SettingsUiKit.SetText(cardHint,
            kind == RowKind.Action
                ? Localize.T("按下去就會執行", "按下去就会执行", "Runs when pressed")
                : kind == RowKind.Switch
                    ? Localize.T("左右任一邊都會切換", "左右任一边都会切换", "Either side toggles")
                    : Localize.T("按住可以連續調", "按住可以连续调", "Hold to repeat"));
    }

    private void StepOpenTile(int direction)
    {
        if (openTile < 0) return;
        if (settings[openTile].isAction) return;
        UiSfx.Tick();
        StepSetting(openTile, direction);
    }

    private void RunOpenTile()
    {
        if (openTile < 0) return;
        int index = openTile;
        // 先收卡片再動作：有些動作會換畫面（曲庫管理就會），卡片留在上面會蓋住它。
        CloseTile(true);
        UiSfx.Select();
        RunSettingAction(index);
    }

    // ------------------------------------------------------------------
    // 鍵盤（MIDI）
    // ------------------------------------------------------------------

    /// <summary>現在攤開的是方塊版面嗎。</summary>
    private bool TileModeShowing =>
        screenMode == ScreenMode.Page && openCategory.HasValue && tileMode && tiles.Count > 0;

    /// <summary>
    /// 鍵盤的游標就是那張卡片。
    /// </summary>
    /// <remarks>
    /// 方塊版面沒有「一列一列的高光」可以搬 —— 真要做就得再畫一套格子游標，而那
    /// 一套只有鍵盤看得到。既然按下去本來就會長出一張卡片，就讓卡片當游標：往下
    /// 一格，卡片換成下一項的內容，**卡片不關**。關掉再開一次會讓人以為自己退出
    /// 了這一層。
    /// </remarks>
    private void MoveTileFocus(int delta)
    {
        if (tiles.Count == 0 || delta == 0) return;
        int at = -1;
        for (int i = 0; i < tiles.Count; i++)
            if (tiles[i] != null && tiles[i].Index == openTile) { at = i; break; }
        at = at < 0 ? (delta > 0 ? 0 : tiles.Count - 1)
                    : ((at + delta) % tiles.Count + tiles.Count) % tiles.Count;
        int index = tiles[at].Index;

        if (openTile >= 0 && openCard != null && openCard.gameObject.activeSelf)
        {
            openTile = index;
            FillOpenCard(index);
            UiSfx.Move();
            return;
        }
        OpenTile(index);
    }

    private void StepTileFocus(int direction)
    {
        if (openTile < 0)
        {
            if (tiles.Count > 0) OpenTile(tiles[0].Index);
            return;
        }
        if (settings[openTile].isAction) RunOpenTile();
        else StepOpenTile(direction);
    }

    private TileView FindTile(int index)
    {
        for (int i = 0; i < tiles.Count; i++)
            if (tiles[i] != null && tiles[i].Index == index) return tiles[i];
        return null;
    }

    /// <summary>某一格在「卡片住的那一層」裡的位置和大小。</summary>
    /// <remarks>
    /// 不能直接讀格子的 anchoredPosition：它住在會捲動的內容裡，而卡片住在不動的
    /// 那一層。兩邊的座標系不同，差的正是捲到哪裡。用世界座標轉一次才對得上。
    /// </remarks>
    private Rect LocalRect(RectTransform rect)
    {
        var parent = openCard != null ? openCard.parent as RectTransform : null;
        if (rect == null || parent == null) return new Rect(0f, 0f, TileWidth, TileHeight);
        var corners = new Vector3[4];
        rect.GetWorldCorners(corners);
        Vector2 min = parent.InverseTransformPoint(corners[0]);
        Vector2 max = parent.InverseTransformPoint(corners[2]);
        return new Rect((min.x + max.x) * 0.5f, (min.y + max.y) * 0.5f, max.x - min.x, max.y - min.y);
    }

    private static float Ease(float t)
    {
        t = Mathf.Clamp01(t);
        return t * t * (3f - 2f * t);
    }

    // ------------------------------------------------------------------
    // 兩種版面
    // ------------------------------------------------------------------

    private void ToggleTileMode()
    {
        SetTileMode(!tileMode, true);
    }

    private void SetTileMode(bool tilesOn, bool animate)
    {
        tileMode = tilesOn;
        PlayerPrefs.SetInt(TileModeKey, tilesOn ? 1 : 0);
        if (!tilesOn) CloseTile(false);
        ApplyTileMode(animate);
        RefreshChrome();
    }

    /// <summary>照目前的狀態決定哪一份看得見。</summary>
    private void ApplyTileMode(bool animate)
    {
        bool detail = openCategory.HasValue && screenMode == ScreenMode.Page;
        // 用琴打開的話這一層換成轉盤，方塊和清單都不出場（見 ReelShowing）。
        bool wantReel = detail && ReelShowing;
        bool wantTiles = detail && !wantReel && tileMode;
        bool wantList = detail && !wantReel && !tileMode;

        if (settingsTileHost != null) settingsTileHost.SetActive(wantTiles);
        if (settingsListHost != null) settingsListHost.SetActive(wantList);
        if (settingsReelHost != null) settingsReelHost.SetActive(wantReel);
        if (!detail || wantReel) CloseTile(false);

        if (!animate) return;
        // 發牌要等格子真的被打開之後才開始 —— 建格子的時候這一層還是關著的，
        // 關著的物件上啟動的協程不會跑。
        if (wantTiles && tiles.Count > 0) StartCoroutine(DealTiles());
        // 換版面是一次交接，不是兩個畫面各自淡入淡出：接手的那一份從 0 升到 1，
        // 走的那一份已經關掉了，所以只需要一條曲線。
        CanvasGroup entering = wantTiles ? tileGroup : wantList ? listGroup
            : wantReel ? reelGroup : null;
        if (entering != null)
        {
            entering.alpha = 0f;
            StartCoroutine(FadeGroup(entering, 1f, TileFadeSeconds));
        }
    }
}
