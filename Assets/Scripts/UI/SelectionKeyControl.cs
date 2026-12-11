using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

/// <summary>
/// 用 MIDI 鍵盤或電腦鍵盤操作選曲與設定，並在畫面下緣畫出每一段鍵現在的作用。
/// </summary>
/// <remarks>
/// **為什麼住在自己的物件上，不掛在選曲面板上。** 打開設定會把選曲面板整個關掉
/// （<c>HideSelectionPanelOnly</c>）—— 掛在上面的話，一進設定這個元件就跟著停了，
/// 而設定正是最需要它的地方。它自己一個常駐物件，每幀決定「現在哪個畫面在前面」，
/// 再把區域條搬過去。
///
/// **滑奏不需要特別處理。** 右半邊每收到一個 note on 就往前一首，所以手指滑過去
/// 自然產生一串 note on，就是一串連續的捲動 —— 和滾輪一格一格轉是同一件事。
/// 特別去偵測「這是不是滑奏」只會多一個會誤判的狀態機，而且慢的滑奏和快的連點
/// 本來就該是同一個結果。
///
/// **為什麼用鍵位不用 MIDI note。** <see cref="MidiNoteToKeyMapper"/> 已經把兩種
/// 裝置配置（28 鍵表、88 鍵中央白鍵表）都收斂成 0–27 的鍵位。照 note 分區的話，
/// 同一段程式在兩種裝置上會切在不同的地方；照鍵位分，「最右邊那個鍵」永遠是 27。
/// </remarks>
[DisallowMultipleComponent]
public sealed class SelectionKeyControl : MonoBehaviour
{
    /// <summary>最高鍵要按多久才切換設定。</summary>
    /// <remarks>
    /// 它同時也在右區裡（右區一路到底）。按一下是往前一首，按住才是開設定 ——
    /// 滑奏掃到最頂端不應該把設定叫出來，而滑奏在每個鍵上停留的時間短一個數量級。
    /// 0.55 秒：比滑奏長一個數量級，又短到不會讓人以為沒反應。
    /// </remarks>
    private const float SettingsHoldSeconds = 0.55f;

    private const int TopKey = KeyZoneBar.KeyCount - 1;

    /// <summary>最右邊幾個鍵專門給「設定」。</summary>
    /// <remarks>
    /// **為什麼要有一塊，而不是只靠按住最高音。** 看不見的手勢等於不存在 ——
    /// 沒人會去猜「按住最右邊那個鍵會開設定」。
    ///
    /// **為什麼這一塊仍然要長按。** 按一下就開的話，**往右滑奏滑到底就會開設定**，
    /// 而滑到底是正常操作。長按把「掃過去」和「停在那裡」分開：滑奏在每個鍵上
    /// 停留的時間比 <see cref="SettingsHoldSeconds"/> 短一個數量級。
    ///
    /// （2026-11-29 起這一塊在**刷鍵途中**照樣前進：刷鍵不看鍵位，只看手的方向，
    /// 而掃過去的那一下不會起手長按。所以原本「往右滑奏的最後兩個鍵不前進」那個
    /// 代價已經沒有了。）
    /// </remarks>
    private const int SettingsZoneFirstKey = 26;

    /// <summary>最左邊幾個鍵專門給「分類」。</summary>
    /// <remarks>
    /// 和右邊的設定區塊對稱，連「要長按」的理由也一樣：**往左滑奏滑到底就會停在
    /// 這裡**，而滑到底是正常操作。長按把「掃過去」和「停在那裡」分開。
    /// </remarks>
    private const int CategoryZoneLastKey = 1;

    /// <summary>中間偏右的一小塊：演奏會 ↔ 練習。</summary>
    /// <remarks>
    /// **為什麼要有自己的位置，不藏在設定裡。** 這是選曲畫面上改得最勤的一個開關
    /// （畫面右上那顆按鈕就是它），而從設定裡翻出來要長按、進清單、再找一項 ——
    /// 滑鼠一下就按得到的東西，用琴要走四步，那等於沒有。
    ///
    /// **為什麼是按一下不是長按。** 兩端的區塊非長按不可，因為滑奏會掃到底；中間
    /// 這一塊在滑奏途中，而滑奏的第一下就會讓轉盤進入轉場，之後整串音都被
    /// <c>AcceptsKeyboardNavigation</c> 擋著 —— 掃過去不會順手切掉模式。
    ///
    /// **為什麼借設定那個酒紅色。** 它和「決定」貼在一起，同一個金色會讓兩塊看起來
    /// 是一塊。而且它做的事和設定、返回是同一種：**換一個地方**，不是在這個地方
    /// 做決定。
    /// </remarks>
    private const int ModeZoneFirstKey = 16;
    private const int ModeZoneLastKey = 18;

    /// <summary>同一個鍵連續觸發的最小間隔，擋住彈跳與重複的 note on。</summary>
    private const float RepeatGuardSeconds = 0.02f;

    /// <summary>每一層的「左邊那塊」都蓋到這個鍵，「右邊那塊」都蓋到那個鍵。</summary>
    /// <remarks>
    /// 刷鍵與連發要走「左／右那一塊」的意思，而每一塊的邊界寫在各層的 Handle*Key
    /// 裡。與其把那些邊界再抄一次（抄了就會走樣），這裡挑兩個**所有層都落在步進
    /// 區塊內**的鍵，照常走同一條分派。瀏覽時 0–1 是長按的分類鍵，所以左邊取 2。
    /// </remarks>
    /// <summary>
    /// 設定頁轉盤版面的中間那一塊（「進入／完成」）。
    /// </summary>
    /// <remarks>
    /// 兩端各 9 格、中間 9 格，和選曲畫面同一套分法。**條子和分派要用同一組數字**：
    /// 分開寫的話，條子上寫著「進入」而按下去是換一項，而這種錯不會報任何東西。
    /// </remarks>
    private const int ReelMiddleFirstKey = 9;
    private const int ReelMiddleLastKey = 17;

    private const int LeftStepKey = 2;
    private const int RightStepKey = 25;

