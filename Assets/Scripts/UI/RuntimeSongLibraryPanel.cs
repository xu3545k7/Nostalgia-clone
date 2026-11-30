using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using Debug = UnityEngine.Debug;

/// <summary>
/// Runtime-created song management window. It is opened only from Settings.
/// </summary>
public sealed class RuntimeSongLibraryPanel : MonoBehaviour
{
    public enum ManagementMode
    {
        Add,
        Edit,
        Delete,
        CreateCategory,

        /// <summary>連結一個放在別處的曲庫，曲子留在原地。</summary>
        LinkLibrary,

        /// <summary>
        /// 直接對譜面檔案動刀的那幾支工具。
        /// </summary>
        /// <remarks>
        /// 和另外五頁差在**改的東西不一樣**：那五頁改的是曲目的設定（名稱、分類、哪個檔案
        /// 是譜面），這一頁改的是譜面檔案的內容。所以它自己一頁，而且每一支工具都先給預覽。
        /// </remarks>
        DeveloperTools
    }

    private static RuntimeSongLibraryPanel activeInstance;
    private SongSelectionManager selection;
    private GameObject window;
    private TextMeshProUGUI windowTitle;
    private TextMeshProUGUI statusLabel;
    private TMP_InputField chartInput;
    private TMP_InputField addTitleInput;
    private TMP_InputField addAuthorInput;
    private TMP_InputField editTitleInput;
    private TMP_InputField editAuthorInput;
    private TMP_InputField audioInput;
    private TMP_InputField pianoInput;
    private TMP_InputField coverInput;
    private TMP_InputField difficultyInput;
    private TMP_InputField levelInput;
    private TMP_InputField newCategoryInput;
    private TMP_InputField editDifficultyNameInput;
    private TMP_InputField editDifficultyLevelInput;
    private TMP_InputField editDifficultyChartInput;
    private TMP_InputField editDifficultyAudioInput;
    private TMP_InputField editDifficultyPianoInput;
    private TMP_InputField editDifficultyCoverInput;
    private CategorySelector addCategoryDropdown;
    private CategorySelector editCategoryDropdown;
    private CategorySelector difficultyDropdown;
    private Button saveButton;
    private Button deleteButton;
    private Button manageDifficultyButton;
    private Button addDifficultySaveButton;
    private Button updateDifficultySaveButton;
    private GameObject editCategoryReadOnly;
    private TextMeshProUGUI editCategoryLabel;
    private GameObject addGroup;
    private GameObject selectionGroup;
    private GameObject difficultyManagementGroup;
    private GameObject categoryGroup;
    private GameObject linkGroup;
    private TMP_InputField linkPathInput;
    private RectTransform linkListRoot;
    private GameObject devGroup;
    private TextMeshProUGUI devSongLabel;
    private CategorySelector devDifficultyDropdown;
    private TMP_InputField devGapInput;
    private TMP_InputField devRingInput;
    private Button devScopeButton;
    private Button devSequentialButton;
    private Button devRingButton;
    private Button devTrimAllButton;
    private Button devPreviewButton;
    private Button devFixButton;
    private Coroutine holdTailPass;

    /// <summary>這次要動哪些譜面。</summary>
    private enum DevScope
    {
        /// <summary>下拉選單上那一個難度。</summary>
        Difficulty,

        /// <summary>這首曲目的每一個難度。</summary>
        Song,

        /// <summary>
        /// 曲庫裡每一首玩家匯入的曲目。
        /// </summary>
        /// <remarks>
        /// 連結來的不算 —— 那些檔案在別人的資料夾裡，這個曲庫改不得
        /// （<c>ExternalSongLibrary.GetOwnedSongIds</c>）。
        /// </remarks>
        Library
    }

    private DevScope devScope = DevScope.Difficulty;
    private bool devSequentialGap = true;
    private bool devRingLimit;
    private bool devTrimAll;
    private float holdTailArmedUntil;
    private List<ExternalSongLibrary.DifficultyInfo> devDifficulties =
        new List<ExternalSongLibrary.DifficultyInfo>();

    /// <summary>
    /// 數字欄用琴鍵加減時的 (最小, 最大, 一步多少)。
    /// </summary>
    /// <remarks>
    /// 沒登記的照難度等級那條 1~99、一次一步 —— 這扇窗本來只有那一個數字欄，所以範圍是寫死
    /// 的。間隔是毫秒（預設 40），一次加一要按四十下才到 80，而且 99 就到頂了。
    /// </remarks>
    private readonly Dictionary<TMP_InputField, Vector3Int> numberRanges =
        new Dictionary<TMP_InputField, Vector3Int>();
    private List<ExternalSongLibrary.DifficultyInfo> difficultyInfos =
        new List<ExternalSongLibrary.DifficultyInfo>();
    private int selectedDifficultyIndex = -1;
    private ManagementMode managementMode;
    private float deleteArmedUntil;
    private float difficultyDeleteArmedUntil;

    // 琴鍵游標。清單不留著，每次按鍵重新收一次 —— 見下面「用琴鍵操作這扇窗」。
    private static readonly List<Selectable> focusBuffer = new List<Selectable>(64);
    private static readonly Vector3[] cornerBuffer = new Vector3[4];
    private readonly List<Selectable> focusOrder = new List<Selectable>(64);
    private Selectable focused;
    private Selectable focusBeforePopup;
    private RectTransform focusFrame;

    public static void Attach(SongSelectionManager manager, GameObject selectionPanel)
    {
        if (manager == null || selectionPanel == null) return;
        RuntimeSongLibraryPanel existing =
            selectionPanel.GetComponentInChildren<RuntimeSongLibraryPanel>(true);
        if (existing != null)
        {
            activeInstance = existing;
            existing.selection = manager;
            return;
        }

        var host = new GameObject("RuntimeSongLibraryPanel", typeof(RectTransform),
            typeof(RuntimeSongLibraryPanel));
        host.layer = selectionPanel.layer;
        RectTransform rect = host.GetComponent<RectTransform>();
        rect.SetParent(selectionPanel.transform, false);
        rect.anchorMin = rect.anchorMax = Vector2.zero;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
        RuntimeSongLibraryPanel panel = host.GetComponent<RuntimeSongLibraryPanel>();
        activeInstance = panel;
        panel.selection = manager;
        panel.Build();
        host.SetActive(false);
    }

    public static void OpenFromSettings(Transform settingsParent,
        ManagementMode mode = ManagementMode.Add)
    {
        if (activeInstance == null)
        {
            RuntimeSongLibraryPanel[] panels = Resources.FindObjectsOfTypeAll<RuntimeSongLibraryPanel>();
            if (panels != null && panels.Length > 0) activeInstance = panels[0];
        }
        if (activeInstance == null || settingsParent == null) return;
        activeInstance.managementMode = mode;
        activeInstance.RefreshLocalization();
        activeInstance.OpenWindowAt(settingsParent);
    }

    public static void RefreshActiveLocalization()
    {
        if (activeInstance != null) activeInstance.RefreshLocalization();
    }

    private void Build()
    {
        // 這扇窗整個重建過（換語言就會），上一輪那些欄位已經不在了。
        numberRanges.Clear();
        window = new GameObject("SongLibraryWindow", typeof(RectTransform), typeof(CanvasRenderer),
            typeof(Image), typeof(Outline));
        window.layer = gameObject.layer;
        RectTransform windowRect = window.GetComponent<RectTransform>();
        windowRect.SetParent(transform.parent, false);
        windowRect.anchorMin = new Vector2(0.12f, 0.035f);
        windowRect.anchorMax = new Vector2(0.88f, 0.965f);
        windowRect.offsetMin = windowRect.offsetMax = Vector2.zero;
        window.GetComponent<Image>().color = new Color(0.10f, 0.045f, 0.025f, 0.992f);
        window.GetComponent<Outline>().effectColor = new Color(0.82f, 0.64f, 0.25f);
        window.GetComponent<Outline>().effectDistance = new Vector2(3f, -3f);

        windowTitle = AddLabel(window.transform, T("新增曲目", "新增曲目", "Add Song"),
            0.045f, 0.925f, 0.78f, 0.985f, 28f, TextAlignmentOptions.Left);
        AddButton(window.transform, T("關閉", "关闭", "Close"),
            0.82f, 0.925f, 0.96f, 0.985f, CloseWindow);

        addGroup = AddGroup(window.transform, "StructuredImport");
        BuildAddForm(addGroup.transform);
        selectionGroup = AddGroup(window.transform, "SelectionManagement");
        BuildSelectionForm(selectionGroup.transform);
        manageDifficultyButton = AddButton(selectionGroup.transform,
            T("管理難度", "管理难度", "Manage Difficulties"),
            0.34f, 0.055f, 0.66f, 0.15f, OpenDifficultyManagement);
        difficultyManagementGroup = AddFullGroup(selectionGroup.transform, "DifficultyManagement");
        BuildDifficultyManagementForm(difficultyManagementGroup.transform);
        difficultyManagementGroup.SetActive(false);
        categoryGroup = AddGroup(window.transform, "CategoryManagement");
        BuildCategoryForm(categoryGroup.transform);
        linkGroup = AddGroup(window.transform, "LinkedLibraries");
        BuildLinkForm(linkGroup.transform);
        devGroup = AddGroup(window.transform, "DeveloperTools");
        BuildDeveloperForm(devGroup.transform);

        statusLabel = AddLabel(window.transform, string.Empty,
            0.045f, 0.015f, 0.955f, 0.115f, 15f, TextAlignmentOptions.TopLeft);
        statusLabel.enableAutoSizing = true;
        statusLabel.fontSizeMin = 11f;
        statusLabel.fontSizeMax = 16f;
        ApplyManagementMode();
        window.SetActive(false);
    }

    private void BuildAddForm(Transform parent)
    {
        chartInput = AddPathRow(parent, T("譜面 JSON / XML", "谱面 JSON / XML", "Chart JSON / XML"),
            0.84f, out Button chartButton);
        chartButton.onClick.AddListener(() => PickFile(chartInput,
            "Chart files\0*.json;*.xml\0JSON\0*.json\0XML\0*.xml\0\0",
            T("選擇譜面", "选择谱面", "Choose Chart")));

        addTitleInput = AddTextRow(parent, T("曲子名稱", "曲子名称", "Song Title"), 0.755f,
            T("必填", "必填", "Required"));
        addAuthorInput = AddTextRow(parent, T("作者", "作者", "Author"), 0.67f,
            T("必填", "必填", "Required"));

        audioInput = AddPathRow(parent, T("歌曲音訊", "歌曲音频", "Music Audio"), 0.585f,
            out Button audioButton);
        audioButton.onClick.AddListener(() => PickFile(audioInput,
            "Audio\0*.wav;*.ogg;*.mp3;*.aif;*.aiff\0\0",
            T("選擇歌曲音訊", "选择歌曲音频", "Choose Music Audio")));

        pianoInput = AddPathRow(parent, T("鋼琴音訊（選填）", "钢琴音频（选填）", "Piano Audio (optional)"),
            0.50f, out Button pianoButton);
        pianoButton.onClick.AddListener(() => PickFile(pianoInput,
            "Audio\0*.wav;*.ogg;*.mp3;*.aif;*.aiff\0\0",
            T("選擇鋼琴音訊", "选择钢琴音频", "Choose Piano Audio")));

        coverInput = AddPathRow(parent, T("曲繪（選填）", "曲绘（选填）", "Cover (optional)"),
            0.415f, out Button coverButton);
        coverButton.onClick.AddListener(() => PickFile(coverInput,
            "Images\0*.png;*.jpg;*.jpeg\0\0",
            T("選擇曲繪", "选择曲绘", "Choose Cover")));

        difficultyInput = AddTextRow(parent, T("難度名稱", "难度名称", "Difficulty"), 0.33f,
            T("例如 Real", "例如 Real", "e.g. Real"));
        levelInput = AddTextRow(parent, T("難度等級", "难度等级", "Level"), 0.25f, "1 - 99");
        levelInput.contentType = TMP_InputField.ContentType.IntegerNumber;
        levelInput.text = "1";

        AddLabel(parent, T("分類", "分类", "Category"), 0.045f, 0.105f, 0.21f, 0.17f,
            17f, TextAlignmentOptions.MidlineLeft);
        addCategoryDropdown = AddDropdown(parent, 0.22f, 0.105f, 0.56f, 0.17f);
        AddButton(parent, T("驗證", "验证", "Validate"), 0.58f, 0.105f, 0.75f, 0.17f, ValidateStructured);
        AddButton(parent, T("匯入並重整", "导入并刷新", "Import & Refresh"),
            0.77f, 0.105f, 0.955f, 0.17f, ImportStructured);

        AddButton(parent, T("開啟曲庫資料夾", "打开曲库文件夹", "Open Library Folder"),
            0.045f, 0.02f, 0.30f, 0.08f, OpenLibraryFolder);
    }

