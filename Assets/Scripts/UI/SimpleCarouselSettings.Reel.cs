using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 設定頁的轉盤版面：用琴把設定叫出來時看到的那一份。
/// </summary>
/// <remarks>
/// **為什麼要第三種版面。** 方塊版面是一牆格子，而琴上沒有「往右上那一格」這種
/// 動作 —— 只有往左、往右。一牆格子配上「左右各走一格」的操作，等於要玩家自己在
/// 腦子裡把二維的牆攤成一條線，而且攤的方式還得和程式的順序一樣。
///
/// 轉盤把那條線畫出來：中間那張是現在這一項，兩邊是上一項和下一項，手往哪邊刷就
/// 往哪邊走。這和選曲畫面是同一件事、同一個手勢，所以不必學第二次。
///
/// **兩層，而且左右永遠是那個大動作。**
/// 瀏覽時左右＝換一項、中間＝進入；進入之後左右＝調小調大、中間＝完成。
/// 兩層的左右都是「刷過去」，差別只在它作用在什麼上面，所以同一個手勢不會在同一層
/// 裡有兩個意思 —— 原本的版面是左右換項、中間調值，於是調值永遠只能一下一下點，
/// 刷不動。
///
/// **滑鼠照樣能用**（側邊兩張卡片、中間的 ◀ ▶ 和「完成」都是按鈕）：用琴打開之後
/// 順手抓滑鼠是很正常的事，那一刻畫面不該變成不能點的東西。用滑鼠打開設定則完全
/// 看不到這一份，見 <see cref="ReelShowing"/>。
/// </remarks>
public partial class SimpleCarouselSettings
{
    private const float ReelCardWidth = 560f;
    private const float ReelCardHeight = 392f;
    private const float ReelSideWidth = 304f;
    private const float ReelSideHeight = 214f;

    /// <summary>中間那張和旁邊那張的間距（也是滑動一格的距離）。</summary>
    private const float ReelSlotSpacing = 470f;

    /// <summary>滑一格要多久。比方塊版面的 0.22 短：這個動作會連著做。</summary>
    private const float ReelSlideSeconds = 0.13f;

    /// <summary>旁邊那兩張有多淡。瀏覽時看得清楚，調整時退得更遠。</summary>
    private const float ReelSideAlphaBrowse = 0.52f;
    private const float ReelSideAlphaAdjust = 0.18f;

    private sealed class ReelCard
    {
        public RectTransform Root;
        public CanvasGroup Group;
        public SettingDiagramGraphic Diagram;
        public TextMeshProUGUI Title;
        public TextMeshProUGUI Value;
        public Button Button;
    }

    private sealed class ReelItem
    {
        public int Index;
        public SettingsGroup Group;
    }

    private GameObject settingsReelHost;
    private CanvasGroup reelGroup;
    private RectTransform reelRow;
    private ReelCard reelLeft;
    private ReelCard reelCentre;
    private ReelCard reelRight;
    private TextMeshProUGUI reelGroupLabel;
    private TextMeshProUGUI reelPositionLabel;
    private TextMeshProUGUI reelHint;
    private Button reelMinus;
    private Button reelPlus;
    private Button reelDone;
    private Button reelAction;
    private TextMeshProUGUI reelActionLabel;
    private readonly List<ReelItem> reelItems = new List<ReelItem>(32);
    private int reelFocus;
    private bool reelAdjusting;
    private Coroutine reelSlide;

    /// <summary>這一次的設定是用琴鍵叫出來的。</summary>
    /// <remarks>
    /// 記的是**怎麼打開的**，不是輸入模式：琴接著的人也可能只是用滑鼠按了那顆鈕，
    /// 那一刻他的手在滑鼠上，轉盤對他只是個比較難點的版面。
    /// </remarks>
    private bool openedFromKeys;

    /// <summary>琴鍵在設定頁上現在是哪一層的意思。區域條靠它決定要印什麼。</summary>
    public enum SettingsKeyStage
    {
        /// <summary>大項清單：左右換一類、中間進入。</summary>
        Menu,
        /// <summary>清單或方塊版面：左右換一項、中間調值。</summary>
        List,
        /// <summary>轉盤、瀏覽中：左右換一項、中間進入。</summary>
        ReelBrowse,
        /// <summary>轉盤、調整中：左右調小調大、中間完成。</summary>
        ReelAdjust,
    }