    // ── 刷鍵 ＝ 拖曳 ─────────────────────────────────────────────────
    // 刷過去的時候每一下都照它落在哪一塊做事，這件事本身就是錯的：往右刷一遍會
    // 先往回捲七格，再在中間那塊**按下決定**。所以刷鍵不看鍵位，只看手的方向。
    //
    // **方向是反的，和觸控一樣。** 手往右刷＝把名單往右拖＝看到的是前面的曲子。
    // 剛好和區域條對得上：往右刷一定是從左邊那塊起手，而左邊那塊就是「上一首」。
    // 所以同一個手勢從頭到尾都是同一個方向，不會在中途改變意思。

    /// <summary>上一下按鍵之後多久以內算同一次刷鍵。</summary>
    /// <remarks>
    /// 刷奏在每個鍵上停留約 15～80ms。0.15 秒放得過整段刷鍵，又短到「刷完停手、
    /// 再去點中間那塊」不會被當成刷鍵的延續。
    /// </remarks>
    private const float SweepWindowSeconds = 0.15f;

    /// <summary>一次最多跨幾個鍵還算刷鍵。</summary>
    /// <remarks>
    /// 擋住「兩隻手按在兩端」這種不是刷鍵的同時按。刷鍵一次一鍵，和弦最多差幾個。
    /// </remarks>
    private const int SweepMaxLeap = 4;

    // ── 按住連發 ─────────────────────────────────────────────────────
    // 名單有幾百首，一下一格的話刷鍵是唯一的快速方式，而刷鍵一次只有 28 格。
    // 按住一個步進鍵就連發，和任何清單介面一樣。**只有步進鍵連發**：決定、切模式、
    // 進入某一類連發出去是災難，兩端的長按鍵也不連發（那是另一個手勢）。

    /// <summary>按住多久開始連發。</summary>
    /// <remarks>
    /// 比 <see cref="SettingsHoldSeconds"/> 短，但那兩個不會撞到：長按鍵不連發。
    /// 0.34 秒短到按住就有反應，又長到正常的一下（80～200ms）不會多走一格。
    /// </remarks>
    private const float RepeatDelaySeconds = 0.34f;

    /// <summary>連發的間隔，以及按久之後加速到多快。</summary>
    private const float RepeatIntervalSeconds = 0.1f;
    private const float RepeatFastIntervalSeconds = 0.05f;
    private const float RepeatAccelAfterSeconds = 1.2f;

    /// <summary>移動（上一首／下一首／上下選）的光：暗一階的黃銅。</summary>
    /// <remarks>
    /// **只有兩個顏色，因為只有兩種角色。** 瀏覽是「移動／決定」，設定是「移動／改值」——
    /// 兩個畫面其實是同一組語意。第一版給了三個顏色（亮綠、亮金、亮藍），那是街機的
    /// 配色，和這個遊戲的深紅絨布＋金完全不同家；而且多出來的那個顏色沒有對應到任何
    /// 多出來的意思。
    ///
    /// 色票取自 <see cref="ClassicalBookUITheme"/>（整個遊戲共用的那一組），不自己發明：
    /// 移動是把 Gold 壓暗的黃銅，作用就是 Gold 本身。兩者同一個色相、差在明度 ——
    /// 分得出來，又不會有一塊跳出畫面。
    /// </remarks>
    private static readonly Color MoveGlow = new Color(0.46f, 0.31f, 0.12f, 1f);

    /// <summary>作用（決定／開始練習／改值）的光：直接用主題的金。</summary>
    private static readonly Color ActGlow = ClassicalBookUITheme.Gold;

    /// <summary>設定／返回那一塊：主題的酒紅。和兩個金色分得開，又還在同一組色票裡。</summary>
    private static readonly Color SettingsGlow = new Color(0.46f, 0.12f, 0.11f, 1f);

    /// <remarks>
    /// 設定有兩個模式，因為設定有兩層：停在大項清單上的時候中間那幾塊鍵是「選定」，
    /// 進到一類裡面才是「調小／調大」。印著「調大」卻在清單上按不出任何變化，比沒
    /// 有字還糟 —— 區域條說的必須是按下去真的會發生的事。
    /// </remarks>
    private enum Mode { Browse, Settings, SettingsMenu, Practice, Category, Book, Library }

    private static SelectionKeyControl instance;

    private SongSelectionManager selection;
    private GameObject selectionPanel;
    private KeyZoneBar bar;
    private Mode mode = Mode.Browse;
    private bool zonesBuilt;

    /// <summary>曲庫管理那一層，游標停在哪一種控制項上。換了就要重畫條子。</summary>
    private RuntimeSongLibraryPanel.FocusKind libraryFocus;
    /// <summary>設定頁現在是哪一層（轉盤的瀏覽／調整要印不一樣的字）。</summary>
    private SimpleCarouselSettings.SettingsKeyStage settingsStage =
        SimpleCarouselSettings.SettingsKeyStage.List;

    /// <summary>現在訂閱著的那一個管理器。</summary>
    /// <remarks>
    /// 以前這裡是一個 <c>bool subscribed</c>。問題是這個管理器**會死也會換人**：
    /// * 場景裡那一份和 <c>InputManager</c> 同一個物件，掛在 <c>GameplayRoot</c>
    ///   底下，而選曲畫面把那個 root 關掉 —— 關著的物件不是 null，只是不跑。
    /// * <c>GameManager.EnsureMIDIInputManagerEnabled(false)</c> 會把整個物件
    ///   Destroy 掉（輸入模式切回電腦鍵盤時）。
    ///
    /// 一個 bool 記不住「訂的是誰」：綁上去一次之後就永遠是 true，對方死了也不會
    /// 重訂，鍵盤按下去就是一點反應都沒有。改成記得是哪一個，每幀檢查它還活著嗎。
    /// </remarks>
    private MIDIInputManager boundManager;

    /// <summary>第一次綁定時印一行，出問題時才分得出是哪一段斷掉。</summary>
    private static bool bindLogged;

    private readonly bool[] keyDown = new bool[KeyZoneBar.KeyCount];

    /// <summary>鍵道 → 實體按鍵。和遊玩時用的是同一份對照表（botton_setting.json）。</summary>
    private Key[] laneKeys;
    private readonly float[] lastTrigger = new float[KeyZoneBar.KeyCount];
    private float topKeyHeldSince = -1f;
    private bool holdIsCategory;
    private int lastPressedKey = -1;
    private float lastPressedAt = -1f;
    private int repeatKey = -1;
    private float repeatHeldSince = -1f;
    private float repeatNextAt = -1f;
    private readonly List<KeyZoneBar.Zone> zones = new List<KeyZoneBar.Zone>(4);