    private void BuildSelectionForm(Transform parent)
    {
        editTitleInput = AddTextRow(parent, T("曲子名稱", "曲子名称", "Song Title"), 0.80f, string.Empty);
        editAuthorInput = AddTextRow(parent, T("作者", "作者", "Author"), 0.63f, string.Empty);
        AddLabel(parent, T("分類", "分类", "Category"), 0.07f, 0.42f, 0.22f, 0.53f,
            18f, TextAlignmentOptions.MidlineLeft);
        editCategoryDropdown = AddDropdown(parent, 0.23f, 0.41f, 0.91f, 0.53f);
        editCategoryReadOnly = new GameObject("CategoryReadOnly", typeof(RectTransform),
            typeof(CanvasRenderer), typeof(Image));
        editCategoryReadOnly.layer = parent.gameObject.layer;
        SetRect(editCategoryReadOnly.GetComponent<RectTransform>(), parent, 0.23f, 0.41f, 0.91f, 0.53f);
        editCategoryReadOnly.GetComponent<Image>().color = new Color(0.78f, 0.75f, 0.68f, 0.96f);
        editCategoryLabel = AddLabel(editCategoryReadOnly.transform, string.Empty,
            0.04f, 0.08f, 0.96f, 0.92f,
            17f, TextAlignmentOptions.MidlineLeft);
        editCategoryLabel.color = new Color(0.18f, 0.11f, 0.07f);
        editCategoryReadOnly.SetActive(false);
        AddButton(parent, T("載入目前曲目", "载入当前曲目", "Load Selected"),
            0.08f, 0.19f, 0.38f, 0.31f, LoadSelected);
        saveButton = AddButton(parent, T("儲存並重整", "保存并刷新", "Save & Refresh"),
            0.55f, 0.19f, 0.91f, 0.31f, SaveSelected);
        deleteButton = AddButton(parent, T("刪除目前曲目", "删除当前曲目", "Delete Selected"),
            0.55f, 0.19f, 0.91f, 0.31f, DeleteSelected);
    }

    private void BuildDifficultyManagementForm(Transform parent)
    {
        AddButton(parent, T("返回", "返回", "Back"), 0.045f, 0.90f, 0.17f, 0.975f,
            CloseDifficultyManagement);
        AddLabel(parent, T("目前難度", "当前难度", "Difficulty"),
            0.20f, 0.90f, 0.35f, 0.975f, 17f, TextAlignmentOptions.MidlineLeft);
        difficultyDropdown = AddDropdown(parent, 0.35f, 0.90f, 0.955f, 0.975f,
            _ => LoadDifficultyForm());

        AddButton(parent, T("新增難度", "新增难度", "Add Difficulty"),
            0.045f, 0.80f, 0.31f, 0.875f, BeginAddDifficulty);
        AddButton(parent, T("修改難度", "修改难度", "Edit Difficulty"),
            0.37f, 0.80f, 0.63f, 0.875f, BeginEditDifficulty);
        AddButton(parent, T("刪除難度", "删除难度", "Delete Difficulty"),
            0.69f, 0.80f, 0.955f, 0.875f, DeleteDifficulty);

        editDifficultyChartInput = AddPathRow(parent,
            T("譜面 JSON / XML", "谱面 JSON / XML", "Chart JSON / XML"),
            0.735f, out Button chartButton);
        chartButton.onClick.AddListener(() => PickFile(editDifficultyChartInput,
            "Chart files\0*.json;*.xml\0JSON\0*.json\0XML\0*.xml\0\0",
            T("選擇譜面", "选择谱面", "Choose Chart")));
        editDifficultyNameInput = AddTextRow(parent,
            T("難度名稱", "难度名称", "Difficulty"), 0.645f,
            T("例如 Real", "例如 Real", "e.g. Real"));
        editDifficultyLevelInput = AddTextRow(parent,
            T("難度等級", "难度等级", "Level"), 0.555f, "1 - 99");
        editDifficultyLevelInput.contentType = TMP_InputField.ContentType.IntegerNumber;

        editDifficultyAudioInput = AddPathRow(parent,
            T("歌曲音訊", "歌曲音频", "Music Audio"), 0.465f, out Button audioButton);
        audioButton.onClick.AddListener(() => PickFile(editDifficultyAudioInput,
            "Audio\0*.wav;*.ogg;*.mp3;*.aif;*.aiff\0\0",
            T("選擇歌曲音訊", "选择歌曲音频", "Choose Music Audio")));
        editDifficultyPianoInput = AddPathRow(parent,
            T("鋼琴音訊（選填）", "钢琴音频（选填）", "Piano Audio (optional)"),
            0.375f, out Button pianoButton);
        pianoButton.onClick.AddListener(() => PickFile(editDifficultyPianoInput,
            "Audio\0*.wav;*.ogg;*.mp3;*.aif;*.aiff\0\0",
            T("選擇鋼琴音訊", "选择钢琴音频", "Choose Piano Audio")));
        editDifficultyCoverInput = AddPathRow(parent,
            T("曲繪（選填）", "曲绘（选填）", "Cover (optional)"),
            0.285f, out Button coverButton);
        coverButton.onClick.AddListener(() => PickFile(editDifficultyCoverInput,
            "Images\0*.png;*.jpg;*.jpeg\0\0",
            T("選擇曲繪", "选择曲绘", "Choose Cover")));

        AddLabel(parent,
            T("新增時音訊與曲繪留空會沿用原曲；修改時未變更的檔案會保留。",
                "新增时音频与曲绘留空会沿用原曲；修改时未变更的文件会保留。",
                "Blank new assets inherit from the song; unchanged edit paths are retained."),
            0.045f, 0.17f, 0.955f, 0.235f, 14f, TextAlignmentOptions.Center);
        addDifficultySaveButton = AddButton(parent,
            T("新增並重整", "新增并刷新", "Add & Refresh"),
            0.34f, 0.065f, 0.66f, 0.15f, SaveNewDifficulty);
        updateDifficultySaveButton = AddButton(parent,
            T("儲存並重整", "保存并刷新", "Save & Refresh"),
            0.34f, 0.065f, 0.66f, 0.15f, SaveDifficultyChanges);
        addDifficultySaveButton.gameObject.SetActive(false);
    }

    private void BuildCategoryForm(Transform parent)
    {
        AddLabel(parent, T("建立新分類", "创建新分类", "Create Category"),
            0.08f, 0.63f, 0.92f, 0.75f, 23f, TextAlignmentOptions.Center);
        newCategoryInput = AddInput(parent, 0.12f, 0.47f, 0.88f, 0.58f,
            T("分類名稱", "分类名称", "Category name"));
        AddButton(parent, T("建立分類", "创建分类", "Create"),
            0.32f, 0.31f, 0.68f, 0.41f, CreateCategory);
        AddLabel(parent, T("建立後會出現在新增與修改曲目的分類下拉選單中。",
                "创建后会出现在新增与修改曲目的分类下拉选单中。",
                "The category will appear in the Add and Edit dropdowns."),
            0.10f, 0.18f, 0.90f, 0.28f, 16f, TextAlignmentOptions.Center);
    }

    /// <summary>
    /// 連結外部曲庫那一頁。
    /// </summary>
    /// <remarks>
    /// 這一頁和另外四頁的差別是它**不產生任何檔案**：連結只是把一個路徑記進
    /// <c>links.json</c>，曲子留在原處。所以頁面上不給「分類」「名稱」這些欄位 ——
    /// 那些是那個曲庫自己的事，這裡改不了也不該改。
    ///
    /// 清單裡每一行都印出實際路徑和找到幾首。印路徑是刻意的：同名的資料夾可以放在
    /// 兩顆硬碟上，只印名字的話沒辦法分辨哪一個失效了。
    /// </remarks>
    private void BuildLinkForm(Transform parent)
    {
        AddLabel(parent, T("連結只是指向那個資料夾，不會複製任何檔案。那邊的曲子可以直接玩，"
                + "但不能從這裡修改或刪除。",
                "链接只是指向那个文件夹，不会复制任何文件。那边的曲子可以直接玩，"
                + "但不能从这里修改或删除。",
                "A link points at the folder; nothing is copied. Linked songs play as usual "
                + "but cannot be edited or deleted here."),
            0.045f, 0.86f, 0.955f, 0.975f, 16f, TextAlignmentOptions.TopLeft);

        linkPathInput = AddPathRow(parent, T("曲庫資料夾", "曲库文件夹", "Library Folder"),
            0.80f, out Button browseButton);
        browseButton.onClick.AddListener(PickLibraryFolder);

        AddButton(parent, T("連結這個曲庫", "链接这个曲库", "Link Library"),
            0.22f, 0.655f, 0.52f, 0.73f, LinkChosenLibrary);
        AddButton(parent, T("重新整理", "刷新", "Refresh"),
            0.54f, 0.655f, 0.75f, 0.73f, RefreshLinkedLibraries);
        AddButton(parent, T("開啟曲庫資料夾", "打开曲库文件夹", "Open Library Folder"),
            0.77f, 0.655f, 0.955f, 0.73f, OpenLibraryFolder);

        AddLabel(parent, T("已連結的曲庫", "已链接的曲库", "Linked libraries"),
            0.045f, 0.555f, 0.40f, 0.625f, 18f, TextAlignmentOptions.MidlineLeft);

        // 把本機曲庫的實際位置印出來：「外部」是相對它而言的，而這一頁上最常見的
        // 誤選就是選到它自己（或它的上一層）。看得到路徑，那個錯就不會發生第二次。
        TextMeshProUGUI own = AddLabel(parent,
            T("本機曲庫：", "本机曲库：", "This library: ") + ExternalSongLibrary.RootPath,
            0.41f, 0.555f, 0.955f, 0.625f, 14f, TextAlignmentOptions.MidlineRight);
        own.textWrappingMode = TextWrappingModes.NoWrap;
        own.overflowMode = TextOverflowModes.Ellipsis;
        own.color = new Color(0.80f, 0.72f, 0.58f, 0.85f);

        var listObject = new GameObject("LinkList", typeof(RectTransform));
        listObject.layer = parent.gameObject.layer;
        linkListRoot = listObject.GetComponent<RectTransform>();
        SetRect(linkListRoot, parent, 0.045f, 0.02f, 0.955f, 0.55f);
    }

    // ===================== 開發者選項 =====================
    //
    // 製譜器有一整排這種工具，這裡只收**在遊戲裡發現問題時當場要用**的那幾支。第一支是
    // 長條尾端處理：玩到一首譜面覺得長條拖過頭了，不必開製譜器、載譜面、找選單。
    //
    // 它和這扇窗的另外五頁有一個本質差別：**它改的是譜面檔案的內容**。所以版面上的順序
    // 是「動到哪一份檔案 → 用什麼參數 → 先預覽 → 再寫檔」，而不是把按鈕擺在最順手的
    // 地方。預覽排在執行前面也是這個理由。

    /// <summary>開發者選項那一頁。</summary>
    private void BuildDeveloperForm(Transform parent)
    {
        AddLabel(parent,
            T("長條尾端處理：把長條的尾巴壓到「這隻手非放開不可的那一刻」之前。",
                "长条尾端处理：把长条的尾巴压到「这只手非放开不可的那一刻」之前。",
                "Hold tails: pull each tail back before the hand has to let go."),
            0.045f, 0.895f, 0.955f, 0.965f, 17f, TextAlignmentOptions.Center);

        AddLabel(parent, T("曲目", "曲目", "Song"),
            0.045f, 0.800f, 0.17f, 0.865f, 16f, TextAlignmentOptions.MidlineLeft);
        devSongLabel = AddLabel(parent, string.Empty,
            0.18f, 0.800f, 0.955f, 0.865f, 16f, TextAlignmentOptions.MidlineLeft);
        devSongLabel.textWrappingMode = TextWrappingModes.NoWrap;
        devSongLabel.overflowMode = TextOverflowModes.Ellipsis;

        AddLabel(parent, T("難度", "难度", "Difficulty"),
            0.045f, 0.715f, 0.17f, 0.780f, 16f, TextAlignmentOptions.MidlineLeft);
        devDifficultyDropdown = AddDropdown(parent, 0.18f, 0.715f, 0.60f, 0.780f);
        devScopeButton = AddButton(parent, T("範圍", "范围", "Scope"),
            0.62f, 0.715f, 0.955f, 0.780f, ToggleDevScope);

        AddLabel(parent, T("尾端至少留出", "尾端至少留出", "Keep a gap of"),
            0.045f, 0.630f, 0.24f, 0.695f, 16f, TextAlignmentOptions.MidlineLeft);
        devGapInput = AddInput(parent, 0.25f, 0.630f, 0.38f, 0.695f,
            HoldTailTool.DefaultGapMs.ToString());
        devGapInput.contentType = TMP_InputField.ContentType.IntegerNumber;
        devGapInput.text = HoldTailTool.DefaultGapMs.ToString();
        numberRanges[devGapInput] = new Vector3Int(0, 1000, 5);
        AddLabel(parent, T("毫秒", "毫秒", "ms"),
            0.39f, 0.630f, 0.52f, 0.695f, 16f, TextAlignmentOptions.MidlineLeft);

        devSequentialButton = AddButton(parent, T("前後關係", "前后关系", "Sequential"),
            0.045f, 0.545f, 0.955f, 0.610f, ToggleDevSequential);
        devRingButton = AddButton(parent, T("一串幾顆", "一串几颗", "Run length"),
            0.045f, 0.460f, 0.74f, 0.525f, ToggleDevRing);
        devRingInput = AddInput(parent, 0.76f, 0.460f, 0.88f, 0.525f, "5");
        devRingInput.contentType = TMP_InputField.ContentType.IntegerNumber;
        devRingInput.text = "5";
        numberRanges[devRingInput] = new Vector3Int(1, 16, 1);
        AddLabel(parent, T("顆", "颗", "notes"),
            0.89f, 0.460f, 0.955f, 0.525f, 16f, TextAlignmentOptions.MidlineLeft);
        devTrimAllButton = AddButton(parent, T("一律裁", "一律裁", "Trim all"),
            0.045f, 0.375f, 0.955f, 0.440f, ToggleDevTrimAll);

        devPreviewButton = AddButton(parent, T("預覽（不寫檔）", "预览（不写档）", "Preview"),
            0.11f, 0.245f, 0.47f, 0.325f, PreviewHoldTails);
        devFixButton = AddButton(parent, T("處理並寫檔", "处理并写档", "Fix & Write"),
            0.53f, 0.245f, 0.89f, 0.325f, FixHoldTails);

        AddLabel(parent,
            T("只動純長條（顫音、滑奏、斷奏不碰），也不動隱藏音符 —— 它不佔按鍵，不會逼一隻手"
                + "放開。動手之前會在譜面旁邊留一份 .holdtail.bak，而且只留第一次的原件。",
                "只动纯长条（颤音、滑奏、断奏不碰），也不动隐藏音符 —— 它不占按键，不会逼一只手"
                + "放开。动手之前会在谱面旁边留一份 .holdtail.bak，而且只留第一次的原件。",
                "Only plain holds are touched, never trills, slides, staccato or hidden notes -- a "
                + "hidden note is never pressed, so it cannot force a release. A .holdtail.bak "
                + "of the untouched original is left beside the chart the first time."),
            0.045f, 0.03f, 0.955f, 0.21f, 14f, TextAlignmentOptions.Top);

        // 四顆切換鈕的字就是它們的值，所以一建好就要寫上去 —— 上面傳進 AddButton 的那幾個
        // 短詞只是給物件取個看得懂的名字。
        RefreshDeveloperCaptions();
    }