    public SettingsKeyStage KeyStage =>
        CategoryMenuShowing ? SettingsKeyStage.Menu
        : !ReelShowing ? SettingsKeyStage.List
        : reelAdjusting ? SettingsKeyStage.ReelAdjust
        : SettingsKeyStage.ReelBrowse;

    /// <summary>現在攤開的是轉盤版面嗎。</summary>
    private bool ReelShowing =>
        openedFromKeys && screenMode == ScreenMode.Page && openCategory.HasValue &&
        reelItems.Count > 0;

    /// <summary>游標停在哪一項（settings 的索引）。-1 ＝ 這一類是空的。</summary>
    private int ReelIndex =>
        reelFocus >= 0 && reelFocus < reelItems.Count ? reelItems[reelFocus].Index : -1;

    // ------------------------------------------------------------------
    // 建構
    // ------------------------------------------------------------------

    private void BuildReelScreen(RectTransform parent)
    {
        RectTransform host = SettingsUiKit.CreateRect("ReelHost", parent);
        host.anchorMin = new Vector2(0f, 0f);
        host.anchorMax = new Vector2(1f, 1f);
        host.offsetMin = new Vector2(0f, 40f);
        host.offsetMax = new Vector2(0f, -132f);
        reelGroup = host.gameObject.AddComponent<CanvasGroup>();
        settingsReelHost = host.gameObject;

        reelGroupLabel = SettingsUiKit.CreateLabel(host, "Group", 22f, SettingsUiKit.MutedText,
            TextAlignmentOptions.Center);
        reelGroupLabel.characterSpacing = 6f;
        SettingsUiKit.Place(reelGroupLabel.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -6f), new Vector2(900f, 32f));

        // 三張卡片住在同一個 row 上，滑動就是搬這個 row。各自搬的話，三張的
        // 起點不同、曲線也要各算一次，而它們本來就是一起動的。
        reelRow = SettingsUiKit.CreateRect("Row", host);
        reelRow.anchorMin = reelRow.anchorMax = new Vector2(0.5f, 0.5f);
        reelRow.pivot = new Vector2(0.5f, 0.5f);
        reelRow.sizeDelta = Vector2.zero;
        reelRow.anchoredPosition = new Vector2(0f, 28f);

        reelLeft = BuildReelCard("Previous", ReelSideWidth, ReelSideHeight, -ReelSlotSpacing);
        reelRight = BuildReelCard("Next", ReelSideWidth, ReelSideHeight, ReelSlotSpacing);
        reelCentre = BuildReelCard("Current", ReelCardWidth, ReelCardHeight, 0f);
        // 中間那張最後建：它比旁邊的大，兩邊的邊緣要被它壓過去。
        reelCentre.Root.SetAsLastSibling();

        reelLeft.Button.onClick.AddListener(() => ReelCardPressed(-1));
        reelRight.Button.onClick.AddListener(() => ReelCardPressed(1));
        reelCentre.Button.onClick.AddListener(ToggleReelAdjust);

        reelMinus = SettingsUiKit.CreateButton(reelCentre.Root, "Minus", SettingsUiKit.Tone.Lacquer,
            SettingsGlyph.Shape.ChevronLeft, null, 0f, new Vector2(84f, 84f), out _, out _);
        SettingsUiKit.Place((RectTransform)reelMinus.transform, new Vector2(0f, 0.5f),
            new Vector2(0f, 0.5f), new Vector2(26f, -14f), new Vector2(84f, 84f));
        reelMinus.onClick.AddListener(() => StepReelValue(-1));

        reelPlus = SettingsUiKit.CreateButton(reelCentre.Root, "Plus", SettingsUiKit.Tone.Lacquer,
            SettingsGlyph.Shape.ChevronRight, null, 0f, new Vector2(84f, 84f), out _, out _);
        SettingsUiKit.Place((RectTransform)reelPlus.transform, new Vector2(1f, 0.5f),
            new Vector2(1f, 0.5f), new Vector2(-26f, -14f), new Vector2(84f, 84f));
        reelPlus.onClick.AddListener(() => StepReelValue(1));