    public static SelectionKeyControl Attach(SongSelectionManager manager, GameObject panel)
    {
        if (manager == null || panel == null) return null;
        if (instance == null)
        {
            var go = new GameObject("SelectionKeyControl");
            instance = go.AddComponent<SelectionKeyControl>();
        }
        instance.selection = manager;
        instance.selectionPanel = panel;
        return instance;
    }

    private void OnDisable()
    {
        Unsubscribe();
        for (int i = 0; i < keyDown.Length; i++) keyDown[i] = false;
        topKeyHeldSince = -1f;
    }

    private void Update()
    {
        using var _hp = HitchProbe.Measure("selKeys");
        // 每幀確認自己還綁在一個**活著**的管理器上。不是只在一開始綁一次：管理器
        // 會因為 GameplayRoot 被關掉而停擺，也會被 GameManager 直接 Destroy。
        if (boundManager == null || !boundManager.isActiveAndEnabled)
        {
            Unsubscribe();
            EnsureMidiManager();
            Subscribe();
        }

        var settings = SimpleCarouselSettingsRef();
        bool settingsOpen = settings != null && settings.SettingsOpen;
        PracticeRoomScreen practice = PracticeRoomScreen.Instance;
        bool practiceOpen = practice != null && practice.IsOpen;
        bool selectionOpen = selectionPanel != null && selectionPanel.activeInHierarchy;
        // 樂譜書是按下「決定」之後蓋上來的那一層，選難度就在它上面發生。
        bool bookOpen = SongScoreBookOverlay.IsOpen;
        // 曲庫管理是從設定頁叫出來、蓋在設定清單上面的一扇窗。它開著的時候琴鍵全部
        // 歸它 —— 不然按下去移動的是背後那張清單，窗上看起來完全沒反應。
        bool libraryOpen = RuntimeSongLibraryPanel.KeyboardReady;

        if (bar == null) bar = KeyZoneBar.Ensure();

        // 這幾張卡開著的時候整支讓開。MIDI 那條路在 MidiInputManager 就被攔掉了
        // （Feed 完直接 return，事件不會發出來），但電腦鍵盤是這裡自己去問
        // Keyboard.current 的，繞過那一關 —— 不讓開的話，刷鍵時順手打字會移動
        // 背後那張設定清單。條子也要收起來：那一刻按下去的意思由那張卡決定。
        //
        // 開場那兩張卡（選語言、報上名來）也在這裡面，而且「報上名來」是最嚴重的
        // 一個：那張卡上有一個**文字輸入框**，打名字的每一個字母同時也是這裡的一
        // 個鍵道，於是打一個名字就把背後的選曲清單翻過好幾首。
        if (MidiSweepCalibrationOverlay.IsOpen || LanguageChoiceCard.IsOpen ||
            PlayerProfileCard.IsOpen)
        {
            bar.SetVisible(false);
            bar.SetPressedKeys(null);
            CancelRepeat();
            return;
        }

        // 沒有畫面在聽的時候就收起來。條子說的是「現在按下去會發生什麼」——
        // 沒有人在聽的時候它說的就是假話。
        if (!settingsOpen && !practiceOpen && !selectionOpen && !bookOpen && !libraryOpen)
        {
            bar.SetVisible(false);
            bar.SetPressedKeys(null);
            CancelRepeat();
            return;
        }
        bar.SetVisible(true);

        // 由上往下問：曲庫管理那扇窗蓋在設定上面，設定又蓋在任何畫面之上；
        // 練習室和選曲互斥。
        bool categoryOpen = selectionOpen && selection != null && selection.CategoryMenuOpen;
        Mode want = libraryOpen ? Mode.Library
                  : settingsOpen ? (settings.SettingsMenuShowing ? Mode.SettingsMenu : Mode.Settings)
                  : practiceOpen ? Mode.Practice
                  : bookOpen ? Mode.Book
                  : categoryOpen ? Mode.Category
                  : Mode.Browse;
        // 曲庫管理那一層，中間兩塊鍵的意思會隨游標停在什麼上面而變（按鈕／數字／
        // 文字），所以那一層也要在游標換種類時重畫條子。
        RuntimeSongLibraryPanel.FocusKind focusKind = libraryOpen
            ? RuntimeSongLibraryPanel.CurrentFocusKind
            : RuntimeSongLibraryPanel.FocusKind.None;
        // 設定頁的轉盤版面也會換意思（瀏覽時左右是換一項，調整時是調值），所以它
        // 和曲庫那扇窗一樣要進重畫條件裡。
        SimpleCarouselSettings.SettingsKeyStage stage = settingsOpen
            ? settings.KeyStage
            : SimpleCarouselSettings.SettingsKeyStage.List;
        if (want != mode || focusKind != libraryFocus || stage != settingsStage || !zonesBuilt)
        {
            // 換層了就停止連發：按住的那個鍵在新的一層通常是別的意思，而手還沒放開。
            if (want != mode || stage != settingsStage) CancelRepeat();
            mode = want;
            libraryFocus = focusKind;
            settingsStage = stage;
            BuildZones();
            zonesBuilt = true;
        }

        PollComputerKeyboard();
        bar.SetPressedKeys(IsKeyDown);
        UpdateHoldRepeat();

        if (topKeyHeldSince >= 0f && Time.unscaledTime - topKeyHeldSince >= SettingsHoldSeconds)
        {
            topKeyHeldSince = -1f;
            // 右邊那一塊在每一層的意思都是「退出這一層」，而不是固定去開設定。
            // 分類抽屜拉下來的時候條子上寫著「返回」，按下去卻是把設定叫出來 ——
            // 那是上一版的實際行為，條子說的和發生的事不是同一件。
            if (holdIsCategory) ToggleCategoryMenu();
            else if (mode == Mode.Library) RuntimeSongLibraryPanel.CloseFromKeyboard();
            else if (mode == Mode.Book) SongScoreBookOverlay.CloseFromKeyboard();
            else if (mode == Mode.Category) CloseCategoryMenu();
            else ToggleSettings();
        }
    }

    // ------------------------------------------------------------------