    private void ToggleDevScope()
    {
        devScope = devScope == DevScope.Difficulty ? DevScope.Song
            : devScope == DevScope.Song ? DevScope.Library
            : DevScope.Difficulty;
        holdTailArmedUntil = 0f;
        RefreshDeveloperCaptions();
    }

    private void ToggleDevSequential()
    {
        devSequentialGap = !devSequentialGap;
        holdTailArmedUntil = 0f;
        RefreshDeveloperCaptions();
    }

    private void ToggleDevRing()
    {
        devRingLimit = !devRingLimit;
        holdTailArmedUntil = 0f;
        RefreshDeveloperCaptions();
    }

    private void ToggleDevTrimAll()
    {
        devTrimAll = !devTrimAll;
        holdTailArmedUntil = 0f;
        RefreshDeveloperCaptions();
    }

    /// <summary>
    /// 四顆切換鈕的字就是它們現在的值。
    /// </summary>
    /// <remarks>
    /// 這扇窗沒有勾選框，而且不該為了這一頁長出一個 —— 琴鍵的游標只認 Button 和輸入欄
    /// （見 <see cref="KindOf"/>），多一種控制項就要在那裡多一個分支。按鈕把狀態寫在自己
    /// 的字上，滑鼠和琴鍵都不用改。
    ///
    /// 「一律裁到同手下一顆」打開時另外兩個選項沒有意義（那條規則根本不看衝突），所以跟著
    /// 停用 —— 和製譜器那個對話框的 sync() 同一個行為。停用的控制項會自動從琴鍵的游標順序
    /// 裡消失，因為 <see cref="CollectFocusables"/> 收的是「按得動的」。
    /// </remarks>
    private void RefreshDeveloperCaptions()
    {
        SetButtonCaption(devScopeButton,
            devScope == DevScope.Library
                ? T("範圍：整個曲庫（全部曲目）", "范围：整个曲库（全部曲目）",
                    "Scope: the whole library")
                : devScope == DevScope.Song
                    ? T("範圍：這首全部難度", "范围：这首全部难度", "Scope: every difficulty")
                    : T("範圍：只這個難度", "范围：只这个难度", "Scope: this difficulty"));
        SetButtonCaption(devSequentialButton, devSequentialGap
            ? T("同手下一顆沒重疊到就留間隔：開", "同手下一颗没重叠到就留间隔：开",
                "Gap before a note that does not overlap: on")
            : T("同手下一顆沒重疊到就留間隔：關", "同手下一颗没重叠到就留间隔：关",
                "Gap before a note that does not overlap: off"));
        SetButtonCaption(devRingButton, devRingLimit
            ? T("長押底下串超過幾顆同手音就放開：開", "长押底下串超过几颗同手音就放开：开",
                "Release after this many notes underneath: on")
            : T("長押底下串超過幾顆同手音就放開：關", "长押底下串超过几颗同手音就放开：关",
                "Release after this many notes underneath: off"));
        SetButtonCaption(devTrimAllButton, devTrimAll
            ? T("一律裁到同手下一顆（分解和弦也砍）：開", "一律裁到同手下一颗（分解和弦也砍）：开",
                "Always trim to the next note of that hand: on")
            : T("一律裁到同手下一顆（分解和弦也砍）：關", "一律裁到同手下一颗（分解和弦也砍）：关",
                "Always trim to the next note of that hand: off"));

        if (devSequentialButton != null) devSequentialButton.interactable = !devTrimAll;
        if (devRingButton != null) devRingButton.interactable = !devTrimAll;
        if (devRingInput != null) devRingInput.interactable = devRingLimit && !devTrimAll;
        // 整首（或整個曲庫）都要處理的時候，選哪一個難度沒有意義。
        if (devDifficultyDropdown != null)
            devDifficultyDropdown.interactable = devScope == DevScope.Difficulty;
    }

    private static void SetButtonCaption(Button button, string caption)
    {
        if (button == null) return;
        TextMeshProUGUI label = button.GetComponentInChildren<TextMeshProUGUI>(true);
        if (label == null) return;
        label.text = caption;
        ClassicalBookUITheme.ApplyLocalizedFont(label);
    }

    /// <summary>開窗時把這一頁對準選歌畫面現在停在哪一首、哪一個難度。</summary>
    private void RefreshDeveloperForm()
    {
        string id = selection != null ? selection.SelectedExternalSongId : null;
        devDifficulties = string.IsNullOrEmpty(id)
            ? new List<ExternalSongLibrary.DifficultyInfo>()
            : ExternalSongLibrary.GetDifficulties(id, out _);

        var labels = new List<string>();
        for (int i = 0; i < devDifficulties.Count; i++) labels.Add(devDifficulties[i].DisplayLabel);
        // 預選使用者剛剛在選歌畫面挑的那個難度。開這一頁的理由幾乎都是「剛才玩的那一份
        // 譜面有問題」，所以預設值該是那一份，不是清單上的第一個。
        string preferred = labels.Count > 0 ? labels[0] : null;
        string playing = selection != null && selection.GetSelectedSong() != null
            ? selection.GetSelectedSong().difficultyName
            : null;
        if (!string.IsNullOrEmpty(playing))
        {
            for (int i = 0; i < devDifficulties.Count; i++)
            {
                if (!string.Equals(devDifficulties[i].difficultyName, playing,
                        StringComparison.OrdinalIgnoreCase)) continue;
                preferred = devDifficulties[i].DisplayLabel;
                break;
            }
        }
        if (devDifficultyDropdown != null) devDifficultyDropdown.SetOptions(labels, preferred);

        if (devSongLabel != null)
        {
            devSongLabel.text = string.IsNullOrEmpty(id)
                ? T("（選歌畫面現在停的是內建或連結來的曲目）", "（选歌画面现在停的是内置或链接来的曲目）",
                    "(the song selection is on a built-in or linked song)")
                : selection.SelectedSongTitle;
            ClassicalBookUITheme.ApplyLocalizedFont(devSongLabel);
        }

        holdTailArmedUntil = 0f;
        SetHoldTailButtons(holdTailPass == null);
        RefreshDeveloperCaptions();
        SetStatus(string.IsNullOrEmpty(id)
            ? T("這一頁只能改玩家匯入的曲目。請先在選歌畫面選一首。",
                "这一页只能改玩家导入的曲目。请先在选歌画面选一首。",
                "Only imported songs can be changed here. Pick one in song selection first.")
            : T("先按「預覽」看會改幾顆，再決定要不要寫檔。",
                "先按「预览」看会改几颗，再决定要不要写档。",
                "Preview first to see how many notes would change."));
    }

    private ExternalSongLibrary.DifficultyInfo SelectedDevDifficulty()
    {
        string selected = devDifficultyDropdown?.SelectedValue;
        ExternalSongLibrary.DifficultyInfo info = devDifficulties.Find(item =>
            item != null && string.Equals(item.DisplayLabel, selected, StringComparison.Ordinal));
        if (info == null && devDifficulties.Count > 0) info = devDifficulties[0];
        return info;
    }

    private HoldTailTool.Options ReadHoldTailOptions()
    {
        int.TryParse(devGapInput != null ? devGapInput.text : null, out int gap);
        int.TryParse(devRingInput != null ? devRingInput.text : null, out int ring);
        return new HoldTailTool.Options
        {
            gapMs = Mathf.Clamp(gap, 0, 1000),
            onlyConflicts = !devTrimAll,
            sequentialGap = devSequentialGap,
            maxRingNotes = devRingLimit ? Mathf.Clamp(ring, 1, 16) : 0
        };
    }

    /// <summary>這次要動的譜面檔案。拿不到就把原因寫進 <paramref name="message"/>。</summary>
    private List<string> CollectDeveloperCharts(out string message)
    {
        var charts = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (devScope == DevScope.Library)
        {
            List<string> ids = ExternalSongLibrary.GetOwnedSongIds();
            for (int i = 0; i < ids.Count; i++)
            {
                List<ExternalSongLibrary.DifficultyInfo> all =
                    ExternalSongLibrary.GetDifficulties(ids[i], out _);
                for (int d = 0; d < all.Count; d++) AddDeveloperChart(charts, seen, all[d]);
            }
            message = charts.Count > 0
                ? null
                : T("曲庫裡沒有找得到的 JSON 譜面檔案。", "曲库里没有找得到的 JSON 谱面文件。",
                    "No JSON chart files were found in the library.");
            return charts;
        }

        string id = selection != null ? selection.SelectedExternalSongId : null;
        if (string.IsNullOrEmpty(id))
        {
            message = T("請先在選歌畫面選一首玩家匯入的曲目；內建與連結來的曲目不能從這裡改。"
                    + "（要一次處理全部，把範圍切到「整個曲庫」。）",
                "请先在选歌画面选一首玩家导入的曲目；内置与链接来的曲目不能从这里改。"
                    + "（要一次处理全部，把范围切到「整个曲库」。）",
                "Pick an imported song in song selection first. Built-in and linked songs are "
                    + "read-only. To do them all at once, switch the scope to the whole library.");
            return charts;
        }
        if (devDifficulties.Count == 0)
            devDifficulties = ExternalSongLibrary.GetDifficulties(id, out _);

        if (devScope == DevScope.Song)
        {
            for (int i = 0; i < devDifficulties.Count; i++)
                AddDeveloperChart(charts, seen, devDifficulties[i]);
        }
        else AddDeveloperChart(charts, seen, SelectedDevDifficulty());

        message = charts.Count > 0
            ? null
            : T("找不到這首曲目的 JSON 譜面檔案。", "找不到这首曲目的 JSON 谱面文件。",
                "No JSON chart file was found for this song.");
        return charts;
    }

    private static void AddDeveloperChart(List<string> charts, HashSet<string> seen,
        ExternalSongLibrary.DifficultyInfo info)
    {
        string path = info?.chartPath;
        if (string.IsNullOrEmpty(path)) return;
        // XML 的譜面匯入時就轉成 JSON 了，所以曲庫裡不該有；真的有的話這支工具讀不懂。
        if (!path.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) return;
        // 同一份譜面被好幾個難度共用是常見的（有的只差 level），同一個檔案裁兩次沒意義。
        if (!seen.Add(path)) return;
        if (File.Exists(path)) charts.Add(path);
    }

    private void PreviewHoldTails()
    {
        holdTailArmedUntil = 0f;
        StartHoldTailPass(true, false);
    }

    private void FixHoldTails()
    {
        // 和刪除曲目同一套：改檔案的動作要按兩次。第一次順便把預覽跑完，所以那句確認訊息
        // 裡就寫著「會改幾顆、備份佔多少」—— 要確認的正是那兩個數字。
        bool armed = Time.unscaledTime <= holdTailArmedUntil;
        holdTailArmedUntil = 0f;
        StartHoldTailPass(!armed, !armed);
    }