        reelAction = SettingsUiKit.CreateButton(reelCentre.Root, "Run", SettingsUiKit.Tone.Accent,
            SettingsGlyph.Shape.Play, "", 24f, new Vector2(300f, 68f), out reelActionLabel, out _);
        SettingsUiKit.Place((RectTransform)reelAction.transform, new Vector2(0.5f, 0f),
            new Vector2(0.5f, 0f), new Vector2(0f, 64f), new Vector2(300f, 68f));
        reelAction.onClick.AddListener(RunReelItem);

        reelDone = SettingsUiKit.CreateButton(reelCentre.Root, "Done", SettingsUiKit.Tone.Accent,
            null, Localize.T("完成", "完成", "Done"), 22f, new Vector2(180f, 52f), out _, out _);
        // 和說明文字錯開：說明永遠在最底下那一條（22–52），這顆在它上面。
        // 兩個都 pivot 在下緣，位置寫同一個數字就會疊在一起。
        SettingsUiKit.Place((RectTransform)reelDone.transform, new Vector2(0.5f, 0f),
            new Vector2(0.5f, 0f), new Vector2(0f, 64f), new Vector2(180f, 52f));
        reelDone.onClick.AddListener(() => SetReelAdjusting(false));

        reelHint = SettingsUiKit.CreateLabel(reelCentre.Root, "Hint", 19f, SettingsUiKit.MutedText,
            TextAlignmentOptions.Center);
        SettingsUiKit.Place(reelHint.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, 22f), new Vector2(ReelCardWidth - 80f, 30f));

        reelPositionLabel = SettingsUiKit.CreateLabel(host, "Position", 20f, SettingsUiKit.Gold,
            TextAlignmentOptions.Center);
        SettingsUiKit.Place(reelPositionLabel.rectTransform, new Vector2(0.5f, 0f),
            new Vector2(0.5f, 0f), new Vector2(0f, 24f), new Vector2(400f, 28f));

        host.gameObject.SetActive(false);
    }

    private ReelCard BuildReelCard(string name, float width, float height, float x)
    {
        var card = new ReelCard();
        Button button = SettingsUiKit.CreateButton(reelRow, "Card" + name,
            SettingsUiKit.Tone.Lacquer, null, null, 0f, new Vector2(width, height), out _, out _);
        card.Button = button;
        card.Root = (RectTransform)button.transform;
        SettingsUiKit.Place(card.Root, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
            new Vector2(x, 0f), new Vector2(width, height));
        card.Group = card.Root.gameObject.AddComponent<CanvasGroup>();

        float scale = width / ReelCardWidth;
        RectTransform diagram = SettingsUiKit.CreateRect("Diagram", card.Root);
        SettingsUiKit.Place(diagram, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -24f * scale), new Vector2(210f * scale, 128f * scale));
        card.Diagram = diagram.gameObject.AddComponent<SettingDiagramGraphic>();
        card.Diagram.raycastTarget = false;

        card.Title = SettingsUiKit.CreateLabel(card.Root, "Title", 30f * scale,
            SettingsUiKit.TextColour, TextAlignmentOptions.Center, FontStyles.Bold);
        card.Title.enableAutoSizing = true;
        card.Title.fontSizeMin = 18f * scale;
        card.Title.fontSizeMax = 30f * scale;
        SettingsUiKit.Place(card.Title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -164f * scale), new Vector2(width - 56f, 48f * scale));

        card.Value = SettingsUiKit.CreateLabel(card.Root, "Value", 34f * scale,
            SettingsUiKit.GoldBright, TextAlignmentOptions.Center, FontStyles.Bold);
        card.Value.enableAutoSizing = true;
        card.Value.fontSizeMin = 18f * scale;
        card.Value.fontSizeMax = 34f * scale;
        SettingsUiKit.Place(card.Value.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, -216f * scale), new Vector2(width - 240f * scale, 56f * scale));
        return card;
    }

    // ------------------------------------------------------------------
    // 內容
    // ------------------------------------------------------------------

    /// <summary>換了一類（或換了語言、或有列被藏起來）就重排一次。</summary>
    private void RebuildReel()
    {
        reelItems.Clear();
        reelAdjusting = false;
        reelFocus = 0;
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
                reelItems.Add(new ReelItem { Index = index, Group = groups[g] });
            }
        }
        RefreshReel();
    }

    private void RefreshReel()
    {
        if (settingsReelHost == null || reelItems.Count == 0) return;
        reelFocus = Mathf.Clamp(reelFocus, 0, reelItems.Count - 1);

        FillReelCard(reelCentre, reelFocus);
        // 只有一項的時候兩邊不畫 —— 繞回去看到自己三次，看起來像壞掉。
        bool many = reelItems.Count > 1;
        reelLeft.Root.gameObject.SetActive(many);
        reelRight.Root.gameObject.SetActive(many);
        if (many)
        {
            FillReelCard(reelLeft, Wrap(reelFocus - 1));
            FillReelCard(reelRight, Wrap(reelFocus + 1));
        }

        float sideAlpha = reelAdjusting ? ReelSideAlphaAdjust : ReelSideAlphaBrowse;
        reelLeft.Group.alpha = sideAlpha;
        reelRight.Group.alpha = sideAlpha;
        // 調整中旁邊那兩張不能按：那一刻左右是「調值」的意思，點旁邊卻會換項，
        // 滑鼠和琴會講出兩件不同的事。
        reelLeft.Group.interactable = !reelAdjusting;
        reelRight.Group.interactable = !reelAdjusting;

        int index = ReelIndex;
        SettingData setting = index >= 0 ? settings[index] : null;
        RowKind kind = setting != null ? ResolveRowKind(setting) : RowKind.Action;
        bool action = kind == RowKind.Action;

        SettingsUiKit.SetText(reelGroupLabel, GetGroupName(reelItems[reelFocus].Group));
        SettingsUiKit.SetText(reelPositionLabel,
            (reelFocus + 1).ToString() + " / " + reelItems.Count.ToString());

        // 動作類沒有值可調，所以它沒有「調整」那一層：進入就是露出那顆執行鈕。
        if (reelMinus != null) reelMinus.gameObject.SetActive(reelAdjusting && !action);
        if (reelPlus != null) reelPlus.gameObject.SetActive(reelAdjusting && !action);
        if (reelAction != null) reelAction.gameObject.SetActive(reelAdjusting && action);
        if (reelDone != null) reelDone.gameObject.SetActive(reelAdjusting && !action);
        if (reelAction != null && action) SettingsUiKit.SetText(reelActionLabel, ActionCaption(index));

        if (reelMinus != null && reelPlus != null && kind == RowKind.Number && setting != null)
        {
            float epsilon = Mathf.Max(0.0001f, setting.step * 0.25f);
            reelMinus.interactable = setting.value > setting.min + epsilon;
            reelPlus.interactable = setting.value < setting.max - epsilon;
        }
        else if (reelMinus != null && reelPlus != null)
        {
            reelMinus.interactable = true;
            reelPlus.interactable = true;
        }

        SettingsUiKit.SetText(reelHint, reelAdjusting
            ? (action
                ? Localize.T("按中間執行", "按中间执行", "Press the middle to run")
                : Localize.T("左右調整　中間完成", "左右调整　中间完成", "Sides adjust · middle done"))
            : Localize.T("左右換一項　中間進入", "左右换一项　中间进入",
                "Sides change item · middle opens"));
    }

    private void FillReelCard(ReelCard card, int position)
    {
        if (card == null || position < 0 || position >= reelItems.Count) return;
        int index = reelItems[position].Index;
        SettingsUiKit.SetText(card.Title, settings[index].title);
        SettingsUiKit.SetText(card.Value, TileHintText(index));
        PaintDiagram(card.Diagram, index);
    }

    private int Wrap(int position)
    {
        int count = reelItems.Count;
        return count <= 0 ? 0 : (position % count + count) % count;
    }

    // ------------------------------------------------------------------
    // 動作
    // ------------------------------------------------------------------

    /// <summary>
    /// 左邊那塊或右邊那塊。
    /// </summary>
    /// <remarks>
    /// <paramref name="listDelta"/> 是**清單方向**（+1 ＝往下一項），因為
    /// <see cref="MoveSettingFocus"/> 的呼叫端是這樣講的：最左邊那塊鍵傳 +1。
    /// 轉盤是橫的，所以要翻過來：手在左邊 ＝ 看左邊那張 ＝ 上一項。和選曲畫面
    /// 一致（那邊左邊那塊也是「上一首」）。
    /// </remarks>
    private void ReelLeftOrRight(int listDelta)
    {
        if (listDelta == 0) return;
        int side = -listDelta;
        if (reelAdjusting) StepReelValue(side);
        else StepReelFocus(side);
    }

    private void StepReelFocus(int side)
    {
        if (reelItems.Count <= 1 || side == 0)
        {
            UiSfx.Denied();
            return;
        }
        reelFocus = Wrap(reelFocus + side);
        UiSfx.Move();
        RefreshReel();
        StartReelSlide(side);
    }

    private void StepReelValue(int side)
    {
        int index = ReelIndex;
        if (index < 0 || side == 0) return;
        if (settings[index].isAction)
        {
            // 動作類在調整層只有一顆執行鈕，左右沒有意義。按下去沒反應比發出
            // 一聲拒絕更難懂。
            UiSfx.Denied();
            return;
        }
        UiSfx.Tick();
        StepSetting(index, side);
        RefreshReel();
    }

    /// <summary>中間那塊：進入，或完成。</summary>
    private void ToggleReelAdjust()
    {
        int index = ReelIndex;
        if (index < 0) return;
        // 動作類進去之後中間那塊就是「執行」，不是再切一次。
        if (reelAdjusting && settings[index].isAction)
        {
            RunReelItem();
            return;
        }
        SetReelAdjusting(!reelAdjusting);
    }

    private void SetReelAdjusting(bool adjusting)
    {
        if (reelAdjusting == adjusting) return;
        reelAdjusting = adjusting;
        if (adjusting) UiSfx.Open();
        else UiSfx.Back();
        RefreshReel();
    }

    private void RunReelItem()
    {
        int index = ReelIndex;
        if (index < 0) return;
        // 先退回瀏覽層再執行：有些動作會換畫面（曲庫管理就會），而回來的時候
        // 停在「調整中」會讓左右變成調值，手一刷就改到別的東西。
        reelAdjusting = false;
        RefreshReel();
        UiSfx.Select();
        RunSettingAction(index);
    }

    /// <summary>點旁邊那張卡片＝往那一邊走一格。</summary>
    private void ReelCardPressed(int side)
    {
        if (reelAdjusting) return;
        StepReelFocus(side);
    }

    /// <summary>
    /// 從剛才那一格滑進來。
    /// </summary>
    /// <remarks>
    /// 內容已經換好了，所以把整排先推到「上一格的位置」再滑回來 —— 看起來就是新的
    /// 那一張從手來的方向移進中間。純淡入做不到這件事：淡入沒有方向，而方向正是這
    /// 個手勢唯一要傳達的東西。
    /// </remarks>
    private void StartReelSlide(int side)
    {
        if (reelRow == null || settingsReelHost == null) return;
        if (reelSlide != null) StopCoroutine(reelSlide);
        if (!settingsReelHost.activeInHierarchy)
        {
            reelRow.anchoredPosition = new Vector2(0f, reelRow.anchoredPosition.y);
            return;
        }
        reelSlide = StartCoroutine(SlideReel(side * ReelSlotSpacing));
    }

    private IEnumerator SlideReel(float from)
    {
        float y = reelRow.anchoredPosition.y;
        float elapsed = 0f;
        while (elapsed < ReelSlideSeconds && reelRow != null)
        {
            elapsed += Time.unscaledDeltaTime;
            reelRow.anchoredPosition =
                new Vector2(Mathf.Lerp(from, 0f, Ease(elapsed / ReelSlideSeconds)), y);
            yield return null;
        }
        if (reelRow != null) reelRow.anchoredPosition = new Vector2(0f, y);
        reelSlide = null;
    }
}