    private void BuildZones()
    {
        if (bar == null) return;
        zones.Clear();
        if (mode == Mode.Practice)
        {
            // 和瀏覽同一套手勢，只是作用在練習室的曲目清單上 —— 兩個畫面做的是
            // 同一件事（挑一首、開始），手不該重學。
            zones.Add(new KeyZoneBar.Zone(0, 8, Localize.T("◀ 上一首", "◀ 上一首", "◀ PREV"), MoveGlow));
            zones.Add(new KeyZoneBar.Zone(9, ModeZoneFirstKey - 1,
                Localize.T("開始練習", "开始练习", "START"), ActGlow));
            zones.Add(new KeyZoneBar.Zone(ModeZoneFirstKey, ModeZoneLastKey,
                Localize.T("演奏會", "演奏会", "RECITAL"), SettingsGlow));
            zones.Add(new KeyZoneBar.Zone(ModeZoneLastKey + 1, SettingsZoneFirstKey - 1,
                Localize.T("下一首 ▶", "下一首 ▶", "NEXT ▶"), MoveGlow));
            zones.Add(new KeyZoneBar.Zone(SettingsZoneFirstKey, TopKey,
                Localize.T("設定（長按）", "设定（长按）", "SETTINGS (HOLD)"), SettingsGlow));
        }
        else if (mode == Mode.Browse)
        {
            // 左右兩塊故意比中間大：捲動是這個畫面最常做的事，而且滑奏需要一段
            // 夠長的跑道才順手。
            zones.Add(new KeyZoneBar.Zone(0, CategoryZoneLastKey,
                Localize.T("分類（長按）", "分类（长按）", "GENRE (HOLD)"), SettingsGlow));
            zones.Add(new KeyZoneBar.Zone(CategoryZoneLastKey + 1, 8,
                Localize.T("◀ 上一首", "◀ 上一首", "◀ PREV"), MoveGlow));
            zones.Add(new KeyZoneBar.Zone(9, ModeZoneFirstKey - 1,
                Localize.T("決定", "决定", "OK"), ActGlow));
            zones.Add(new KeyZoneBar.Zone(ModeZoneFirstKey, ModeZoneLastKey,
                Localize.T("模式", "模式", "MODE"), SettingsGlow));
            zones.Add(new KeyZoneBar.Zone(ModeZoneLastKey + 1, SettingsZoneFirstKey - 1,
                Localize.T("下一首 ▶", "下一首 ▶", "NEXT ▶"), MoveGlow));
            zones.Add(new KeyZoneBar.Zone(SettingsZoneFirstKey, TopKey,
                Localize.T("設定（長按）", "设定（长按）", "SETTINGS (HOLD)"), SettingsGlow));
        }
        else if (mode == Mode.Book)
        {
            // 紙條是直的一疊，所以照設定清單那一套：左邊往下、右邊往上。低音在
            // 左、清單的下方也在左，手和眼看到的是同一個方向。
            zones.Add(new KeyZoneBar.Zone(0, 8,
                Localize.T("▼ 下一個難度", "▼ 下一个难度", "▼ NEXT"), MoveGlow));
            zones.Add(new KeyZoneBar.Zone(9, 17, Localize.T("開始", "开始", "START"), ActGlow));
            zones.Add(new KeyZoneBar.Zone(18, SettingsZoneFirstKey - 1,
                Localize.T("▲ 上一個難度", "▲ 上一个难度", "▲ PREV"), MoveGlow));
            zones.Add(new KeyZoneBar.Zone(SettingsZoneFirstKey, TopKey,
                Localize.T("返回（長按）", "返回（长按）", "BACK (HOLD)"), SettingsGlow));
        }
        else if (mode == Mode.Category)
        {
            zones.Add(new KeyZoneBar.Zone(0, 8,
                Localize.T("◀ 上一類", "◀ 上一类", "◀ PREV GENRE"), MoveGlow));
            zones.Add(new KeyZoneBar.Zone(9, 17, Localize.T("選定", "选定", "CHOOSE"), ActGlow));
            zones.Add(new KeyZoneBar.Zone(18, SettingsZoneFirstKey - 1,
                Localize.T("下一類 ▶", "下一类 ▶", "NEXT GENRE ▶"), MoveGlow));
            zones.Add(new KeyZoneBar.Zone(SettingsZoneFirstKey, TopKey,
                Localize.T("返回（長按）", "返回（长按）", "BACK (HOLD)"), SettingsGlow));
        }
        else if (mode == Mode.Library)
        {
            // 和設定頁同一套手勢（左往下、右往上），因為做的是同一件事：在一疊欄位
            // 上挑一個、改它。中間兩塊的字跟著游標停在什麼上面換 —— 停在按鈕上印
            // 「調大」而按下去什麼都沒變，比沒有字還糟。
            zones.Add(new KeyZoneBar.Zone(0, 6, Localize.T("▼ 往下", "▼ 往下", "▼ DOWN"), MoveGlow));
            if (libraryFocus == RuntimeSongLibraryPanel.FocusKind.Number)
            {
                zones.Add(new KeyZoneBar.Zone(7, 13,
                    Localize.T("－ 調小", "－ 调小", "− VALUE"), ActGlow));
                zones.Add(new KeyZoneBar.Zone(14, 20,
                    Localize.T("＋ 調大", "＋ 调大", "+ VALUE"), ActGlow));
            }
            else if (libraryFocus == RuntimeSongLibraryPanel.FocusKind.Typing)
            {
                // 收字中：字母鍵全部進那一欄，所以這裡要印的是**怎麼出來**。
                zones.Add(new KeyZoneBar.Zone(7, 20,
                    Localize.T("打字中（Enter 完成）", "打字中（Enter 完成）", "TYPING (ENTER)"),
                    ActGlow));
            }
            else if (libraryFocus == RuntimeSongLibraryPanel.FocusKind.Text)
            {
                zones.Add(new KeyZoneBar.Zone(7, 20,
                    Localize.T("輸入（用電腦鍵盤）", "输入（用电脑键盘）", "TYPE (USE KEYBOARD)"),
                    ActGlow));
            }
            else
            {
                zones.Add(new KeyZoneBar.Zone(7, 20, Localize.T("按下", "按下", "PRESS"), ActGlow));
            }
            zones.Add(new KeyZoneBar.Zone(21, SettingsZoneFirstKey - 1,
                Localize.T("▲ 往上", "▲ 往上", "▲ UP"), MoveGlow));
            zones.Add(new KeyZoneBar.Zone(SettingsZoneFirstKey, TopKey,
                Localize.T("返回（長按）", "返回（长按）", "BACK (HOLD)"), SettingsGlow));
        }
        else if (mode == Mode.SettingsMenu)
        {
            // 大項清單：只有「移動」和「選定」兩件事。中間兩塊併成一塊，因為
            // 這一層沒有「調小／調大」可做。
            zones.Add(new KeyZoneBar.Zone(0, 6, Localize.T("▼ 往下", "▼ 往下", "▼ DOWN"), MoveGlow));
            zones.Add(new KeyZoneBar.Zone(7, 20, Localize.T("進入", "进入", "OPEN"), ActGlow));
            zones.Add(new KeyZoneBar.Zone(21, SettingsZoneFirstKey - 1,
                Localize.T("▲ 往上", "▲ 往上", "▲ UP"), MoveGlow));
            zones.Add(new KeyZoneBar.Zone(SettingsZoneFirstKey, TopKey,
                Localize.T("返回（長按）", "返回（长按）", "BACK (HOLD)"), SettingsGlow));
        }
        else if (settingsStage == SimpleCarouselSettings.SettingsKeyStage.ReelBrowse ||
                 settingsStage == SimpleCarouselSettings.SettingsKeyStage.ReelAdjust)
        {
            // 轉盤版面：和選曲畫面同一套分法（兩端大、中間一塊），因為做的是同一件
            // 事 —— 刷過去挑一個、按中間決定。兩層只有字不一樣：
            // 瀏覽時左右換一項，進去之後左右就是調小調大。
            bool adjusting = settingsStage == SimpleCarouselSettings.SettingsKeyStage.ReelAdjust;
            zones.Add(new KeyZoneBar.Zone(0, ReelMiddleFirstKey - 1, adjusting
                ? Localize.T("◀ 調小", "◀ 调小", "◀ LESS")
                : Localize.T("◀ 上一項", "◀ 上一项", "◀ PREV"), MoveGlow));
            zones.Add(new KeyZoneBar.Zone(ReelMiddleFirstKey, ReelMiddleLastKey, adjusting
                ? Localize.T("完成", "完成", "DONE")
                : Localize.T("進入", "进入", "OPEN"), ActGlow));
            zones.Add(new KeyZoneBar.Zone(ReelMiddleLastKey + 1, SettingsZoneFirstKey - 1, adjusting
                ? Localize.T("調大 ▶", "调大 ▶", "MORE ▶")
                : Localize.T("下一項 ▶", "下一项 ▶", "NEXT ▶"), MoveGlow));
            zones.Add(new KeyZoneBar.Zone(SettingsZoneFirstKey, TopKey,
                Localize.T("返回（長按）", "返回（长按）", "BACK (HOLD)"), SettingsGlow));
        }
        else
        {
            // 四等分。最左往下、最右往上 —— 和清單在畫面上的方向一致：
            // 往右是往回（上面），往左是往前（下面）。
            zones.Add(new KeyZoneBar.Zone(0, 6, Localize.T("▼ 往下", "▼ 往下", "▼ DOWN"), MoveGlow));
            zones.Add(new KeyZoneBar.Zone(7, 13, Localize.T("－ 調小", "－ 调小", "− VALUE"), ActGlow));
            zones.Add(new KeyZoneBar.Zone(14, 20, Localize.T("＋ 調大", "＋ 调大", "+ VALUE"), ActGlow));
            zones.Add(new KeyZoneBar.Zone(21, SettingsZoneFirstKey - 1,
                Localize.T("▲ 往上", "▲ 往上", "▲ UP"), MoveGlow));
            // 出口和入口用同一塊鍵、同一個手勢。進得去卻找不到出口是最糟的狀態。
            zones.Add(new KeyZoneBar.Zone(SettingsZoneFirstKey, TopKey,
                Localize.T("返回（長按）", "返回（长按）", "BACK (HOLD)"), SettingsGlow));
        }
        bar.SetZones(zones);
    }