    /// <summary>
    /// 跑一輪。<paramref name="arming"/> 為 true 表示這是「處理」的第一下，只預覽然後等確認。
    /// </summary>
    private void StartHoldTailPass(bool dryRun, bool arming)
    {
        if (holdTailPass != null) return;       // 跑著的時候兩顆鈕都停用，這裡只是保險
        List<string> charts = CollectDeveloperCharts(out string message);
        if (charts.Count == 0)
        {
            SetStatus(message, false);
            return;
        }

        HoldTailTool.Options options = ReadHoldTailOptions();
        MonoBehaviour runner = HoldTailRunner;
        if (runner == null)
        {
            // 沒有地方跑 coroutine 就只好卡著做完。整個曲庫會停好幾秒，但那比「按了沒反應」
            // 好 —— 而且這條路平常走不到。
            FinishHoldTailPass(HoldTailTool.Run(charts, options, dryRun), charts, dryRun, arming);
            return;
        }
        SetHoldTailButtons(false);
        holdTailPass = runner.StartCoroutine(HoldTailPass(charts, options, dryRun, arming));
    }

    /// <summary>
    /// 一幀做幾份，做滿 <see cref="HoldTailFrameBudgetMs"/> 就讓出去。
    /// </summary>
    /// <remarks>
    /// 一份譜面平均 9 毫秒（這個曲庫 469 份共 407 MB 的 JSON），所以整個曲庫掃一遍要 4.3 秒，
    /// 寫檔還要再加上備份的複製。一口氣做完就是畫面停著不動好幾秒 —— 使用者分不出那是當掉
    /// 還是在做事，而這支工具正在改他的譜面。
    /// </remarks>
    private IEnumerator HoldTailPass(List<string> charts, HoldTailTool.Options options,
        bool dryRun, bool arming)
    {
        var summary = new HoldTailTool.Summary();
        var clock = Stopwatch.StartNew();
        for (int i = 0; i < charts.Count; i++)
        {
            HoldTailTool.ProcessOne(charts[i], options, dryRun, summary);
            if (clock.Elapsed.TotalMilliseconds < HoldTailFrameBudgetMs) continue;
            clock.Restart();
            if (charts.Count > 1)
            {
                SetStatus(Localize.F(
                    dryRun ? "掃描中… {0} / {1} 份譜面。" : "處理中… {0} / {1} 份譜面。",
                    dryRun ? "扫描中… {0} / {1} 份谱面。" : "处理中… {0} / {1} 份谱面。",
                    dryRun ? "Scanning... {0} / {1} charts." : "Working... {0} / {1} charts.",
                    i + 1, charts.Count));
            }
            yield return null;
        }
        holdTailPass = null;
        SetHoldTailButtons(true);
        FinishHoldTailPass(summary, charts, dryRun, arming);
    }

    private void FinishHoldTailPass(HoldTailTool.Summary summary, List<string> charts,
        bool dryRun, bool arming)
    {
        if (!dryRun)
        {
            // 譜面的內容變了，算好的密度、雷達、節奏點全部不能用了（而那份快取靠檔案大小
            // 判斷新舊，這種改動常常一個字節都沒變）。
            if (summary.trimmed > 0)
                for (int i = 0; i < charts.Count; i++) ChartAnalysisCache.Forget(charts[i]);
            SetStatus(DescribeHoldTails(summary, false), summary.failed == 0);
            return;
        }

        if (!arming || summary.trimmed == 0)
        {
            SetStatus(DescribeHoldTails(summary, true),
                summary.failed == 0 && summary.trimmed > 0);
            return;
        }

        holdTailArmedUntil = Time.unscaledTime + 8f;
        string confirm = DescribeHoldTails(summary, true) + "\n"
            + T("請在 8 秒內再按一次「處理並寫檔」確認。",
                "请在 8 秒内再按一次「处理并写档」确认。",
                "Press Fix & Write again within 8 seconds to confirm.");
        if (summary.backupBytes > 0)
        {
            confirm += Localize.F("（原件備份會佔掉 {0} MB。）", "（原件备份会占掉 {0} MB。）",
                " The backups will take {0} MB.", Megabytes(summary.backupBytes));
        }
        SetStatus(confirm, false);
    }

    /// <summary>一幀最多花在裁長條上的毫秒數。</summary>
    private const double HoldTailFrameBudgetMs = 8.0;

    /// <summary>
    /// 借來跑 coroutine 的那個元件。
    /// </summary>
    /// <remarks>
    /// **這個元件自己跑不了。** <see cref="Attach"/> 最後把它的 host 關掉了（窗本體是另一個
    /// 物件，開窗時掛到設定頁底下），而關著的 GameObject 上 <c>StartCoroutine</c> 不會跑 ——
    /// 它不丟例外，只是安靜地什麼都不做。選曲管理器在設定頁開著的時候一定是活的，因為設定頁
    /// 就是從它開出來的。
    /// </remarks>
    private MonoBehaviour HoldTailRunner =>
        selection != null && selection.isActiveAndEnabled ? selection : null;

    private void SetHoldTailButtons(bool on)
    {
        // 停用的控制項會自動從琴鍵的游標順序裡消失（CollectFocusables 收的是按得動的），
        // 所以跑的時候用琴也按不到第二下。
        if (devPreviewButton != null) devPreviewButton.interactable = on;
        if (devFixButton != null) devFixButton.interactable = on;
    }