    private bool IsKeyDown(int key) => key >= 0 && key < keyDown.Length && keyDown[key];

    /// <summary>設定頁那一份。場景裡只有一個，所以找到就留著。</summary>
    /// <remarks>
    /// 以前這裡每次呼叫都 `FindAnyObjectByType`，而 <see cref="Update"/> 每幀問一次。
    /// `FindObjectsInactive.Include` 是最貴的那個版本（連關著的物件一起走），實測
    /// `[SlowFrames]` 上 `selKeys=0.54ms`／幀 —— 144Hz 一格 6.94ms，光這一句就 8%。
    ///
    /// 它在 `main_scene` 裡，沒有任何程式用 `AddComponent` 建它，所以**不會換人**
    /// （MIDI 管理器那種「會死也會換」的情況在這裡不存在，見 <see cref="boundManager"/>
    /// 的註解）。留著的那一份被 Destroy 時 Unity 的 `== null` 會是 true，自然重找；
    /// 還沒載好時也是 null，下一幀再問一次就有了。
    /// </remarks>
    private static SimpleCarouselSettings cachedSettings;

    private static SimpleCarouselSettings SimpleCarouselSettingsRef()
    {
        if (cachedSettings == null)
            cachedSettings = FindAnyObjectByType<SimpleCarouselSettings>(FindObjectsInactive.Include);
        return cachedSettings;
    }

    /// <summary>
    /// 找一個**跑得動的** MIDI 管理器，沒有就建一個不會被畫面切換關掉的。
    /// </summary>
    /// <remarks>
    /// 舊版只問「存不存在」：<c>Instance != null</c> 就回去了。而場景裡那一份和
    /// <c>InputManager</c> 共用 <c>GameplayRoot/inputManager</c> 這個物件 —— 選曲畫面把
    /// <c>GameplayRoot</c> 關掉的時候，它的 <c>Update</c> 不跑（沒人抽 MidiJack 的佇列）、
    /// <c>OnDisable</c> 還把原生回呼退訂掉了。訂到那一份身上永遠等不到事件。
    ///
    /// 所以這裡問的是 <c>isActiveAndEnabled</c> 不是 <c>!= null</c>；搜尋時包含關著的
    /// 物件，是為了分得出「一個都沒有」和「有但都關著」—— 兩種情況的做法一樣（自己
    /// 建一個放在根目錄），但分不出來就會寫成「找得到就回去」的舊錯。
    ///
    /// 自建的那一份住在場景根目錄，沒有任何畫面關得掉它。玩家進曲子時場景那一份會
    /// 醒來，它的 <c>Awake</c> 看到已經有一個活著的就會自己退場，不會變成兩份。
    /// </remarks>
    private void EnsureMidiManager()
    {
        MIDIInputManager live = MIDIInputManager.Instance;
        if (live != null && live.isActiveAndEnabled) return;

        foreach (MIDIInputManager candidate in FindObjectsByType<MIDIInputManager>(
                     FindObjectsInactive.Include))
        {
            if (candidate != null && candidate.isActiveAndEnabled) return;
        }

        var go = new GameObject("MIDIInputManager");
        go.AddComponent<MIDIInputManager>();   // Awake 裡就會接手 Instance
    }

    private void Subscribe()
    {
        MIDIInputManager manager = MIDIInputManager.Instance;
        if (manager == null || !manager.isActiveAndEnabled) return;
        manager.OnMidiNoteOn += HandleNoteOn;
        manager.OnMidiNoteOff += HandleNoteOff;
        boundManager = manager;
        if (!bindLogged)
        {
            bindLogged = true;
            Debug.Log("[SelectionKeys] 綁定 MIDI 管理器：" + ScenePath(manager.transform));
        }
    }

    /// <summary>物件在階層裡的完整路徑。診斷用：名字一樣的物件可能有好幾個。</summary>
    private static string ScenePath(Transform t)
    {
        string path = t.name;
        for (Transform p = t.parent; p != null; p = p.parent) path = p.name + "/" + path;
        return path;
    }

    private void Unsubscribe()
    {
        if (boundManager == null) return;
        boundManager.OnMidiNoteOn -= HandleNoteOn;
        boundManager.OnMidiNoteOff -= HandleNoteOff;
        boundManager = null;
    }

    private void HandleNoteOn(int note, float velocity)
        => PressKey(MidiNoteToKeyMapper.GetKeyIndex(note));

    private void HandleNoteOff(int note, float velocity)
        => ReleaseKey(MidiNoteToKeyMapper.GetKeyIndex(note));

    /// <summary>一個鍵按下去。琴和電腦鍵盤走同一條路。</summary>
    /// <remarks>
    /// 兩種輸入看到的必須是同一套區域 —— 下面那條說明只有一條，它說的事不能只對其中
    /// 一種輸入成立。所以這裡不是「鍵盤版的操作」，是同一個 <c>key</c>（0–27）進同一個
    /// 分派：琴用 <see cref="MidiNoteToKeyMapper"/> 換成鍵位，鍵盤用
    /// <see cref="KeyboardInputAdapter.LoadLaneKeyMap"/> 換成鍵位。
    /// </remarks>
    private void PressKey(int key)
    {
        if (key < 0 || key >= keyDown.Length) return;
        keyDown[key] = true;

        float now = Time.unscaledTime;
        int sweep = ResolveSweepDirection(key, now);
        lastPressedKey = key;
        lastPressedAt = now;

        // 左邊那一塊只有在**瀏覽**的時候才是長按的分類鍵。其他層（書、分類抽屜、
        // 練習室）它是正常的一格，按住不該在背後把分類選單拉開。
        // 刷鍵掃過去的那一下不算起手：刷到底停在最左或最右，不該把抽屜或設定拉開。
        bool leftHold = sweep == 0 && mode == Mode.Browse && key <= CategoryZoneLastKey;
        bool rightHold = sweep == 0 && key >= SettingsZoneFirstKey;
        if (leftHold || rightHold)
        {
            topKeyHeldSince = now;
            holdIsCategory = leftHold;
        }

        if (now - lastTrigger[key] < RepeatGuardSeconds) return;
        lastTrigger[key] = now;

        if (sweep != 0)
        {
            // 刷鍵不是長按手勢。前一個鍵還壓著（圓滑地刷過去）的話，那個長按計時
            // 器會在刷到一半把設定叫出來，所以這裡把它取消。
            topKeyHeldSince = -1f;
            // 手往右（sweep > 0）＝名單往左走＝上一首，也就是左邊那塊的意思。
            StepBlock(SweepIsPositional ? sweep : -sweep);
            // 刷完停手就停住，不接著連發：手已經不動了。
            CancelRepeat();
            return;
        }

        DispatchKey(key);
        BeginRepeat(key, now);
    }

    private void DispatchKey(int key)
    {
        if (mode == Mode.Library) HandleLibraryKey(key);
        else if (mode == Mode.Settings || mode == Mode.SettingsMenu) HandleSettingsKey(key);
        else if (mode == Mode.Practice) HandlePracticeKey(key);
        else if (mode == Mode.Book) HandleBookKey(key);
        else if (mode == Mode.Category) HandleCategoryKey(key);
        else HandleBrowseKey(key);
    }

    /// <summary>這一下是刷鍵的一部分嗎？回傳**手**移動的方向（0 ＝不是刷鍵）。</summary>
    /// <remarks>
    /// 只看「上一下按鍵」，不累積狀態機：刷鍵的每一下都和前一下相鄰、又在同一個
    /// 時間窗裡，這兩個條件就夠了。同一個鍵再按一次（顫音、連點）不是刷鍵 ——
    /// 連點「下一首」要照鍵位一直往前，不是互相抵消。
    /// </remarks>
    private int ResolveSweepDirection(int key, float now)
    {
        if (lastPressedAt < 0f) return 0;
        return SweepDirection(key, lastPressedKey, now - lastPressedAt);
    }

    /// <summary>上面那條的純函式版本：只看鍵位差和間隔。</summary>
    /// <remarks>抽出來是為了能單獨驗（SelectionSweepTests），這裡沒有任何狀態。</remarks>
    private static int SweepDirection(int key, int lastKey, float secondsSinceLast)
    {
        if (lastKey < 0 || lastKey == key) return 0;
        if (secondsSinceLast < 0f || secondsSinceLast > SweepWindowSeconds) return 0;
        int delta = key - lastKey;
        if (delta > SweepMaxLeap || delta < -SweepMaxLeap) return 0;
        return delta > 0 ? 1 : -1;
    }