    private static string Megabytes(long bytes)
    {
        double megabytes = bytes / 1048576.0;
        return megabytes >= 10.0
            ? megabytes.ToString("0", System.Globalization.CultureInfo.InvariantCulture)
            : megabytes.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string DescribeHoldTails(HoldTailTool.Summary summary, bool dryRun)
    {
        if (summary == null) return string.Empty;
        var text = new System.Text.StringBuilder();
        string seconds = (summary.shortenedMs / 1000.0).ToString("0.0",
            System.Globalization.CultureInfo.InvariantCulture);
        if (summary.trimmed == 0)
        {
            text.Append(Localize.F(
                "看過 {0} 份譜面、{1} 顆長條，沒有一顆的尾端需要動。",
                "看过 {0} 份谱面、{1} 颗长条，没有一颗的尾端需要动。",
                "Looked at {0} charts and {1} holds; no tail needs changing.",
                summary.charts, summary.holds));
        }
        else if (dryRun)
        {
            text.Append(Localize.F(
                "預覽：{0} 份譜面、{1} 顆長條，其中 {2} 顆的尾端會縮短，共 {3} 秒；最長一顆砍掉 {4} 毫秒。",
                "预览：{0} 份谱面、{1} 颗长条，其中 {2} 颗的尾端会缩短，共 {3} 秒；最长一颗砍掉 {4} 毫秒。",
                "Preview: {0} charts, {1} holds, {2} tails would be shortened by {3}s in total; "
                + "the longest cut is {4} ms.",
                summary.charts, summary.holds, summary.trimmed, seconds, summary.longestCutMs));
        }
        else
        {
            text.Append(Localize.F(
                "已處理：{0} 份譜面、{1} 顆長條，{2} 顆的尾端縮短，共 {3} 秒；最長一顆砍掉 {4} 毫秒。",
                "已处理：{0} 份谱面、{1} 颗长条，{2} 颗的尾端缩短，共 {3} 秒；最长一颗砍掉 {4} 毫秒。",
                "Done: {0} charts, {1} holds, {2} tails shortened by {3}s in total; "
                + "the longest cut is {4} ms.",
                summary.charts, summary.holds, summary.trimmed, seconds, summary.longestCutMs));
            text.Append("\n");
            text.Append(Localize.F(
                "其中 {0} 顆的聲音長度跟著縮；原件留在旁邊的 .holdtail.bak（這次留了 {1} 份）。",
                "其中 {0} 颗的声音长度跟着缩；原件留在旁边的 .holdtail.bak（这次留了 {1} 份）。",
                "{0} of them had their sound length follow. A .holdtail.bak of the original sits "
                + "beside the chart ({1} written this time).",
                summary.soundFollowed, summary.backups));
        }
        if (summary.failed > 0)
        {
            text.Append("\n");
            text.Append(Localize.F("有 {0} 份讀不起來：{1}", "有 {0} 份读不起来：{1}",
                "{0} charts could not be read: {1}",
                summary.failed, summary.firstError ?? string.Empty));
        }
        return text.ToString();
    }

    /// <summary>重畫連結清單。每次開窗、每次連結或解除之後都要叫。</summary>
    /// <remarks>
    /// 整排重建而不是就地更新：行數會變，而每一行上面那顆「解除連結」綁的是**那一個
    /// 路徑**。留著舊的按鈕去改它的文字，遲早會出現按下去解除到別一個的狀況。
    /// </remarks>
    private void RefreshLinkList()
    {
        if (linkListRoot == null) return;
        for (int i = linkListRoot.childCount - 1; i >= 0; i--)
        {
            GameObject child = linkListRoot.GetChild(i).gameObject;
            // 先關掉再丟。Destroy 要到這一幀結束才生效，而琴鍵的游標收的是「當下
            // 看得見又按得動的」—— 不先關掉的話，剛被丟掉的那一行還會被收進去，
            // 游標框就停在一個下一幀就不存在的位置上。
            child.SetActive(false);
            Destroy(child);
        }

        List<ExternalSongLibrary.LinkedLibrary> links =
            ExternalSongLibrary.GetLinkedLibraryStatus();
        if (links.Count == 0)
        {
            AddLabel(linkListRoot, T("還沒有連結任何曲庫。", "还没有链接任何曲库。",
                    "No libraries are linked yet."),
                0f, 0.84f, 1f, 1f, 16f, TextAlignmentOptions.MidlineLeft);
            return;
        }

        // 一頁最多六行。再多就該用捲動的清單，而那是另一件事 —— 真的連到第七個
        // 曲庫的人，先看得到前六個加一行「還有幾個」比看到被切掉的半行好。
        const int maxRows = 6;
        int shown = Mathf.Min(links.Count, maxRows);
        float rowHeight = 1f / maxRows;
        for (int i = 0; i < shown; i++)
        {
            ExternalSongLibrary.LinkedLibrary link = links[i];
            float top = 1f - i * rowHeight;
            float bottom = top - rowHeight * 0.86f;
            string count = link.exists
                ? Localize.SF("{0} 首", link.songCount)
                : T("找不到", "找不到", "missing");
            TextMeshProUGUI label = AddLabel(linkListRoot, link.path + "　(" + count + ")",
                0f, bottom, 0.76f, top, 15f, TextAlignmentOptions.MidlineLeft);
            label.textWrappingMode = TextWrappingModes.NoWrap;
            label.overflowMode = TextOverflowModes.Ellipsis;
            // 找不到的那一行印成警示色，但**留在清單上** —— 外接硬碟插回來就會自己好，
            // 自動移除等於替玩家決定那個曲庫不要了。
            if (!link.exists) label.color = new Color(1f, 0.72f, 0.45f);

            string path = link.path;
            AddButton(linkListRoot, T("解除連結", "解除链接", "Unlink"),
                0.78f, bottom, 1f, top, () => UnlinkLibrary(path));
        }

        if (links.Count > shown)
        {
            AddLabel(linkListRoot, Localize.SF("…另外還有 {0} 個連結。", links.Count - shown),
                0f, 0f, 1f, rowHeight * 0.86f, 15f, TextAlignmentOptions.MidlineLeft);
        }
    }

    private void PickLibraryFolder()
    {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        string path = WindowsFolderPicker.TryPick(
            T("選擇要連結的曲庫資料夾", "选择要链接的曲库文件夹", "Choose a library folder"));
        if (!string.IsNullOrEmpty(path)) linkPathInput.text = path;
        else SetStatus(T("沒有選擇資料夾。也可以直接把完整路徑貼進上面那一欄。",
            "没有选择文件夹。也可以直接把完整路径粘贴到上面那一栏。",
            "No folder chosen. You can also paste the full path above."));
#else
        SetStatus(T("此平台請直接貼上完整資料夾路徑。", "此平台请直接粘贴完整文件夹路径。",
            "Paste the full folder path on this platform."));
#endif
    }

    private void LinkChosenLibrary()
    {
        if (!ExternalSongLibrary.LinkLibrary(linkPathInput?.text, out string message))
        {
            SetStatus(message, false);
            return;
        }
        linkPathInput.text = string.Empty;
        RefreshLinkList();
        selection.RefreshSongLibrary();
        SetStatus(message + "\n" + T("選歌畫面已經重新整理。", "选歌画面已经刷新。",
            "Song selection was refreshed."), true);
    }

    private void UnlinkLibrary(string path)
    {
        if (!ExternalSongLibrary.UnlinkLibrary(path, out string message))
        {
            SetStatus(message, false);
            return;
        }
        RefreshLinkList();
        selection.RefreshSongLibrary();
        SetStatus(message, true);
        FocusFirst();
    }

    /// <summary>重掃一次：外接硬碟插回來、或那邊剛加了幾首。</summary>
    private void RefreshLinkedLibraries()
    {
        RefreshLinkList();
        selection.RefreshSongLibrary();
        SetStatus(T("已重新掃描連結的曲庫並重整選歌畫面。", "已重新扫描链接的曲库并刷新选歌画面。",
            "Linked libraries were rescanned and song selection refreshed."), true);
    }

    private void OpenWindowAt(Transform parent)
    {
        if (window == null || parent == null) return;
        window.transform.SetParent(parent, false);
        ReserveRoomForKeyBar();
        ApplyManagementMode();
        window.SetActive(true);
        window.transform.SetAsLastSibling();
        if (managementMode == ManagementMode.Add)
        {
            RefreshCategoryDropdown(ExternalSongLibrary.DefaultCategory);
            if (string.IsNullOrWhiteSpace(difficultyInput.text)) difficultyInput.text = "Real";
            if (string.IsNullOrWhiteSpace(levelInput.text)) levelInput.text = "1";
            SetStatus(T("請分別選擇譜面、音訊與曲繪；匯入前會檢查格式與曲目結構。",
                "请分别选择谱面、音频与曲绘；导入前会检查格式与曲目结构。",
                "Choose each asset separately. The chart and generated song structure are validated before import."));
        }
        else if (managementMode == ManagementMode.CreateCategory)
        {
            SetStatus(T("ALL 會自動彙整全部曲目，不能建立或指派；一般曲目預設使用 Other。",
                "ALL 会自动汇总全部曲目，不能创建或指派；一般曲目默认使用 Other。",
                "ALL is generated automatically and cannot be assigned. Songs default to Other."));
        }
        else if (managementMode == ManagementMode.LinkLibrary)
        {
            RefreshLinkList();
            SetStatus(T("選一個底下放著曲目資料夾（各有 register.json）的資料夾。那個曲庫自己的"
                + " library.json 會被拿來分類。",
                "选一个底下放着曲目文件夹（各有 register.json）的文件夹。那个曲库自己的"
                + " library.json 会被拿来分类。",
                "Choose a folder whose subfolders each contain a register.json. "
                + "That library's own library.json supplies the categories."));
        }
        else if (managementMode == ManagementMode.DeveloperTools) RefreshDeveloperForm();
        else LoadSelected();

        // 開窗就讓游標停在第一顆上。用琴的人要先看得到游標在哪裡，才知道自己在哪一層。
        FocusFirst();
    }

    private void ApplyManagementMode()
    {
        bool add = managementMode == ManagementMode.Add;
        bool edit = managementMode == ManagementMode.Edit;
        bool delete = managementMode == ManagementMode.Delete;
        addGroup.SetActive(add);
        selectionGroup.SetActive(edit || delete);
        categoryGroup.SetActive(managementMode == ManagementMode.CreateCategory);
        if (linkGroup != null) linkGroup.SetActive(managementMode == ManagementMode.LinkLibrary);
        if (devGroup != null) devGroup.SetActive(managementMode == ManagementMode.DeveloperTools);
        if (saveButton != null) saveButton.gameObject.SetActive(edit);
        if (deleteButton != null) deleteButton.gameObject.SetActive(delete);
        if (manageDifficultyButton != null) manageDifficultyButton.gameObject.SetActive(edit);
        if (difficultyManagementGroup != null) difficultyManagementGroup.SetActive(false);
        SetSongDetailsVisible(true);
        if (editTitleInput != null) editTitleInput.interactable = edit;
        if (editAuthorInput != null) editAuthorInput.interactable = edit;
        if (editCategoryDropdown != null)
        {
            editCategoryDropdown.visible = edit;
            editCategoryDropdown.interactable = edit;
        }
        if (editCategoryReadOnly != null) editCategoryReadOnly.SetActive(delete);

        if (windowTitle == null) return;
        switch (managementMode)
        {
            case ManagementMode.Edit:
                windowTitle.text = T("修改曲目", "修改曲目", "Edit Song");
                break;
            case ManagementMode.Delete:
                windowTitle.text = T("刪除曲目", "删除曲目", "Delete Song");
                break;
            case ManagementMode.CreateCategory:
                windowTitle.text = T("建立分類", "创建分类", "Create Category");
                break;
            case ManagementMode.LinkLibrary:
                windowTitle.text = T("連結外部曲庫", "链接外部曲库", "Link External Library");
                break;
            case ManagementMode.DeveloperTools:
                windowTitle.text = T("開發者選項", "开发者选项", "Developer Tools");
                break;
            default:
                windowTitle.text = T("新增曲目", "新增曲目", "Add Song");
                break;
        }
    }

    private ExternalSongLibrary.StructuredImportRequest ReadRequest()
    {
        int.TryParse(levelInput?.text, out int level);
        return new ExternalSongLibrary.StructuredImportRequest
        {
            chartPath = chartInput?.text,
            displayName = addTitleInput?.text,
            author = addAuthorInput?.text,
            audioPath = audioInput?.text,
            pianoAudioPath = pianoInput?.text,
            coverPath = coverInput?.text,
            difficultyName = difficultyInput?.text,
            difficultyLevel = level,
            category = SelectedCategory()
        };
    }

    private void ValidateStructured()
    {
        ExternalSongLibrary.ValidationResult result =
            ExternalSongLibrary.ValidateStructured(ReadRequest());
        SetStatus(result.ToDisplayText(), result.IsValid);
    }

    private void ImportStructured()
    {
        if (!ExternalSongLibrary.ImportStructured(ReadRequest(), out string id, out string message))
        {
            SetStatus(message, false);
            return;
        }

        selection.RefreshSongLibraryAndFocus(id);
        ClearAddForm();
        RefreshCategoryDropdown(ExternalSongLibrary.DefaultCategory);
        SetStatus(message + "\n" + T("已重新整理選歌畫面並定位到剛加入的曲子；仍可自由切換曲目。",
            "已刷新选歌画面并定位到刚加入的曲子；仍可自由切换曲目。",
            "Song selection was refreshed and focused on the new song. Navigation remains unlocked."), true);
    }

    private void LoadSelected()
    {
        string id = selection.SelectedExternalSongId;
        editTitleInput.text = selection.SelectedSongTitle;
        editAuthorInput.text = selection.SelectedSongAuthor;
        RefreshCategoryDropdown(selection.SelectedSongCategory);
        if (editCategoryLabel != null)
        {
            editCategoryLabel.text = string.IsNullOrWhiteSpace(selection.SelectedSongCategory)
                ? ExternalSongLibrary.DefaultCategory
                : selection.SelectedSongCategory;
            ClassicalBookUITheme.ApplyLocalizedFont(editCategoryLabel);
        }
        bool editable = !string.IsNullOrEmpty(id);
        editTitleInput.interactable = editable && managementMode == ManagementMode.Edit;
        editAuthorInput.interactable = editable && managementMode == ManagementMode.Edit;
        editCategoryDropdown.interactable = editable && managementMode == ManagementMode.Edit;
        if (saveButton != null) saveButton.interactable = editable;
        if (deleteButton != null) deleteButton.interactable = editable;
        SetStatus(editable
            ? T("已載入目前選擇的玩家曲目。", "已载入当前选择的玩家曲目。",
                "Loaded the selected imported song.")
            : T("內建曲目只能查看，不能修改或刪除。", "内置曲目只能查看，不能修改或删除。",
                "Built-in songs are read-only."), editable);
    }

    private void SaveSelected()
    {
        string id = selection.SelectedExternalSongId;
        if (string.IsNullOrEmpty(id))
        {
            SetStatus(T("請先在選歌畫面選擇玩家匯入的曲目。", "请先在选歌画面选择玩家导入的曲目。",
                "Select an imported song first."), false);
            return;
        }
        if (ExternalSongLibrary.Update(id, editTitleInput.text, editAuthorInput.text, SelectedCategory(false),
                out string message))
        {
            selection.RefreshSongLibraryAndFocus(id);
            SetStatus(message, true);
        }
        else SetStatus(message, false);
    }

    private void OpenDifficultyManagement()
    {
        string id = selection.SelectedExternalSongId;
        if (string.IsNullOrEmpty(id))
        {
            SetStatus(T("內建曲目無法修改難度。", "内置曲目无法修改难度。",
                "Built-in song difficulties are read-only."), false);
            return;
        }

        RefreshDifficultyList();
        SetSongDetailsVisible(false);
        difficultyManagementGroup.SetActive(true);
        difficultyManagementGroup.transform.SetAsLastSibling();
        BeginEditDifficulty();
        // 換了一層。「管理難度」那顆還活著、只是被蓋住了，游標留在上面的話框會停在
        // 一個看不見的地方。
        if (focused != null) FocusFirst();
    }

    private void CloseDifficultyManagement()
    {
        if (difficultyManagementGroup != null) difficultyManagementGroup.SetActive(false);
        SetSongDetailsVisible(true);
        if (focused != null) FocusFirst();
    }

    private void SetSongDetailsVisible(bool visible)
    {
        if (selectionGroup == null) return;
        for (int i = 0; i < selectionGroup.transform.childCount; i++)
        {
            GameObject child = selectionGroup.transform.GetChild(i).gameObject;
            if (child == difficultyManagementGroup) continue;
            if (child.name == "CategoryOptions")
            {
                child.SetActive(false);
                continue;
            }
            child.SetActive(visible);
        }
        if (!visible) return;

        bool edit = managementMode == ManagementMode.Edit;
        bool delete = managementMode == ManagementMode.Delete;
        if (saveButton != null) saveButton.gameObject.SetActive(edit);
        if (deleteButton != null) deleteButton.gameObject.SetActive(delete);
        if (manageDifficultyButton != null) manageDifficultyButton.gameObject.SetActive(edit);
        if (editCategoryDropdown != null) editCategoryDropdown.visible = edit;
        if (editCategoryReadOnly != null) editCategoryReadOnly.SetActive(delete);
    }

    private void RefreshDifficultyList(string preferred = null)
    {
        string id = selection.SelectedExternalSongId;
        difficultyInfos = ExternalSongLibrary.GetDifficulties(id, out string message);
        var labels = new List<string>();
        for (int i = 0; i < difficultyInfos.Count; i++)
            labels.Add(difficultyInfos[i].DisplayLabel);

        if (difficultyDropdown != null)
            difficultyDropdown.SetOptions(labels,
                string.IsNullOrEmpty(preferred) && labels.Count > 0 ? labels[0] : preferred);
        LoadDifficultyForm();
        SetStatus(message, difficultyInfos.Count > 0);
    }

    private ExternalSongLibrary.DifficultyInfo GetSelectedDifficulty()
    {
        string selected = difficultyDropdown?.SelectedValue;
        ExternalSongLibrary.DifficultyInfo info = difficultyInfos.Find(item =>
            item != null && string.Equals(item.DisplayLabel, selected, StringComparison.Ordinal));
        if (info == null && difficultyInfos.Count > 0) info = difficultyInfos[0];
        return info;
    }

    private void LoadDifficultyForm()
    {
        ExternalSongLibrary.DifficultyInfo info = GetSelectedDifficulty();
        selectedDifficultyIndex = info?.index ?? -1;
        if (info == null) return;
        editDifficultyNameInput.text = info.difficultyName ?? string.Empty;
        editDifficultyLevelInput.text = info.difficultyLevel.ToString();
        editDifficultyChartInput.text = info.chartPath ?? string.Empty;
        editDifficultyAudioInput.text = info.audioPath ?? string.Empty;
        editDifficultyPianoInput.text = info.pianoAudioPath ?? string.Empty;
        editDifficultyCoverInput.text = info.coverPath ?? string.Empty;
    }

    private void BeginAddDifficulty()
    {
        selectedDifficultyIndex = -1;
        editDifficultyNameInput.text = string.Empty;
        editDifficultyLevelInput.text = "1";
        editDifficultyChartInput.text = string.Empty;
        editDifficultyAudioInput.text = string.Empty;
        editDifficultyPianoInput.text = string.Empty;
        editDifficultyCoverInput.text = string.Empty;
        addDifficultySaveButton.gameObject.SetActive(true);
        updateDifficultySaveButton.gameObject.SetActive(false);
        SetStatus(T("新增難度需要譜面、難度名稱與等級；音訊和曲繪留空會沿用原曲。",
            "新增难度需要谱面、难度名称与等级；音频和曲绘留空会沿用原曲。",
            "A chart, difficulty name and level are required. Blank assets inherit from the song."));
    }

    private void BeginEditDifficulty()
    {
        LoadDifficultyForm();
        addDifficultySaveButton.gameObject.SetActive(false);
        updateDifficultySaveButton.gameObject.SetActive(true);
        SetStatus(T("修改名稱或等級即可；只有重新選擇的檔案才會被替換。",
            "修改名称或等级即可；只有重新选择的文件才会被替换。",
            "Edit the name or level; only newly selected files are replaced."), true);
    }

    private ExternalSongLibrary.DifficultyEditRequest ReadDifficultyRequest(bool adding)
    {
        int.TryParse(editDifficultyLevelInput?.text, out int level);
        ExternalSongLibrary.DifficultyInfo current = adding ? null : GetSelectedDifficulty();
        return new ExternalSongLibrary.DifficultyEditRequest
        {
            difficultyName = editDifficultyNameInput?.text,
            difficultyLevel = level,
            chartPath = ChangedPath(editDifficultyChartInput?.text, current?.chartPath, adding),
            audioPath = ChangedPath(editDifficultyAudioInput?.text, current?.audioPath, adding),
            pianoAudioPath = ChangedPath(editDifficultyPianoInput?.text, current?.pianoAudioPath, adding),
            coverPath = ChangedPath(editDifficultyCoverInput?.text, current?.coverPath, adding)
        };
    }

    private static string ChangedPath(string entered, string existing, bool adding)
    {
        string value = (entered ?? string.Empty).Trim().Trim('"');
        if (!adding && string.Equals(value, existing ?? string.Empty,
                StringComparison.OrdinalIgnoreCase))
            return null;
        return value;
    }

    private void SaveNewDifficulty()
    {
        string id = selection.SelectedExternalSongId;
        if (!ExternalSongLibrary.AddDifficulty(id, ReadDifficultyRequest(true), out string message))
        {
            SetStatus(message, false);
            return;
        }

        string preferredName = editDifficultyNameInput.text.Trim();
        selection.RefreshSongLibraryAndFocus(id);
        RefreshDifficultyListByName(preferredName);
        SetStatus(message, true);
        BeginEditDifficulty();
    }

    private void SaveDifficultyChanges()
    {
        ExternalSongLibrary.DifficultyInfo current = GetSelectedDifficulty();
        if (current == null)
        {
            SetStatus(T("請先選擇難度。", "请先选择难度。", "Select a difficulty first."), false);
            return;
        }
        string id = selection.SelectedExternalSongId;
        string preferredName = editDifficultyNameInput.text.Trim();
        if (!ExternalSongLibrary.UpdateDifficulty(id, current.index,
                ReadDifficultyRequest(false), out string message))
        {
            SetStatus(message, false);
            return;
        }

        selection.RefreshSongLibraryAndFocus(id);
        RefreshDifficultyListByName(preferredName);
        SetStatus(message, true);
    }

    private void DeleteDifficulty()
    {
        ExternalSongLibrary.DifficultyInfo current = GetSelectedDifficulty();
        if (current == null)
        {
            SetStatus(T("請先選擇難度。", "请先选择难度。", "Select a difficulty first."), false);
            return;
        }
        if (Time.unscaledTime > difficultyDeleteArmedUntil)
        {
            difficultyDeleteArmedUntil = Time.unscaledTime + 4f;
            SetStatus(T($"再次按下「刪除難度」以確認刪除 {current.DisplayLabel}。",
                $"再次按下“删除难度”以确认删除 {current.DisplayLabel}。",
                $"Press Delete Difficulty again to remove {current.DisplayLabel}."));
            return;
        }

        difficultyDeleteArmedUntil = 0f;
        string id = selection.SelectedExternalSongId;
        if (!ExternalSongLibrary.DeleteDifficulty(id, current.index, out string message))
        {
            SetStatus(message, false);
            return;
        }
        selection.RefreshSongLibraryAndFocus(id);
        RefreshDifficultyList();
        SetStatus(message, true);
        BeginEditDifficulty();
    }

    private void RefreshDifficultyListByName(string preferredName)
    {
        string id = selection.SelectedExternalSongId;
        difficultyInfos = ExternalSongLibrary.GetDifficulties(id, out string message);
        var labels = new List<string>();
        string preferred = null;
        for (int i = 0; i < difficultyInfos.Count; i++)
        {
            labels.Add(difficultyInfos[i].DisplayLabel);
            if (string.Equals(difficultyInfos[i].difficultyName, preferredName,
                    StringComparison.OrdinalIgnoreCase))
                preferred = difficultyInfos[i].DisplayLabel;
        }
        difficultyDropdown.SetOptions(labels, preferred);
        LoadDifficultyForm();
        SetStatus(message, difficultyInfos.Count > 0);
    }

    private void DeleteSelected()
    {
        string id = selection.SelectedExternalSongId;
        if (string.IsNullOrEmpty(id))
        {
            SetStatus(T("內建曲目不能刪除。", "内置曲目不能删除.", "Built-in songs cannot be deleted."), false);
            return;
        }
        if (Time.unscaledTime > deleteArmedUntil)
        {
            deleteArmedUntil = Time.unscaledTime + 4f;
            SetStatus(T("這會刪除玩家曲庫中的副本；請在 4 秒內再按一次確認。",
                "这会删除玩家曲库中的副本；请在 4 秒内再按一次确认。",
                "This removes the imported copy. Press again within 4 seconds to confirm."), false);
            return;
        }
        deleteArmedUntil = 0f;
        if (ExternalSongLibrary.Delete(id, out string message))
        {
            selection.RefreshSongLibrary();
            editTitleInput.text = editAuthorInput.text = string.Empty;
            SetStatus(message, true);
        }
        else SetStatus(message, false);
    }

    private void CreateCategory()
    {
        if (ExternalSongLibrary.CreateCategory(newCategoryInput.text, out string message))
        {
            newCategoryInput.text = string.Empty;
            SetStatus(message, true);
        }
        else SetStatus(message, false);
    }

    private void RefreshCategoryDropdown(string preferred)
    {
        CategorySelector dropdown = managementMode == ManagementMode.Add
            ? addCategoryDropdown
            : editCategoryDropdown;
        if (dropdown == null) return;
        List<string> categories = selection != null
            ? selection.GetAvailableSongCategories()
            : ExternalSongLibrary.GetCategories();
        categories.RemoveAll(value =>
            string.Equals(value, ExternalSongLibrary.AllCategory, StringComparison.OrdinalIgnoreCase));
        if (!categories.Exists(value => string.Equals(value,
                ExternalSongLibrary.DefaultCategory, StringComparison.OrdinalIgnoreCase)))
            categories.Insert(0, ExternalSongLibrary.DefaultCategory);
        dropdown.SetOptions(categories, preferred);
    }

    private string SelectedCategory(bool add = true)
    {
        CategorySelector dropdown = add ? addCategoryDropdown : editCategoryDropdown;
        return dropdown != null ? dropdown.SelectedValue : ExternalSongLibrary.DefaultCategory;
    }

    private void ClearAddForm()
    {
        chartInput.text = addTitleInput.text = addAuthorInput.text = audioInput.text =
            pianoInput.text = coverInput.text = string.Empty;
        difficultyInput.text = "Real";
        levelInput.text = "1";
    }

    private void OpenLibraryFolder()
    {
        try
        {
            ExternalSongLibrary.EnsureCreated();
            Process.Start(new ProcessStartInfo
            {
                FileName = ExternalSongLibrary.RootPath,
                UseShellExecute = true
            });
            SetStatus(T("已開啟玩家曲庫資料夾。", "已打开玩家曲库文件夹。",
                "Opened the player song library folder."), true);
        }
        catch (Exception ex)
        {
            SetStatus(T("無法開啟資料夾：", "无法打开文件夹：", "Unable to open folder: ") + ex.Message);
        }
    }

    private void PickFile(TMP_InputField target, string filter, string title)
    {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        string path = WindowsFilePicker.TryPick(filter, title);
        if (!string.IsNullOrEmpty(path)) target.text = path;
#else
        SetStatus(T("此平台請直接貼上完整檔案路徑。", "此平台请直接粘贴完整文件路径。",
            "Paste the full file path on this platform."));
#endif
    }

    private void CloseWindow()
    {
        SetFocus(null);
        window.SetActive(false);
    }

    private void SetStatus(string text, bool success = false)
    {
        if (statusLabel == null) return;
        statusLabel.text = text;
        statusLabel.color = success ? new Color(0.66f, 0.92f, 0.62f) : new Color(1f, 0.76f, 0.52f);
    }

    private void RefreshLocalization()
    {
        bool reopen = window != null && window.activeSelf;
        Transform parent = window != null ? window.transform.parent : transform.parent;
        if (window != null) DestroyImmediate(window);
        Build();
        if (window != null && parent != null) window.transform.SetParent(parent, false);
        if (reopen) OpenWindowAt(parent);
    }

    // 同一份判斷曾經有好幾份拷貝，現在集中在 Localize。這裡保留同名的短捷徑，
    // 因為這個檔案裡有幾十個呼叫點。
    private static string T(string traditional, string simplified, string english)
        => Localize.T(traditional, simplified, english);

    // ===================== 用琴鍵操作這扇窗 =====================
    //
    // 這扇窗原本只認滑鼠。它是從設定頁叫出來的，而設定頁自己在琴鍵下是活的
    // （<c>SettingsOpen</c> 看的是「設定面板還開著沒有」），所以窗開著的時候，琴鍵
    // 移動的是**背後那張設定清單**：窗上看起來一點反應都沒有，實際上在改別的東西。
    //
    // 游標不自己留一份控制項清單，每次按鍵都去窗裡重新收一次。這扇窗有好幾層會互相
    // 蓋掉（難度管理蓋在曲目那一層上面、分類下拉選單展開時會長出一排選項按鈕），寫死
    // 的清單每多一層就要同步一次，而且錯了只表現成「某一顆按不到」。收的是**當下看得見
    // 又按得動的** Selectable，所以下拉選單一展開，那排選項自動變成走訪得到的格子，
    // 不必為它寫特例。

    /// <summary>游標現在停在哪一種控制項上。區域條靠它決定中間那兩塊鍵要印什麼。</summary>
    public enum FocusKind
    {
        None,
        Button,

        /// <summary>文字欄：用琴打不出字，按下去是把它叫起來讓電腦鍵盤接手。</summary>
        Text,

        /// <summary>那一欄真的在收字了。這時候字母鍵全部歸它，條子要說怎麼出來。</summary>
        Typing,

        /// <summary>數字欄（難度等級）：中間兩塊鍵就是減一、加一。</summary>
        Number
    }

    /// <summary>窗開著嗎。開著的時候琴鍵全部歸它，不能漏到背後的設定清單。</summary>
    public static bool KeyboardReady =>
        activeInstance != null && activeInstance.window != null &&
        activeInstance.window.activeInHierarchy;

    public static FocusKind CurrentFocusKind =>
        KeyboardReady ? KindOf(activeInstance.focused) : FocusKind.None;

    public static void StepFocus(int delta)
    {
        if (KeyboardReady) activeInstance.MoveFocus(delta);
    }

    public static void ActivateFocus(int direction)
    {
        if (KeyboardReady) activeInstance.ActivateFocused(direction);
    }

    /// <summary>返回：一次退一層，退到底才關窗。</summary>
    public static void CloseFromKeyboard()
    {
        if (KeyboardReady) activeInstance.BackOneLayer();
    }

    private static FocusKind KindOf(Selectable item)
    {
        if (item == null) return FocusKind.None;
        var field = item as TMP_InputField;
        if (field == null) return FocusKind.Button;
        if (field.contentType == TMP_InputField.ContentType.IntegerNumber) return FocusKind.Number;
        // 在收字的時候字母鍵是那一欄的，不是區域鍵的（PollComputerKeyboard 整個讓開）。
        return field.isFocused ? FocusKind.Typing : FocusKind.Text;
    }

    /// <summary>收齊當下看得見、按得動的控制項，照「一列一列、列內從左到右」排好。</summary>
    /// <remarks>
    /// 這裡照螢幕幾何排是可以的，因為這扇窗是單欄的（設定頁不行，它是兩欄的，照幾何
    /// 走會在欄與欄之間跳）。同一列上常常有好幾顆（路徑欄 ＋ 選擇…；分類 ＋ 驗證 ＋
    /// 匯入），所以先用一個容差把同一列的分成一組，再在組內從左往右。容差取窗高的
    /// 2.5%：比列距小得多，又比同一列裡的高低差大。
    /// </remarks>
    private void CollectFocusables()
    {
        focusOrder.Clear();
        if (window == null || !window.activeInHierarchy) return;
        focusBuffer.Clear();
        window.transform.GetComponentsInChildren(false, focusBuffer);
        for (int i = 0; i < focusBuffer.Count; i++)
        {
            Selectable item = focusBuffer[i];
            if (item == null || !item.IsInteractable()) continue;
            var rect = item.transform as RectTransform;
            if (rect == null || rect.rect.width <= 1f || rect.rect.height <= 1f) continue;
            focusOrder.Add(item);
        }

        float tolerance = WindowWorldHeight() * 0.025f;
        focusOrder.Sort((a, b) =>
            CompareRowThenColumn(a.transform.position, b.transform.position, tolerance));
    }

    /// <summary>排序鍵：先分列（Y 由高到低），同一列再由左到右。</summary>
    /// <remarks>
    /// Y **先量化成「第幾列」再比**，不是直接比大小。寫成 `Mathf.Abs(a.y - b.y) > 容差`
    /// 的話這個比較子**不遞移**（a≈b、b≈c，但 a 和 c 差得開），而 `List.Sort` 偵測到
    /// 不一致會丟 `InvalidOperationException` —— 那會變成按一下琴鍵就炸一次，而且炸在
    /// 一個和「排序」看起來毫無關係的地方。量化成整數就是一個真正的鍵，自動遞移。
    /// </remarks>
    internal static int CompareRowThenColumn(Vector3 a, Vector3 b, float tolerance)
    {
        float step = Mathf.Max(0.0001f, tolerance);
        int rowA = Mathf.RoundToInt(a.y / step);
        int rowB = Mathf.RoundToInt(b.y / step);
        if (rowA != rowB) return rowB.CompareTo(rowA);
        return a.x.CompareTo(b.x);
    }

    private float WindowWorldHeight()
    {
        var rect = window != null ? window.transform as RectTransform : null;
        if (rect == null) return 1f;
        rect.GetWorldCorners(cornerBuffer);
        return Mathf.Max(0.0001f, cornerBuffer[1].y - cornerBuffer[0].y);
    }

    /// <summary>游標往下（+1）或往上（-1）移一格。</summary>
    private void MoveFocus(int delta)
    {
        CollectFocusables();
        if (focusOrder.Count == 0)
        {
            SetFocus(null);
            return;
        }

        int at = focused != null ? focusOrder.IndexOf(focused) : -1;
        // 還沒有游標時停在第一顆（往上則是最後一顆）：第一次按下應該停在開頭，不是
        // 從開頭再走一步。和設定頁的游標同一套，繞回也一樣。
        at = at < 0
            ? (delta > 0 ? 0 : focusOrder.Count - 1)
            : ((at + delta) % focusOrder.Count + focusOrder.Count) % focusOrder.Count;
        SetFocus(focusOrder[at]);
    }

    private void FocusFirst()
    {
        CollectFocusables();
        SetFocus(focusOrder.Count > 0 ? focusOrder[0] : null);
    }

    private void SetFocus(Selectable item)
    {
        // 離開一個正在輸入的欄位就把它收掉，不然畫面上會有兩個地方同時亮著，而字
        // 進的是舊的那一個。
        var leaving = focused as TMP_InputField;
        if (leaving != null && focused != item) leaving.DeactivateInputField();

        focused = item;
        // 記住「進下拉選單之前停在哪」。選完一個選項那排按鈕就整排消失，游標得有地方
        // 可以回去。
        if (item != null && !IsInsidePopup(item)) focusBeforePopup = item;
        if (item == null)
        {
            if (focusFrame != null) focusFrame.gameObject.SetActive(false);
            return;
        }

        EnsureFocusFrame();
        focusFrame.gameObject.SetActive(true);
        focusFrame.SetAsLastSibling();
        MoveFrameTo(item.transform as RectTransform);
    }

    /// <summary>中間那兩塊鍵：按下按鈕，或改這一欄的值。</summary>
    /// <remarks>
    /// 文字欄用琴打不出字（這扇窗要的是檔案路徑、曲名、分類名），所以按下去是把那
    /// 一欄叫起來，讓電腦鍵盤接手。數字欄（難度等級）兩塊鍵直接加一減一 —— 那是這扇
    /// 窗上唯一光用琴就填得完的欄位。
    /// </remarks>
    private void ActivateFocused(int direction)
    {
        if (focused == null)
        {
            MoveFocus(1);
            return;
        }

        var field = focused as TMP_InputField;
        if (field != null)
        {
            if (field.contentType == TMP_InputField.ContentType.IntegerNumber)
            {
                int.TryParse(field.text, out int value);
                Vector3Int range = numberRanges.TryGetValue(field, out Vector3Int found)
                    ? found
                    : new Vector3Int(1, 99, 1);
                int step = Mathf.Max(1, range.z) * (direction >= 0 ? 1 : -1);
                field.text = Mathf.Clamp(value + step, range.x, range.y).ToString();
                return;
            }

            field.Select();
            field.ActivateInputField();
            return;
        }

        var button = focused as Button;
        if (button == null || !button.IsInteractable()) return;
        button.onClick.Invoke();

        // 按下去之後版面可能整個換一層（管理難度、下拉選單展開、關窗），所以重新收
        // 一次：游標指著一顆已經不在的東西，框就會留在上一層的位置上。
        if (!KeyboardReady)
        {
            focused = null;
            return;
        }
        CollectFocusables();
        if (focused != null && focusOrder.IndexOf(focused) >= 0)
        {
            MoveFrameTo(focused.transform as RectTransform);
        }
        else if (focusBeforePopup != null && focusOrder.IndexOf(focusBeforePopup) >= 0)
        {
            // 剛剛那顆是下拉選單裡的選項，選完整排就收起來了：回到那顆下拉選單上，
            // 不是跳回整扇窗的第一顆。
            SetFocus(focusBeforePopup);
        }
        else
        {
            FocusFirst();
        }
    }

    /// <summary>這顆是下拉選單展開後長出來的選項嗎。</summary>
    /// <remarks>選單那個物件叫 CategoryOptions —— SetSongDetailsVisible 也靠同一個名字認它。</remarks>
    private static bool IsInsidePopup(Selectable item)
    {
        Transform parent = item != null ? item.transform.parent : null;
        return parent != null && parent.name == "CategoryOptions";
    }

    /// <summary>返回：下拉選單 → 難度管理 → 關窗。進得去的每一層都要出得來。</summary>
    private void BackOneLayer()
    {
        if (ClosePopups())
        {
            FocusFirst();
            return;
        }
        if (difficultyManagementGroup != null && difficultyManagementGroup.activeSelf)
        {
            CloseDifficultyManagement();
            return;
        }
        CloseWindow();
    }

    private bool ClosePopups()
    {
        bool closed = false;
        if (addCategoryDropdown != null && addCategoryDropdown.ClosePopup()) closed = true;
        if (editCategoryDropdown != null && editCategoryDropdown.ClosePopup()) closed = true;
        if (difficultyDropdown != null && difficultyDropdown.ClosePopup()) closed = true;
        return closed;
    }

    /// <summary>游標是一圈金色細框 ＋ 左緣一條粗線，畫在控制項上面。</summary>
    /// <remarks>
    /// 設定頁的游標是「淡金底 ＋ 左緣實心線」，但這扇窗上每一顆控制項都有自己的底色
    /// （按鈕深褐、輸入欄米白），墊在底下的淡金完全看不到，所以改成畫在上面的一圈框。
    /// 左緣那條照設定頁加粗：只有細框的話，在一排同樣大小的按鈕之間要盯著找。
    ///
    /// 只有一個框、搬到目前那一顆上面。每顆各掛一個就得跟著這扇窗的每一次重建同步
    /// （換語言時整扇窗是 Destroy 再 Build 的）。
    /// </remarks>
    private void EnsureFocusFrame()
    {
        if (focusFrame != null) return;
        var host = new GameObject("KeyFocusFrame", typeof(RectTransform));
        host.layer = window.layer;
        focusFrame = host.GetComponent<RectTransform>();
        focusFrame.SetParent(window.transform, false);

        Color gold = ClassicalBookUITheme.Gold;
        AddFrameEdge("Top", new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0.5f, 1f),
            new Vector2(0f, 2f), gold);
        AddFrameEdge("Bottom", new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0.5f, 0f),
            new Vector2(0f, 2f), gold);
        AddFrameEdge("Left", new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(0f, 0.5f),
            new Vector2(5f, 0f), gold);
        AddFrameEdge("Right", new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1f, 0.5f),
            new Vector2(2f, 0f), gold);
    }

    private void AddFrameEdge(string name, Vector2 anchorMin, Vector2 anchorMax, Vector2 pivot,
        Vector2 size, Color colour)
    {
        var edge = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        edge.layer = window.layer;
        var rect = edge.GetComponent<RectTransform>();
        rect.SetParent(focusFrame, false);
        rect.anchorMin = anchorMin;
        rect.anchorMax = anchorMax;
        rect.pivot = pivot;
        rect.anchoredPosition = Vector2.zero;
        rect.sizeDelta = size;
        Image image = edge.GetComponent<Image>();
        image.color = colour;
        // 框不能擋住滑鼠：兩種輸入看的是同一扇窗，不是兩套。
        image.raycastTarget = false;
    }

    private void MoveFrameTo(RectTransform target)
    {
        if (target == null || focusFrame == null) return;
        var host = focusFrame.parent as RectTransform;
        if (host == null) return;

        target.GetWorldCorners(cornerBuffer);
        Vector2 min = host.InverseTransformPoint(cornerBuffer[0]);
        Vector2 max = host.InverseTransformPoint(cornerBuffer[2]);
        const float pad = 4f;
        focusFrame.anchorMin = focusFrame.anchorMax = new Vector2(0.5f, 0.5f);
        focusFrame.pivot = new Vector2(0.5f, 0.5f);
        focusFrame.anchoredPosition = (min + max) * 0.5f;
        focusFrame.sizeDelta = new Vector2(max.x - min.x + pad * 2f, max.y - min.y + pad * 2f);
    }

    /// <summary>把窗底抬高，讓出畫面最下面那條按鍵說明。</summary>
    /// <remarks>
    /// <see cref="KeyZoneBar"/> 自己一個覆蓋層畫布，不會推開任何東西，而這扇窗的狀態列
    /// 就貼在窗底 —— 驗證和匯入失敗的訊息常常好幾行，不讓位的話下半截在條子後面。
    /// 兩邊的參考解析度不一定一樣，所以換算走螢幕像素，不是直接拿 92 來用。
    /// </remarks>
    private void ReserveRoomForKeyBar()
    {
        var rect = window != null ? window.transform as RectTransform : null;
        if (rect == null) return;
        Canvas canvas = window.GetComponentInParent<Canvas>();
        float scale = canvas != null && canvas.scaleFactor > 0.0001f ? canvas.scaleFactor : 1f;
        rect.offsetMin = new Vector2(0f, KeyZoneBar.ReservedScreenPixels / scale + 10f);
    }

    private static GameObject AddGroup(Transform parent, string name)
    {
        var root = new GameObject(name, typeof(RectTransform));
        root.layer = parent.gameObject.layer;
        SetRect(root.GetComponent<RectTransform>(), parent, 0f, 0.10f, 1f, 0.92f);
        return root;
    }

    private static GameObject AddFullGroup(Transform parent, string name)
    {
        var root = new GameObject(name, typeof(RectTransform));
        root.layer = parent.gameObject.layer;
        SetRect(root.GetComponent<RectTransform>(), parent, 0f, 0f, 1f, 1f);
        return root;
    }

    private static TMP_InputField AddPathRow(Transform parent, string label, float top,
        out Button chooseButton)
    {
        AddLabel(parent, label, 0.045f, top - 0.065f, 0.22f, top, 16f,
            TextAlignmentOptions.MidlineLeft);
        TMP_InputField input = AddInput(parent, 0.22f, top - 0.065f, 0.79f, top, string.Empty);
        chooseButton = AddButton(parent, T("選擇", "选择", "Choose"),
            0.805f, top - 0.065f, 0.955f, top, null);
        return input;
    }

    private static TMP_InputField AddTextRow(Transform parent, string label, float top, string placeholder)
    {
        AddLabel(parent, label, 0.045f, top - 0.065f, 0.22f, top, 16f,
            TextAlignmentOptions.MidlineLeft);
        return AddInput(parent, 0.22f, top - 0.065f, 0.955f, top, placeholder);
    }

    private static TMP_InputField AddInput(Transform parent, float x1, float y1, float x2, float y2,
        string placeholder)
    {
        var root = new GameObject("Input", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image),
            typeof(TMP_InputField));
        root.layer = parent.gameObject.layer;
        SetRect(root.GetComponent<RectTransform>(), parent, x1, y1, x2, y2);
        root.GetComponent<Image>().color = new Color(0.94f, 0.89f, 0.78f, 0.98f);
        TMP_InputField input = root.GetComponent<TMP_InputField>();
        TextMeshProUGUI text = AddLabel(root.transform, string.Empty,
            0.025f, 0.05f, 0.975f, 0.95f, 16f, TextAlignmentOptions.MidlineLeft);
        text.color = new Color(0.12f, 0.07f, 0.04f);
        TextMeshProUGUI hint = AddLabel(root.transform, placeholder,
            0.025f, 0.05f, 0.975f, 0.95f, 15f, TextAlignmentOptions.MidlineLeft);
        hint.color = new Color(0.35f, 0.28f, 0.22f, 0.60f);
        input.textComponent = text;
        input.textViewport = text.rectTransform;
        input.placeholder = hint;
        input.lineType = TMP_InputField.LineType.SingleLine;
        input.onValueChanged.AddListener(_ => ClassicalBookUITheme.ApplyLocalizedFont(text));
        return input;
    }

    private static CategorySelector AddDropdown(Transform parent, float x1, float y1, float x2, float y2)
    {
        return AddDropdown(parent, x1, y1, x2, y2, null);
    }

    private static CategorySelector AddDropdown(Transform parent, float x1, float y1, float x2, float y2,
        Action<string> onSelected)
    {
        var root = new GameObject("Dropdown", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image),
            typeof(Button));
        root.layer = parent.gameObject.layer;
        SetRect(root.GetComponent<RectTransform>(), parent, x1, y1, x2, y2);
        root.GetComponent<Image>().color = new Color(0.94f, 0.89f, 0.78f, 0.98f);
        TextMeshProUGUI caption = AddLabel(root.transform, ExternalSongLibrary.DefaultCategory,
            0.04f, 0.05f, 0.84f, 0.95f, 16f, TextAlignmentOptions.MidlineLeft);
        caption.color = new Color(0.12f, 0.07f, 0.04f);
        var arrowObject = new GameObject("DropdownArrow", typeof(RectTransform),
            typeof(CanvasRenderer), typeof(ClassicalArrowGraphic));
        arrowObject.layer = root.layer;
        RectTransform arrowRect = arrowObject.GetComponent<RectTransform>();
        arrowRect.SetParent(root.transform, false);
        arrowRect.anchorMin = new Vector2(0.87f, 0.28f);
        arrowRect.anchorMax = new Vector2(0.95f, 0.72f);
        arrowRect.offsetMin = Vector2.zero;
        arrowRect.offsetMax = Vector2.zero;
        ClassicalArrowGraphic arrow = arrowObject.GetComponent<ClassicalArrowGraphic>();
        arrow.PointsUp = false;
        arrow.color = new Color(0.25f, 0.12f, 0.05f);
        arrow.raycastTarget = false;
        caption.raycastTarget = false;
        return new CategorySelector(root.GetComponent<RectTransform>(), parent,
            root.GetComponent<Button>(), caption, onSelected);
    }

    private static Button AddButton(Transform parent, string caption, float x1, float y1, float x2,
        float y2, UnityEngine.Events.UnityAction action)
    {
        var root = new GameObject(caption, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image),
            typeof(Button), typeof(Outline));
        root.layer = parent.gameObject.layer;
        SetRect(root.GetComponent<RectTransform>(), parent, x1, y1, x2, y2);
        root.GetComponent<Image>().color = new Color(0.28f, 0.12f, 0.055f, 1f);
        root.GetComponent<Outline>().effectColor = new Color(0.75f, 0.57f, 0.22f);
        Button button = root.GetComponent<Button>();
        if (action != null) button.onClick.AddListener(action);
        TextMeshProUGUI label = AddLabel(root.transform, caption, 0f, 0f, 1f, 1f, 16f,
            TextAlignmentOptions.Center);
        label.raycastTarget = false;
        // 鈕的寬度是面板寬的一個比例，字長是語言訂的：「開啟曲庫資料夾」在英文是
        // Open Library Folder。TMP 預設會換行，而這些鈕只有一行的高度 ——
        // 換成兩行是上下各被切掉一截，比字小一點難讀得多。改成單行＋放不下就縮。
        // 只動按鈕上的字：AddLabel 也用在說明文字上，那些該換行。
        label.textWrappingMode = TextWrappingModes.NoWrap;
        label.enableAutoSizing = true;
        label.fontSizeMin = 16f * 0.72f;
        label.fontSizeMax = 16f;
        return button;
    }

    private static TextMeshProUGUI AddLabel(Transform parent, string caption, float x1, float y1,
        float x2, float y2, float size, TextAlignmentOptions alignment)
    {
        var root = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer),
            typeof(TextMeshProUGUI));
        root.layer = parent.gameObject.layer;
        SetRect(root.GetComponent<RectTransform>(), parent, x1, y1, x2, y2);
        TextMeshProUGUI label = root.GetComponent<TextMeshProUGUI>();
        label.text = caption;
        label.fontSize = size;
        label.color = new Color(0.95f, 0.87f, 0.67f);
        label.alignment = alignment;
        ClassicalBookUITheme.ApplyLocalizedFont(label);
        return label;
    }

    private static void SetRect(RectTransform rect, Transform parent,
        float x1, float y1, float x2, float y2)
    {
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(x1, y1);
        rect.anchorMax = new Vector2(x2, y2);
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    private sealed class CategorySelector
    {
        private readonly List<string> options = new List<string>();
        private readonly RectTransform root;
        private readonly Transform popupParent;
        private Button button;
        private TextMeshProUGUI caption;
        private GameObject popup;
        private string selectedValue = ExternalSongLibrary.DefaultCategory;
        private readonly Action<string> onSelected;

        public string SelectedValue => string.IsNullOrWhiteSpace(selectedValue)
            ? ExternalSongLibrary.DefaultCategory
            : selectedValue;

        public bool interactable
        {
            get => button != null && button.interactable;
            set
            {
                if (button != null) button.interactable = value;
                if (!value && popup != null) popup.SetActive(false);
            }
        }

        public bool visible
        {
            get => root != null && root.gameObject.activeSelf;
            set
            {
                if (root != null) root.gameObject.SetActive(value);
                if (!value && popup != null) popup.SetActive(false);
            }
        }

        public CategorySelector(RectTransform targetRoot, Transform targetPopupParent,
            Button targetButton, TextMeshProUGUI targetCaption, Action<string> selectedCallback)
        {
            root = targetRoot;
            popupParent = targetPopupParent;
            button = targetButton;
            caption = targetCaption;
            onSelected = selectedCallback;
            button.onClick.RemoveAllListeners();
            button.onClick.AddListener(TogglePopup);
        }

        public void SetOptions(List<string> values, string preferred)
        {
            options.Clear();
            if (values != null)
            {
                for (int i = 0; i < values.Count; i++)
                {
                    string value = values[i]?.Trim();
                    if (string.IsNullOrEmpty(value) ||
                        string.Equals(value, ExternalSongLibrary.AllCategory,
                            StringComparison.OrdinalIgnoreCase) ||
                        options.Exists(item => string.Equals(item, value,
                            StringComparison.OrdinalIgnoreCase)))
                        continue;
                    options.Add(value);
                }
            }
            if (options.Count == 0) options.Add(ExternalSongLibrary.DefaultCategory);
            int selectedIndex = options.FindIndex(item =>
                string.Equals(item, preferred, StringComparison.OrdinalIgnoreCase));
            Select(options[selectedIndex >= 0 ? selectedIndex : 0]);
            RebuildPopup();
        }

        private void TogglePopup()
        {
            if (!interactable) return;
            if (popup == null) RebuildPopup();
            if (popup == null) return;
            popup.SetActive(!popup.activeSelf);
            if (popup.activeSelf) popup.transform.SetAsLastSibling();
        }

        /// <summary>收起展開中的選單，回傳「它本來是開著的」。返回鍵要一層一層退。</summary>
        public bool ClosePopup()
        {
            if (popup == null || !popup.activeSelf) return false;
            popup.SetActive(false);
            return true;
        }

        private void RebuildPopup()
        {
            if (popup != null)
            {
                popup.SetActive(false);
                UnityEngine.Object.Destroy(popup);
            }

            popup = new GameObject("CategoryOptions", typeof(RectTransform), typeof(CanvasRenderer),
                typeof(Image), typeof(Outline));
            popup.layer = root.gameObject.layer;
            RectTransform rect = popup.GetComponent<RectTransform>();
            rect.SetParent(popupParent, false);
            bool openDownward = root.anchorMin.y > 0.55f;
            float anchorY = openDownward ? root.anchorMin.y : root.anchorMax.y;
            rect.anchorMin = new Vector2(root.anchorMin.x, anchorY);
            rect.anchorMax = new Vector2(root.anchorMax.x, anchorY);
            rect.pivot = new Vector2(0.5f, openDownward ? 1f : 0f);
            rect.anchoredPosition = new Vector2(0f, openDownward ? -5f : 5f);
            rect.sizeDelta = new Vector2(0f, Mathf.Min(420f, Mathf.Max(42f, options.Count * 38f)));
            popup.GetComponent<Image>().color = new Color(0.96f, 0.91f, 0.80f, 1f);
            popup.GetComponent<Outline>().effectColor = new Color(0.70f, 0.48f, 0.16f, 1f);
            popup.transform.SetAsLastSibling();

            int count = Mathf.Max(1, options.Count);
            for (int i = 0; i < options.Count; i++)
            {
                string optionValue = options[i];
                float y2 = 1f - i / (float)count;
                float y1 = 1f - (i + 1) / (float)count;
                Button optionButton = AddButton(popup.transform, optionValue,
                    0.015f, y1 + 0.01f, 0.985f, y2 - 0.01f, () =>
                    {
                        Select(optionValue);
                        popup.SetActive(false);
                    });
                optionButton.GetComponent<Image>().color =
                    string.Equals(optionValue, selectedValue, StringComparison.OrdinalIgnoreCase)
                        ? new Color(0.45f, 0.21f, 0.08f, 1f)
                        : new Color(0.28f, 0.12f, 0.055f, 1f);
            }
            popup.SetActive(false);
        }

        private void Select(string value)
        {
            selectedValue = string.IsNullOrWhiteSpace(value)
                ? ExternalSongLibrary.DefaultCategory
                : value;
            if (caption != null)
            {
                caption.text = selectedValue;
                ClassicalBookUITheme.ApplyLocalizedFont(caption);
            }
            onSelected?.Invoke(selectedValue);
        }
    }

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
    /// <summary>
    /// 原生的選資料夾對話框。
    /// </summary>
    /// <remarks>
    /// 不能用 <see cref="WindowsFilePicker"/>：<c>GetOpenFileName</c> 選的是檔案，沒有
    /// 選資料夾的模式。這裡走的是 shell 的 <c>SHBrowseForFolder</c>，它的對話框樣式
    /// 比較舊，但不必宣告一整套 COM 介面，而且 BIF_EDITBOX 讓人可以直接把路徑貼進去。
    ///
    /// 失敗（含玩家按取消）回傳 null。連結那一頁的路徑欄本來就能手動貼，所以對話框
    /// 叫不出來不會讓這個功能不能用。
    /// </remarks>
    internal static class WindowsFolderPicker
    {
        private const int MaxPath = 260;
        private const uint ReturnOnlyFileSystemDirectories = 0x0001;
        private const uint UseNewDialogStyle = 0x0040;
        private const uint ShowEditBox = 0x0010;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct BrowseInfo
        {
            public IntPtr owner;
            public IntPtr root;
            public IntPtr displayName;
            [MarshalAs(UnmanagedType.LPWStr)] public string title;
            public uint flags;
            public IntPtr callback;
            public IntPtr parameter;
            public int image;
        }

        [DllImport("shell32.dll", EntryPoint = "SHBrowseForFolderW", CharSet = CharSet.Unicode)]
        private static extern IntPtr SHBrowseForFolder(ref BrowseInfo info);

        [DllImport("shell32.dll", EntryPoint = "SHGetPathFromIDListW", CharSet = CharSet.Unicode)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SHGetPathFromIDList(IntPtr list, IntPtr path);

        [DllImport("ole32.dll")]
        private static extern void CoTaskMemFree(IntPtr pointer);

        public static string TryPick(string title)
        {
            IntPtr nameBuffer = IntPtr.Zero;
            IntPtr pathBuffer = IntPtr.Zero;
            IntPtr list = IntPtr.Zero;
            try
            {
                nameBuffer = Marshal.AllocHGlobal(MaxPath * sizeof(char));
                pathBuffer = Marshal.AllocHGlobal(MaxPath * sizeof(char));
                var info = new BrowseInfo
                {
                    displayName = nameBuffer,
                    title = title,
                    flags = ReturnOnlyFileSystemDirectories | UseNewDialogStyle | ShowEditBox
                };
                list = SHBrowseForFolder(ref info);
                if (list == IntPtr.Zero) return null;
                return SHGetPathFromIDList(list, pathBuffer)
                    ? Marshal.PtrToStringUni(pathBuffer)
                    : null;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[RuntimeSongLibraryPanel] Folder picker failed: " + ex.Message);
                return null;
            }
            finally
            {
                if (list != IntPtr.Zero) CoTaskMemFree(list);
                if (pathBuffer != IntPtr.Zero) Marshal.FreeHGlobal(pathBuffer);
                if (nameBuffer != IntPtr.Zero) Marshal.FreeHGlobal(nameBuffer);
            }
        }
    }

    /// <summary>原生的開檔對話框。玩家頭像那邊也用同一個，不要再寫一份 P/Invoke。</summary>
    internal static class WindowsFilePicker
    {
        [StructLayout(LayoutKind.Sequential)]
        private struct OpenFileName
        {
            public int structSize;
            public IntPtr owner;
            public IntPtr instance;
            public IntPtr filter;
            public IntPtr customFilter;
            public int maxCustomFilter;
            public int filterIndex;
            public IntPtr file;
            public int maxFile;
            public IntPtr fileTitle;
            public int maxFileTitle;
            public IntPtr initialDir;
            public IntPtr title;
            public int flags;
            public short fileOffset;
            public short fileExtension;
            public IntPtr defaultExtension;
            public IntPtr customData;
            public IntPtr hook;
            public IntPtr templateName;
            public IntPtr reserved;
            public int reserved2;
            public int flagsEx;
        }

        [DllImport("comdlg32.dll", EntryPoint = "GetOpenFileNameW",
            CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetOpenFileName(ref OpenFileName data);

        public static string TryPick(string filter, string title)
        {
            const int capacity = 32768;
            IntPtr fileBuffer = IntPtr.Zero;
            IntPtr filterBuffer = IntPtr.Zero;
            IntPtr titleBuffer = IntPtr.Zero;
            try
            {
                fileBuffer = Marshal.AllocHGlobal(capacity * sizeof(char));
                for (int offset = 0; offset < capacity * sizeof(char); offset += sizeof(long))
                    Marshal.WriteInt64(fileBuffer, offset, 0L);
                filterBuffer = Marshal.StringToHGlobalUni(filter);
                titleBuffer = Marshal.StringToHGlobalUni(title);
                var data = new OpenFileName
                {
                    structSize = Marshal.SizeOf(typeof(OpenFileName)),
                    filter = filterBuffer,
                    filterIndex = 1,
                    file = fileBuffer,
                    maxFile = capacity,
                    title = titleBuffer,
                    flags = 0x00001000 | 0x00000800 | 0x00000008
                };
                return GetOpenFileName(ref data) ? Marshal.PtrToStringUni(fileBuffer) : null;
            }
            catch (Exception ex)
            {
                Debug.LogWarning("[RuntimeSongLibraryPanel] File picker failed: " + ex.Message);
                return null;
            }
            finally
            {
                if (titleBuffer != IntPtr.Zero) Marshal.FreeHGlobal(titleBuffer);
                if (filterBuffer != IntPtr.Zero) Marshal.FreeHGlobal(filterBuffer);
                if (fileBuffer != IntPtr.Zero) Marshal.FreeHGlobal(fileBuffer);
            }
        }
    }
#endif
}