    /// <summary>
    /// 這一層的刷鍵該照手的位置算，而不是反過來。
    /// </summary>
    /// <remarks>
    /// 刷鍵平常是**拖著一份清單走**，所以作用在手來的那一邊（往右刷＝把清單往右
    /// 拖＝看到前面的，見 <see cref="PressKey"/>）。
    ///
    /// 設定頁轉盤的調整層沒有清單可以拖：那裡左右是調小和調大，而右邊就是大 ——
    /// 條子上也是這樣寫的。反過來的話，手往右刷、數字往下掉，而手底下那一塊鍵
    /// 印著「調大」。
    /// </remarks>
    private bool SweepIsPositional =>
        mode == Mode.Settings &&
        settingsStage == SimpleCarouselSettings.SettingsKeyStage.ReelAdjust;

    /// <summary>走一格，照「左邊那塊」或「右邊那塊」在這一層的意思。</summary>
    private void StepBlock(int side)
    {
        if (side == 0) return;
        DispatchKey(side < 0 ? LeftStepKey : RightStepKey);
    }

    /// <summary>按住這個鍵連發安全嗎？</summary>
    /// <remarks>
    /// 「走一格／調一格」可以；「決定」「切模式」「進入這一類」不行 —— 連發出去
    /// 會開一首歌、或把整個模式切回來切過去。兩端的長按區也不連發，那是另一個手勢。
    /// </remarks>
    private bool RepeatsWhileHeld(int key)
    {
        if (key >= SettingsZoneFirstKey) return false;
        if (mode == Mode.Browse && key <= CategoryZoneLastKey) return false;
        if (mode == Mode.Library)
        {
            // 中間那塊在數字欄上是「－／＋」，連發才調得動 1..99；在按鈕和文字欄
            // 上是「按下」。
            return key <= 6 || key >= 21 ||
                   libraryFocus == RuntimeSongLibraryPanel.FocusKind.Number;
        }
        // 設定頁：游標上下和調值都該連發（音量、偏移這些本來就要拉一段）。
        if (mode == Mode.Settings)
        {
            // 轉盤瀏覽層的中間那一塊是「進入」，連發出去會一直進進出出。調整層
            // 的中間是「完成」，同樣只該按一下。所以轉盤只有兩端連發。
            if (settingsStage == SimpleCarouselSettings.SettingsKeyStage.ReelBrowse ||
                settingsStage == SimpleCarouselSettings.SettingsKeyStage.ReelAdjust)
                return key < ReelMiddleFirstKey || key > ReelMiddleLastKey;
            return true;
        }
        // 大項清單那一層，中間是「進入」。
        if (mode == Mode.SettingsMenu) return key <= 6 || key >= 21;
        if (mode == Mode.Book || mode == Mode.Category) return key <= 8 || key >= 18;
        // 瀏覽與練習室：中間是決定，16–18 是切模式。
        return key <= 8 || key > ModeZoneLastKey;
    }

    private void BeginRepeat(int key, float now)
    {
        if (!RepeatsWhileHeld(key)) { CancelRepeat(); return; }
        repeatKey = key;
        repeatHeldSince = now;
        repeatNextAt = now + RepeatDelaySeconds;
    }

    private void CancelRepeat()
    {
        repeatKey = -1;
        repeatHeldSince = -1f;
        repeatNextAt = -1f;
    }

    private void UpdateHoldRepeat()
    {
        if (repeatKey < 0) return;
        if (!keyDown[repeatKey] || !RepeatsWhileHeld(repeatKey)) { CancelRepeat(); return; }

        float now = Time.unscaledTime;
        if (now < repeatNextAt) return;
        DispatchKey(repeatKey);
        float interval = now - repeatHeldSince >= RepeatAccelAfterSeconds
            ? RepeatFastIntervalSeconds
            : RepeatIntervalSeconds;
        repeatNextAt = now + interval;
    }

    private void HandleBrowseKey(int key)
    {
        if (selection == null) selection = SongSelectionManager.Instance;
        if (selection == null) return;
        // 兩端的區塊按一下不做事：它們只認長按，見 SettingsZoneFirstKey／CategoryZoneLastKey。
        if (key >= SettingsZoneFirstKey || key <= CategoryZoneLastKey) return;

        // 捲動走的門檻比決定寬一階：轉盤正在轉的時候照樣收，累進到吸附目標。
        // 用 AcceptsKeyboardNavigation 的話，刷鍵和連發都只會走一格 —— 第一下
        // 讓轉盤開始轉，剩下的全部落在轉場裡被丟掉。
        if (key <= 8 || key > ModeZoneLastKey)
        {
            if (!selection.AcceptsKeyboardScroll) return;
            selection.NudgeFromKeyboard(key <= 8 ? -1 : 1);
            return;
        }

        if (!selection.AcceptsKeyboardNavigation) return;
        if (key < ModeZoneFirstKey) selection.ConfirmFromKeyboard();
        else selection.ToggleRecitalFromKeyboard();
    }

    private void HandleCategoryKey(int key)
    {
        if (selection == null) return;
        if (key >= SettingsZoneFirstKey) return;
        if (key <= 8) selection.StepCategoryFromKeyboard(-1);
        else if (key <= 17) selection.SetCategoryMenuOpen(false);   // 選定就收起抽屜
        else selection.StepCategoryFromKeyboard(1);
    }

    private void HandlePracticeKey(int key)
    {
        PracticeRoomScreen practice = PracticeRoomScreen.Instance;
        if (practice == null || !practice.IsOpen) return;
        if (key >= SettingsZoneFirstKey) return;
        if (key <= 8) practice.StepSelection(-1);
        else if (key < ModeZoneFirstKey) practice.ConfirmFromKeyboard();
        // 練習室這一邊的「模式」是回演奏會 —— 進得來就要出得去，而且是同一個位置。
        else if (key <= ModeZoneLastKey) practice.ToggleModeFromKeyboard();
        else practice.StepSelection(1);
    }

    /// <summary>樂譜書：挑一張紙條，開始。</summary>
    /// <remarks>
    /// 這一層原本完全不認琴鍵。按「決定」之後書翻開，而選難度就在書上 —— 少了這
    /// 一段，整條琴鍵操作在最後一步斷掉，連退回選曲都做不到。
    /// </remarks>
    private void HandleBookKey(int key)
    {
        if (!SongScoreBookOverlay.KeyboardReady) return;
        if (key >= SettingsZoneFirstKey) return;   // 右邊那一塊只認長按
        if (key <= 8) SongScoreBookOverlay.StepFocus(1);
        else if (key <= 17) SongScoreBookOverlay.ConfirmFocus();
        else SongScoreBookOverlay.StepFocus(-1);
    }

    /// <summary>曲庫管理那扇窗：在欄位之間走，按下或改值。</summary>
    /// <remarks>
    /// 這扇窗原本整個不認琴鍵，而它是用琴的人唯一能在遊戲裡加曲、改曲的地方。
    /// 走訪的是「當下看得見又按得動的控制項」，所以分類下拉選單展開之後，那排選項
    /// 就是接下去的格子 —— 不需要為下拉選單寫一套特別的操作。
    /// </remarks>
    private void HandleLibraryKey(int key)
    {
        if (!RuntimeSongLibraryPanel.KeyboardReady) return;
        if (key >= SettingsZoneFirstKey) return;   // 右邊那一塊只認長按
        if (key <= 6) RuntimeSongLibraryPanel.StepFocus(1);
        else if (key <= 13) RuntimeSongLibraryPanel.ActivateFocus(-1);
        else if (key <= 20) RuntimeSongLibraryPanel.ActivateFocus(1);
        else RuntimeSongLibraryPanel.StepFocus(-1);
    }

    private void HandleSettingsKey(int key)
    {
        var settings = SimpleCarouselSettingsRef();
        if (settings == null || !settings.SettingsOpen) return;
        if (key >= SettingsZoneFirstKey) return;

        // 轉盤版面照選曲畫面分：兩端 9 格、中間 9 格。中間那一塊的兩半是同一個
        // 意思（進入／完成），所以傳哪個方向都一樣 —— 真正的分岔在
        // StepFocusedSetting 裡面，那邊才知道現在是哪一層。
        if (settingsStage == SimpleCarouselSettings.SettingsKeyStage.ReelBrowse ||
            settingsStage == SimpleCarouselSettings.SettingsKeyStage.ReelAdjust)
        {
            if (key < ReelMiddleFirstKey) settings.MoveSettingFocus(1);
            else if (key <= ReelMiddleLastKey) settings.StepFocusedSetting(1);
            else settings.MoveSettingFocus(-1);
            return;
        }

        if (key <= 6) settings.MoveSettingFocus(1);
        // 大項清單上，中間兩塊都是「進入」—— StepFocusedSetting 在那一層不看方向
        // （見它自己的實作）。那一層沒有值可調，分成兩個方向只會讓其中一邊按下去
        // 沒反應。
        else if (key <= 13) settings.StepFocusedSetting(-1);
        else if (key <= 20) settings.StepFocusedSetting(1);
        else settings.MoveSettingFocus(-1);
    }

    private void ReleaseKey(int key)
    {
        if (key < 0 || key >= keyDown.Length) return;
        keyDown[key] = false;
        if (key >= SettingsZoneFirstKey || key <= CategoryZoneLastKey) topKeyHeldSince = -1f;
        if (repeatKey == key) CancelRepeat();
    }

    /// <summary>電腦鍵盤：把遊玩用的那 28 個鍵當成同樣的 28 個鍵位。</summary>
    /// <remarks>
    /// **為什麼不是方向鍵。** 這 28 個鍵就是玩家彈的那 28 個鍵（鍵道 0 是 a、25 是 z、
    /// 26–27 是 9 和 0）。用方向鍵的話，畫面下緣那條說明對鍵盤玩家全是假的，而且手要
    /// 從演奏的位置挪開。練習室和那幾個蓋上來的小窗另外有方向鍵與 Esc，那是滑鼠使用者
    /// 的路，兩條不衝突（字母鍵本來沒有人在用）。
    ///
    /// **正在打字的時候整個讓開。** 不然曲庫管理那扇窗裡打一個 a 就會順手把游標往下
    /// 搬一格。問的是 EventSystem 選到誰，不是某一扇窗 —— 任何畫面叫起一個輸入欄，
    /// 鍵盤就該整個歸它。
    ///
    /// 這裡刻意不看輸入模式：模式是「用什麼彈」，不是「用什麼操作選單」。琴接著的人
    /// 照樣可以用鍵盤翻曲子。
    /// </remarks>
    private void PollComputerKeyboard()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null || TextFieldFocused()) return;
        if (laneKeys == null) laneKeys = KeyboardInputAdapter.LoadLaneKeyMap();

        int count = Mathf.Min(laneKeys.Length, keyDown.Length);
        for (int lane = 0; lane < count; lane++)
        {
            Key code = laneKeys[lane];
            if (code == Key.None) continue;
            var control = keyboard[code];
            if (control == null) continue;
            if (control.wasPressedThisFrame) PressKey(lane);
            else if (control.wasReleasedThisFrame) ReleaseKey(lane);
        }
    }

    /// <summary>有沒有一個文字欄正在收字。</summary>
    private static bool TextFieldFocused()
    {
        EventSystem events = EventSystem.current;
        GameObject selected = events != null ? events.currentSelectedGameObject : null;
        if (selected == null) return false;
        var field = selected.GetComponent<TMP_InputField>();
        return field != null && field.isFocused;
    }

    /// <summary>按住最左邊那一塊，拉下／收起分類選單。</summary>
    private void ToggleCategoryMenu()
    {
        if (selection == null) selection = SongSelectionManager.Instance;
        if (selection == null || !selection.AcceptsKeyboardNavigation) return;
        selection.SetCategoryMenuOpen(!selection.CategoryMenuOpen);
    }

    /// <summary>收起分類抽屜。條子上寫「返回」，做的就得是返回。</summary>
    private void CloseCategoryMenu()
    {
        if (selection == null) selection = SongSelectionManager.Instance;
        if (selection == null) return;
        selection.SetCategoryMenuOpen(false);
    }

    /// <summary>按住最高鍵在兩個模式之間切換。進得去就要出得來，用同一個動作。</summary>
    private void ToggleSettings()
    {
        var settings = SimpleCarouselSettingsRef();
        if (settings == null) return;
        // 退一層，不是直接關 —— 和畫面左上那顆「返回」同一個出口。在某一類裡面
        // 按住會回到大項清單，在大項清單上按住才離開設定。
        if (settings.SettingsOpen) settings.BackOrClose();
        else settings.ShowSettingsFromKeys();
    }
}
