using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using UnityEngine.Video;

public class GameBackgroundManager : MonoBehaviour
{
    public RawImage backgroundImage; // 顯示單張背景圖片或黑背景
    public RawImage songImage; // 指定用於放置曲子繪圖的 RawImage 區域 (由外部繪圖工具填入)
    public TMP_Text songTitleText; // 顯示曲名 (TextMeshPro)
    public TMP_Text songAuthorText; // 顯示作者 (TextMeshPro)
    [Header("Video Backdrop")]
    [Tooltip("Optional backdrop RawImage shown behind the video while waiting to start (cover or black).")]
    public RawImage videoBackdrop;
    [Header("Gameplay HUD")]
    [Tooltip("Optional: Text element in the gameplay HUD to show selected difficulty")]
    [SerializeField] private TMP_Text gameplayDifficultyText;
    public VideoPlayer videoPlayer;  // 用於播放背景影片
    [Header("Video Overlay")]
    [Tooltip("Runtime-created semi-transparent overlay above the video background (created automatically)")]
    private UnityEngine.UI.RawImage videoOverlay;
    [Tooltip("Overlay color (default: semi-transparent black)")]
    [SerializeField] private Color overlayColor = new Color(0f, 0f, 0f, 0.5f);
    [Tooltip("Opacity applied to the video overlay to dim the video (0=transparent, 1=fully black).")]
    [Range(0f, 1f)] [SerializeField] private float videoOverlayOpacity = 0.65f;
    private Color _backgroundImageBaseColor = Color.white;
    private bool _backgroundImageBaseColorCached;
    private bool _backgroundDimApplied;
    private static Texture2D sBlackTexture;
    [Header("Masking")]
    [SerializeField] private bool maskVideoGraphics = true;
    [SerializeField] private bool maskSongImageGraphic = false;
    [SerializeField] private bool maskSongTextGraphics = false;
    [SerializeField] private bool maskGameplayDifficultyGraphic = false;

    /// <summary>分數那一塊的框，和 <c>JudgmentManager.ConfigureClassicalGameplayHud</c> 裡寫的同一組。</summary>
    /// <remarks>
    /// **為什麼抄一份而不是去量分數的 rect。** 量不到 —— 那一組值是
    /// <c>ConfigureClassicalGameplayHud</c> 設上去的，而它和這裡誰先跑沒有保證。排在
    /// 它前面的話，量到的是場景裡那個還沒被改過的舊值，排完就被搬走，速度那一塊自然
    /// 落在無關的地方。
    ///
    /// 改這組值的時候 JudgmentManager 那邊要一起改。兩邊會分開的風險，換掉的是一個
    /// 「看場景載入順序決定對不對」的版面。
    /// </remarks>
    private static readonly Vector2 ScoreBoxOffset = new Vector2(-54f, -42f);
    private static readonly Vector2 ScoreBoxSize = new Vector2(390f, 108f);

    /// <summary>分數的字實際畫出來有多高。</summary>
    /// <remarks>
    /// **不是 <see cref="ScoreBoxSize"/>.y。** 那是框的高度（108），而分數那顆是舊版
    /// <c>Text</c> 開著 <c>VerticalWrapMode.Overflow</c>、靠右上角對齊往下排 —— 字塊
    /// 會溢出框。兩行 48pt 加一份 (3,-3) 的投影，量出來大約 126。
    ///
    /// 拿框高去讓，讓出來的會短 18，速度那一塊就頂在數字的下緣上。這是同一個錯誤的
    /// 第二種形狀：第一次是只讓了一行的高度，第二次是只讓了框的高度。要讓的一直都是
    /// **看得到的那一塊**。
    /// </remarks>
    private const float ScoreTextHeight = 126f;

    /// <summary>分數字塊底緣到速度框頂緣的空隙。</summary>
    private const float ScoreToBpmGap = 22f;

    [Header("Song Title Marquee")]
    [SerializeField, Min(1f)] private float songTitleMarqueeSpeed = 58f;
    [SerializeField, Min(0f)] private float songTitleMarqueeStartDelay = 0.8f;

    private RectTransform _songTitleViewport;
    private RectTransform _songTitleRect;
    private Canvas _songTitleFrontCanvas;
    private Vector2 _songTitleOriginalSize;
    private TextAlignmentOptions _songTitleOriginalAlignment;
    private string _songTitleSource = string.Empty;
    private bool _songTitleMarqueeActive;
    private float _songTitleMarqueeOffset;
    private float _songTitleMarqueeLoopWidth;
    private float _songTitleMarqueeElapsed;
    private RectTransform _songAuthorViewport;
    private RectTransform _songAuthorRect;
    private Canvas _songAuthorFrontCanvas;
    private Vector2 _songAuthorOriginalSize;
    private TextAlignmentOptions _songAuthorOriginalAlignment;
    private string _songAuthorSource = string.Empty;
    private bool _songAuthorMarqueeActive;
    private float _songAuthorMarqueeOffset;
    private float _songAuthorMarqueeLoopWidth;
    private float _songAuthorMarqueeElapsed;
    private RectTransform _difficultyViewport;
    private RectTransform _difficultyRect;
    private Canvas _difficultyFrontCanvas;
    private DifficultyFrameGraphic _difficultyFrame;
    private int _difficultyThemeLevel = 1;
    private RectTransform _classicalSongInfoPanel;
    private RectTransform _coverFrame;
    /// <summary>資訊卡收起來了嗎。</summary>
    /// <remarks>
    /// **static 加 PlayerPrefs，兩個都要。** 每開一首曲就是一個新的
    /// <see cref="GameBackgroundManager"/>，所以狀態不能放在實例上 —— 放了的話換一首曲
    /// 就彈回來。static 活過換曲，PlayerPrefs 活過重開遊戲。
    /// </remarks>
    private const string CollapsedKey = "Nostalgia.Gameplay.SongInfoCollapsed";
    private static int _infoCollapsedCache = -1;

    private static bool InfoCollapsed
    {
        get
        {
            if (_infoCollapsedCache < 0)
                _infoCollapsedCache = PlayerPrefs.GetInt(CollapsedKey, 0);
            return _infoCollapsedCache != 0;
        }
        set
        {
            _infoCollapsedCache = value ? 1 : 0;
            PlayerPrefs.SetInt(CollapsedKey, _infoCollapsedCache);
            PlayerPrefs.Save();
        }
    }

    private RectTransform _infoBody;
    private CollapseArrowGraphic _infoArrow;
    // 2026-12-11：緞帶拿掉了。這一塊現在只是一個空的容器，字直接寫在紙卡上。
    private RectTransform _difficultyGroup;
    private RawImage _difficultyCloth;
    private RawImage _difficultyPlate;
    private TextMeshProUGUI _difficultyName;
    private TextMeshProUGUI _difficultyLevel;
    private TextMeshProUGUI _difficultyNameShade;
    private TextMeshProUGUI _difficultyLevelShade;
    private Canvas _classicalSongInfoOverlay;
    private ProgressGlowBar _songProgressGlow;
    private TextMeshProUGUI _songProgressTime;
    // These HUD elements are detached to the root canvas for foreground sorting.
    // They therefore need an explicit presentation state when gameplayRoot is hidden.
    private bool _gameplayHudPresentationVisible = true;

    private string coverResourcePath;
    private string videoPath;
    // Remember last assigned resource to avoid redundant re-assigns
    private string _lastAssignedResourcePath;
    private Texture2D _lastAssignedTexture;
    // Cache original RectTransform values for songImage to avoid accidental stretch/anchor changes
    private Vector2 _songAnchorMin, _songAnchorMax, _songPivot;
    private Vector2 _songOffsetMin, _songOffsetMax, _songAnchoredPosition, _songSizeDelta;
    private bool _songRectCached = false;
    private RectTransform _songRectTransform;
    private UnityEngine.UI.LayoutElement _songLayoutElement;
    private Transform _originalSongImageParent;
    private int _originalSongImageSiblingIndex;
    private RectTransform _runtimeSongImageParent;
    private Canvas _songImageFrontCanvas;
    [Header("Song Image Rect Guard")]
    [SerializeField] private bool lockSongImageRectDuringPlay = true;
    [SerializeField] private bool logSongImageRectChanges = false;
    [SerializeField] private bool detachSongImageFromLayouts = true;
    // Serialized copy of the editor-time RectTransform values (populated in editor via OnValidate or context menu)
    [SerializeField] private Vector2 serializedSongAnchorMin;
    [SerializeField] private Vector2 serializedSongAnchorMax;
    [SerializeField] private Vector2 serializedSongPivot;
    [SerializeField] private Vector2 serializedSongOffsetMin;
    [SerializeField] private Vector2 serializedSongOffsetMax;
    [SerializeField] private Vector2 serializedSongAnchoredPosition;
    [SerializeField] private Vector2 serializedSongSizeDelta;
    [SerializeField] private bool serializedSongRectAvailable = false;

    // Track if the difficulty text was explicitly set by the player
    private bool _playerSetDifficulty = false;
    // DSP-scheduled video start time (AudioSettings.dspTime). If >0, video playback will wait until this DSP time.
    private double scheduledDspStart = -1.0;
    // Optional per-song requested video start delay in seconds (video waits this long after dspStart before starting from t=0)
    private double scheduledVideoStartOffsetSec = 0.0;
    // Keep track of any active coroutine waiting for a DSP start time
    private Coroutine videoPlaybackRoutine;
    // Cached per-song requested video start offset (seconds) from SongSelectionManager metadata
    private double perSongVideoStartOffsetSec = 0.0;

    /// <summary>When Prepare() was asked for, so a slow decode can be named as such.</summary>
    private float _prepareStartedRealtime = -1f;
    private bool _prepareReported = false;

    // Track dimmer support when a background video is active
    private bool _videoRequestedForTrackDimmer = false;
    private float _currentTrackDimmerApplied = 0f;
    private Transform _cachedTrackRoot;
    private readonly List<TrackRendererEntry> _trackRendererEntries = new List<TrackRendererEntry>();
    private Coroutine _trackDimmerRetryRoutine;
    private Coroutine _trackDimmerVerifyRoutine;
    private bool _loggedMissingTrackRoot = false;
    private static readonly int ShaderColorId = Shader.PropertyToID("_Color");
    private static readonly int ShaderBaseColorId = Shader.PropertyToID("_BaseColor");
    private static readonly int ShaderTintColorId = Shader.PropertyToID("_TintColor");

    // 進度字串的快取：秒數沒變就不要重新組字。見 UpdateDspProgress。
    private string _lastDspProgressText = null;
    private long _lastDspProgressSecond = -1;

    void Update()
    {
        using var _hp = HitchProbe.Measure("bgManager");
        UpdateDspProgress();
        UpdateSongTitleMarquee();
        UpdateSongAuthorMarquee();
        WarnIfPreparationStalled();
    }

    /// <summary>
    /// Says so, once, when a video is still decoding long after it was asked for.
    /// </summary>
    /// <remarks>
    /// A large file simply takes time, and until it lands the background is
    /// whatever was there before — indistinguishable from a video that failed,
    /// a path that was wrong, or a player that was never wired up. Naming it
    /// separates "slow" from "broken" without any further investigation.
    /// </remarks>
    private void WarnIfPreparationStalled()
    {
        if (_prepareReported || _prepareStartedRealtime < 0f || videoPlayer == null) return;
        if (Time.realtimeSinceStartup - _prepareStartedRealtime < 10f) return;
        _prepareReported = true;
        Debug.LogWarning($"[Background] Video still not prepared after 10s: " +
            $"isPrepared={videoPlayer.isPrepared} url={videoPlayer.url}. " +
            "A large or awkwardly encoded file decodes slowly; the picture will " +
            "appear whenever preparation finishes.");
    }

    void Start()
    {
        // 假設選擇的歌曲資訊已經存儲在一個全局管理器中
        // 嘗試從 SongSelectionManager 安全地取得目前被選取的歌曲（如果存在）
        var selector = FindAnyObjectByType<SongSelectionManager>();
        if (selector != null)
        {
            var selectedSong = selector.GetSelectedSong();
            if (selectedSong != null)
            {
                coverResourcePath = selectedSong.coverResourcePath;
                videoPath = selectedSong.videoPath;
                perSongVideoStartOffsetSec = selectedSong.videoStartTimeSec;
                LoadBackground(coverResourcePath, videoPath);
                // 嘗試顯示曲名與作者（如果資料結構包含）
                try
                {
                    string title = null;
                    string author = null;
                    // 以動態方式嘗試讀取常見欄位名稱
                    var songType = selectedSong.GetType();
                    var titleProp = songType.GetProperty("title") ?? songType.GetProperty("name");
                    var authorProp = songType.GetProperty("author") ?? songType.GetProperty("artist");
                    if (titleProp != null) title = titleProp.GetValue(selectedSong)?.ToString();
                    if (authorProp != null) author = authorProp.GetValue(selectedSong)?.ToString();
                    SetSongInfo(title, author);
                    // 如果 coverResourcePath 或 title/author 尚未填入，嘗試從 displayName 或 UI 的 songTitleText 裡解析
                    bool needCover = string.IsNullOrEmpty(coverResourcePath);
                    bool needTitle = string.IsNullOrEmpty(title);
                    bool needAuthor = string.IsNullOrEmpty(author);
                    if (needCover || needTitle || needAuthor)
                    {
                        string fallbackSource = null;
                        var displayNameProp = songType.GetProperty("displayName");
                        if (displayNameProp != null)
                        {
                            fallbackSource = displayNameProp.GetValue(selectedSong)?.ToString();
                        }
                        if (string.IsNullOrWhiteSpace(fallbackSource) && songTitleText != null)
                        {
                            fallbackSource = songTitleText.text;
                        }

                        if (!string.IsNullOrWhiteSpace(fallbackSource))
                        {
                            string parsedPath, parsedTitle, parsedAuthor;
                            if (TryParseSongTitleString(fallbackSource, out parsedPath, out parsedTitle, out parsedAuthor))
                            {
                                BuildLogger.Log($"GameBackgroundManager: Parsed fallback song info -> path='{parsedPath}' title='{parsedTitle}' author='{parsedAuthor}'");
                                if (needCover && !string.IsNullOrWhiteSpace(parsedPath))
                                {
                                    // 如果解析出來的路徑看起來合理，採用它並載入
                                    coverResourcePath = parsedPath;
                                    LoadBackground(coverResourcePath, videoPath);
                                }
                                if (needTitle && !string.IsNullOrWhiteSpace(parsedTitle)) title = parsedTitle;
                                if (needAuthor && !string.IsNullOrWhiteSpace(parsedAuthor)) author = parsedAuthor;
                                SetSongInfo(title, author);
                            }
                        }
                    }
                }
                catch { }
            }
        }

        // If no selected song, start a short coroutine to retry because SongSelectionManager
        // might initialize after this object in some execution orders.
        StartCoroutine(EnsureSelectionThenRefresh());

        // Note: we no longer cache from runtime state here. Instead we prefer the editor-captured
        // serialized rect values (populated via OnValidate or the context menu). If those aren't
        // available at runtime, fall back to caching current RectTransform in Awake.
    }

    private void Awake()
    {
        EnsureBlackTexture();
        if (backgroundImage != null)
        {
            _backgroundImageBaseColor = backgroundImage.color;
            _backgroundImageBaseColorCached = true;
        }
        // 左右上角那一小塊布幕與木條。掛在背景圖旁邊，不是 HUD ——
        // HUD 畫在所有東西上面，而音符是從畫面頂端掉下來的。
        GameplayCornerDrape.Attach(backgroundImage);
        // Restore cached editor rects into runtime cache before other Start() calls run
        _songRectTransform = songImage != null ? songImage.GetComponent<RectTransform>() : null;
        if (songImage != null && detachSongImageFromLayouts)
        {
            DetachSongImageFromLayouts();
        }
        EnsureSongImageLayoutIgnored();
        EnsureVideoBackdrop();
        EnsureVideoOverlay();
        EnsureSongTitlePresentation();
        EnsureSongAuthorPresentation();
        EnsureDifficultyPresentation();

        if (serializedSongRectAvailable && songImage != null)
        {
            _songAnchorMin = serializedSongAnchorMin;
            _songAnchorMax = serializedSongAnchorMax;
            _songPivot = serializedSongPivot;
            _songOffsetMin = serializedSongOffsetMin;
            _songOffsetMax = serializedSongOffsetMax;
            _songAnchoredPosition = serializedSongAnchoredPosition;
            _songSizeDelta = serializedSongSizeDelta;
            _songRectCached = true;
            BuildLogger.Log("GameBackgroundManager: Loaded serialized songImage rect for runtime restore.");
        }
        else
        {
            // If no serialized data was captured in the editor, capture current values now as a fallback
            CacheSongImageRect();
            BuildLogger.Log("GameBackgroundManager: No serialized song rect found; cached current Rect as fallback.");
        }
        // Start a robust restore task that will re-apply the cached/editor rect several times
        // across frames to beat other layout scripts that may run in Start/Awake.
        // Ensure the cached rect is applied once up-front
        RestoreSongImageRect();
        RebuildClassicalSongInfoPanel();

        ApplyMaskPreferences();
    }

    private void RebuildClassicalSongInfoPanel()
    {
        if (_classicalSongInfoPanel != null || songImage == null) return;
        Canvas sourceCanvas = backgroundImage != null ? backgroundImage.canvas : songImage.canvas;
        Canvas rootCanvas = sourceCanvas != null ? sourceCanvas.rootCanvas : null;
        if (rootCanvas == null) return;

        // **GraphicRaycaster 不能漏。** 這張畫布本來只放字和圖，所以沒人發現少了它；
        // 現在上面有暫停鍵，而沒有 raycaster 的 Canvas 是按不到的 —— 按鈕本身看起來
        // 完全正常，只是事件永遠到不了。
        GameObject overlayObject = new GameObject("ClassicalSongInfoOverlay", typeof(RectTransform),
            typeof(Canvas), typeof(CanvasScaler), typeof(UnityEngine.UI.GraphicRaycaster));
        overlayObject.layer = 5;
        overlayObject.transform.SetParent(transform, false);
        RectTransform overlayRect = overlayObject.GetComponent<RectTransform>();
        overlayRect.anchorMin = Vector2.zero;
        overlayRect.anchorMax = Vector2.one;
        overlayRect.offsetMin = Vector2.zero;
        overlayRect.offsetMax = Vector2.zero;
        overlayRect.localScale = Vector3.one;
        _classicalSongInfoOverlay = overlayObject.GetComponent<Canvas>();
        _classicalSongInfoOverlay.renderMode = RenderMode.ScreenSpaceOverlay;
        _classicalSongInfoOverlay.overrideSorting = true;
        _classicalSongInfoOverlay.sortingOrder = 23980;
        CanvasScaler overlayScaler = overlayObject.GetComponent<CanvasScaler>();
        overlayScaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        overlayScaler.referenceResolution = new Vector2(2560f, 1440f);
        overlayScaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        overlayScaler.matchWidthOrHeight = 0.5f;

        // 一張卡。
        //
        // **拆成三張試過，比較差。** 三塊紙各自帶框帶影，邊框的總量比內容還多，
        // 而且卡與卡之間的縫在一個本來就很擠的角落裡只是更磎。一張長卡、內部靠間
        // 距分區，讀起來安靜得多。
        //
        // 版面：上排是暫停鍵、收合鍵、難度，接著曲名 → 作者 → 進度，右邊一塊封面。
        // 右緣守在 552：再寬就侵到軌道上（舊的 650 就是這樣壞的）。
        //
        // **高度是 200 不是 264。** 難度原本是一塊 206x60 的緞帶，自己佔一層；
        // 2026-12-12 它搬到上排兩顆鍵旁邊之後那一層就空了，進度條往上提，卡跟著
        // 收矮。200 不能再少：曲繪框最高 176，上下各留 12。
        _classicalSongInfoPanel = MakeInfoCard(overlayObject.transform, "ClassicalSongInfoPanel",
            new Vector2(40f, -28f), CardSize, true);

        // 內容包一層：收合就是把這一層關掉，兩顆鍵留在卡上。
        //
        // 逐個 SetActive 的話會和底下已經有的很多可見性判斷搶（沒曲繪、沒難度、
        // HUD 整組隱藏）—— 收合只該管一件事，別人的判斷留在這一層裡面。
        GameObject bodyObject = new GameObject("Body", typeof(RectTransform));
        bodyObject.layer = 5;
        _infoBody = bodyObject.GetComponent<RectTransform>();
        _infoBody.SetParent(_classicalSongInfoPanel, false);
        _infoBody.anchorMin = _infoBody.anchorMax = _infoBody.pivot = new Vector2(0f, 1f);
        _infoBody.anchoredPosition = Vector2.zero;
        _infoBody.sizeDelta = CardSize;

        _difficultyFrame = DifficultyFrameGraphic.Attach(_classicalSongInfoPanel, 11f);
        ApplyDifficultyTheme(gameplayDifficultyText != null ? gameplayDifficultyText.text : null);

        // The gameplay thumbnail gets the same framed treatment as the results
        // book: a mount, a gilt edge and a drop shadow, with the frame itself
        // taking the artwork's proportions instead of padding it out to a square.
        GameObject frameObject = new GameObject("CoverFrame", typeof(RectTransform),
            typeof(CanvasRenderer), typeof(Image));
        frameObject.layer = 5;
        _coverFrame = frameObject.GetComponent<RectTransform>();
        // 封面靠右：左邊是要**讀**的（曲名、難度），圖是讓你認出來的，不必先讀。
        _coverFrame.SetParent(_infoBody, false);
        SetPanelRect(_coverFrame, new Vector2(322f, -12f),
            new Vector2(CoverFrameLongEdge, CoverFrameLongEdge));

        Image frameFill = frameObject.GetComponent<Image>();
        frameFill.color = new Color(0.985f, 0.972f, 0.90f, 1f);
        frameFill.raycastTarget = false;
        Outline frameEdge = frameObject.AddComponent<Outline>();
        frameEdge.effectColor = new Color(0.76f, 0.57f, 0.25f, 0.9f);
        frameEdge.effectDistance = new Vector2(2f, -2f);
        Shadow frameShadow = frameObject.AddComponent<Shadow>();
        frameShadow.effectColor = new Color(0f, 0f, 0f, 0.5f);
        frameShadow.effectDistance = new Vector2(5f, -5f);

        RectTransform cover = songImage.rectTransform;
        cover.SetParent(_coverFrame, false);
        cover.anchorMin = Vector2.zero;
        cover.anchorMax = Vector2.one;
        cover.pivot = new Vector2(0.5f, 0.5f);
        cover.offsetMin = new Vector2(CoverMount, CoverMount);
        cover.offsetMax = new Vector2(-CoverMount, -CoverMount);
        cover.localScale = Vector3.one;
        cover.localRotation = Quaternion.identity;
        songImage.transform.SetAsLastSibling();
        ApplyCoverAspect(songImage.texture);

        if (_songTitleViewport != null)
        {
            _songTitleViewport.SetParent(_infoBody, false);
            SetPanelRect(_songTitleViewport, new Vector2(14f, -66f), new Vector2(300f, 40f));
            _songTitleOriginalSize = new Vector2(300f, 40f);
            if (_songTitleFrontCanvas != null)
            {
                Destroy(_songTitleFrontCanvas);
                _songTitleFrontCanvas = null;
            }
        }
        if (_songAuthorViewport != null)
        {
            _songAuthorViewport.SetParent(_infoBody, false);
            SetPanelRect(_songAuthorViewport, new Vector2(14f, -108f), new Vector2(300f, 26f));
            _songAuthorOriginalSize = new Vector2(300f, 26f);
            if (_songAuthorFrontCanvas != null)
            {
                Destroy(_songAuthorFrontCanvas);
                _songAuthorFrontCanvas = null;
            }
        }
        // 舊的難度文字收起來：它還是唯一的資料來源（ApplyDifficultyTheme 要讀回去
        // 剖名稱和等級），但畫面上改由難度牌上那兩個白字負責。
        if (_difficultyViewport != null) _difficultyViewport.gameObject.SetActive(false);

        BuildPauseButton(_classicalSongInfoPanel);
        BuildCollapseButton(_classicalSongInfoPanel);
        BuildDifficultyBadge(_infoBody);

        EnsureSongProgressBar();

        BpmDisplay bpmDisplay = FindAnyObjectByType<BpmDisplay>();
        if (bpmDisplay != null && bpmDisplay.bpmText != null)
        {
            RectTransform bpmRect = bpmDisplay.bpmText.rectTransform;

            // **速度和拍號貼著分數排。** 它們和分數是同一類東西 —— 一局的讀數，
            // 不是曲目的身分。原本放在畫面左側中間漂著，既不屬於字卡也不屬於 HUD，
            // 而那一帶正好是音符落下來的路徑。
            RectTransform scoreAnchor = null;
            var judge = FindAnyObjectByType<Judgment.JudgmentManager>();
            if (judge != null) scoreAnchor = judge.ScoreAnchor;

            if (scoreAnchor != null && scoreAnchor.parent != null)
            {
                // **位置整組寫死，不從分數的 rect 推。** 分數那一塊的框在程式裡是
                // 定值（見 ScoreBoxOffset），但它要等 JudgmentManager 跑過才會是那個
                // 值 —— 去讀它等於賭執行順序。而且分數那一塊用右上角當 pivot、靠
                // Overflow 讓字自己溢出框，所以它的 sizeDelta 和看得到的字塊不是同一
                // 件事，拿去當位移的尺一定會算短。
                //
                // 往下讓的是「分數的字實際佔掉多高」，不是框高、更不是一個字級。
                // 分數是「SCORE」加數字兩行，畫出來約 126 —— 比它自己的框（108）還高，
                // 因為那顆開著 Overflow。照框讓會短 18，照字級讓會短 78。
                bpmRect.SetParent(scoreAnchor.parent, false);
                bpmRect.anchorMin = new Vector2(1f, 1f);
                bpmRect.anchorMax = new Vector2(1f, 1f);
                bpmRect.pivot = new Vector2(1f, 1f);
                bpmRect.sizeDelta = new Vector2(ScoreBoxSize.x, 76f);
                bpmRect.anchoredPosition = new Vector2(
                    ScoreBoxOffset.x,
                    ScoreBoxOffset.y - ScoreTextHeight - ScoreToBpmGap);
            }
            else
            {
                // 找不到分數就維持舊位置，總比疊在左上角好。
                bpmRect.SetParent(overlayObject.transform, false);
                bpmRect.anchorMin = new Vector2(0f, 0.5f);
                bpmRect.anchorMax = new Vector2(0f, 0.5f);
                bpmRect.pivot = new Vector2(0f, 0.5f);
                bpmRect.anchoredPosition = new Vector2(48f, 0f);
                bpmRect.sizeDelta = new Vector2(430f, 180f);
            }
            bpmRect.localScale = Vector3.one;
            bpmRect.localRotation = Quaternion.identity;
            bpmDisplay.ConfigureFloatingPresentation();

            // **一定要排在 ConfigureFloatingPresentation 後面。** 那個函式會把對齊設
            // 回 MidlineLeft、字級設回 64（自動縮放上限也是 64）—— 排在它前面的話，
            // 這兩行全部會被蓋掉。
            if (scoreAnchor != null && scoreAnchor.parent != null)
            {
                bpmDisplay.bpmText.alignment = TMPro.TextAlignmentOptions.TopRight;
                bpmDisplay.bpmText.enableAutoSizing = false;
                bpmDisplay.bpmText.fontSize = 44f;
            }

            // 鎖在最後：BpmDisplay.Start 還沒跑的話，它會把框撐回 400×82、對齊設回
            // MidlineLeft、再掛一支自己的 Canvas，上面排的全部白做。鎖完才清 Canvas，
            // 順序反過來的話清掉的是還沒被補上的那一個。
            bpmDisplay.LockPlacement();
            Canvas bpmCanvas = bpmDisplay.bpmText.GetComponent<Canvas>();
            if (bpmCanvas != null) Destroy(bpmCanvas);
            bpmRect.SetAsLastSibling();
        }

        ApplyInfoCollapsed();

        // From this point the cover's canonical rect is panel-local; update the
        // guard cache so legacy authored coordinates cannot pull it back out.
        CacheSongImageRect();
        overlayObject.SetActive(_gameplayHudPresentationVisible);
    }

    private void EnsureSongProgressBar()
    {
        if (_infoBody == null || _songProgressGlow != null) return;

        GameObject barObject = new GameObject("SongProgressBar", typeof(RectTransform));
        barObject.layer = 5;
        RectTransform barRect = barObject.GetComponent<RectTransform>();
        barRect.SetParent(_infoBody, false);
        // 難度搬到上排之後，原本那一層（-142）空出來，進度條接上去。放在最後
        // 一層：它是這張卡上唯一一直在動的東西，墊在底下才不會把上面的字搶走。
        SetPanelRect(barRect, new Vector2(14f, -142f), new Vector2(298f, 46f));

        GameObject timeObject = new GameObject("SongProgressTime", typeof(RectTransform),
            typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        timeObject.layer = 5;
        RectTransform timeRect = timeObject.GetComponent<RectTransform>();
        timeRect.SetParent(barRect, false);
        timeRect.anchorMin = new Vector2(0f, 0.48f);
        timeRect.anchorMax = new Vector2(1f, 1f);
        timeRect.offsetMin = timeRect.offsetMax = Vector2.zero;
        _songProgressTime = timeObject.GetComponent<TextMeshProUGUI>();
        _songProgressTime.text = "00:00 / 00:00";
        _lastDspProgressText = null;
        _lastDspProgressSecond = -1;
        _songProgressTime.alignment = TextAlignmentOptions.Center;
        _songProgressTime.fontSize = 17f;
        _songProgressTime.fontStyle = FontStyles.Bold;
        _songProgressTime.color = new Color(0.20f, 0.12f, 0.075f, 1f);
        _songProgressTime.raycastTarget = false;

        GameObject glowObject = new GameObject("ProgressGlow", typeof(RectTransform),
            typeof(CanvasRenderer), typeof(ProgressGlowBar));
        glowObject.layer = 5;
        RectTransform glowRect = glowObject.GetComponent<RectTransform>();
        glowRect.SetParent(barRect, false);
        glowRect.anchorMin = new Vector2(0.04f, 0.02f);
        glowRect.anchorMax = new Vector2(0.96f, 0.44f);
        glowRect.offsetMin = glowRect.offsetMax = Vector2.zero;
        _songProgressGlow = glowObject.GetComponent<ProgressGlowBar>();
        _songProgressGlow.raycastTarget = false;
    }


    /// <summary>展開時的卡片尺寸。三個地方要同一個值：紙、Body、收合還原。</summary>
    private static readonly Vector2 CardSize = new Vector2(512f, 200f);

    /// <summary>Longest edge of the framed thumbnail, mount included.</summary>
    private const float CoverFrameLongEdge = 176f;

    /// <summary>Paper mount between the gilt edge and the artwork.</summary>
    private const float CoverMount = 5f;

    /// <summary>曲繪框離卡片上緣多遠。和建立時的 SetPanelRect 同一個值。</summary>
    private const float CoverFrameTopInset = 12f;

    /// <summary>缺口的左緣。進度條右緣 312、曲繪左緣 322，切在中間。</summary>
    private const float NotchLeft = 316f;

    /// <summary>曲繪框下緣到裁切口之間要留多少紙。</summary>
    /// <remarks>
    /// 和上緣的 <see cref="CoverFrameTopInset"/> 一樣，所以曲繪在那一塊紙裡是上下
    /// 置中的。第一版把缺口切在曲繪框的下緣上（這個值等於 0），結果是上面有一道
    /// 內縮、下面直接見底 —— 圖看起來像是被卡在紙的斷口上，而不是被紙托著。
    /// </remarks>
    private const float CoverFrameBottomGap = CoverFrameTopInset;

    /// <summary>
    /// Reshapes the thumbnail frame to the artwork's own proportions.
    /// </summary>
    /// <remarks>
    /// Stretching a non-square cover into a square rect distorts it; padding it
    /// leaves bars that read as damage rather than design. The frame follows the
    /// picture instead — the longer edge keeps the size the square frame had, so
    /// the card's layout never has to move, and the shorter one gives way.
    /// </remarks>
    private void ApplyCoverAspect(Texture texture)
    {
        if (_coverFrame == null) return;
        float width = texture != null ? texture.width : 0f;
        float height = texture != null ? texture.height : 0f;
        float aspect = (width > 0f && height > 0f) ? width / height : 1f;

        float inner = CoverFrameLongEdge - CoverMount * 2f;
        Vector2 art = aspect >= 1f
            ? new Vector2(inner, inner / aspect)
            : new Vector2(inner * aspect, inner);
        _coverFrame.sizeDelta = art + new Vector2(CoverMount * 2f, CoverMount * 2f);
        ApplyCardNotch(_coverFrame.sizeDelta.y);
    }

    /// <summary>
    /// 曲繪底下那塊用不到的紙，從卡片上切掉。
    /// </summary>
    /// <remarks>
    /// 缺口的高度 ＝ 卡片高 −（曲繪的上緣位移 ＋ 曲繪框的實際高度）。方的圖只空出
    /// 76，16:9 的圖空出 149 —— 差一倍，所以這個非跟著算不可，寫死一個值會不是切
    /// 太少就是切到圖。
    ///
    /// 缺口的左緣用 <see cref="NotchLeft"/>：進度條右緣在 312、曲繪左緣在 322，
    /// 316 落在兩者之間，所以左欄的任何東西都不會被切到。
    /// </remarks>
    private void ApplyCardNotch(float coverFrameHeight)
    {
        if (_classicalSongInfoPanel == null) return;
        float cardW = _classicalSongInfoPanel.sizeDelta.x;
        float cardH = _classicalSongInfoPanel.sizeDelta.y;
        float used = CoverFrameTopInset + Mathf.Max(0f, coverFrameHeight) + CoverFrameBottomGap;
        Vector2 notch = new Vector2(
            Mathf.Max(0f, cardW - NotchLeft),
            Mathf.Clamp(cardH - used, 0f, cardH));

        var paper = _classicalSongInfoPanel.GetComponent<NotchedRectGraphic>();
        if (paper != null) paper.SetNotch(notch);
        Transform rule = _classicalSongInfoPanel.Find("GiltRule");
        var ruleGraphic = rule != null ? rule.GetComponent<NotchedRectGraphic>() : null;
        // 金級內縮 6，所以它的缺口也要跟著內縮同樣的量。
        if (ruleGraphic != null) ruleGraphic.SetNotch(notch - new Vector2(6f, 6f));
        if (_difficultyFrame != null) _difficultyFrame.SetNotch(notch);
    }

    /// <summary>
    /// 一張資訊卡：紙、棕色的外框、落影，再加一道內縮的金級。
    /// </summary>
    /// <remarks>
    /// 金級是內縮 6 的一個空框，不是把外框改成金色：兩條線一棕一金、間隢 6，
    /// 卡才讀得出是「裱了邊的紙」而不是一個框。只有一條的話，小卡在遠一點看
    /// 就是一塊色塊。
    ///
    /// <paramref name="mask"/> 只有曲名那張要：曲名太長時是跑馬燈，要裁在紙邊上。
    /// </remarks>
    /// <summary>
    /// 卡的左上角：暫停。
    /// </summary>
    /// <remarks>
    /// 放在這裡而不是畫面角落：遊玩中唯一可以按的東西就它，而眼睛已經會往這張
    /// 卡看（曲名、難度都在上面）。另外掉到畫面角落的話，它就和分數、連擊歸到
    /// 同一區，而那一區是看的不是按的。
    /// </remarks>
    private void BuildPauseButton(RectTransform card)
    {
        if (card == null || card.Find("PauseButton") != null) return;

        GameObject buttonObject = new GameObject("PauseButton", typeof(RectTransform),
            typeof(CanvasRenderer), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button));
        buttonObject.layer = 5;
        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        rect.SetParent(card, false);
        SetPanelRect(rect, new Vector2(14f, -12f), new Vector2(46f, 46f));

        // 沒有底板也沒有框：卡上已經有一圈框了，再套一個小框只是兩條線搶同一件事。
        // 圖本身只是點擊區 —— 完全透明的 Image 拿不到射線，所以留一點點 alpha。
        UnityEngine.UI.Image plate = buttonObject.GetComponent<UnityEngine.UI.Image>();
        plate.color = new Color(0f, 0f, 0f, 0.0001f);
        plate.raycastTarget = true;

        // 兩條竹。畫兩塊而不是放一個「‖」：字形的粗細和間距跟著字型走，
        // 換一支字型這顆鍵就變了。
        for (int side = -1; side <= 1; side += 2)
        {
            GameObject bar = new GameObject(side < 0 ? "BarLeft" : "BarRight",
                typeof(RectTransform), typeof(CanvasRenderer), typeof(UnityEngine.UI.Image));
            bar.layer = 5;
            RectTransform barRect = bar.GetComponent<RectTransform>();
            barRect.SetParent(rect, false);
            barRect.anchorMin = barRect.anchorMax = barRect.pivot = new Vector2(0.5f, 0.5f);
            barRect.anchoredPosition = new Vector2(side * 5.5f, 0f);
            barRect.sizeDelta = new Vector2(5f, 20f);
            UnityEngine.UI.Image barImage = bar.GetComponent<UnityEngine.UI.Image>();
            // 深色：底下是淡色的紙，淺色的章在上面是看不見的。
            barImage.color = new Color(0.20f, 0.12f, 0.075f, 1f);
            barImage.raycastTarget = false;
        }

        buttonObject.GetComponent<UnityEngine.UI.Button>().onClick.AddListener(() =>
        {
            GamePauseManager manager = GamePauseManager.Instance;
            if (manager == null) manager = FindAnyObjectByType<GamePauseManager>();
            if (manager != null) manager.ShowPauseOverlay();
        });
    }

    /// <summary>
    /// 暫停鍵旁邊的收合鍵：把卡收成只剩兩顆鍵。
    /// </summary>
    /// <remarks>
    /// 收起來之後箭頭翻成往下 —— 箭頭指的是「按下去會發生的事」，不是目前的狀態。
    /// </remarks>
    private void BuildCollapseButton(RectTransform card)
    {
        if (card == null || card.Find("CollapseButton") != null) return;

        GameObject buttonObject = new GameObject("CollapseButton", typeof(RectTransform),
            typeof(CanvasRenderer), typeof(UnityEngine.UI.Image), typeof(UnityEngine.UI.Button));
        buttonObject.layer = 5;
        RectTransform rect = buttonObject.GetComponent<RectTransform>();
        rect.SetParent(card, false);
        SetPanelRect(rect, new Vector2(62f, -12f), new Vector2(44f, 44f));

        UnityEngine.UI.Image plate = buttonObject.GetComponent<UnityEngine.UI.Image>();
        plate.color = new Color(0f, 0f, 0f, 0.0001f);
        plate.raycastTarget = true;

        GameObject arrowObject = new GameObject("Arrow", typeof(RectTransform),
            typeof(CanvasRenderer), typeof(CollapseArrowGraphic));
        arrowObject.layer = 5;
        RectTransform arrowRect = arrowObject.GetComponent<RectTransform>();
        arrowRect.SetParent(rect, false);
        arrowRect.anchorMin = Vector2.zero;
        arrowRect.anchorMax = Vector2.one;
        arrowRect.offsetMin = Vector2.zero;
        arrowRect.offsetMax = Vector2.zero;
        _infoArrow = arrowObject.GetComponent<CollapseArrowGraphic>();
        _infoArrow.color = new Color(0.20f, 0.12f, 0.075f, 1f);
        _infoArrow.raycastTarget = false;

        buttonObject.GetComponent<UnityEngine.UI.Button>().onClick.AddListener(() =>
        {
            InfoCollapsed = !InfoCollapsed;
            ApplyInfoCollapsed();
        });
    }

    /// <summary>把目前的收合狀態套到卡上。</summary>
    private void ApplyInfoCollapsed()
    {
        bool collapsed = InfoCollapsed;
        if (_infoBody != null) _infoBody.gameObject.SetActive(!collapsed);
        if (_classicalSongInfoPanel != null)
        {
            // 兩顆鍵在 (14,-12) 和 (62,-12)、各 44 寬，所以收起來只要 120x68。
            _classicalSongInfoPanel.sizeDelta = collapsed
                ? new Vector2(120f, 68f) : CardSize;
        }
        // 裝飾框是卡的**兄弟**，尺寸在 Attach 的那一刻就固定了 —— 卡縮了它不會
        // 跟，所以收起來之後會留一圈框在原地。兩顆鍵外面再套一圈難度色的框也沒意義，
        // 直接收掉。
        if (_difficultyFrame != null) _difficultyFrame.gameObject.SetActive(!collapsed);
        if (_infoArrow != null) _infoArrow.PointsDown = collapsed;
    }

    /// <summary>
    /// 難度：直接寫在紙卡上的一行字，沒有底板。
    /// </summary>
    /// <remarks>
    /// 2026-12-11 使用者：「我放棄左上的緞帶了，改成直接在上面寫字就好」。
    ///
    /// **排法跟著「有沒有底」走，來回過兩次。** 緞帶在的時候字靠底板和紙分開，
    /// 名字靠左、等級靠右撐滿 206 是為了把那條帶子填滿。緞帶拿掉、字直接寫在紙上
    /// 之後就沒有東西要填，兩個字之間那段空白變成一道沒有理由的縫（使用者：「不用
    /// 站滿，擁擠一點」），所以那一版是名字和等級貼在一起。現在底下又有黃銅護片的
    /// 綢標了，面有自己的邊界，字就該貼著那兩道邊：名字的墨跡左緣對左界、等級的墨跡
    /// 右緣對右界（<see cref="PackDifficultyLine"/>）。
    ///
    /// 名字是書寫體（Playball）、等級是碑刻體。**書寫體的數字不能用**：
    /// 1 是一撇、3 要下沉，「11」會讀成兩道斜線、「13」分不出來。離線比過三種
    /// （全書寫體／名字書寫體＋等級碑刻體／全碑刻體）。
    /// </remarks>
    private void BuildDifficultyBadge(RectTransform card)
    {
        if (card == null || _difficultyGroup != null) return;

        GameObject groupObject = new GameObject("Difficulty", typeof(RectTransform));
        groupObject.layer = 5;
        _difficultyGroup = groupObject.GetComponent<RectTransform>();
        _difficultyGroup.SetParent(card, false);
        // 上排，兩顆鍵的右邊（暫停 14..60、收合 62..106）。
        //
        // **y 是 -24 不是 -12。** 兩顆鍵的格子是 -12..-58，中線在 -35；而
        // BaselineLeft 把基線放在框的垂直中線，字的量體全在基線**上方**，照框
        // 中線對齊會整行偏高半個大寫。要讓字的量體落在 -35，基線得在
        // -35 − 24/2 = -47，也就是這個 46 高的框要從 -24 開始。
        SetPanelRect(_difficultyGroup, new Vector2(118f, -24f), new Vector2(190f, 46f));

        BuildDifficultyPlate();

        // **兩段同點數。** 書寫體的字腔比碑刻體小很多（Playball 的 x 高只有
        // 0.40 em），同一個點數看起來會小一截 —— 第一版照 x 高換算成 24，結果
        // 名字在數字旁邊整個被壓掉（使用者：「難度字體太小」）。34 的時候兩邊的
        // 大寫高剛好對上（Playball 0.706 em = 24.0，Cinzel 0.70 em = 23.8），
        // 讀起來才是同一行寫出來的字。最長的 Beginner 在 34pt 墨跡寬 109，
        // 加上縫和兩位數的等級是 147，還在這一格的 206 裡面。
        //
        // 燙金要有一層影子才坐得住綢面。**影子只能另開一層文字**：TMP 的
        // underlay 在 fontMaterial 上，而這裡的字型是動態圖集，一碰材質就把
        // _MainTex 釘在第 0 張，中日韓溢到第二張的字會畫成別的字。
        _difficultyNameShade = MakeBadgeLabel(_difficultyGroup, "NameShade", 34f,
            TextAlignmentOptions.BaselineLeft, 15f, 0f, true);
        SetPanelRect(_difficultyNameShade.rectTransform,
            new Vector2(DifficultyTextMargin + GiltShadow.x, DifficultyLineTop + GiltShadow.y),
            new Vector2(150f, 52f));
        _difficultyLevelShade = MakeBadgeLabel(_difficultyGroup, "LevelShade", 34f,
            TextAlignmentOptions.BaselineLeft, 22f, 0f, false);
        SetPanelRect(_difficultyLevelShade.rectTransform,
            new Vector2(DifficultyTextMargin + GiltShadow.x, DifficultyLineTop + GiltShadow.y),
            new Vector2(60f, 52f));

        _difficultyName = MakeBadgeLabel(_difficultyGroup, "Name", 34f,
            TextAlignmentOptions.BaselineLeft, 15f, 0f, true);
        SetPanelRect(_difficultyName.rectTransform,
            new Vector2(DifficultyTextMargin, DifficultyLineTop), new Vector2(150f, 52f));

        // 等級：這張卡上唯一一眼就要讀到的數字。
        _difficultyLevel = MakeBadgeLabel(_difficultyGroup, "Level", 34f,
            TextAlignmentOptions.BaselineLeft, 22f, 0f, false);
        SetPanelRect(_difficultyLevel.rectTransform,
            new Vector2(DifficultyTextMargin, DifficultyLineTop), new Vector2(60f, 52f));
    }

    /// <summary>難度那一行底下的黃銅護片：兩張烘好的貼圖疊起來。</summary>
    /// <remarks>
    /// 形狀是書本邊上那種防撞的護片（上底長、下底短的梯形，兩端各一顆鉚釘），
    /// 中間凹下去一塊嵌綢標。貼圖是離線烘的，產生器在
    /// <c>tools/bake_difficulty_plate.py</c>，那裡寫了為什麼金屬得靠反射環境、
    /// 牌面為什麼要有一點鼓起、布為什麼得真的織出來。
    ///
    /// **綢只有一張，是中性灰，執行期乘上難度色。** 0.30 灰 × 難度色 × 光，等於
    /// 直接拿「難度色 × 0.30」當 albedo 去算漫射，所以主要那一項是精確的；代價
    /// 是光澤也跟著被染色（真絲的光澤有一部分是白的）。四個難度色都看過，差別
    /// 看不出來，不值得為它多烘三張。
    ///
    /// 貼圖載不到就整塊不蓋，字退回紙上的墨色（見 <see cref="ApplyDifficultyTheme"/>）。
    /// 少一塊裝飾可以，金色的字落在米色紙上就真的讀不到了。
    /// </remarks>
    private void BuildDifficultyPlate()
    {
        LoadPlateTextures();
        if (_plateFrameTexture == null || _plateClothTexture == null) return;

        // 貼圖的畫布比牌子本體每邊多 PlatePad（留給烘進去的投影）。
        // 本體是 -9..-61，比兩顆鍵那一列（-12..-58）上下各多 2～3：護片本來就該
        // 比它旁邊的鍵大一點。高度不能照鍵的 46 —— 凹場要裝得下 34pt 的一行字，
        // 連下伸算進去是 34.2，46 的牌子扣掉兩道凹緣只剩 32.8（見烘貼圖的腳本）。
        // 下緣 -61 加上烘進去的投影到 -67，曲名的框從 -66 開始，那一點點柔影落在
        // 框的最上緣、字又是垂直置中的，看不出來。
        // 這一組的框從 -24 起算，所以本體上緣在組內 +15，貼圖上緣再往上 PlatePad。
        Vector2 size = new Vector2(PlateWidth + PlatePad * 2f, PlateHeight + PlatePad * 2f);
        Vector2 at = new Vector2(-PlatePad, PlateTopInGroup + PlatePad);

        _difficultyCloth = MakePlateLayer("Silk", _plateClothTexture, at, size);
        _difficultyPlate = MakePlateLayer("Brass", _plateFrameTexture, at, size);
    }

    private RawImage MakePlateLayer(string name, Texture2D texture, Vector2 at, Vector2 size)
    {
        GameObject layer = new GameObject(name, typeof(RectTransform),
            typeof(CanvasRenderer), typeof(RawImage));
        layer.layer = 5;
        RawImage image = layer.GetComponent<RawImage>();
        image.rectTransform.SetParent(_difficultyGroup, false);
        image.texture = texture;
        image.raycastTarget = false;
        SetPanelRect(image.rectTransform, at, size);
        return image;
    }

    private static void LoadPlateTextures()
    {
        if (_plateTexturesLoaded) return;
        _plateTexturesLoaded = true;
        _plateFrameTexture = Resources.Load<Texture2D>("UI/DifficultyPlateFrame");
        _plateClothTexture = Resources.Load<Texture2D>("UI/DifficultyPlateCloth");
    }

    private static Texture2D _plateFrameTexture;
    private static Texture2D _plateClothTexture;
    private static bool _plateTexturesLoaded;

    /// <summary>護片本體的大小，和貼圖四周留的邊。要跟 bake_difficulty_plate.py 一致。</summary>
    private const float PlateWidth = 190f;
    private const float PlateHeight = 52f;
    private const float PlatePad = 6f;
    private const float PlateTopInGroup = 15f;

    /// <summary>燙金底下那層影子的位移。右下一格，和環境裡主光的方向一致。</summary>
    private static readonly Vector2 GiltShadow = new Vector2(1f, -1f);

    /// <summary>燙金的上下兩色。一個字元只有四個頂點，所以漸層只能是直線的。</summary>
    private static readonly Color GiltTop = new Color(0.97f, 0.87f, 0.55f, 1f);
    private static readonly Color GiltBottom = new Color(0.72f, 0.50f, 0.18f, 1f);
    private static readonly Color GiltShade = new Color(0.16f, 0.10f, 0.03f, 0.75f);

    private static TextMeshProUGUI MakeBadgeLabel(RectTransform parent, string name,
        float size, TextAlignmentOptions alignment, float minSize, float spacing, bool script)
    {
        GameObject labelObject = new GameObject(name, typeof(RectTransform),
            typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        labelObject.layer = 5;
        labelObject.GetComponent<RectTransform>().SetParent(parent, false);
        TextMeshProUGUI label = labelObject.GetComponent<TextMeshProUGUI>();
        label.fontSize = size;
        // 碑刻體要補一點假粗體（理由同緞帶），書寫體**不可以**：等量外擴會把連筆
        // 那一段翻好幾倍，筆勢就平掉了。
        label.fontStyle = script ? FontStyles.Normal : FontStyles.Bold;
        // **垂直要對基線，不能對框底。** Bottom 是把那一行的**下伸線**貼到框底，
        // 而下伸量是各個字型自己的（Cinzel 0.372 em、Playball 另一個數字），
        // 兩段字的基線就會差一截，數字看起來像浮在名字上面。Baseline 把基線直接
        // 放在框的垂直中線，兩邊用同一條線。
        label.alignment = alignment;
        label.raycastTarget = false;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        // 框高 < 字級 × 1.5 的時候 TMP 會整段不畫，所以一律 Overflow。
        label.overflowMode = TextOverflowModes.Overflow;
        label.characterSpacing = spacing;
        // **自動縮字要關掉。** 它一開，TMP 會把字級調成「剛好塞進框」，而量墨跡
        // 右緣是在框比字寬的前提下做的；縮過的名字量出來的位置會跟著框走，等級就
        // 黏不住了。名字框給到 150，難度名再長也塞得下。
        label.enableAutoSizing = false;
        label.fontSizeMin = minSize;
        label.fontSizeMax = size;
        if (script) ClassicalBookUITheme.ApplyScriptFont(label);
        else ClassicalBookUITheme.ApplyDisplayFont(label);
        return label;
    }

    /// <summary>紙卡上的墨色：把難度色壓暗到對比度達標為止。</summary>
    /// <remarks>
    /// 原本是固定乘 0.68，而**固定的係數對四個顏色不會同時成立**：紙是
    /// (0.94, 0.90, 0.82)，黃色壓 0.68 之後只有 3.2:1，紫色卻已經 6.9:1。
    /// 改成二分搜尋到指定的對比度，四個顏色各自落在自己的係數上
    /// （綠 0.61、黃 0.53、紅 0.82、紫 0.76）。
    /// </remarks>
    private static Color PaperInk(Color theme, float target = 5f)
    {
        float lo = 0.02f, hi = 1f;
        for (int i = 0; i < 24; i++)
        {
            float mid = (lo + hi) * 0.5f;
            if (PaperContrast(theme * mid) >= target) lo = mid; else hi = mid;
        }
        return new Color(theme.r * lo, theme.g * lo, theme.b * lo, 1f);
    }

    private static float PaperContrast(Color ink)
    {
        // 紙面是 paper.color（見 MakeInfoCard）。
        float paper = RelativeLuminance(new Color(0.94f, 0.90f, 0.82f, 1f)) + 0.05f;
        float mark = RelativeLuminance(ink) + 0.05f;
        return paper > mark ? paper / mark : mark / paper;
    }

    private static float RelativeLuminance(Color c)
    {
        return 0.2126f * SrgbToLinear(c.r) + 0.7152f * SrgbToLinear(c.g)
             + 0.0722f * SrgbToLinear(c.b);
    }

    private static float SrgbToLinear(float c)
    {
        c = Mathf.Clamp01(c);
        return c <= 0.04045f ? c / 12.92f : Mathf.Pow((c + 0.055f) / 1.055f, 2.4f);
    }

    private static RectTransform MakeInfoCard(Transform parent, string name,
        Vector2 position, Vector2 size, bool mask)
    {
        GameObject cardObject = new GameObject(name, typeof(RectTransform),
            typeof(CanvasRenderer));
        cardObject.layer = 5;
        RectTransform rect = cardObject.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;

        // 紙面是一個右下角被切掉的 L，不是矩形 —— 右邊那塊紙唯一的作用是撐住曲繪，
        // 曲繪底下就不需要紙。缺口大小由 ApplyCoverAspect 每次換圖時算。
        //
        // 用一份 mesh 而不是兩張 Image 拼：棕框和落影是 Outline／Shadow 從 mesh
        // 複製出來的，兩張圖會在內部接縫上也描一條線。
        var paper = cardObject.AddComponent<NotchedRectGraphic>();
        paper.Configure(ClassicalBookUITheme.GetPaperTextureSprite(), Vector2.zero, 220f);
        paper.color = new Color(0.94f, 0.90f, 0.82f, 0.98f);
        paper.raycastTarget = false;

        UnityEngine.UI.Outline border = cardObject.AddComponent<UnityEngine.UI.Outline>();
        border.effectColor = new Color(0.42f, 0.27f, 0.13f, 0.82f);
        border.effectDistance = new Vector2(2f, -2f);
        UnityEngine.UI.Shadow drop = cardObject.AddComponent<UnityEngine.UI.Shadow>();
        drop.effectColor = new Color(0f, 0f, 0f, 0.58f);
        drop.effectDistance = new Vector2(6f, -6f);

        GameObject ruleObject = new GameObject("GiltRule", typeof(RectTransform),
            typeof(CanvasRenderer));
        ruleObject.layer = 5;
        RectTransform rule = ruleObject.GetComponent<RectTransform>();
        rule.SetParent(rect, false);
        rule.anchorMin = Vector2.zero;
        rule.anchorMax = Vector2.one;
        rule.offsetMin = new Vector2(6f, 6f);
        rule.offsetMax = new Vector2(-6f, -6f);
        // 金級也要是 L，否則它會橫過缺口、在空的地方畫一條線。
        // 本體全透明，那圈金是底下 Outline 複製 mesh 做出來的。
        var ruleImage = ruleObject.AddComponent<NotchedRectGraphic>();
        ruleImage.Configure(null, Vector2.zero, 0f);
        ruleImage.color = new Color(0f, 0f, 0f, 0f);       // 只要那圈框
        ruleImage.raycastTarget = false;
        UnityEngine.UI.Outline gilt = ruleObject.AddComponent<UnityEngine.UI.Outline>();
        gilt.effectColor = new Color(0.72f, 0.55f, 0.24f, 0.55f);
        gilt.effectDistance = new Vector2(1f, -1f);

        if (mask)
        {
            UnityEngine.UI.RectMask2D clip = cardObject.AddComponent<UnityEngine.UI.RectMask2D>();
            clip.padding = Vector4.zero;
            clip.softness = new Vector2Int(2, 2);
        }
        return rect;
    }

    private static void SetPanelRect(RectTransform rect, Vector2 position, Vector2 size)
    {
        if (rect == null) return;
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        rect.localScale = Vector3.one;
        rect.localRotation = Quaternion.identity;
    }

    private void UpdateDspProgress()
    {
        double elapsedMs = 0.0;
        double finishMs = 0.0;

        var gm = GameManager.Instance;
        if (gm != null)
        {
            try
            {
                if (gm.Conductor != null)
                {
                    AudioSource source = gm.Conductor.audioSync != null
                        ? gm.Conductor.audioSync.audioSource
                        : gm.Conductor.GetComponent<AudioSource>();
                    if (source != null && source.clip != null)
                    {
                        // clip.length 和 source.time 都是**檔案裡的秒數**，和牆上時間
                        // 差一個 pitch。練習模式把音源放慢、譜面拉長，實際要播的時間
                        // 是檔案長度除以速率 —— 不除的話進度條走得比標示慢，而總長
                        // 永遠停在原曲的長度上。譜面自己的 audioSpeedEvents 也一樣。
                        double rate = Mathf.Abs(source.pitch) > 0.001f ? source.pitch : 1.0;
                        finishMs = source.clip.length * 1000.0 / rate;
                        elapsedMs = source.time * 1000.0 / rate;
                    }
                    else
                    {
                        elapsedMs = gm.Conductor.songPosition;
                    }
                }
                if (finishMs <= 0.0 && gm.CurrentChart != null &&
                    gm.CurrentChart.music_finish_time_msec > 0)
                {
                    finishMs = gm.CurrentChart.music_finish_time_msec;
                }
                else if (finishMs <= 0.0 && gm.CurrentChartHeader != null &&
                    gm.CurrentChartHeader.music_finish_time_msec > 0)
                {
                    finishMs = gm.CurrentChartHeader.music_finish_time_msec;
                }
            }
            catch { }
        }

        float progress = finishMs > 0.0
            ? Mathf.Clamp01((float)(elapsedMs / finishMs))
            : 0f;
        // 這裡每一幀都設，但網格只有走到下一個像素才重建（守衛在
        // ProgressGlowBar.Progress 裡）。
        if (_songProgressGlow != null) _songProgressGlow.Progress = progress;

        // 顯示的是整秒，所以一秒才會變一次 —— 但這個函式每一幀都跑。沒有這道
        // 守衛的話，每一幀都會配一個新字串出來丟掉（TMP 的 text setter 自己會比
        // 對、字一樣就不重建網格，所以看不出來，但那些垃圾是真的）。
        //
        // 鍵同時蓋住「現在第幾秒」和「總長第幾秒」：總長會在音訊載進來那一刻從 0
        // 變成真值，只看現在第幾秒的話，那一下的更新會被吃掉最多一秒。
        long progressKey = (long)(elapsedMs / 1000.0) * 100000L + (long)(finishMs / 1000.0);
        if (progressKey != _lastDspProgressSecond || _lastDspProgressText == null)
        {
            _lastDspProgressSecond = progressKey;
            _lastDspProgressText = $"{FormatSongTime(elapsedMs)} / {FormatSongTime(finishMs)}";
            if (_songProgressTime != null) _songProgressTime.text = _lastDspProgressText;
        }
    }

    private static string FormatSongTime(double milliseconds)
    {
        int totalSeconds = Mathf.Max(0, Mathf.FloorToInt((float)(milliseconds / 1000.0)));
        int minutes = totalSeconds / 60;
        int seconds = totalSeconds % 60;
        return $"{minutes:00}:{seconds:00}";
    }

    private static void EnsureBlackTexture()
    {
        if (sBlackTexture != null) return;
        sBlackTexture = new Texture2D(1, 1, TextureFormat.RGBA32, false)
        {
            name = "GameBackgroundManager_Black",
            hideFlags = HideFlags.HideAndDontSave
        };
        sBlackTexture.SetPixel(0, 0, Color.black);
        sBlackTexture.Apply(false, true);
    }

    private void EnsureVideoOverlay()
    {
        if (videoOverlay != null || backgroundImage == null) return;
        try
        {
            var go = new GameObject("VideoOverlay_Runtime", typeof(UnityEngine.UI.RawImage));
            var ri = go.GetComponent<UnityEngine.UI.RawImage>();
            ri.color = overlayColor;
            ri.raycastTarget = false;
            var parent = backgroundImage.transform.parent != null ? backgroundImage.transform.parent : backgroundImage.transform;
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            try
            {
                int bgIndex = backgroundImage.transform.GetSiblingIndex();
                int targetIndex = Mathf.Min(parent.childCount - 1, bgIndex + 1);
                go.transform.SetSiblingIndex(targetIndex);
            }
            catch { go.transform.SetAsLastSibling(); }
            ri.gameObject.SetActive(false);
            videoOverlay = ri;
            BuildLogger.Log("GameBackgroundManager: Created runtime video overlay RawImage.");
            try
            {
                if (backgroundImage != null)
                {
                    var canvasTransform = backgroundImage.canvas != null ? backgroundImage.canvas.transform : backgroundImage.transform.parent;
                    if (canvasTransform != null)
                    {
                        backgroundImage.transform.SetParent(canvasTransform, false);
                        backgroundImage.transform.SetAsFirstSibling();
                        int bgIndex = backgroundImage.transform.GetSiblingIndex();
                        int overlayIndex = Mathf.Min(canvasTransform.childCount - 1, bgIndex + 1);
                        videoOverlay.transform.SetSiblingIndex(overlayIndex);
                        // Keep backdrop under the background image on the same canvas to avoid covering video
                        try
                        {
                            if (videoBackdrop != null)
                            {
                                videoBackdrop.transform.SetParent(canvasTransform, false);
                                int backdropIndex = Mathf.Max(0, backgroundImage.transform.GetSiblingIndex());
                                videoBackdrop.transform.SetSiblingIndex(backdropIndex);
                            }
                        }
                        catch { }
                    }
                }
            }
            catch (System.Exception ex)
            {
                BuildLogger.LogWarning($"GameBackgroundManager: Failed to reorder background/overlay siblings: {ex.Message}");
            }
        }
        catch (System.Exception ex)
        {
            BuildLogger.LogWarning($"GameBackgroundManager: Failed to create runtime video overlay: {ex.Message}");
        }
    }

    private void EnsureVideoBackdrop()
    {
        if (videoBackdrop != null || backgroundImage == null) return;
        try
        {
            var go = new GameObject("VideoBackdrop_Runtime", typeof(UnityEngine.UI.RawImage));
            var ri = go.GetComponent<UnityEngine.UI.RawImage>();
            ri.raycastTarget = false;
            ri.texture = sBlackTexture;
            ri.color = Color.black;
            var parent = backgroundImage.transform.parent != null ? backgroundImage.transform.parent : backgroundImage.transform;
            go.transform.SetParent(parent, false);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = Vector2.zero;
            rt.offsetMax = Vector2.zero;
            // Place just before the backgroundImage so video sits above it
            try
            {
                int bgIndex = backgroundImage.transform.GetSiblingIndex();
                int targetIndex = Mathf.Max(0, bgIndex);
                go.transform.SetSiblingIndex(targetIndex);
            }
            catch { go.transform.SetAsFirstSibling(); }
            videoBackdrop = ri;
        }
        catch (System.Exception ex)
        {
            BuildLogger.LogWarning($"GameBackgroundManager: Failed to create runtime video backdrop: {ex.Message}");
        }
    }


    private void ConfigureMaskableGraphic(Component component, bool maskable)
    {
        if (component == null) return;
        if (component is MaskableGraphic maskableGraphic)
        {
            maskableGraphic.maskable = maskable;
            maskableGraphic.SetMaterialDirty();
            maskableGraphic.SetVerticesDirty();
        }
    }

    private void ApplyMaskPreferences()
    {
        bool unifiedPanel = _classicalSongInfoPanel != null;
        ConfigureMaskableGraphic(backgroundImage, maskVideoGraphics);
        ConfigureMaskableGraphic(videoOverlay, maskVideoGraphics);
        // Every graphic inside the rebuilt card must participate in its RectMask2D.
        // Inspector flags belong to the legacy independent HUD and must not disable
        // clipping after the unified panel has already been constructed.
        ConfigureMaskableGraphic(songImage, unifiedPanel || maskSongImageGraphic);
        ConfigureMaskableGraphic(songTitleText, unifiedPanel || maskSongTextGraphics);
        ConfigureMaskableGraphic(songAuthorText, unifiedPanel || maskSongTextGraphics);
        ConfigureMaskableGraphic(gameplayDifficultyText, unifiedPanel || maskGameplayDifficultyGraphic);
    }

    private void LateUpdate()
    {
        using var _hp = HitchProbe.Measure("bgManagerLate");
        if (!lockSongImageRectDuringPlay || !_songRectCached || _songRectTransform == null) return;
        if (!SongRectMatchesCache(_songRectTransform, out var diffSummary))
        {
            if (logSongImageRectChanges)
            {
                BuildLogger.LogWarning($"GameBackgroundManager: Detected external change to songImage RectTransform -> {diffSummary}. Restoring cached values.");
            }
            RestoreSongImageRect();
        }
    }

    private void OnEnable()
    {
        Canvas.willRenderCanvases += GuardSongImageRect;
    }

    private void OnDisable()
    {
        Canvas.willRenderCanvases -= GuardSongImageRect;
    }

    // Retry a few frames until SongSelectionManager provides a selection, then refresh
    private System.Collections.IEnumerator EnsureSelectionThenRefresh()
    {
        int attempts = 0;
        while (attempts < 12)
        {
            var selector = SongSelectionManager.Instance ?? FindAnyObjectByType<SongSelectionManager>();
            if (selector != null)
            {
                var sel = selector.GetSelectedSong();
                if (sel != null)
                {
                    perSongVideoStartOffsetSec = sel.videoStartTimeSec;
                    RefreshFromSelected(selector);
                    // subscribe to live selection changes
                    try
                    {
                        selector.OnSelectionChanged -= OnSongSelectionChanged;
                        selector.OnSelectionChanged += OnSongSelectionChanged;
                    }
                    catch (System.Exception) { }
                    yield break;
                }
            }
            attempts++;
            yield return null; // wait a frame
        }
        // final attempt even if selector missing
        var fallbackSelector = SongSelectionManager.Instance ?? FindAnyObjectByType<SongSelectionManager>();
        if (fallbackSelector != null)
        {
            try { perSongVideoStartOffsetSec = fallbackSelector.GetSelectedSong()?.videoStartTimeSec ?? 0.0; }
            catch { perSongVideoStartOffsetSec = 0.0; }
            RefreshFromSelected(fallbackSelector);
        }

        yield break;
    }

    private void OnSongSelectionChanged(SongSelectionManager.SongOption option)
    {
        if (option == null) return;

        try
        {
            // If this manager is inactive or disabled, ignore selection events to avoid
            // performing UI changes or starting coroutines on an inactive GameObject.
            if (!isActiveAndEnabled)
            {
                BuildLogger.Log("GameBackgroundManager: OnSongSelectionChanged received while inactive — ignoring.");
                try
                {
                    if (backgroundImage != null)
                    {
                        backgroundImage.texture = sBlackTexture;
                        backgroundImage.color = Color.black;
                        backgroundImage.gameObject.SetActive(true);
                    }
                    if (videoBackdrop != null)
                    {
                        videoBackdrop.texture = sBlackTexture;
                        videoBackdrop.color = Color.black;
                        videoBackdrop.gameObject.SetActive(true);
                    }
                    if (songImage != null)
                    {
                        // Keep songImage visible only if it has texture
                        songImage.gameObject.SetActive(songImage.texture != null);
                        // The frame is a sibling-level object, so it has to be
                        // hidden with the artwork or an empty mount is left behind.
                        if (_coverFrame != null)
                            _coverFrame.gameObject.SetActive(songImage.texture != null);

                    }
                }
                catch { }

                return;
            }

            if (option.difficultyVariants != null && option.difficultyVariants.Count > 1)
            {
                // multiple variants — wait for player's explicit choice before showing difficulty
                SetSongDifficulty(string.Empty);
            }
            else
            {
                SetSongDifficultyFromOption(option);
            }
        }
        catch (System.Exception ex)
        {
            BuildLogger.LogWarning($"GameBackgroundManager: OnSongSelectionChanged handler error: {ex.Message}");
        }
    }

    private void OnDestroy()
    {
        try
        {
            var s = SongSelectionManager.Instance;
            if (s != null) s.OnSelectionChanged -= OnSongSelectionChanged;
        }
        catch (System.Exception) { }

        if (detachSongImageFromLayouts && songImage != null && _originalSongImageParent != null)
        {
            songImage.transform.SetParent(_originalSongImageParent, false);
            songImage.transform.SetSiblingIndex(_originalSongImageSiblingIndex);
        }

        RestoreTrackDimmerImmediate();
        _videoRequestedForTrackDimmer = false;
    }

    // Public helper to refresh background/metadata from SongSelectionManager
    public void RefreshFromSelected(SongSelectionManager selector = null)
    {
        var sel = selector ?? (SongSelectionManager.Instance ?? FindAnyObjectByType<SongSelectionManager>());
        if (sel == null)
        {
            BuildLogger.Log("GameBackgroundManager: No SongSelectionManager available to refresh from.");
            return;
        }
        var selectedSong = sel.GetSelectedSong();
        if (selectedSong == null)
        {
            BuildLogger.Log("GameBackgroundManager: SongSelectionManager returned null selected song.");
            return;
        }

        coverResourcePath = selectedSong.coverResourcePath;
        videoPath = selectedSong.videoPath;
        perSongVideoStartOffsetSec = selectedSong.videoStartTimeSec;
        BuildLogger.Log($"GameBackgroundManager: RefreshFromSelected coverPath='{coverResourcePath}' videoPath='{videoPath}' displayName='{selectedSong.displayName}' author='{selectedSong.author}'");
        LoadBackground(coverResourcePath, videoPath);

        // try title/author
        string title = selectedSong.displayName;
        string author = selectedSong.author;
        if (string.IsNullOrWhiteSpace(title) && songTitleText != null)
        {
            title = songTitleText.text;
        }
        // parse fallback if needed
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(author) || string.IsNullOrWhiteSpace(coverResourcePath))
        {
            string fallback = selectedSong.displayName;
            if (string.IsNullOrWhiteSpace(fallback) && songTitleText != null) fallback = songTitleText.text;
            if (!string.IsNullOrWhiteSpace(fallback))
            {
                string parsedPath, parsedTitle, parsedAuthor;
                if (TryParseSongTitleString(fallback, out parsedPath, out parsedTitle, out parsedAuthor))
                {
                    BuildLogger.Log($"GameBackgroundManager: RefreshFromSelected parsed fallback -> path='{parsedPath}' title='{parsedTitle}' author='{parsedAuthor}'");
                    if (string.IsNullOrWhiteSpace(coverResourcePath) && !string.IsNullOrWhiteSpace(parsedPath))
                    {
                        coverResourcePath = parsedPath;
                        LoadBackground(coverResourcePath, videoPath);
                    }
                    if (string.IsNullOrWhiteSpace(title) && !string.IsNullOrWhiteSpace(parsedTitle)) title = parsedTitle;
                    if (string.IsNullOrWhiteSpace(author) && !string.IsNullOrWhiteSpace(parsedAuthor)) author = parsedAuthor;
                }
            }
        }

        SetSongInfo(title, author);
        // Only update difficulty display automatically when there is a single difficulty.
        try
        {
            if (selectedSong.difficultyVariants != null && selectedSong.difficultyVariants.Count > 1)
            {
                // Only clear auto-difficulty if the player hasn't already chosen a difficulty
                if (!_playerSetDifficulty) SetSongDifficulty(string.Empty);
            }
            else
            {
                SetSongDifficultyFromOption(selectedSong);
            }
        }
        catch { }
    }

    // Public API: set difficulty text directly
    public void SetSongDifficulty(string difficultyText)
    {
        if (gameplayDifficultyText == null) return;
        try
        {
            gameplayDifficultyText.text = string.IsNullOrEmpty(difficultyText) ? string.Empty : difficultyText;
            gameplayDifficultyText.gameObject.SetActive(!string.IsNullOrEmpty(gameplayDifficultyText.text));
            if (_difficultyViewport != null)
            {
                // 難度牌接手之後這一個永遠不再開回來。它還是唯一的資料來源
                // （ApplyDifficultyTheme 要從它的字串剖名稱和等級），只是不再上場。
                _difficultyViewport.gameObject.SetActive(_difficultyName == null &&
                    _gameplayHudPresentationVisible && !string.IsNullOrEmpty(gameplayDifficultyText.text));
            }
            ApplyDifficultyTheme(gameplayDifficultyText.text);
            BuildLogger.Log($"GameBackgroundManager: SetSongDifficulty -> '{gameplayDifficultyText.text}'");
            // If we clear the difficulty text, clear player-set flag as well
            if (string.IsNullOrEmpty(difficultyText)) _playerSetDifficulty = false;
        }
        catch { }
    }

    /// <summary>
    /// Colours the difficulty caption and the card's frame for the chart shown.
    /// </summary>
    /// <remarks>
    /// The level is read back out of the caption rather than plumbed through:
    /// <see cref="SetSongDifficulty"/> is the public entry point and several
    /// callers reach it with a string they built themselves, so a parameter
    /// would be right only for the callers that happen to remember it.
    /// </remarks>
    private void ApplyDifficultyTheme(string caption)
    {
        int parsed = ParseDifficultyLevel(caption);
        if (parsed <= 0) parsed = LevelFromDifficultyName(caption);
        if (parsed > 0) _difficultyThemeLevel = parsed;

        // 顏色照**難度名稱**（Normal 綠 / Hard 黃 / Expert 紅 / 其他紫），不看
        // 等級——同一個名字在不同曲子的等級差很多，照等級上色會讓同一階難度
        // 在不同曲子間變色。剖不出名字時（例如「Lv. 16~8」這種還沒選的區間）
        // 才退回等級。
        string parsedName = ParseDifficultyName(caption);
        Color theme = string.IsNullOrEmpty(parsedName)
            ? DifficultyVisualPalette.ForLevel(_difficultyThemeLevel)
            : DifficultyVisualPalette.For(parsedName, _difficultyThemeLevel);
        // 紙卡是米色的，飽和度全開的黃或綠在上面幾乎讀不到，所以壓暗再用。
        Color ink = PaperInk(theme);
        if (gameplayDifficultyText != null) gameplayDifficultyText.color = ink;

        // 綢標染難度色。護片在的時候字改成燙金，難度色由布承擔；護片沒載到才
        // 退回紙上的墨色。**不能兩邊都用金色**：金字落在米色紙上只有 1.3:1。
        bool plated = _difficultyPlate != null && _difficultyCloth != null;
        if (plated) _difficultyCloth.color = theme;

        // 難度牌：整塊上色，名稱和等級都是白的。
        //
        // 名稱剖不出來的時候留空而不是填 caption：caption 可能是「Lv. 16~8」
        // 這種還沒選的區間，整串塞進一個 104 寬的框裡只會被截成一堆雜訊。
        //
        // 換字要跟著重挑字型：難度名是譜面自己寫的字，可能是日文（<c>ApplyContentFont</c>
        // 按**內容**挑，不是按介面語言）。選曲畫面那條書籤就是這樣做的。
        string shownName = TitleCase(parsedName);
        string shownLevel = _difficultyThemeLevel > 0
            ? _difficultyThemeLevel.ToString() : string.Empty;

        if (_difficultyName != null)
        {
            // **不再轉成全大寫。** 書寫體的大寫是裝飾性的起筆，一整串全大寫
            // （MASTER）在銅版體裡幾乎認不出字母，首字大寫才是它本來要寫的樣子。
            _difficultyName.text = shownName;
            ClassicalBookUITheme.ApplyScriptFont(_difficultyName);
            PaintGilt(_difficultyName, plated, ink);
        }
        if (_difficultyLevel != null)
        {
            _difficultyLevel.text = shownLevel;
            PaintGilt(_difficultyLevel, plated, ink);
        }
        if (_difficultyNameShade != null)
        {
            _difficultyNameShade.text = shownName;
            ClassicalBookUITheme.ApplyScriptFont(_difficultyNameShade);
            _difficultyNameShade.enableVertexGradient = false;
            _difficultyNameShade.color = GiltShade;
            _difficultyNameShade.gameObject.SetActive(plated);
        }
        if (_difficultyLevelShade != null)
        {
            _difficultyLevelShade.text = shownLevel;
            _difficultyLevelShade.enableVertexGradient = false;
            _difficultyLevelShade.color = GiltShade;
            _difficultyLevelShade.gameObject.SetActive(plated);
        }
        PackDifficultyLine();

        // 沒有難度可寫的時候（還沒選、或剖不出來）整塊收掉。一塊空的銅牌比
        // 沒有牌更奇怪，而且它會擋住曲繪左邊那一條。
        bool anything = !string.IsNullOrEmpty(shownName) || !string.IsNullOrEmpty(shownLevel);
        if (_difficultyPlate != null) _difficultyPlate.gameObject.SetActive(anything);
        if (_difficultyCloth != null) _difficultyCloth.gameObject.SetActive(anything);

        if (_difficultyFrame != null)
        {
            // Level 決定外框的裝飾階數（愈難愈華麗），顏色則由 OverrideInk
            // 帶進去，兩者刻意分開。
            _difficultyFrame.Level = _difficultyThemeLevel;
            _difficultyFrame.OverrideInk = theme;
        }
    }

    /// <summary>
    /// 把名字推到左界、等級推到右界。
    /// </summary>
    /// <remarks>
    /// **對齊的是墨跡，不是字框。** 兩段字的框都比字寬（名字 150、等級 60），
    /// 而且框內的墨跡不是從 0 開始：書寫體最後一筆的出鋒會伸到框外面（Playball
    /// 最多 0.29 em 的 f），碑刻體的數字左邊有一截左側邊距。照框的邊界擺，兩邊
    /// 都會被看不見的空白推歪 —— 等級看起來離右緣還有一段，名字卻快要碰到左邊
    /// 那道凹緣。所以兩段各自量墨跡的左右緣，再把墨跡本身對到
    /// 牌子兩端留出 <see cref="DifficultyTextMargin"/> 之後的那兩道邊。
    ///
    /// **兩端對齊，不是置中。** 綢標是一塊有邊界的面，字貼著它自己的兩道邊才像
    /// 嵌在裡面；置中會讓短的難度名（Hard）在中間縮成一小團，左右各留一大片空綢。
    ///
    /// 名字長到和數字要撞上的時候（<see cref="DifficultyLineGap"/> 是最小的縫），
    /// 數字讓開往右移，寧可破右界也不要疊在名字上。
    ///
    /// <c>ForceMeshUpdate</c> 在物件沒啟用的時候**不做事**，量出來會是 0；那時候
    /// 退回前進寬度（書寫體再加上最壞情況的出鋒），等卡真的顯示出來再量一次。
    /// </remarks>
    private void PackDifficultyLine()
    {
        if (_difficultyName == null || _difficultyLevel == null) return;

        bool hasName = MeasureInk(_difficultyName,
            _difficultyName.fontSize * 0.30f, out float nameL, out float nameR);
        bool hasLevel = MeasureInk(_difficultyLevel, 0f, out float levelL, out float levelR);

        float nameWidth = hasName ? nameR - nameL : 0f;
        float levelWidth = hasLevel ? levelR - levelL : 0f;
        float gap = hasName && hasLevel ? DifficultyLineGap : 0f;

        // 想留的邊距先給滿；這一行真的塞不下才讓步，讓到地板為止。
        float margin = DifficultyTextMargin;
        float widest = (PlateWidth - (nameWidth + gap + levelWidth)) * 0.5f;
        if (widest < margin) margin = Mathf.Max(widest, DifficultyTextMarginFloor);

        // 墨跡左緣減掉框內的墨跡起點，才是框該放的位置。
        PlaceDifficultyLabel(_difficultyName, _difficultyNameShade, margin - nameL);

        // 等級：墨跡**右**緣貼右界。只有等級沒有名字的時候一樣成立。
        float levelX = PlateWidth - margin - (hasLevel ? levelR : 0f);
        if (hasName && hasLevel)
        {
            float earliest = margin + nameWidth + gap - levelL;
            if (levelX < earliest) levelX = earliest;
        }
        PlaceDifficultyLabel(_difficultyLevel, _difficultyLevelShade, levelX);
    }

    /// <summary>量一段字的墨跡左右緣（框內座標）。</summary>
    /// <remarks>
    /// 沒啟用的時候 <c>ForceMeshUpdate</c> 不做事，所有頂點都是 0；那時候退回
    /// 前進寬度，左緣當 0，右緣再加 <paramref name="overshoot"/>（書寫體的出鋒）。
    /// </remarks>
    private static bool MeasureInk(TextMeshProUGUI label, float overshoot,
        out float left, out float right)
    {
        left = 0f;
        right = 0f;
        if (label == null || string.IsNullOrEmpty(label.text)) return false;

        if (label.isActiveAndEnabled)
        {
            label.ForceMeshUpdate();
            var info = label.textInfo;
            float lo = float.MaxValue;
            float hi = float.MinValue;
            for (int i = 0; i < info.characterCount; i++)
            {
                if (!info.characterInfo[i].isVisible) continue;
                lo = Mathf.Min(lo, info.characterInfo[i].vertex_BL.position.x);
                hi = Mathf.Max(hi, info.characterInfo[i].vertex_BR.position.x);
            }
            if (hi > lo)
            {
                left = lo;
                right = hi;
                return true;
            }
        }

        right = label.preferredWidth + overshoot;
        return right > 0.01f;
    }

    /// <summary>把一段字和它的影子搬到組內的 x（影子差一個 <see cref="GiltShadow"/>）。</summary>
    private static void PlaceDifficultyLabel(TextMeshProUGUI label, TextMeshProUGUI shade, float x)
    {
        if (label != null)
        {
            Vector2 at = label.rectTransform.anchoredPosition;
            label.rectTransform.anchoredPosition = new Vector2(x, at.y);
        }
        if (shade != null)
        {
            Vector2 at = shade.rectTransform.anchoredPosition;
            shade.rectTransform.anchoredPosition = new Vector2(x + GiltShadow.x, at.y);
        }
    }

    /// <summary>
    /// 把一段字塗成燙金，或在沒有護片的時候退回紙上的墨色。
    /// </summary>
    /// <remarks>
    /// 金色只能走**頂點漸層**，不能動 fontMaterial。這裡的字型是動態圖集，
    /// 一碰材質就會把 _MainTex 釘在第 0 張圖集上，溢到第二張的字會畫成別的字。
    /// 一個字元只有四個頂點，所以漸層畫得出來的只有直線 —— 剛好燙金要的就是
    /// 上亮下暗一條直線。
    /// </remarks>
    private static void PaintGilt(TextMeshProUGUI label, bool gilt, Color ink)
    {
        if (label == null) return;
        label.enableVertexGradient = gilt;
        if (gilt)
        {
            label.color = Color.white;
            label.colorGradient = new VertexGradient(GiltTop, GiltTop, GiltBottom, GiltBottom);
        }
        else
        {
            label.color = ink;
        }
    }

    /// <summary>
    /// 名字和等級之間**最小**的縫。書寫體的出鋒已經扣掉了，這是純粹的字距。
    /// 兩端對齊的時候實際的縫通常比這個大；只有名字長到快撞上數字才會用到它。
    /// </summary>
    private const float DifficultyLineGap = 8f;

    /// <summary>
    /// 難度那兩段字的框頂在組內的 y。基線＝框頂 − 框高/2（BaselineLeft 把基線放在
    /// 框的垂直中線），所以 8 − 26 = −18，在卡片上是 −42；牌子上緣 −9、凹場上緣
    /// −15.6，34pt 的大寫高 24.0 往上到 −18，下伸 10.2 往下到 −52.2，凹場下緣 −54.4。
    /// 上下各剩 2.3。**這個值不能照框的中線猜**：舊的 −4 會把基線放到 −54，比兩顆
    /// 鍵的中線低 7，牌子一蓋上去字就壓在下面那道凹緣上。
    /// </summary>
    private const float DifficultyLineTop = 8f;

    /// <summary>
    /// 難度那一行離牌子兩端留的邊（組內 x）：名字的墨跡左緣在 <c>margin</c>、
    /// 等級的墨跡右緣在 <c>PlateWidth − margin</c>，左右對稱。
    ///
    /// 凹場左右各內縮 11（兩端要留出放鉚釘的耳），斜邊在中線又收掉 4.25，所以綢面是
    /// 15.25..174.75。28 的時候字離綢邊 12.75；第一版是 20，只剩 4.75，貼得太緊。
    ///
    /// **這是「想留」的邊，不是硬界。** 28 剩下 134 的淨寬，Normal（墨跡 102＋
    /// 兩位數 21＋縫 8 ＝ 131）和 Master（131.3）剛好塞得下，但名字再長就不行了。
    /// 塞不下的時候 <see cref="PackDifficultyLine"/> 會把邊距讓到這一行塞得下為止，
    /// 下限是 <see cref="DifficultyTextMarginFloor"/>。
    /// </summary>
    private const float DifficultyTextMargin = 28f;

    /// <summary>
    /// 邊距讓步的地板。**不可以是 0**：0 是牌子的最左緣，字會直接壓在黃銅框上；
    /// 20 剛好在綢面 15.25 裡面還留 4.75。讓到地板還是塞不下（例如 Beginner 17，
    /// 淨寬要 149.4），就換等級往右讓，寧可破邊也不要疊在名字上。
    /// </summary>
    private const float DifficultyTextMarginFloor = 20f;

    /// <summary>首字大寫、其餘小寫。非拉丁的難度名原樣送回去。</summary>
    private static string TitleCase(string value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        string trimmed = value.Trim();
        if (trimmed.Length == 0) return string.Empty;
        return char.ToUpperInvariant(trimmed[0]) + trimmed.Substring(1).ToLowerInvariant();
    }

    /// <summary>
    /// 從「Expert Lv. 14」這種標題裡取出難度名（"Lv." 之前那一段）。
    /// 只有等級、沒有名字（"Lv. 16~8"）時回空字串。
    /// </summary>
    private static string ParseDifficultyName(string caption)
    {
        if (string.IsNullOrWhiteSpace(caption)) return string.Empty;
        int marker = caption.IndexOf("Lv.", System.StringComparison.OrdinalIgnoreCase);
        string name = marker > 0 ? caption.Substring(0, marker) : caption;
        return name.Trim();
    }

    /// <summary>
    /// Pulls the level out of captions like "Master Lv. 10" or "Lv. 16~13".
    /// </summary>
    /// <remarks>
    /// A range shows the highest first, and the highest is the one that should
    /// decide the colour, so the first run of digits is the right one to take.
    /// </remarks>
    private static int ParseDifficultyLevel(string caption)
    {
        if (string.IsNullOrEmpty(caption)) return 0;

        int marker = caption.IndexOf("Lv.", System.StringComparison.OrdinalIgnoreCase);
        int cursor = marker >= 0 ? marker + 3 : 0;
        int value = 0;
        bool found = false;
        for (; cursor < caption.Length; cursor++)
        {
            char c = caption[cursor];
            if (c >= '0' && c <= '9')
            {
                value = value * 10 + (c - '0');
                found = true;
            }
            else if (found)
            {
                break;
            }
        }

        return found ? value : 0;
    }

    /// <summary>Fallback for captions that carry a name but no number.</summary>
    private static int LevelFromDifficultyName(string caption)
    {
        if (string.IsNullOrEmpty(caption)) return 0;
        string name = caption.ToLowerInvariant();
        if (name.Contains("real")) return 13;
        if (name.Contains("master") || name.Contains("extreme")) return 11;
        if (name.Contains("hard")) return 8;
        if (name.Contains("normal") || name.Contains("easy")) return 4;
        return 0;
    }

    // Public helper: derive difficulty display from a SongSelectionManager.SongOption
    /// <summary>
    /// 正在遊玩的那一個難度，靠譜面檔名比對出來；沒在遊玩就回 null。
    /// </summary>
    private static SongSelectionManager.SongOption ResolvePlayingVariant(
        SongSelectionManager.SongOption option)
    {
        if (option == null) return null;
        string playing = null;
        try
        {
            playing = GameManager.Instance != null ? GameManager.Instance.chartFileName : null;
        }
        catch { }
        if (string.IsNullOrWhiteSpace(playing)) return null;

        if (string.Equals(option.chartFileName, playing, System.StringComparison.OrdinalIgnoreCase)
            && option.difficultyLevel > 0
            && (option.difficultyVariants == null || option.difficultyVariants.Count <= 1))
        {
            return option;
        }
        if (option.difficultyVariants == null) return null;
        foreach (var variant in option.difficultyVariants)
        {
            if (variant == null) continue;
            if (string.Equals(variant.chartFileName, playing,
                    System.StringComparison.OrdinalIgnoreCase))
                return variant;
        }
        return null;
    }

    public void SetSongDifficultyFromOption(SongSelectionManager.SongOption option)
    {
        if (option == null)
        {
            SetSongDifficulty(string.Empty);
            return;
        }

        // If the selection manager stored a player-chosen concrete variant on the group,
        // prefer that variant to avoid showing the aggregated range.
        bool forceUseVariant = false;
        try
        {
            if (option.selectedVariant != null)
            {
                // If selectedVariant points to a different object, switch to it.
                if (!object.ReferenceEquals(option, option.selectedVariant))
                {
                    option = option.selectedVariant;
                }
                else
                {
                    // selectedVariant references the same instance (primary selected).
                    // In that case we still want to treat the primary as a concrete
                    // variant (not show the aggregated range), so set a flag.
                    forceUseVariant = true;
                }
            }
        }
        catch { }

        try
        {
            BuildLogger.Log($"GameBackgroundManager: SetSongDifficultyFromOption called -> displayName='{option.displayName}' difficulty='{option.difficultyName}' level={option.difficultyLevel} variants={(option.difficultyVariants!=null?option.difficultyVariants.Count:0)} selectedVariant={(option.selectedVariant!=null?option.selectedVariant.displayName:"null")} forceUseVariant={forceUseVariant}");
        }
        catch { }

        // 已經定下來是哪一個難度時，就顯示那一個——玩家要看的是「我現在打的是
        // 哪個難度、幾級」，不是這首歌涵蓋的級數範圍。「Lv. 16~8」只在還沒選、
        // 游標停在歌曲群組上時才有意義。
        //
        // 判斷順序：正在遊玩的譜面檔 > 選單記下的 selectedVariant。前者最可靠
        // ——遊玩中一定只有一份譜在跑，而 selectedVariant 會被
        // SongSelectionManager 幾處清成 null，清掉之後標籤就退回區間了。
        SongSelectionManager.SongOption picked =
            ResolvePlayingVariant(option) ?? option.selectedVariant;
        if (picked != null && picked.difficultyLevel > 0)
        {
            SetSongDifficulty(string.IsNullOrWhiteSpace(picked.difficultyName)
                ? $"Lv. {picked.difficultyLevel}"
                : $"{picked.difficultyName} Lv. {picked.difficultyLevel}");
            _playerSetDifficulty = true;
            return;
        }

        // If grouped variants exist, show range "Lv.max~min" (unless we're forcing use of a concrete variant)
        if (option.difficultyVariants != null && option.difficultyVariants.Count > 1 && !forceUseVariant)
        {
            int min = int.MaxValue;
            int max = int.MinValue;
            bool hasLevel = false;
            var names = new HashSet<string>();
            foreach (var v in option.difficultyVariants)
            {
                if (v == null) continue;
                if (!string.IsNullOrWhiteSpace(v.difficultyName)) names.Add(v.difficultyName);
                if (v.difficultyLevel > 0)
                {
                    hasLevel = true;
                    if (v.difficultyLevel < min) min = v.difficultyLevel;
                    if (v.difficultyLevel > max) max = v.difficultyLevel;
                }
            }

            if (hasLevel && min <= max)
            {
                if (min == max) { SetSongDifficulty($"Lv. {max}"); _playerSetDifficulty = true; return; }
                SetSongDifficulty($"Lv. {max}~{min}"); _playerSetDifficulty = true; return;
            }

            if (names.Count > 1) { SetSongDifficulty(string.Join("/", names)); _playerSetDifficulty = true; return; }
            if (names.Count == 1) { foreach (var n in names) { SetSongDifficulty(n); _playerSetDifficulty = true; return; } }
        }

        // Fallback to single option display
        if (string.IsNullOrWhiteSpace(option.difficultyName))
        {
            SetSongDifficulty(option.difficultyLevel > 0 ? $"Lv. {option.difficultyLevel}" : string.Empty);
            _playerSetDifficulty = true;
            return;
        }

        SetSongDifficulty(option.difficultyLevel > 0 ? $"{option.difficultyName} Lv. {option.difficultyLevel}" : option.difficultyName);
        _playerSetDifficulty = true;
    }

    private void LoadBackgroundImage(string resourcePath, bool skipVideoStateChanges = false)
    {
        BuildLogger.Log($"GameBackgroundManager: Attempting to load background resource '{resourcePath}'");
        BuildLogger.Log($"GameBackgroundManager: UI refs -> backgroundImage assigned={(backgroundImage!=null)} songImage assigned={(songImage!=null)} backgroundActive={(backgroundImage!=null?backgroundImage.gameObject.activeInHierarchy:false)}");
        Texture2D texture = null;
        Sprite sprite = null;
        try
        {
            // Prefer using SongSelectionManager's loading logic if available (keeps behavior consistent)
            var selector = SongSelectionManager.Instance ?? FindAnyObjectByType<SongSelectionManager>();
            if (selector != null)
            {
                var selOption = selector.GetSelectedSong();
                if (selOption != null)
                {
                    BuildLogger.Log($"GameBackgroundManager: SongSelectionManager selected -> displayName='{selOption.displayName}' coverResourcePath='{selOption.coverResourcePath}' coverSpriteSet={(selOption.coverSprite!=null)}");
                }

                try
                {
                    sprite = selector.LoadCoverSprite(resourcePath, resourcePath);
                    if (sprite != null)
                    {
                        texture = sprite.texture;
                        BuildLogger.Log($"GameBackgroundManager: Loaded Sprite via SongSelectionManager '{resourcePath}' name='{sprite.name}' size={texture.width}x{texture.height}");
                    }
                    else
                    {
                        BuildLogger.Log($"GameBackgroundManager: SongSelectionManager.LoadCoverSprite returned null for '{resourcePath}'");
                    }
                }
                    catch (System.Exception ex)
                    {
                        BuildLogger.LogWarning($"GameBackgroundManager: SongSelectionManager.LoadCoverSprite threw: {ex.Message}");
                    }
            }

            // Fallback to direct Resources.Load if selector didn't provide a sprite
            if (texture == null)
            {
                // Try Sprite first (assets imported as Sprite)
                sprite = Resources.Load<Sprite>(resourcePath);
                if (sprite != null)
                {
                    texture = sprite.texture;
                    BuildLogger.Log($"GameBackgroundManager: Loaded Sprite resource '{resourcePath}' name='{sprite.name}' size={texture.width}x{texture.height}");
                }
                else
                {
                    texture = Resources.Load<Texture2D>(resourcePath);
                    if (texture != null)
                    {
                        BuildLogger.Log($"GameBackgroundManager: Loaded Texture2D resource '{resourcePath}' size={texture.width}x{texture.height}");
                    }
                }
            }
        }
            catch (System.Exception ex)
            {
                BuildLogger.LogWarning($"GameBackgroundManager: Resources.Load threw: {ex.Message}");
            }

        // Fallback: try to locate by filename in all Resources (expensive but useful for troubleshooting)
        if (texture == null)
        {
            try
            {
                string fileName = System.IO.Path.GetFileName(resourcePath);
                if (!string.IsNullOrEmpty(fileName))
                {
                    var allSprites = Resources.LoadAll<Sprite>("");
                    foreach (var s in allSprites)
                    {
                        if (s == null) continue;
                        if (string.Equals(s.name, fileName, System.StringComparison.OrdinalIgnoreCase))
                        {
                            sprite = s;
                            texture = s.texture;
                            BuildLogger.Log($"GameBackgroundManager: Fallback found Sprite by name '{s.name}' size={texture.width}x{texture.height}");
                            break;
                        }
                    }

                    if (texture == null)
                    {
                        var allTex = Resources.LoadAll<Texture2D>("");
                        foreach (var t in allTex)
                        {
                            if (t == null) continue;
                            if (string.Equals(t.name, fileName, System.StringComparison.OrdinalIgnoreCase))
                            {
                                texture = t;
                                BuildLogger.Log($"GameBackgroundManager: Fallback found Texture2D by name '{t.name}' size={texture.width}x{texture.height}");
                                break;
                            }
                        }
                    }
                }
                }
                catch (System.Exception ex)
                {
                    BuildLogger.LogWarning($"GameBackgroundManager: Fallback search exception: {ex.Message}");
                }
        }

        if (texture == null)
        {
            BuildLogger.LogError($"GameBackgroundManager: 無法載入背景圖片: {resourcePath} (tried SongSelectionManager/Resources and fallback search)");
            return;
        }

        if (!skipVideoStateChanges)
        {
            videoPlayer?.gameObject.SetActive(false);
        }

        // Prefer displaying the artwork in `songImage` (used for chart drawing) when available.
        if (songImage != null)
        {
            BuildLogger.Log($"GameBackgroundManager: Assigning loaded texture to songImage (preferred)");
            // Avoid redundant assigns for same resource/texture
            if (string.Equals(_lastAssignedResourcePath, resourcePath, StringComparison.OrdinalIgnoreCase) && _lastAssignedTexture == texture)
            {
                BuildLogger.Log("GameBackgroundManager: Skipping assign — same resource already set on songImage.");
            }
            else
            {
                // clear background so it doesn't occlude the songImage
                try
                {
                    if (backgroundImage != null)
                    {
                        // Clear texture so it doesn't accidentally show the previous image,
                        // but do not deactivate the GameObject here — leave activation
                        // control to the fallback logic or video player.
                        backgroundImage.texture = sBlackTexture;
                        // Keep a neutral black fill so the pre-roll phase stays clean instead of flashing white
                        backgroundImage.color = Color.black;
                        backgroundImage.gameObject.SetActive(true);
                    }
                }
                catch { }

                ShowImageOnRawImage(songImage, texture);
                _lastAssignedResourcePath = resourcePath;
                _lastAssignedTexture = texture;
                // re-run layout adjustment next frame to capture correct rect sizes
                if (isActiveAndEnabled)
                {
                    StartCoroutine(RefreshImageLayoutNextFrame(songImage));
                }
                else
                {
                    // If the manager is not active, do a best-effort immediate adjust
                    try { AdjustImageSize(songImage); } catch { }
                }
            }
        }
        else if (backgroundImage != null)
        {
            BuildLogger.Log($"GameBackgroundManager: Assigning loaded texture to backgroundImage (fallback)");
            if (!(string.Equals(_lastAssignedResourcePath, resourcePath, StringComparison.OrdinalIgnoreCase) && _lastAssignedTexture == texture))
            {
                ShowImageOnRawImage(backgroundImage, texture);
                _lastAssignedResourcePath = resourcePath;
                _lastAssignedTexture = texture;
                if (isActiveAndEnabled)
                {
                    StartCoroutine(RefreshImageLayoutNextFrame(backgroundImage));
                }
                else
                {
                    try { AdjustImageSize(backgroundImage); } catch { }
                }
            }
            else
            {
                BuildLogger.Log("GameBackgroundManager: Skipping assign — same resource already set on backgroundImage.");
            }
        }
        else
        {
            BuildLogger.LogWarning("GameBackgroundManager: 未設定可用的 RawImage 以顯示背景或曲譜封面。");
        }
    }

    private void PlayBackgroundVideo(string videoPath)
    {
        if (videoPlayer == null)
        {
            // Silent until now: every other report on this path is a stripped
            // BuildLogger.Log, so a missing player looked exactly like a missing
            // video file.
            Debug.LogWarning($"[Background] No VideoPlayer assigned; '{videoPath}' cannot play.");
            return;
        }
        // Normalize path separators
        string normalizedPath = videoPath.Replace("\\", "/");
            if (videoBackdrop != null)
            {
                // Keep backdrop as last loaded cover or black; if not set, ensure black
                if (videoBackdrop.texture == null)
                {
                    videoBackdrop.texture = sBlackTexture;
                    videoBackdrop.color = Color.black;
                }
                videoBackdrop.gameObject.SetActive(true);
            }
        // Imported songs live under UserSongs, not StreamingAssets: their register
        // paths come back from ExternalSongLibrary carrying the "external://"
        // prefix and an absolute path.  Joining that onto streamingAssetsPath
        // produced a path that never exists, so every imported song's video was
        // silently skipped with only a stripped BuildLogger line to show for it.
        string externalPath = ExternalSongLibrary.ToLocalPath(videoPath);
        bool isExternal = !string.IsNullOrEmpty(externalPath);
        string candidate = isExternal
            ? externalPath.Replace("\\", "/")
            : System.IO.Path.Combine(Application.streamingAssetsPath, normalizedPath).Replace("\\", "/");

        // Prefer explicit file:// URL on Windows for the VideoPlayer.  Imported
        // songs are handed the bare path instead: their folders are named by the
        // player and routinely hold non-ASCII characters and '+', which a
        // hand-built file:/// URL does not escape and the player then mis-reads.
        string fullUrl = candidate;
        if (!isExternal && System.IO.Path.IsPathRooted(candidate) && !candidate.StartsWith("file://"))
        {
            fullUrl = "file:///" + candidate;
        }

        // Defensive: check file existence and try common extensions if missing
        string filesystemPath = candidate;
        bool exists = false;
        try { exists = System.IO.File.Exists(filesystemPath); } catch { exists = false; }
        if (!exists)
        {
            // Try with .mp4 extension
            try
            {
                if (!filesystemPath.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
                {
                    var tryMp4 = filesystemPath + ".mp4";
                    if (System.IO.File.Exists(tryMp4))
                    {
                        filesystemPath = tryMp4;
                        fullUrl = isExternal
                            ? tryMp4.Replace("\\", "/")
                            : "file:///" + tryMp4.Replace("\\", "/");
                        exists = true;
                    }
                }
            }
            catch { }
        }

        if (!exists)
        {
            BuildLogger.LogWarning($"GameBackgroundManager: Video file not found at '{filesystemPath}'. URL used='{fullUrl}'");
            return;
        }

        // Configure VideoPlayer for API usage and wire up events so we can assign its texture to UI
        try
        {
            videoPlayer.errorReceived -= OnVideoErrorReceived;
            videoPlayer.prepareCompleted -= OnVideoPrepared;
                videoPlayer.started -= OnVideoStarted;
        }
        catch { }
        videoPlayer.errorReceived += OnVideoErrorReceived;
        videoPlayer.prepareCompleted += OnVideoPrepared;
            videoPlayer.started += OnVideoStarted;
        try
        {
            if (videoPlayer.audioOutputMode != VideoAudioOutputMode.None)
            {
                videoPlayer.audioOutputMode = VideoAudioOutputMode.None;
                BuildLogger.Log("GameBackgroundManager: Disabled VideoPlayer audio output (mute).");
            }
        }
        catch (Exception ex)
        {
            BuildLogger.LogWarning($"GameBackgroundManager: Failed to disable VideoPlayer audio output: {ex.Message}");
        }

        // Pre-fill background with black so the pre-roll phase never shows a white RawImage while the video prepares
        try
        {
            if (backgroundImage != null)
            {
                backgroundImage.texture = sBlackTexture;
                backgroundImage.color = Color.black;
                backgroundImage.gameObject.SetActive(true);
            }
        }
        catch { }

        // assign url and prepare; actual Play() will be triggered in prepare callback
        _prepareStartedRealtime = Time.realtimeSinceStartup;
        _prepareReported = false;
        videoPlayer.url = fullUrl;
        videoPlayer.gameObject.SetActive(true);
        if (backgroundImage != null)
        {
            // keep backgroundImage active so we can assign texture when ready
            backgroundImage.gameObject.SetActive(true);
        }
        // If we previously assigned artwork to songImage, keep it visible while video prepares
        try
        {
            if (songImage != null && songImage.texture != null)
            {
                songImage.gameObject.SetActive(true);
            }
        }
        catch { }
        // Use Prepare to ensure texture is available before attempting to read videoPlayer.texture
        try { videoPlayer.Prepare(); } catch (Exception ex) { BuildLogger.LogWarning($"GameBackgroundManager: VideoPlayer.Prepare() threw: {ex}"); }
    }

    private void OnVideoErrorReceived(VideoPlayer source, string message)
    {
        Debug.LogWarning($"[Background] VideoPlayer error: {message} url={source.url}");
        // On error, hide overlay and ensure player is stopped
        try
        {
            SetVideoOverlay(false);
            if (source.isPlaying) source.Stop();
            source.errorReceived -= OnVideoErrorReceived;
            source.prepareCompleted -= OnVideoPrepared;
            videoPlayer.gameObject.SetActive(false);
        }
        catch { }
    }

    private void OnVideoPrepared(VideoPlayer source)
    {
        // Always on. Everything else on this path logs through BuildLogger.Log,
        // which is stripped unless NOSTALGIA_VERBOSE_LOGGING is defined — in the
        // editor too — so how long preparation took was invisible even while
        // watching the console.
        float prepareSeconds = _prepareStartedRealtime >= 0f
            ? Time.realtimeSinceStartup - _prepareStartedRealtime
            : -1f;
        _prepareReported = true;
        Debug.Log($"[Background] Video prepared in {prepareSeconds:F2}s " +
            $"({source.width}x{source.height}, {source.length:F1}s, {source.frameRate:F1}fps)");
        try
        {
            // Assign the video texture to the background RawImage so the UI shows the video.
            // Keep it black until the actual playback start event fires.
            if (backgroundImage != null && source.texture != null)
            {
                backgroundImage.texture = source.texture;
                backgroundImage.color = Color.black;
                backgroundImage.raycastTarget = false;
                // LoadBackground calls AdjustVideoPlayerSize() straight after
                // PlayBackgroundVideo(), but that is only a Prepare() — the texture
                // does not exist yet, so the sizing returned immediately and the
                // RawImage kept the AspectRatioFitter the *cover* left behind.
                // A square 500x500 cover therefore squeezed a 16:9 video into a
                // square envelope.  Now that the texture is real, size it for the
                // video.
                AdjustVideoPlayerSize();
            }

            // Apply visual pre-roll offset from Conductor/Settings so video aligns with pre-rolled notes
            float preRollSec = 0f;
            var gm = GameManager.Instance;
            Conductor c = null;
            try { c = gm != null ? gm.Conductor : FindAnyObjectByType<Conductor>(); } catch { c = null; }
            if (c != null)
            {
                float preRollMs = c.isVisualPlaying ? Mathf.Max(0f, -c.visualSongPosition) : c.RemainingPreRollMs;
                preRollSec = preRollMs / 1000f;
            }

            // If a per-song video offset was provided via SchedulePlaybackAtDsp:
            // - If scheduledVideoStartOffsetSec > 0: interpret it as "start the video at this time offset when dspStart occurs"
            //   (i.e. do NOT play early to show pre-roll frames). This is the strict offset mode requested by user.
            // - Otherwise, fallback to using conductor pre-roll behavior (play earlier so pre-roll frames are visible).
            if (scheduledVideoStartOffsetSec <= 0.0)
            {
                try
                {
                    var selectedSong = SongSelectionManager.Instance != null ? SongSelectionManager.Instance.GetSelectedSong() : null;
                    if (selectedSong != null && selectedSong.videoStartTimeSec > 0f)
                    {
                        scheduledVideoStartOffsetSec = selectedSong.videoStartTimeSec;
                    }
                }
                catch { }
            }
            double effectivePreRoll = preRollSec;
            bool strictDelayMode = scheduledVideoStartOffsetSec > 0.0;
            BuildLogger.Log($"GameBackgroundManager: OnVideoPrepared preRollSec={preRollSec:F3} strictDelayMode={strictDelayMode} delaySec={scheduledVideoStartOffsetSec:F3} canSetTime={source.canSetTime}, url={source.url}, length={source.length:F3}, frameRate={source.frameRate}");

            // ensure playOnAwake is false so we control when playback starts
            try { source.playOnAwake = false; } catch { }

            bool seeked = false;
            bool skipPlaybackScheduling = false;

            if (strictDelayMode && scheduledDspStart <= 0.0)
            {
                skipPlaybackScheduling = true;
                try
                {
                    if (source.isPlaying) source.Pause();
                }
                catch { }
                try
                {
                    if (source.canSetTime)
                    {
                        source.time = 0.0;
                    }
                }
                catch { }
                if (videoPlaybackRoutine != null)
                {
                    try { StopCoroutine(videoPlaybackRoutine); }
                    catch { }
                    videoPlaybackRoutine = null;
                }
                BuildLogger.Log("GameBackgroundManager: StrictDelayMode pending dsp schedule; awaiting SchedulePlaybackAtDsp before starting video.");
            }

            // Decide how to apply pre-roll: prefer starting the video earlier so it can show pre-roll frames
            // i.e. play the video at (dspStart - preRollSec) from time 0 so at dspStart the video reached preRollSec.
            // If we cannot start earlier (too close to now), fallback to seeking to preRollSec and playing at dspStart.
            if (!skipPlaybackScheduling)
            {
                try
                {
                    if (scheduledDspStart > 0)
                    {
                        double nowDsp = AudioSettings.dspTime;
                        if (strictDelayMode)
                        {
                            // STRICT DELAY MODE: wait for (dspStart + delay) before starting playback, beginning at t=0.
                            double playbackDsp = scheduledDspStart + scheduledVideoStartOffsetSec;
                            if (source.canSetTime)
                            {
                                try
                                {
                                    source.time = 0.0;
                                    seeked = true;
                                    BuildLogger.Log($"GameBackgroundManager: StrictDelayMode: reset VideoPlayer.time to 0.000s (will Play at dsp={playbackDsp:F3})");
                                }
                                catch (Exception ex)
                                {
                                    BuildLogger.LogWarning($"GameBackgroundManager: StrictDelayMode failed to reset time pre-start: {ex}");
                                }
                            }
                            else
                            {
                                // If we cannot set time now, we'll still wait and Play at the delayed dsp start; it's best-effort.
                                BuildLogger.LogWarning($"GameBackgroundManager: StrictDelayMode but VideoPlayer cannot set time before play; will attempt to Play at dsp-delay and hope default position is 0.");
                            }

                            try
                            {
                                if (source.isPlaying) source.Pause();
                            }
                            catch { }
                            BeginWaitForDsp(source, playbackDsp, seeked, /*strictDelayMode*/ true);
                        }
                        else
                        {
                            double desiredVideoStartDsp = scheduledDspStart - (double)effectivePreRoll;
                            // small safety buffer to avoid scheduling in the past
                            double minStart = nowDsp + 0.02;
                            if (desiredVideoStartDsp <= minStart)
                            {
                                // Preparation finished after the moment the video
                                // was supposed to begin — a big file, a cold disk,
                                // a slow decoder. Playing from zero now would put
                                // the picture exactly that far behind the music and
                                // keep it there for the whole song, which is the
                                // "it starts eventually but the timing is wrong"
                                // case. Start from where the song already is.
                                double lateBy = nowDsp - desiredVideoStartDsp;
                                if (lateBy > 0.05 && source.canSetTime)
                                {
                                    try
                                    {
                                        double target = Math.Max(0.0, lateBy);
                                        if (source.length > 0.0 && target < source.length)
                                        {
                                            source.time = target;
                                            seeked = true;
                                            Debug.Log($"[Background] Video prepared {lateBy:F2}s late; " +
                                                $"seeking to {target:F2}s instead of starting from zero.");
                                        }
                                    }
                                    catch (Exception ex)
                                    {
                                        BuildLogger.LogWarning($"GameBackgroundManager: late-prepare seek failed: {ex}");
                                    }
                                }
                                try { BeginWaitForDsp(source, desiredVideoStartDsp, seeked, /*strictDelayMode*/ false); }
                                catch (Exception ex) { BuildLogger.LogWarning($"GameBackgroundManager: Failed to start WaitForDspThenPlay coroutine (late pre-roll): {ex}"); }
                            }
                            else
                            {
                                // Start the video earlier so pre-roll frames play naturally. Do not seek; play from 0 at desiredVideoStartDsp.
                                try { BeginWaitForDsp(source, desiredVideoStartDsp, /*seeked*/ false, /*strictDelayMode*/ false); }
                                catch (Exception ex) { BuildLogger.LogWarning($"GameBackgroundManager: Failed to start WaitForDspThenPlay coroutine (early start): {ex}"); }
                            }
                        }
                    }
                    else if (c != null && !c.isVisualPlaying)
                    {
                        // Start a coroutine that polls conductor state and starts playback when visual pre-roll begins
                        try { StartCoroutine(WaitForConductorThenPlay(source, c, seeked)); }
                        catch (Exception ex) { BuildLogger.LogWarning($"GameBackgroundManager: Failed to start WaitForConductorThenPlay coroutine: {ex}"); }
                    }
                    else
                    {
                        try
                        {
                            source.Play();
                            BuildLogger.Log($"GameBackgroundManager: VideoPlayer.Play() called; seeked={seeked}");
                        }
                        catch (Exception ex)
                        {
                            BuildLogger.LogWarning($"GameBackgroundManager: VideoPlayer.Play() after prepare threw: {ex}");
                        }
                    }
                }
                catch (Exception ex)
                {
                    BuildLogger.LogWarning($"GameBackgroundManager: OnVideoPrepared pre-roll scheduling error: {ex}");
                }
            }

            // Adjust sizing after a frame so texture dimensions are available
            StartCoroutine(DelayedAdjustVideoSize());
        }
        catch (Exception ex)
        {
            BuildLogger.LogWarning($"GameBackgroundManager: OnVideoPrepared exception: {ex}");
        }
    }

    private IEnumerator DelayedAdjustVideoSize()
    {
        // wait one frame for texture to be fully available
        yield return null;
        AdjustVideoPlayerSize();
    }

    private IEnumerator WaitForConductorThenPlay(VideoPlayer source, Conductor conductor, bool seeked)
    {
        float timeout = 10f; // seconds
        float waited = 0f;
        float pollInterval = 0.05f;
        while (waited < timeout)
        {
            try
            {
                if (conductor != null && conductor.isVisualPlaying)
                {
                    try { source.Play(); BuildLogger.Log($"GameBackgroundManager: WaitForConductorThenPlay - started playback after conductor visual pre-roll began; seeked={seeked}"); } catch (Exception ex) { BuildLogger.LogWarning($"GameBackgroundManager: Failed to Play after conductor visual start: {ex}"); }
                    yield break;
                }
            }
            catch { }
            yield return new WaitForSecondsRealtime(pollInterval);
            waited += pollInterval;
        }
        // Timeout: fallback to playing anyway
        try { source.Play(); BuildLogger.Log($"GameBackgroundManager: WaitForConductorThenPlay - timeout reached, starting playback; seeked={seeked}"); } catch (Exception ex) { BuildLogger.LogWarning($"GameBackgroundManager: Failed to Play after timeout: {ex}"); }
    }

    private void BeginWaitForDsp(VideoPlayer source, double dspStart, bool seeked, bool strictDelayMode)
    {
        if (source == null) return;
        if (videoPlaybackRoutine != null)
        {
            try { StopCoroutine(videoPlaybackRoutine); }
            catch { }
            videoPlaybackRoutine = null;
        }
        videoPlaybackRoutine = StartCoroutine(WaitForDspThenPlay(source, dspStart, seeked, strictDelayMode));
    }

    private IEnumerator WaitForDspThenPlay(VideoPlayer source, double dspStart, bool seeked, bool strictDelayMode)
    {
        double timeout = dspStart + 10.0; // give 10s grace beyond scheduled time
        try
        {
            BuildLogger.Log($"GameBackgroundManager: WaitForDspThenPlay started -> dspStart={dspStart:F3}, strictDelay={strictDelayMode}, seeked={seeked}");
        }
        catch { }
        float originalSpeed = 1f;
        if (strictDelayMode)
        {
            try
            {
                originalSpeed = source.playbackSpeed;
                source.playbackSpeed = 0f;
                BuildLogger.Log("GameBackgroundManager: WaitForDspThenPlay clamped playbackSpeed to 0 while waiting.");
            }
            catch (Exception ex)
            {
                BuildLogger.LogWarning($"GameBackgroundManager: WaitForDspThenPlay failed to clamp playbackSpeed: {ex.Message}");
            }
        }
            bool initialWait = strictDelayMode;
            double lastLoggedRemaining = double.MaxValue;
            while (AudioSettings.dspTime < dspStart && AudioSettings.dspTime < timeout)
        {
            double remaining = dspStart - AudioSettings.dspTime;
            bool videoPlaying = false;
            try { videoPlaying = source.isPlaying; }
            catch { }
            if (strictDelayMode && initialWait)
            {
                    if (remaining <= 0.5)
                    {
                        BuildLogger.Log($"GameBackgroundManager: WaitForDspThenPlay waiting... remaining={remaining * 1000.0:F1}ms strictDelay={strictDelayMode} videoPlaying={videoPlaying}");
                        if (videoPlaying)
                        {
                            try
                            {
                                BuildLogger.LogWarning("GameBackgroundManager: WaitForDspThenPlay detected playback during wait; issuing Pause().");
                                source.Pause();
                            }
                            catch (Exception ex)
                            {
                                BuildLogger.LogWarning($"GameBackgroundManager: WaitForDspThenPlay failed to Pause during wait: {ex}");
                            }
                        }
                        initialWait = false;
                        lastLoggedRemaining = remaining;
                    }
                    else if (remaining < lastLoggedRemaining - 0.5)
                    {
                        BuildLogger.Log($"GameBackgroundManager: WaitForDspThenPlay waiting... remaining={remaining:F3}s strictDelay={strictDelayMode} videoPlaying={videoPlaying}");
                        if (videoPlaying)
                        {
                            try
                            {
                                BuildLogger.LogWarning("GameBackgroundManager: WaitForDspThenPlay detected playback during wait; issuing Pause().");
                                source.Pause();
                            }
                            catch (Exception ex)
                            {
                                BuildLogger.LogWarning($"GameBackgroundManager: WaitForDspThenPlay failed to Pause during wait: {ex}");
                            }
                        }
                        lastLoggedRemaining = remaining;
                    }
            }
                if (remaining > 0.05)
                {
                    yield return new WaitForSecondsRealtime(0.04f);
                }
                else if (remaining > 0.005)
                {
                    float wait = Mathf.Clamp((float)(remaining - 0.002), 0.001f, 0.02f);
                    yield return new WaitForSecondsRealtime(wait);
                }
                else
                {
                    yield return null; // poll every frame when within 5ms
                }
        }
        try
        {
            if (strictDelayMode && !seeked)
            {
                if (source.canSetTime)
                {
                    try
                    {
                        source.time = 0.0;
                        seeked = true;
                        BuildLogger.Log("GameBackgroundManager: WaitForDspThenPlay - strict delay ensure time reset to 0 before Play.");
                    }
                    catch (Exception ex)
                    {
                        BuildLogger.LogWarning($"GameBackgroundManager: WaitForDspThenPlay failed to reset time pre-play: {ex}");
                    }
                }
            }
            if (strictDelayMode)
            {
                try
                {
                    source.playbackSpeed = originalSpeed <= 0f ? 1f : originalSpeed;
                    BuildLogger.Log($"GameBackgroundManager: WaitForDspThenPlay restored playbackSpeed to {source.playbackSpeed:F2} before Play().");
                }
                catch (Exception ex)
                {
                    BuildLogger.LogWarning($"GameBackgroundManager: WaitForDspThenPlay failed to restore playbackSpeed: {ex.Message}");
                }
            }
            try { BuildLogger.Log($"GameBackgroundManager: WaitForDspThenPlay invoking Play() at dsp={AudioSettings.dspTime:F3}"); }
            catch { }
            source.Play();
            double actualDsp = AudioSettings.dspTime;
            double deltaMs = (actualDsp - dspStart) * 1000.0;
            BuildLogger.Log($"GameBackgroundManager: WaitForDspThenPlay - started playback at dsp={actualDsp:F3}, scheduled={dspStart:F3}, offset={deltaMs:+0.0;-0.0;0.0}ms, seeked={seeked}, strictDelay={strictDelayMode}");
        }
        catch (Exception ex)
        {
            BuildLogger.LogWarning($"GameBackgroundManager: WaitForDspThenPlay failed to Play (strictDelay={strictDelayMode}): {ex}");
        }
        finally
        {
            if (strictDelayMode)
            {
                try
                {
                    source.playbackSpeed = originalSpeed <= 0f ? 1f : originalSpeed;
                }
                catch { }
            }
        }
        videoPlaybackRoutine = null;
    }

    /// <summary>
    /// Everything the video path switches on, so it can be checked afterwards.
    /// </summary>
    /// <remarks>
    /// The glow appears once a video song has been played and then survives into
    /// songs that have no video at all. That shape of fault is state left behind,
    /// not something being drawn wrongly now — and every candidate here is set by
    /// the video path and cleared somewhere else, which is exactly where a value
    /// gets stranded.
    /// </remarks>
    public string DescribeVideoState()
    {
        string overlay = videoOverlay != null
            ? $"active={videoOverlay.gameObject.activeInHierarchy} colour={videoOverlay.color}"
            : "<none>";
        string background = backgroundImage != null
            ? $"active={backgroundImage.gameObject.activeInHierarchy} colour={backgroundImage.color} " +
              $"tex={(backgroundImage.texture != null ? backgroundImage.texture.name : "<null>")}"
            : "<none>";
        string backdrop = videoBackdrop != null
            ? $"active={videoBackdrop.gameObject.activeInHierarchy} colour={videoBackdrop.color} " +
              $"tex={(videoBackdrop.texture != null ? videoBackdrop.texture.name : "<null>")}"
            : "<none>";
        string player = videoPlayer != null
            ? $"active={videoPlayer.gameObject.activeInHierarchy} playing={videoPlayer.isPlaying} " +
              $"prepared={videoPlayer.isPrepared}"
            : "<none>";
        return $"videoOverlay[{overlay}] background[{background}] backdrop[{backdrop}] " +
            $"player[{player}] dimApplied={_backgroundDimApplied} " +
            $"dimmerRequested={_videoRequestedForTrackDimmer} dimmer={_currentTrackDimmerApplied:F2} " +
            $"dimmerEntries={_trackRendererEntries.Count}";
    }

    private void SetVideoOverlay(bool show)
    {
        if (videoOverlay == null) return;
        try
        {
            // Dim the background pixels themselves. A full-screen overlay Canvas is
            // rendered after world geometry on some targets and can darken the Track.
            // Multiplying the background keeps the exact order: background/dim -> Track -> HUD.
            if (backgroundImage != null)
            {
                if (!_backgroundImageBaseColorCached)
                {
                    _backgroundImageBaseColor = backgroundImage.color;
                    _backgroundImageBaseColorCached = true;
                }
                if (show)
                {
                    if (!_backgroundDimApplied)
                        _backgroundImageBaseColor = backgroundImage.color;
                    float brightness = 1f - Mathf.Clamp01(videoOverlayOpacity);
                    Color baseColor = _backgroundImageBaseColor;
                    backgroundImage.color = new Color(baseColor.r * brightness,
                        baseColor.g * brightness, baseColor.b * brightness, baseColor.a);
                    _backgroundDimApplied = true;
                }
                else
                {
                    backgroundImage.color = _backgroundImageBaseColor;
                    _backgroundDimApplied = false;
                }
                videoOverlay.color = Color.clear;
                videoOverlay.raycastTarget = false;
                videoOverlay.gameObject.SetActive(false);
                return;
            }

            if (show)
            {
                var dimColor = overlayColor;
                dimColor.a = Mathf.Clamp01(videoOverlayOpacity);
                videoOverlay.color = dimColor;
            }
            else
            {
                videoOverlay.color = Color.clear;
            }
            videoOverlay.raycastTarget = false;
            if (show)
            {
                videoOverlay.gameObject.SetActive(true);
                // place overlay directly above backgroundImage (so it doesn't cover HUD elements)
                try
                {
                    if (backgroundImage != null && videoOverlay.transform.parent == backgroundImage.transform.parent)
                    {
                        int bgIndex = backgroundImage.transform.GetSiblingIndex();
                        int targetIndex = Mathf.Min(videoOverlay.transform.parent.childCount - 1, bgIndex + 1);
                        videoOverlay.transform.SetSiblingIndex(targetIndex);
                    }
                }
                catch { }
                // Ensure songImage (cover) and HUD remain above overlay if possible
                try
                {
                    if (songImage != null)
                    {
                        songImage.transform.SetAsLastSibling();
                        songImage.gameObject.SetActive(songImage.texture != null);
                    }
                }
                catch { }
            }
            else
            {
                videoOverlay.gameObject.SetActive(false);
            }
        }
        catch (System.Exception ex)
        {
            BuildLogger.LogWarning($"GameBackgroundManager: SetVideoOverlay failed: {ex.Message}");
        }
    }

    private void StopVideoPlayback()
    {
        try
        {
            if (videoPlayer != null)
            {
                try { videoPlayer.started -= OnVideoStarted; } catch { }
                if (videoPlayer.isPlaying) videoPlayer.Stop();
                try { videoPlayer.errorReceived -= OnVideoErrorReceived; } catch { }
                try { videoPlayer.prepareCompleted -= OnVideoPrepared; } catch { }
                videoPlayer.gameObject.SetActive(false);
                // if we were using a targetTexture, release it
                try
                {
                    if (videoPlayer.targetTexture != null)
                    {
                        var rt = videoPlayer.targetTexture;
                        videoPlayer.targetTexture = null;
                        // Do not Destroy immediate; keep ownership to scene if assigned externally
                        // Destroy(rt);
                    }
                }
                catch { }
            }
        }
        catch { }
        if (videoPlaybackRoutine != null)
        {
            try { StopCoroutine(videoPlaybackRoutine); }
            catch { }
            videoPlaybackRoutine = null;
        }
        // Hide overlay when stopping
        SetVideoOverlay(false);
        SetVideoVisible(false);
        // reset scheduled dsp start
        scheduledDspStart = -1.0;
        scheduledVideoStartOffsetSec = 0.0;
        // Clear the background image texture and restore to black so switching songs doesn't show white
        try
        {
            if (backgroundImage != null)
            {
                backgroundImage.texture = sBlackTexture;
                backgroundImage.color = Color.black;
                backgroundImage.gameObject.SetActive(true);
            }
            if (videoBackdrop != null)
            {
                videoBackdrop.texture = sBlackTexture;
                videoBackdrop.color = Color.black;
                videoBackdrop.gameObject.SetActive(true);
            }
            if (songImage != null)
            {
                // Keep songImage visible only if it has texture
                songImage.gameObject.SetActive(songImage.texture != null);
            }
        }
        catch { }
    }

    private void SetVideoVisible(bool visible)
    {
        try
        {
            if (backgroundImage != null)
            {
                backgroundImage.color = visible ? Color.white : Color.black;
            }
            if (videoBackdrop != null)
            {
                if (visible)
                {
                    // Hide backdrop so it doesn't cover the playing video
                    videoBackdrop.gameObject.SetActive(false);
                }
                else
                {
                    videoBackdrop.texture = videoBackdrop.texture ?? sBlackTexture;
                    videoBackdrop.color = Color.black;
                    videoBackdrop.gameObject.SetActive(true);
                }
            }
        }
        catch { }
    }

    private void OnVideoStarted(VideoPlayer source)
    {
        SetVideoVisible(true);
    }

    // External API: schedule video playback to start at given DSP time (AudioSettings.dspTime base)
    public void SchedulePlaybackAtDsp(double dspStart, double videoDelaySec = 0.0)
    {
        scheduledDspStart = dspStart;
        scheduledVideoStartOffsetSec = videoDelaySec;
        BuildLogger.Log($"GameBackgroundManager: SchedulePlaybackAtDsp called, dspStart={dspStart:F3}, videoDelay={videoDelaySec:F3}");
        // if already prepared, start waiting for the desired video start time (dspStart + delay or dspStart - preRoll)
        if (videoPlayer != null && videoPlayer.isPrepared)
        {
            try
            {
                bool strictDelay = scheduledVideoStartOffsetSec > 0.0;
                double desiredStart;
                bool seeked = false;
                if (strictDelay)
                {
                    // Wait until dspStart + delay and start from t=0
                    desiredStart = dspStart + scheduledVideoStartOffsetSec;
                    if (videoPlayer.canSetTime)
                    {
                        try
                        {
                            videoPlayer.time = 0.0;
                            seeked = true;
                            BuildLogger.Log($"GameBackgroundManager: SchedulePlaybackAtDsp strict delay -> reset VideoPlayer.time to 0 before waiting.");
                        }
                        catch (Exception ex)
                        {
                            BuildLogger.LogWarning($"GameBackgroundManager: SchedulePlaybackAtDsp strict delay failed to reset time: {ex}");
                        }
                    }
                }
                else if (scheduledVideoStartOffsetSec > 0.0)
                {
                    desiredStart = dspStart + scheduledVideoStartOffsetSec;
                }
                else
                {
                    desiredStart = dspStart;
                }
                BeginWaitForDsp(videoPlayer, desiredStart, seeked, strictDelay);
            }
            catch { }
        }
    }

    private void AdjustBackgroundSize()
    {
        if (backgroundImage != null && backgroundImage.texture != null)
        {
            RectTransform rectTransform = backgroundImage.GetComponent<RectTransform>();
            // 將背景設為 stretch 充滿父物件，再用 AspectRatioFitter 保持寬高比
            rectTransform.anchorMin = Vector2.zero;
            rectTransform.anchorMax = Vector2.one;
            rectTransform.pivot = new Vector2(0.5f, 0.5f);
            rectTransform.offsetMin = Vector2.zero;
            rectTransform.offsetMax = Vector2.zero;

            // 設定 RawImage 保持比例顯示（RawImage 沒有 preserveAspect 屬性，AspectRatioFitter 用來處理）

            // 加入或設定 AspectRatioFitter（FitInParent）以在不同 CanvasScaler 下穩定表現
            var arf = backgroundImage.GetComponent<UnityEngine.UI.AspectRatioFitter>();
            if (arf == null)
            {
                arf = backgroundImage.gameObject.AddComponent<UnityEngine.UI.AspectRatioFitter>();
            }
            try
            {
                // Use EnvelopeParent to ensure the background covers the parent (may crop),
                // which prevents visible empty margins on the sides.
                arf.aspectMode = UnityEngine.UI.AspectRatioFitter.AspectMode.EnvelopeParent;
                arf.aspectRatio = (backgroundImage.texture.width > 0 && backgroundImage.texture.height > 0)
                    ? (float)backgroundImage.texture.width / (float)backgroundImage.texture.height
                    : 1f;
            }
            catch { }

            // Ensure backgroundImage does not block raycasts for UI interaction
            backgroundImage.raycastTarget = false;
        }
    }

    private void AdjustSplitBackgroundSize(Texture2D texture)
    {
        // Split 背景功能已移除：改為使用單一 backgroundImage 與獨立的 songImage 作為繪圖區域
        return;
    }

    // ConfigureSplitRect 已移除

    private void AdjustVideoPlayerSize()
    {
        if (videoPlayer == null) return;

        // Prefer the actual video texture; if not available, try targetTexture
        Texture tex = null;
        try { tex = videoPlayer.texture != null ? videoPlayer.texture : (Texture)videoPlayer.targetTexture; } catch { tex = null; }
        if (tex == null) return;

        float videoAspect = (tex.width > 0 && tex.height > 0) ? ((float)tex.width / (float)tex.height) : 1f;
        float screenAspect = (float)Screen.width / (float)Screen.height;

        // If we have a UI RawImage for background, set an AspectRatioFitter on it so the UI displays correctly.
        if (backgroundImage != null)
        {
            var arf = backgroundImage.GetComponent<UnityEngine.UI.AspectRatioFitter>();
            if (arf == null)
            {
                arf = backgroundImage.gameObject.AddComponent<UnityEngine.UI.AspectRatioFitter>();
            }
            try
            {
                arf.aspectMode = UnityEngine.UI.AspectRatioFitter.AspectMode.EnvelopeParent;
                arf.aspectRatio = videoAspect;
            }
            catch { }

            // Ensure RawImage scales to its parent
            var rt = backgroundImage.GetComponent<RectTransform>();
            if (rt != null)
            {
                rt.anchorMin = Vector2.zero;
                rt.anchorMax = Vector2.one;
                rt.pivot = new Vector2(0.5f, 0.5f);
                rt.offsetMin = Vector2.zero;
                rt.offsetMax = Vector2.zero;
            }

            // Fallback surface is switched off in LoadBackground, which runs
            // whether or not the video has finished decoding by now.
            return;
        }

        // Fallback: if Video Player GameObject has a RectTransform (e.g. placed under Canvas), adjust it.
        RectTransform vpRect = null;
        try { videoPlayer.TryGetComponent<RectTransform>(out vpRect); } catch { vpRect = null; }
        if (vpRect != null)
        {
            if (videoAspect > screenAspect)
            {
                vpRect.sizeDelta = new Vector2(Screen.height * videoAspect, Screen.height);
            }
            else
            {
                vpRect.sizeDelta = new Vector2(Screen.width, Screen.width / videoAspect);
            }
        }
    }

    /// <summary>
    /// Switches off the VideoPlayer's own RawImage, the fallback display.
    /// </summary>
    /// <remarks>
    /// Only safe because backgroundImage is showing the same video; the caller
    /// checks that. Disabling the component rather than the GameObject leaves the
    /// VideoPlayer itself running.
    /// </remarks>
    private void HideFallbackVideoSurface()
    {
        if (videoPlayer == null || backgroundImage == null) return;
        try
        {
            // The component may sit on the VideoPlayer or on a child of it, so
            // look for both rather than assuming. Says what it found either way:
            // "no fallback exists" and "the fallback is still on" need different
            // fixes and are indistinguishable from silence.
            var fallback = videoPlayer.GetComponent<RawImage>()
                ?? videoPlayer.GetComponentInChildren<RawImage>(true);
            if (fallback == null)
            {
                Debug.LogWarning("[Background] No RawImage on the VideoPlayer to disable; " +
                    $"the fallback video surface is somewhere else (player='{videoPlayer.name}').");
                return;
            }
            if (fallback == backgroundImage || fallback == videoBackdrop || fallback == songImage)
            {
                Debug.LogWarning($"[Background] The VideoPlayer's RawImage is '{fallback.name}', " +
                    "which is a display we rely on; leaving it alone.");
                return;
            }
            if (!fallback.enabled) return;
            fallback.enabled = false;
            Debug.Log($"[Background] Disabled fallback video surface '{fallback.name}'; " +
                "backgroundImage is the display and the fallback was never positioned.");
        }
        catch { }
    }

    private void ShowSingleBackground(Texture2D texture)
    {
        // Backwards-compatible helper: show texture on the background image
        ShowImageOnRawImage(backgroundImage, texture);
    }

    // Show a Texture2D on the given RawImage and apply sizing/diagnostics.
    private void ShowImageOnRawImage(RawImage img, Texture2D texture)
    {
        if (img == null) return;
        try
        {
            // If this is the songImage, ensure its RectTransform anchors/offsets are the original ones
            if (img == songImage)
            {
                RestoreSongImageRect();
            }
            img.texture = texture;
            img.uvRect = new Rect(0f, 0f, 1f, 1f);
            img.gameObject.SetActive(true);
            img.color = Color.white;
            if (img == songImage) ApplyCoverAspect(texture);
            // Bring to front temporarily for diagnostics
            img.transform.SetAsLastSibling();
            var rt = img.GetComponent<RectTransform>();
            string targetName = (img == songImage ? "songImage" : (img == backgroundImage ? "backgroundImage" : img.gameObject.name));
            BuildLogger.Log($"GameBackgroundManager: ShowImageOnRawImage -> target={targetName}, rect={rt.rect.width}x{rt.rect.height}, parent={(img.transform.parent!=null?img.transform.parent.name:"null")}");

            // Detailed diagnostics: path, instance id, active state, sibling index
            string path = GetHierarchyPath(img.transform);
            BuildLogger.Log($"GameBackgroundManager: Target path={path}, instanceId={img.gameObject.GetEntityId()}, activeInHierarchy={img.gameObject.activeInHierarchy}, siblingIndex={img.transform.GetSiblingIndex()}");

            var c = img.canvas;
            if (c != null)
            {
                BuildLogger.Log($"GameBackgroundManager: Canvas for target name={c.gameObject.name} renderMode={c.renderMode} sortingOrder={c.sortingOrder} overrideSorting={c.overrideSorting}");
            }

            // Print all GameBackgroundManager instances to detect duplicates
            var allBgManagers = FindObjectsByType<GameBackgroundManager>(FindObjectsInactive.Include);
            for (int i = 0; i < allBgManagers.Length; i++)
            {
                var gm = allBgManagers[i];
                BuildLogger.Log($"GameBackgroundManager: Scene instance[{i}] -> go={GetHierarchyPath(gm.transform)} instanceId={gm.gameObject.GetEntityId()} songImageRef={(gm.songImage!=null?gm.songImage.gameObject.GetEntityId():-1)} backgroundImageRef={(gm.backgroundImage!=null?gm.backgroundImage.gameObject.GetEntityId():-1)}");
            }

            // Print other RawImage objects that currently have textures (helps find other background-like images)
            var allRaw = FindObjectsByType<RawImage>(FindObjectsInactive.Include);
            for (int i = 0; i < allRaw.Length; i++)
            {
                var r = allRaw[i];
                if (r == null) continue;
                if (r.texture != null)
                {
                    BuildLogger.Log($"GameBackgroundManager: RawImage[{i}] path={GetHierarchyPath(r.transform)} instanceId={r.gameObject.GetEntityId()} texName={(r.texture!=null?r.texture.name:"null")} texEqualsAssigned={(r.texture==texture)} activeInHierarchy={r.gameObject.activeInHierarchy} siblingIndex={r.transform.GetSiblingIndex()}");
                }
            }
        }
            catch (System.Exception ex)
            {
                BuildLogger.LogWarning($"GameBackgroundManager: ShowImageOnRawImage failed: {ex.Message}");
            }

        // Adjust sizing for whichever image we updated
        AdjustImageSize(img);
    }

    // Adjust a RawImage's RectTransform and AspectRatioFitter so it fills its parent correctly.
    private void AdjustImageSize(RawImage img)
    {
        if (img == null || img.texture == null) return;
        RectTransform rectTransform = img.GetComponent<RectTransform>();

        // If this is the songImage (chart-area artwork), do NOT stretch it to fill the parent.
        // Instead keep its existing RectTransform size and use an AspectRatioFitter with
        // FitInParent so the texture scales within the original rect without altering anchors.
        if (img == songImage)
        {
            // Any AspectRatioFitter attached here will keep forcing anchors/offsets to stretch,
            // which is exactly what we're guarding against, so remove it at runtime.
            var existingFitter = img.GetComponent<UnityEngine.UI.AspectRatioFitter>();
            if (existingFitter != null)
            {
                if (Application.isPlaying)
                {
                    Destroy(existingFitter);
                }
                else
                {
                    DestroyImmediate(existingFitter);
                }
            }

            img.raycastTarget = false;
            // The frame carries the aspect now, and the artwork simply fills it,
            // so a fitter here would only fight the frame.
            ApplyCoverAspect(img.texture);
            return;
        }

        // For backgroundImage and other images, stretch to fill parent (keep previous behaviour)
        rectTransform.anchorMin = Vector2.zero;
        rectTransform.anchorMax = Vector2.one;
        rectTransform.pivot = new Vector2(0.5f, 0.5f);
        rectTransform.offsetMin = Vector2.zero;
        rectTransform.offsetMax = Vector2.zero;

        var arfBg = img.GetComponent<UnityEngine.UI.AspectRatioFitter>();
        if (arfBg == null)
        {
            arfBg = img.gameObject.AddComponent<UnityEngine.UI.AspectRatioFitter>();
        }
        try
        {
            arfBg.aspectMode = UnityEngine.UI.AspectRatioFitter.AspectMode.EnvelopeParent;
            arfBg.aspectRatio = (img.texture.width > 0 && img.texture.height > 0)
                ? (float)img.texture.width / (float)img.texture.height
                : 1f;
        }
        catch { }

        img.raycastTarget = false;
    }

    private System.Collections.IEnumerator RefreshImageLayoutNextFrame(RawImage img)
    {
        // Wait end of frame to allow UI layout to settle, then adjust size again.
        yield return new WaitForEndOfFrame();
        yield return null; // one more frame for safety
        try
        {
            AdjustImageSize(img);
            var rt = img.GetComponent<RectTransform>();
            BuildLogger.Log($"GameBackgroundManager: RefreshImageLayoutNextFrame -> target={(img==songImage?"songImage":"backgroundImage")}, rect={rt.rect.width}x{rt.rect.height}");
        }
            catch (System.Exception ex)
            {
                BuildLogger.LogWarning($"GameBackgroundManager: RefreshImageLayoutNextFrame failed: {ex.Message}");
            }
    }

    private void CacheSongImageRect()
    {
        if (songImage == null) return;
        try
        {
            var rt = _songRectTransform ?? songImage.GetComponent<RectTransform>();
            _songAnchorMin = rt.anchorMin;
            _songAnchorMax = rt.anchorMax;
            _songPivot = rt.pivot;
            _songOffsetMin = rt.offsetMin;
            _songOffsetMax = rt.offsetMax;
            _songAnchoredPosition = rt.anchoredPosition;
            _songSizeDelta = rt.sizeDelta;
            _songRectCached = true;
            BuildLogger.Log($"GameBackgroundManager: Cached songImage rect anchors({_songAnchorMin}/{_songAnchorMax}) offsets({_songOffsetMin}/{_songOffsetMax})");
        }
            catch (System.Exception ex)
            {
                BuildLogger.LogWarning($"GameBackgroundManager: CacheSongImageRect failed: {ex.Message}");
            }
    }

#if UNITY_EDITOR
    // Editor-time helper: capture current inspector values into serialized fields so they persist into Play mode
    private void OnValidate()
    {
        // Only run when the target is assigned
        if (songImage != null)
        {
            try
            {
                var rt = songImage.GetComponent<RectTransform>();
                serializedSongAnchorMin = rt.anchorMin;
                serializedSongAnchorMax = rt.anchorMax;
                serializedSongPivot = rt.pivot;
                serializedSongOffsetMin = rt.offsetMin;
                serializedSongOffsetMax = rt.offsetMax;
                serializedSongAnchoredPosition = rt.anchoredPosition;
                serializedSongSizeDelta = rt.sizeDelta;
                serializedSongRectAvailable = true;
            }
            catch { }
        }

        if (!Application.isPlaying)
        {
            ApplyMaskPreferences();
        }
    }

    [UnityEngine.ContextMenu("Capture SongImage Rect (Editor)")]
    private void CaptureSongImageRectEditor()
    {
        if (songImage == null) return;
        var rt = songImage.GetComponent<RectTransform>();
        serializedSongAnchorMin = rt.anchorMin;
        serializedSongAnchorMax = rt.anchorMax;
        serializedSongPivot = rt.pivot;
        serializedSongOffsetMin = rt.offsetMin;
        serializedSongOffsetMax = rt.offsetMax;
        serializedSongAnchoredPosition = rt.anchoredPosition;
        serializedSongSizeDelta = rt.sizeDelta;
        serializedSongRectAvailable = true;
        BuildLogger.Log("GameBackgroundManager: Captured songImage rect into serialized fields (editor).");
    }
#endif

    private void RestoreSongImageRect()
    {
        if (songImage == null || !_songRectCached) return;
        try
        {
            var rt = _songRectTransform ?? songImage.GetComponent<RectTransform>();
            rt.anchorMin = _songAnchorMin;
            rt.anchorMax = _songAnchorMax;
            rt.pivot = _songPivot;
            rt.offsetMin = _songOffsetMin;
            rt.offsetMax = _songOffsetMax;
            rt.anchoredPosition = _songAnchoredPosition;
            rt.sizeDelta = _songSizeDelta;
            BuildLogger.Log("GameBackgroundManager: Restored songImage rect to cached values");
        }
            catch (System.Exception ex)
            {
                BuildLogger.LogWarning($"GameBackgroundManager: RestoreSongImageRect failed: {ex.Message}");
            }
    }

    private bool SongRectMatchesCache(RectTransform rt, out string diffSummary)
    {
        diffSummary = string.Empty;
        if (rt == null || !_songRectCached) return true;

        System.Text.StringBuilder sb = null;

        void Record(string label, Vector2 current, Vector2 target)
        {
            if (ApproximatelyVec2(current, target)) return;
            sb ??= new System.Text.StringBuilder();
            sb.Append(label).Append(": cur=").Append(current).Append(" target=").Append(target).Append("; ");
        }

        Record("anchorMin", rt.anchorMin, _songAnchorMin);
        Record("anchorMax", rt.anchorMax, _songAnchorMax);
        Record("offsetMin", rt.offsetMin, _songOffsetMin);
        Record("offsetMax", rt.offsetMax, _songOffsetMax);
        Record("anchoredPos", rt.anchoredPosition, _songAnchoredPosition);
        Record("sizeDelta", rt.sizeDelta, _songSizeDelta);
        Record("pivot", rt.pivot, _songPivot);

        if (sb != null)
        {
            diffSummary = sb.ToString();
            return false;
        }

        return true;
    }

    private bool ApproximatelyVec2(Vector2 a, Vector2 b)
    {
        return (a - b).sqrMagnitude <= 0.001f;
    }

    private void GuardSongImageRect()
    {
        if (!isActiveAndEnabled || !lockSongImageRectDuringPlay || _songRectTransform == null || !_songRectCached) return;
        if (!SongRectMatchesCache(_songRectTransform, out var diffSummary))
        {
                if (logSongImageRectChanges)
                {
                    BuildLogger.LogWarning($"GameBackgroundManager: Canvas hook detected songImage rect drift -> {diffSummary}; restoring.");
                }
            RestoreSongImageRect();
        }
    }

    private void EnsureSongImageLayoutIgnored()
    {
        if (songImage == null) return;
        try
        {
            _songLayoutElement = songImage.GetComponent<UnityEngine.UI.LayoutElement>();
            if (_songLayoutElement == null)
            {
                _songLayoutElement = songImage.gameObject.AddComponent<UnityEngine.UI.LayoutElement>();
            }
            _songLayoutElement.ignoreLayout = true;
        }
            catch (System.Exception ex)
            {
                BuildLogger.LogWarning($"GameBackgroundManager: EnsureSongImageLayoutIgnored failed: {ex.Message}");
            }
    }

    private void DetachSongImageFromLayouts()
    {
        if (songImage == null) return;
        try
        {
            _originalSongImageParent = songImage.transform.parent;
            _originalSongImageSiblingIndex = songImage.transform.GetSiblingIndex();
            var rootCanvas = _songRectTransform != null ? (_songRectTransform.GetComponentInParent<Canvas>()?.rootCanvas) : null;
            Transform targetParent = rootCanvas != null ? rootCanvas.transform : transform;

            if (_runtimeSongImageParent == null)
            {
                var go = new GameObject("SongImage_RuntimeContainer", typeof(RectTransform));
                _runtimeSongImageParent = go.GetComponent<RectTransform>();
                _runtimeSongImageParent.SetParent(targetParent, false);
                _runtimeSongImageParent.anchorMin = Vector2.zero;
                _runtimeSongImageParent.anchorMax = Vector2.one;
                _runtimeSongImageParent.offsetMin = Vector2.zero;
                _runtimeSongImageParent.offsetMax = Vector2.zero;
                _runtimeSongImageParent.pivot = new Vector2(0.5f, 0.5f);
                _runtimeSongImageParent.localScale = Vector3.one;
                _runtimeSongImageParent.SetSiblingIndex(targetParent.childCount - 1);
            }
            else
            {
                _runtimeSongImageParent.SetParent(targetParent, false);
            }

            // The cover is the topmost element of the song-info composition.
            // Marquee text stays foreground HUD, but visually passes behind the image.
            if (_songImageFrontCanvas == null)
            {
                _songImageFrontCanvas = _runtimeSongImageParent.GetComponent<Canvas>();
                if (_songImageFrontCanvas == null)
                    _songImageFrontCanvas = _runtimeSongImageParent.gameObject.AddComponent<Canvas>();
            }
            _songImageFrontCanvas.overrideSorting = true;
            _songImageFrontCanvas.sortingLayerID = rootCanvas != null ? rootCanvas.sortingLayerID : 0;
            _songImageFrontCanvas.sortingOrder = 23992;

            songImage.transform.SetParent(_runtimeSongImageParent, false);
            songImage.raycastTarget = false;
            Outline coverOutline = songImage.GetComponent<Outline>();
            if (coverOutline == null) coverOutline = songImage.gameObject.AddComponent<Outline>();
            coverOutline.effectColor = new Color(0.80f, 0.62f, 0.28f, 0.92f);
            coverOutline.effectDistance = new Vector2(3f, -3f);
            coverOutline.useGraphicAlpha = true;
            BuildLogger.Log("GameBackgroundManager: Detached songImage to runtime container to avoid layout interference.");
        }
            catch (System.Exception ex)
            {
                BuildLogger.LogWarning($"GameBackgroundManager: DetachSongImageFromLayouts failed: {ex.Message}");
            }
    }


    private void DisplaySplitBackground(Texture2D texture)
    {
        // Split 背景已移除，直接退回單一背景顯示
        ShowSingleBackground(texture);
    }

    // Convenience API: external 工具可以呼叫這個方法把曲譜/繪圖結果放到 songImage 上
    public void SetSongTexture(Texture2D texture)
    {
        if (songImage == null) return;
        songImage.texture = texture;
        songImage.uvRect = new Rect(0f, 0f, 1f, 1f);
        songImage.gameObject.SetActive(true);
    }

    public void ClearSongTexture()
    {
        if (songImage == null) return;
        songImage.texture = null;
        songImage.gameObject.SetActive(false);
    }

    // 設定顯示的曲名與作者（可以為 null 或空字串以清除）
    public void SetSongInfo(string title, string author)
    {
        if (songTitleText != null)
        {
            SetSongTitle(title);
        }

        if (songAuthorText != null)
        {
            SetSongAuthor(author);
        }
    }

    /// <summary>
    /// Controls the detached foreground HUD as one unit. Selection and difficulty
    /// screens live outside GameplayRoot, so leaving these canvases enabled would
    /// cover the carousel after returning from the first song.
    /// </summary>
    public void SetGameplayHudPresentationVisible(bool visible)
    {
        _gameplayHudPresentationVisible = visible;
        try { Judgment.JudgmentManager.Instance?.SetClassicalHudVisible(visible); } catch { }

        if (_classicalSongInfoOverlay != null)
            _classicalSongInfoOverlay.gameObject.SetActive(visible);

        if (_runtimeSongImageParent != null)
            _runtimeSongImageParent.gameObject.SetActive(visible);

        if (_songTitleViewport != null)
            _songTitleViewport.gameObject.SetActive(visible && !string.IsNullOrEmpty(_songTitleSource));

        if (_songAuthorViewport != null)
            _songAuthorViewport.gameObject.SetActive(visible && !string.IsNullOrEmpty(_songAuthorSource));

        if (_difficultyViewport != null)
        {
            bool hasDifficulty = gameplayDifficultyText != null &&
                                 !string.IsNullOrEmpty(gameplayDifficultyText.text);
            _difficultyViewport.gameObject.SetActive(
                _difficultyName == null && visible && hasDifficulty);
        }

        // 卡剛顯示出來的那一次要重量一次：上一次量的時候文字物件還沒啟用，
        // ForceMeshUpdate 不做事，等級是照退路擺的。
        if (visible) PackDifficultyLine();
    }

    private void EnsureSongTitlePresentation()
    {
        if (songTitleText == null || _songTitleViewport != null) return;

        _songTitleRect = songTitleText.rectTransform;
        Transform originalParent = _songTitleRect.parent;
        if (originalParent == null) return;

        int originalIndex = _songTitleRect.GetSiblingIndex();
        _songTitleOriginalSize = _songTitleRect.sizeDelta;
        _songTitleOriginalAlignment = songTitleText.alignment;

        var viewportObject = new GameObject("SongTitle_ForegroundMarquee",
            typeof(RectTransform), typeof(Canvas), typeof(RectMask2D));
        viewportObject.layer = songTitleText.gameObject.layer;
        _songTitleViewport = viewportObject.GetComponent<RectTransform>();
        _songTitleViewport.SetParent(originalParent, false);
        _songTitleViewport.anchorMin = _songTitleRect.anchorMin;
        _songTitleViewport.anchorMax = _songTitleRect.anchorMax;
        _songTitleViewport.pivot = _songTitleRect.pivot;
        _songTitleViewport.anchoredPosition = _songTitleRect.anchoredPosition;
        _songTitleViewport.sizeDelta = _songTitleRect.sizeDelta;
        _songTitleViewport.localRotation = _songTitleRect.localRotation;
        _songTitleViewport.localScale = _songTitleRect.localScale;
        _songTitleViewport.SetSiblingIndex(originalIndex);

        _songTitleFrontCanvas = viewportObject.GetComponent<Canvas>();
        Canvas rootCanvas = originalParent.GetComponentInParent<Canvas>();
        _songTitleFrontCanvas.overrideSorting = true;
        _songTitleFrontCanvas.sortingLayerID = rootCanvas != null ? rootCanvas.sortingLayerID : 0;
        _songTitleFrontCanvas.sortingOrder = 23991;

        var mask = viewportObject.GetComponent<RectMask2D>();
        mask.padding = new Vector4(2f, 1f, 2f, 1f);
        mask.softness = new Vector2Int(8, 0);

        _songTitleRect.SetParent(_songTitleViewport, false);
        _songTitleRect.localRotation = Quaternion.identity;
        _songTitleRect.localScale = Vector3.one;
        songTitleText.maskable = true;
        songTitleText.raycastTarget = false;
        songTitleText.textWrappingMode = TextWrappingModes.NoWrap;
        songTitleText.overflowMode = TextOverflowModes.Masking;
        if (songTitleText is TextMeshProUGUI titleUi)
        {
            ClassicalBookUITheme.StyleText(titleUi, new Color(0.18f, 0.105f, 0.06f, 1f), 23f, FontStyles.Bold);
            titleUi.characterSpacing = 0f;
            titleUi.wordSpacing = 0f;
            titleUi.enableAutoSizing = true;
            titleUi.fontSizeMin = 15f;
            titleUi.fontSizeMax = 23f;
            titleUi.outlineWidth = 0.12f;
            titleUi.outlineColor = new Color(0.10f, 0.045f, 0.025f, 0.90f);
        }
        _songTitleViewport.SetAsLastSibling();
    }

    private void SetSongTitle(string title)
    {
        EnsureSongTitlePresentation();
        _songTitleSource = string.IsNullOrEmpty(title) ? string.Empty : title;
        bool hasTitle = !string.IsNullOrEmpty(_songTitleSource);
        songTitleText.gameObject.SetActive(hasTitle);
        if (_songTitleViewport != null)
            _songTitleViewport.gameObject.SetActive(_gameplayHudPresentationVisible && hasTitle);
        if (!hasTitle)
        {
            songTitleText.text = string.Empty;
            _songTitleMarqueeActive = false;
            return;
        }

        _songTitleMarqueeActive = DoesSongInfoTextOverflow(
            songTitleText,
            _songTitleViewport,
            _songTitleRect,
            _songTitleOriginalSize,
            _songTitleOriginalAlignment,
            _songTitleSource);
        _songTitleMarqueeOffset = 0f;
        _songTitleMarqueeElapsed = 0f;

        if (!_songTitleMarqueeActive)
        {
            songTitleText.text = _songTitleSource;
            songTitleText.alignment = _songTitleOriginalAlignment;
            _songTitleViewport.sizeDelta = _songTitleOriginalSize;
            _songTitleRect.anchorMin = Vector2.zero;
            _songTitleRect.anchorMax = Vector2.one;
            _songTitleRect.pivot = new Vector2(0.5f, 0.5f);
            _songTitleRect.anchoredPosition = new Vector2(5f, 0f);
            _songTitleRect.sizeDelta = new Vector2(-10f, 0f);
            return;
        }

        const string marqueeGap = "      ";

        songTitleText.text = _songTitleSource + marqueeGap + _songTitleSource;
        songTitleText.alignment = TextAlignmentOptions.MidlineLeft;
        songTitleText.ForceMeshUpdate();

        // Keep the authored HUD cell exactly as-is. RectMask2D clips all marquee
        // content to this original rectangle, regardless of title length.
        _songTitleViewport.sizeDelta = _songTitleOriginalSize;

        float fullWidth = songTitleText.GetPreferredValues(songTitleText.text).x;
        _songTitleMarqueeLoopWidth = Mathf.Max(1f,
            songTitleText.GetPreferredValues(_songTitleSource + marqueeGap).x);
        _songTitleRect.anchorMin = new Vector2(0f, 0f);
        _songTitleRect.anchorMax = new Vector2(0f, 1f);
        _songTitleRect.pivot = new Vector2(0f, 0.5f);
        _songTitleRect.anchoredPosition = new Vector2(5f, 0f);
        _songTitleRect.sizeDelta = new Vector2(fullWidth + 8f, 0f);
    }

    private void UpdateSongTitleMarquee()
    {
        if (!_songTitleMarqueeActive || _songTitleRect == null || !songTitleText.gameObject.activeInHierarchy) return;

        _songTitleMarqueeElapsed += Time.unscaledDeltaTime;
        if (_songTitleMarqueeElapsed < songTitleMarqueeStartDelay) return;

        _songTitleMarqueeOffset += songTitleMarqueeSpeed * Time.unscaledDeltaTime;
        if (_songTitleMarqueeOffset >= _songTitleMarqueeLoopWidth)
        {
            _songTitleMarqueeOffset = 0f;
            _songTitleMarqueeElapsed = 0f;
        }

        Vector2 position = _songTitleRect.anchoredPosition;
        position.x = 5f - _songTitleMarqueeOffset;
        _songTitleRect.anchoredPosition = position;
    }

    private void EnsureSongAuthorPresentation()
    {
        if (songAuthorText == null || _songAuthorViewport != null) return;

        _songAuthorRect = songAuthorText.rectTransform;
        Transform originalParent = _songAuthorRect.parent;
        if (originalParent == null) return;

        int originalIndex = _songAuthorRect.GetSiblingIndex();
        _songAuthorOriginalSize = _songAuthorRect.sizeDelta;
        _songAuthorOriginalAlignment = songAuthorText.alignment;

        var viewportObject = new GameObject("SongAuthor_ForegroundMarquee",
            typeof(RectTransform), typeof(Canvas), typeof(RectMask2D));
        viewportObject.layer = songAuthorText.gameObject.layer;
        _songAuthorViewport = viewportObject.GetComponent<RectTransform>();
        _songAuthorViewport.SetParent(originalParent, false);
        _songAuthorViewport.anchorMin = _songAuthorRect.anchorMin;
        _songAuthorViewport.anchorMax = _songAuthorRect.anchorMax;
        _songAuthorViewport.pivot = _songAuthorRect.pivot;
        _songAuthorViewport.anchoredPosition = _songAuthorRect.anchoredPosition;
        _songAuthorViewport.sizeDelta = _songAuthorRect.sizeDelta;
        _songAuthorViewport.localRotation = _songAuthorRect.localRotation;
        _songAuthorViewport.localScale = _songAuthorRect.localScale;
        _songAuthorViewport.SetSiblingIndex(originalIndex);

        _songAuthorFrontCanvas = viewportObject.GetComponent<Canvas>();
        Canvas rootCanvas = originalParent.GetComponentInParent<Canvas>();
        _songAuthorFrontCanvas.overrideSorting = true;
        _songAuthorFrontCanvas.sortingLayerID = rootCanvas != null ? rootCanvas.sortingLayerID : 0;
        _songAuthorFrontCanvas.sortingOrder = 23990;

        var mask = viewportObject.GetComponent<RectMask2D>();
        mask.padding = new Vector4(2f, 1f, 2f, 1f);
        mask.softness = new Vector2Int(8, 0);

        _songAuthorRect.SetParent(_songAuthorViewport, false);
        _songAuthorRect.localRotation = Quaternion.identity;
        _songAuthorRect.localScale = Vector3.one;
        songAuthorText.maskable = true;
        songAuthorText.raycastTarget = false;
        songAuthorText.textWrappingMode = TextWrappingModes.NoWrap;
        songAuthorText.overflowMode = TextOverflowModes.Masking;
        if (songAuthorText is TextMeshProUGUI authorUi)
        {
            ClassicalBookUITheme.StyleText(authorUi, new Color(0.27f, 0.17f, 0.10f, 1f), 17f, FontStyles.Italic);
            authorUi.characterSpacing = 0f;
            authorUi.wordSpacing = 0f;
            authorUi.enableAutoSizing = true;
            authorUi.fontSizeMin = 13f;
            authorUi.fontSizeMax = 17f;
            authorUi.outlineWidth = 0.10f;
            authorUi.outlineColor = new Color(0.10f, 0.045f, 0.025f, 0.86f);
        }
        _songAuthorViewport.SetAsLastSibling();
    }

    private void SetSongAuthor(string author)
    {
        EnsureSongAuthorPresentation();
        _songAuthorSource = string.IsNullOrEmpty(author) ? string.Empty : author;
        bool hasAuthor = !string.IsNullOrEmpty(_songAuthorSource);
        songAuthorText.gameObject.SetActive(hasAuthor);
        if (_songAuthorViewport != null)
            _songAuthorViewport.gameObject.SetActive(_gameplayHudPresentationVisible && hasAuthor);
        if (!hasAuthor)
        {
            songAuthorText.text = string.Empty;
            _songAuthorMarqueeActive = false;
            return;
        }

        _songAuthorMarqueeActive = DoesSongInfoTextOverflow(
            songAuthorText,
            _songAuthorViewport,
            _songAuthorRect,
            _songAuthorOriginalSize,
            _songAuthorOriginalAlignment,
            _songAuthorSource);
        _songAuthorMarqueeOffset = 0f;
        _songAuthorMarqueeElapsed = 0f;

        if (!_songAuthorMarqueeActive)
        {
            songAuthorText.text = _songAuthorSource;
            songAuthorText.alignment = _songAuthorOriginalAlignment;
            _songAuthorViewport.sizeDelta = _songAuthorOriginalSize;
            _songAuthorRect.anchorMin = Vector2.zero;
            _songAuthorRect.anchorMax = Vector2.one;
            _songAuthorRect.pivot = new Vector2(0.5f, 0.5f);
            _songAuthorRect.anchoredPosition = new Vector2(5f, 0f);
            _songAuthorRect.sizeDelta = new Vector2(-10f, 0f);
            return;
        }

        const string marqueeGap = "      ";

        songAuthorText.text = _songAuthorSource + marqueeGap + _songAuthorSource;
        songAuthorText.alignment = TextAlignmentOptions.MidlineLeft;
        songAuthorText.ForceMeshUpdate();

        _songAuthorViewport.sizeDelta = _songAuthorOriginalSize;

        float fullWidth = songAuthorText.GetPreferredValues(songAuthorText.text).x;
        _songAuthorMarqueeLoopWidth = Mathf.Max(1f,
            songAuthorText.GetPreferredValues(_songAuthorSource + marqueeGap).x);
        _songAuthorRect.anchorMin = new Vector2(0f, 0f);
        _songAuthorRect.anchorMax = new Vector2(0f, 1f);
        _songAuthorRect.pivot = new Vector2(0f, 0.5f);
        _songAuthorRect.anchoredPosition = new Vector2(5f, 0f);
        _songAuthorRect.sizeDelta = new Vector2(fullWidth + 8f, 0f);
    }

    private void UpdateSongAuthorMarquee()
    {
        if (!_songAuthorMarqueeActive || _songAuthorRect == null || !songAuthorText.gameObject.activeInHierarchy) return;

        _songAuthorMarqueeElapsed += Time.unscaledDeltaTime;
        if (_songAuthorMarqueeElapsed < songTitleMarqueeStartDelay) return;

        _songAuthorMarqueeOffset += songTitleMarqueeSpeed * Time.unscaledDeltaTime;
        if (_songAuthorMarqueeOffset >= _songAuthorMarqueeLoopWidth)
        {
            _songAuthorMarqueeOffset = 0f;
            _songAuthorMarqueeElapsed = 0f;
        }

        Vector2 position = _songAuthorRect.anchoredPosition;
        position.x = 5f - _songAuthorMarqueeOffset;
        _songAuthorRect.anchoredPosition = position;
    }

    private static bool DoesSongInfoTextOverflow(
        TMP_Text text,
        RectTransform viewport,
        RectTransform textRect,
        Vector2 viewportSize,
        TextAlignmentOptions alignment,
        string value)
    {
        if (text == null || viewport == null || textRect == null || string.IsNullOrEmpty(value))
            return false;

        // A previous song may have left this RectTransform expanded for its
        // duplicated marquee text. Measure every new value in the real HUD cell.
        viewport.sizeDelta = viewportSize;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.pivot = new Vector2(0.5f, 0.5f);
        textRect.anchoredPosition = Vector2.zero;
        textRect.sizeDelta = Vector2.zero;
        text.alignment = alignment;
        text.text = value;
        text.ForceMeshUpdate(true, true);

        float availableWidth = viewport.rect.width;
        if (availableWidth <= 1f)
            availableWidth = viewportSize.x;

        // textBounds reflects the font fallback, character widths and the final
        // auto-sized font. The small inset matches RectMask2D's horizontal padding.
        float renderedWidth = text.textBounds.size.x;
        return text.isTextOverflowing || renderedWidth > Mathf.Max(1f, availableWidth - 14f);
    }

    private void EnsureDifficultyPresentation()
    {
        if (gameplayDifficultyText == null || _difficultyViewport != null) return;

        _difficultyRect = gameplayDifficultyText.rectTransform;
        Transform originalParent = _difficultyRect.parent;
        if (originalParent == null) return;

        // Anchor against the actual HUD root. A foreground Canvas nested under an
        // arbitrary layout/viewport inherits that parent's coordinate space and
        // can appear on the left at other aspect ratios.
        Canvas parentCanvas = originalParent.GetComponentInParent<Canvas>();
        Canvas rootCanvas = parentCanvas != null ? parentCanvas.rootCanvas : null;
        Transform presentationParent = rootCanvas != null ? rootCanvas.transform : originalParent;

        var viewportObject = new GameObject("Difficulty_Foreground",
            typeof(RectTransform), typeof(Canvas));
        viewportObject.layer = gameplayDifficultyText.gameObject.layer;
        _difficultyViewport = viewportObject.GetComponent<RectTransform>();
        _difficultyViewport.SetParent(presentationParent, false);

        // Place difficulty directly under the cover and align their left edges.
        // The cover may live in its own foreground container, but both containers
        // stretch across the same root Canvas, so its anchored rect is reusable.
        RectTransform coverRect = _songRectTransform != null
            ? _songRectTransform
            : (songImage != null ? songImage.rectTransform : null);
        Vector2 coverAnchor = coverRect != null ? coverRect.anchorMin : new Vector2(0f, 1f);
        Vector2 coverPosition = coverRect != null ? coverRect.anchoredPosition : new Vector2(75f, -200f);
        Vector2 coverSize = coverRect != null ? coverRect.rect.size : new Vector2(150f, 150f);
        Vector2 coverPivot = coverRect != null ? coverRect.pivot : new Vector2(0.5f, 0.5f);
        float coverLeft = coverPosition.x - coverSize.x * coverPivot.x;
        float coverBottom = coverPosition.y - coverSize.y * coverPivot.y;

        _difficultyViewport.anchorMin = coverAnchor;
        _difficultyViewport.anchorMax = coverAnchor;
        _difficultyViewport.pivot = new Vector2(0f, 1f);
        _difficultyViewport.anchoredPosition = new Vector2(coverLeft, coverBottom - 10f);
        _difficultyViewport.sizeDelta = new Vector2(
            Mathf.Max(320f, _difficultyRect.sizeDelta.x),
            Mathf.Max(50f, _difficultyRect.sizeDelta.y));
        _difficultyViewport.localRotation = Quaternion.identity;
        _difficultyViewport.localScale = Vector3.one;

        _difficultyFrontCanvas = viewportObject.GetComponent<Canvas>();
        _difficultyFrontCanvas.overrideSorting = true;
        _difficultyFrontCanvas.sortingLayerID = rootCanvas != null ? rootCanvas.sortingLayerID : 0;
        _difficultyFrontCanvas.sortingOrder = 23989;

        _difficultyRect.SetParent(_difficultyViewport, false);
        _difficultyRect.anchorMin = Vector2.zero;
        _difficultyRect.anchorMax = Vector2.one;
        _difficultyRect.pivot = new Vector2(0.5f, 0.5f);
        _difficultyRect.anchoredPosition = new Vector2(5f, 0f);
        _difficultyRect.sizeDelta = new Vector2(-10f, 0f);
        _difficultyRect.localRotation = Quaternion.identity;
        _difficultyRect.localScale = Vector3.one;
        gameplayDifficultyText.alignment = TextAlignmentOptions.MidlineLeft;
        gameplayDifficultyText.textWrappingMode = TextWrappingModes.NoWrap;
        gameplayDifficultyText.overflowMode = TextOverflowModes.Masking;
        gameplayDifficultyText.maskable = true;
        gameplayDifficultyText.raycastTarget = false;
        if (gameplayDifficultyText is TextMeshProUGUI difficultyUi)
        {
            ClassicalBookUITheme.StyleText(difficultyUi, new Color(0.31f, 0.18f, 0.09f, 1f), 18f, FontStyles.Bold);
            difficultyUi.characterSpacing = 0f;
            difficultyUi.wordSpacing = 0f;
            difficultyUi.enableAutoSizing = true;
            difficultyUi.fontSizeMin = 13f;
            difficultyUi.fontSizeMax = 18f;
            difficultyUi.outlineWidth = 0.10f;
            difficultyUi.outlineColor = new Color(0.10f, 0.045f, 0.025f, 0.84f);
        }
        _difficultyViewport.SetAsLastSibling();
    }

    // 嘗試從單一字串中解析出 cover 路徑、曲名與作者
    // 支援常見分隔符號：'|'、';'、"\n"、" - "。若其中某一欄看起來像 Resources 路徑 (包含 '/'), 會視為 cover 路徑，並嘗試 Resources.Load 檢查存在性。
    private bool TryParseSongTitleString(string src, out string coverPath, out string title, out string author)
    {
        coverPath = null; title = null; author = null;
        if (string.IsNullOrWhiteSpace(src)) return false;

        // Normalize delimiters
        var parts = src.Split(new char[] {'|', ';'}, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 1)
        {
            // Try newline or ' - ' split
            if (src.Contains("\n")) parts = src.Split(new string[] {"\n"}, StringSplitOptions.RemoveEmptyEntries);
            else if (src.Contains(" - ")) parts = src.Split(new string[] {" - "}, StringSplitOptions.RemoveEmptyEntries);
        }

        for (int i = 0; i < parts.Length; i++) parts[i] = parts[i].Trim();

        // Heuristics:
        // - If a token contains '/' assume it's a resource path candidate.
        // - If >=3 tokens: [path, title, author]
        // - If 2 tokens: [title, author] or [path, title]
        if (parts.Length >= 3)
        {
            // try detect path token among first two
            if (parts[0].Contains("/")) coverPath = parts[0];
            title = parts[1];
            author = parts[2];
        }
        else if (parts.Length == 2)
        {
            if (parts[0].Contains("/"))
            {
                coverPath = parts[0];
                title = parts[1];
            }
            else
            {
                title = parts[0];
                author = parts[1];
            }
        }
        else if (parts.Length == 1)
        {
            var token = parts[0];
            // if token has slash, consider path; else treat as title
            if (token.Contains("/"))
            {
                coverPath = token;
                // try to infer title from last segment
                int idx = token.LastIndexOf('/');
                if (idx >= 0 && idx + 1 < token.Length) title = token.Substring(idx + 1);
            }
            else
            {
                title = token;
            }
        }

        // Verify coverPath by trying Resources.Load<Texture2D> (without extension)
        if (!string.IsNullOrWhiteSpace(coverPath))
        {
            try
            {
                var tex = Resources.Load<Texture2D>(coverPath);
                if (tex == null)
                {
                    // fallback: if coverPath had extension, strip it and retry
                    var noExt = System.IO.Path.ChangeExtension(coverPath, null);
                    if (!string.Equals(noExt, coverPath, StringComparison.OrdinalIgnoreCase))
                    {
                        tex = Resources.Load<Texture2D>(noExt);
                        if (tex != null) coverPath = noExt;
                    }
                }
                if (tex == null)
                {
                    // if still null, we won't claim success on path
                    coverPath = null;
                }
            }
            catch { coverPath = null; }
        }

        // success if at least title or coverPath parsed
        return !string.IsNullOrWhiteSpace(title) || !string.IsNullOrWhiteSpace(coverPath) || !string.IsNullOrWhiteSpace(author);
    }

    public void LoadBackground(string coverPath, string videoPath)
    {
        // Stop any previous video first to ensure overlays and player state are clean
        StopVideoPlayback();

        bool hasVideo = !string.IsNullOrEmpty(videoPath);
        _videoRequestedForTrackDimmer = hasVideo;
        // Always on, in builds too. Whether a video was even asked for is the
        // first fork of every "the video is missing" investigation, and the rest
        // of this path logs through BuildLogger.Log, which release builds strip.
        Debug.Log($"[Background] LoadBackground hasVideo={hasVideo} " +
            $"video='{videoPath}' cover='{coverPath}'");

        if (hasVideo)
        {
            // When a video is requested, prime the scheduled offset from the selected song metadata.
            scheduledVideoStartOffsetSec = perSongVideoStartOffsetSec;
            if (!string.IsNullOrEmpty(coverPath))
            {
                // Ensure song artwork is still visible even when a video background is used
                LoadBackgroundImage(coverPath, skipVideoStateChanges: true);
                if (videoBackdrop != null)
                {
                    // Mirror the cover onto the backdrop so it shows while waiting for video start
                    videoBackdrop.texture = _lastAssignedTexture != null ? _lastAssignedTexture : songImage?.texture;
                    if (videoBackdrop.texture == null)
                    {
                        videoBackdrop.texture = sBlackTexture;
                        videoBackdrop.color = Color.black;
                    }
                    else
                    {
                        videoBackdrop.color = Color.white;
                    }
                    videoBackdrop.gameObject.SetActive(true);
                }
            }
            // Start video playback and enable overlay
            PlayBackgroundVideo(videoPath);
            AdjustVideoPlayerSize(); // Adjust video size after loading
            SetVideoOverlay(true);
            UpdateTrackDimmer(true, true);
        }
        else if (!string.IsNullOrEmpty(coverPath))
        {
            // Show static cover image and ensure overlay is disabled
            LoadBackgroundImage(coverPath);
            AdjustBackgroundSize(); // Adjust image size after loading
            SetVideoOverlay(false);
            UpdateTrackDimmer(false, true);
        }
        else
        {
            BuildLogger.LogWarning("GameBackgroundManager: Both coverPath and videoPath are empty.");
            // Ensure background is black when nothing to show
            try
            {
                if (backgroundImage != null)
                {
                    backgroundImage.texture = sBlackTexture;
                    backgroundImage.color = Color.black;
                    backgroundImage.gameObject.SetActive(true);
                }
            }
            catch { }
            SetVideoOverlay(false);
            UpdateTrackDimmer(false, true);
        }
    }

    // Called when the song finishes to stop video immediately.
    public void OnSongEnded()
    {
        StopVideoPlayback();
    }

    // Called from song selection to stop any video preview and show only the cover image.
    public void ShowCoverOnlyFromSelection()
    {
        try
        {
            var selector = SongSelectionManager.Instance ?? FindAnyObjectByType<SongSelectionManager>();
            var selected = selector != null ? selector.GetSelectedSong() : null;
            string cover = selected != null ? selected.coverResourcePath : null;

            StopVideoPlayback();

            if (!string.IsNullOrEmpty(cover))
            {
                LoadBackground(cover, null);
            }
            else
            {
                // No cover; ensure background stays clean black
                SetVideoOverlay(false);
                UpdateTrackDimmer(false, true);
            }
        }
        catch
        {
            StopVideoPlayback();
        }
    }

    private float GetTrackDimmerSetting()
    {
        try
        {
            var settings = SettingsManager.Instance;
            if (settings != null)
            {
                return Mathf.Clamp01(settings.TrackVideoDimmer);
            }
        }
        catch { }
        return 0f;
    }

    private void UpdateTrackDimmer(bool videoActive, bool force = false, float? explicitIntensity = null)
    {
        _videoRequestedForTrackDimmer = videoActive;

        if (!videoActive)
        {
            if (_trackDimmerRetryRoutine != null)
            {
                try { StopCoroutine(_trackDimmerRetryRoutine); } catch { }
                _trackDimmerRetryRoutine = null;
            }
            RestoreTrackDimmerImmediate();
            _currentTrackDimmerApplied = 0f;
            return;
        }

        float target = explicitIntensity.HasValue ? Mathf.Clamp01(explicitIntensity.Value) : GetTrackDimmerSetting();
        BuildLogger.Log($"GameBackgroundManager: UpdateTrackDimmer video={videoActive} force={force} requested={target:F3} current={_currentTrackDimmerApplied:F3}");
        if (!force && Mathf.Approximately(target, _currentTrackDimmerApplied)) return;

        if (!EnsureTrackRendererCache())
        {
            BuildLogger.Log("GameBackgroundManager: Track dimmer cache unavailable; scheduling retry or restoring baseline.");
            ScheduleTrackDimmerRetry(target);
            return;
        }

        bool refreshOriginal = target <= 0.0001f;
        ApplyTrackDimmerToCachedRenderers(target, refreshOriginal);
        BuildLogger.Log($"GameBackgroundManager: Applied track dimmer target={target:F3} refreshOriginal={refreshOriginal} entries={_trackRendererEntries.Count}");
        _currentTrackDimmerApplied = target;
    }

    private bool EnsureTrackRendererCache()
    {
        for (int i = _trackRendererEntries.Count - 1; i >= 0; i--)
        {
            if (_trackRendererEntries[i] == null || !_trackRendererEntries[i].IsValid)
            {
                _trackRendererEntries.RemoveAt(i);
            }
        }

        var trackRoot = TryResolveTrackRoot();

        if (trackRoot == null)
        {
            if (!_loggedMissingTrackRoot)
            {
                BuildLogger.LogWarning("GameBackgroundManager: Track dimmer could not locate a track transform. Assign GameManager.trackTransform or name the track object 'Track'.");
                _loggedMissingTrackRoot = true;
            }
            return _trackRendererEntries.Count > 0;
        }

        _loggedMissingTrackRoot = false;

        if (_cachedTrackRoot != trackRoot)
        {
            RestoreTrackDimmerImmediate();
            _trackRendererEntries.Clear();
            _cachedTrackRoot = trackRoot;
            BuildLogger.Log($"GameBackgroundManager: Track dimmer caching new root {GetHierarchyPath(trackRoot)}");
        }

        if (_trackRendererEntries.Count == 0)
        {
            var renderers = trackRoot.GetComponentsInChildren<Renderer>(true);
            BuildLogger.Log($"GameBackgroundManager: Track dimmer discovered {renderers.Length} renderer(s) under {trackRoot.name}");
            foreach (var renderer in renderers)
            {
                if (renderer == null) continue;
                if (!ShouldIncludeRendererForTrackDimmer(renderer, trackRoot))
                {
                    continue;
                }

                if (renderer is SpriteRenderer spriteRenderer)
                {
                    _trackRendererEntries.Add(new TrackRendererEntry(spriteRenderer));
                    BuildLogger.Log($"GameBackgroundManager: Cached SpriteRenderer {GetHierarchyPath(spriteRenderer.transform)}");
                    continue;
                }

                var sharedMats = renderer.sharedMaterials;
                if (sharedMats == null || sharedMats.Length == 0) continue;

                for (int matIndex = 0; matIndex < sharedMats.Length; matIndex++)
                {
                    var sharedMat = sharedMats[matIndex];
                    if (sharedMat == null) continue;

                    var colorStates = new List<TrackRendererEntry.ColorPropertyState>(3);
                    void TryAddProperty(int propertyId, string propertyName)
                    {
                        if (propertyId < 0) return;
                        if (!sharedMat.HasProperty(propertyId)) return;
                        Color baseColor;
                        try { baseColor = sharedMat.GetColor(propertyId); }
                        catch { baseColor = Color.white; }
                        colorStates.Add(new TrackRendererEntry.ColorPropertyState(propertyId, propertyName, baseColor));
                    }

                    // Prioritise URP/Standard property names; allow shader to expose multiple.
                    TryAddProperty(ShaderBaseColorId, "_BaseColor");
                    TryAddProperty(ShaderColorId, "_Color");
                    TryAddProperty(ShaderTintColorId, "_TintColor");

                    if (colorStates.Count == 0) continue;

                    _trackRendererEntries.Add(new TrackRendererEntry(renderer, matIndex, sharedMat, colorStates));
                    var shaderName = sharedMat != null && sharedMat.shader != null ? sharedMat.shader.name : "<null>";
                    BuildLogger.Log($"GameBackgroundManager: Cached Renderer {GetHierarchyPath(renderer.transform)} materialIndex={matIndex} shader={shaderName} properties={string.Join(",", colorStates.ConvertAll(cs => cs.PropertyName ?? cs.PropertyId.ToString()))}");
                }
            }
            BuildLogger.Log($"GameBackgroundManager: Track dimmer cache entries now {_trackRendererEntries.Count}");
        }

        return _trackRendererEntries.Count > 0;
    }

    // Simple bridge for SettingsManager: apply dimmer using current video state (no-op when video inactive).
    public void ApplyTrackDimmerSetting(float dimStrength)
    {
        // Interpret dimStrength as the desired overlay opacity to dim the video.
        videoOverlayOpacity = Mathf.Clamp01(dimStrength);
        if (_videoRequestedForTrackDimmer) SetVideoOverlay(true);
        UpdateTrackDimmer(_videoRequestedForTrackDimmer, true, Mathf.Clamp01(dimStrength));
    }

    private Transform TryResolveTrackRoot()
    {
        var gm = GameManager.Instance ?? FindAnyObjectByType<GameManager>();
        Transform trackRoot = null;

        if (gm != null)
        {
            trackRoot = gm.trackTransform;
            if (trackRoot == null && gm.gameplayRoot != null)
            {
                try
                {
                    trackRoot = gm.gameplayRoot.transform.Find("Track");
                    if (trackRoot != null)
                    {
                        BuildLogger.Log($"GameBackgroundManager: Found track via gameplayRoot: {GetHierarchyPath(trackRoot)}");
                    }
                }
                catch { trackRoot = null; }
            }
            else if (trackRoot != null)
            {
                BuildLogger.Log($"GameBackgroundManager: Using GameManager.trackTransform -> {GetHierarchyPath(trackRoot)}");
            }
        }

        if (trackRoot == null)
        {
            var spawner = FindAnyObjectByType<NoteSpawner>();
            if (spawner != null && spawner.trackTransform != null)
            {
                trackRoot = spawner.trackTransform;
                BuildLogger.Log($"GameBackgroundManager: Falling back to NoteSpawner.trackTransform -> {GetHierarchyPath(trackRoot)}");
            }
        }

        if (trackRoot == null)
        {
            var beatSpawner = FindAnyObjectByType<BeatLineSpawner>();
            if (beatSpawner != null && beatSpawner.trackTransform != null)
            {
                trackRoot = beatSpawner.trackTransform;
                BuildLogger.Log($"GameBackgroundManager: Falling back to BeatLineSpawner.trackTransform -> {GetHierarchyPath(trackRoot)}");
            }
        }

        if (trackRoot == null)
        {
            try
            {
                var trackObj = GameObject.Find("Track");
                if (trackObj != null)
                {
                    trackRoot = trackObj.transform;
                    BuildLogger.Log($"GameBackgroundManager: Found track via GameObject.Find -> {GetHierarchyPath(trackRoot)}");
                }
            }
            catch { trackRoot = null; }
        }

        return trackRoot;
    }

    private static readonly string[] TrackDimmerExcludeKeywords =
    {
        "note",
        "judge",
        "hit",
        "effect",
        "particle",
        "spark",
        "trail",
        "tail"
    };

    private static readonly string[] TrackDimmerIncludeKeywords =
    {
        "track",
        "floor",
        "lane",
        "board",
        "surface"
    };

    private bool ShouldIncludeRendererForTrackDimmer(Renderer renderer, Transform trackRoot)
    {
        if (renderer == null || trackRoot == null) return false;

        if (renderer is ParticleSystemRenderer || renderer is TrailRenderer || renderer is LineRenderer)
        {
            return false;
        }

        var t = renderer.transform;
        if (t == null) return false;
        if (!t.IsChildOf(trackRoot))
        {
            return false;
        }

        string path = GetHierarchyPath(t);
        if (!string.IsNullOrEmpty(path))
        {
            string lower = path.ToLowerInvariant();
            foreach (var keyword in TrackDimmerExcludeKeywords)
            {
                if (lower.Contains(keyword))
                {
                    return false;
                }
            }
        }

        // Include the track root itself
        if (t == trackRoot)
        {
            return true;
        }

        // Allow any descendant under the track root (not just direct children)
        // as long as the object name suggests it is part of the visible track surface.
        if (!t.IsChildOf(trackRoot))
        {
            return false;
        }

        return HasRenderableSurface(t.name);
    }

    private bool HasRenderableSurface(string objectName)
    {
        if (string.IsNullOrEmpty(objectName)) return false;

        string lower = objectName.ToLowerInvariant();
        foreach (var keyword in TrackDimmerIncludeKeywords)
        {
            if (lower.Contains(keyword))
            {
                return true;
            }
        }

        return false;
    }

    private void ApplyTrackDimmerToCachedRenderers(float intensity, bool refreshOriginalWhenZero)
    {
        for (int i = _trackRendererEntries.Count - 1; i >= 0; i--)
        {
            var entry = _trackRendererEntries[i];
            if (entry == null || !entry.IsValid)
            {
                _trackRendererEntries.RemoveAt(i);
                continue;
            }

            entry.Apply(intensity, refreshOriginalWhenZero && intensity <= 0.0001f);
            entry.LogState(i, intensity);
        }

        ScheduleTrackDimmerVerification(intensity);
    }

    private void ScheduleTrackDimmerVerification(float targetIntensity)
    {
        if (!isActiveAndEnabled) return;
        if (_trackDimmerVerifyRoutine != null)
        {
            try { StopCoroutine(_trackDimmerVerifyRoutine); } catch { }
            _trackDimmerVerifyRoutine = null;
        }
        _trackDimmerVerifyRoutine = StartCoroutine(VerifyTrackDimmerNextFrame(targetIntensity));
    }

    private IEnumerator VerifyTrackDimmerNextFrame(float targetIntensity)
    {
        yield return null;
        if (_trackRendererEntries.Count == 0)
        {
            BuildLogger.Log("GameBackgroundManager: VerifyTrackDimmerNextFrame -> no entries to inspect");
            _trackDimmerVerifyRoutine = null;
            yield break;
        }

        BuildLogger.Log($"GameBackgroundManager: VerifyTrackDimmerNextFrame target={targetIntensity:F3} entries={_trackRendererEntries.Count}");

        for (int i = 0; i < _trackRendererEntries.Count; i++)
        {
            var entry = _trackRendererEntries[i];
            if (entry == null || !entry.IsValid) continue;

            string rendererName = entry.Renderer != null ? entry.Renderer.name : "<null>";
            string spriteName = entry.SpriteRenderer != null ? entry.SpriteRenderer.name : "<null>";
            float spriteAlpha = entry.SpriteRenderer != null ? entry.SpriteRenderer.color.a : -1f;

            if (entry.SpriteRenderer != null)
            {
                BuildLogger.Log($"GameBackgroundManager: verify entry[{i}] renderer={rendererName} sprite={spriteName} spriteAlpha={spriteAlpha:F3} target={targetIntensity:F3} (SpriteRenderer)");
                continue;
            }

            if (entry.Renderer == null || !entry.HasMaterialProperties) continue;

            var pb = entry.PropertyBlock ?? new MaterialPropertyBlock();
            entry.PropertyBlock = pb;
            try
            {
                entry.Renderer.GetPropertyBlock(pb, entry.MaterialIndex);
            }
            catch { }

            Material sharedMat = null;
            try
            {
                var sharedMats = entry.Renderer.sharedMaterials;
                if (sharedMats != null && entry.MaterialIndex >= 0 && entry.MaterialIndex < sharedMats.Length)
                {
                    sharedMat = sharedMats[entry.MaterialIndex];
                }
            }
            catch { sharedMat = null; }

            foreach (var slot in entry.ColorProperties)
            {
                if (slot == null) continue;

                string propertyLabel = slot.PropertyName ?? slot.PropertyId.ToString();

                Color blockColor = Color.clear;
                bool blockAvailable = false;
                if (pb != null)
                {
                    try
                    {
                        blockColor = pb.GetColor(slot.PropertyId);
                        blockAvailable = true;
                    }
                    catch { blockAvailable = false; }
                }

                float sharedAlpha = -1f;
                if (sharedMat != null)
                {
                    try
                    {
                        if (sharedMat.HasProperty(slot.PropertyId))
                        {
                            sharedAlpha = sharedMat.GetColor(slot.PropertyId).a;
                        }
                    }
                    catch { sharedAlpha = -1f; }
                }

                string blockText = blockAvailable ? blockColor.ToString() : "<none>";
                string sharedText = sharedAlpha >= 0f ? sharedAlpha.ToString("F3") : "<n/a>";

                BuildLogger.Log($"GameBackgroundManager: verify entry[{i}] renderer={rendererName} sprite={spriteName} spriteAlpha={spriteAlpha:F3} materialIndex={entry.MaterialIndex} property={propertyLabel} blockColor={blockText} sharedAlpha={sharedText} origAlpha={slot.OriginalColor.a:F3} target={targetIntensity:F3}");
            }
        }

        _trackDimmerVerifyRoutine = null;
    }

    private void RestoreTrackDimmerImmediate()
    {
        if (_trackRendererEntries.Count == 0) return;
        for (int i = _trackRendererEntries.Count - 1; i >= 0; i--)
        {
            var entry = _trackRendererEntries[i];
            if (entry == null || !entry.IsValid)
            {
                _trackRendererEntries.RemoveAt(i);
                continue;
            }
            entry.Apply(0f, true);
        }
        _currentTrackDimmerApplied = 0f;
    }

    private void ScheduleTrackDimmerRetry(float targetIntensity)
    {
        if (_trackDimmerRetryRoutine != null) return;
        _trackDimmerRetryRoutine = StartCoroutine(RetryApplyTrackDimmer(targetIntensity));
    }

    private IEnumerator RetryApplyTrackDimmer(float targetIntensity)
    {
        targetIntensity = Mathf.Clamp01(targetIntensity);
        const int attempts = 10;
        for (int i = 0; i < attempts; i++)
        {
            yield return null;
            if (EnsureTrackRendererCache())
            {
                bool refreshOriginal = targetIntensity <= 0.0001f;
                ApplyTrackDimmerToCachedRenderers(targetIntensity, refreshOriginal);
                _currentTrackDimmerApplied = targetIntensity;
                _trackDimmerRetryRoutine = null;
                yield break;
            }
        }

        _trackDimmerRetryRoutine = null;
    }

    private sealed class TrackRendererEntry
    {
        public sealed class ColorPropertyState
        {
            public int PropertyId { get; }
            public string PropertyName { get; }
            public Color OriginalColor;

            public ColorPropertyState(int propertyId, string propertyName, Color originalColor)
            {
                PropertyId = propertyId;
                PropertyName = propertyName;
                OriginalColor = originalColor;
            }
        }

        public Renderer Renderer;
        public SpriteRenderer SpriteRenderer;
        public int MaterialIndex = -1;
        public MaterialPropertyBlock PropertyBlock;

        public Color SpriteOriginalColor;

        private readonly List<ColorPropertyState> _colorProperties;
        public IReadOnlyList<ColorPropertyState> ColorProperties => _colorProperties;
        public bool HasMaterialProperties => _colorProperties != null && _colorProperties.Count > 0;
        public int PrimaryPropertyId => HasMaterialProperties ? _colorProperties[0].PropertyId : -1;

        private Material _originalSharedMaterial;
        private Material _transparentMaterial;
        private bool _transparentMaterialApplied;
        private int _originalRenderQueue = -1;

        public TrackRendererEntry(SpriteRenderer spriteRenderer)
        {
            Renderer = spriteRenderer;
            SpriteRenderer = spriteRenderer;
            SpriteOriginalColor = spriteRenderer != null ? spriteRenderer.color : Color.white;
            _colorProperties = null;
        }

        public TrackRendererEntry(Renderer renderer, int materialIndex, Material sharedMaterial, List<ColorPropertyState> colorStates)
        {
            Renderer = renderer;
            MaterialIndex = Mathf.Max(materialIndex, 0);
            _colorProperties = colorStates != null ? new List<ColorPropertyState>(colorStates.Count) : new List<ColorPropertyState>();
            _originalSharedMaterial = sharedMaterial;
            _originalRenderQueue = sharedMaterial != null ? sharedMaterial.renderQueue : -1;

            if (colorStates != null)
            {
                foreach (var state in colorStates)
                {
                    if (state == null || state.PropertyId < 0) continue;
                    // Clone the state so cached originals remain stable even if the source list is reused
                    _colorProperties.Add(new ColorPropertyState(state.PropertyId, state.PropertyName, state.OriginalColor));
                }
            }

            if (Renderer != null && HasMaterialProperties)
            {
                try
                {
                    PropertyBlock = new MaterialPropertyBlock();
                    Renderer.GetPropertyBlock(PropertyBlock, MaterialIndex);
                    if (PropertyBlock == null)
                    {
                        PropertyBlock = new MaterialPropertyBlock();
                    }

                    if (sharedMaterial != null)
                    {
                        foreach (var slot in _colorProperties)
                        {
                            try
                            {
                                PropertyBlock.SetColor(slot.PropertyId, slot.OriginalColor);
                            }
                            catch { }
                        }
                    }

                    Renderer.SetPropertyBlock(PropertyBlock, MaterialIndex);
                }
                catch { }
            }
        }

        public bool IsValid => Renderer != null && (SpriteRenderer != null || HasMaterialProperties);

        public void Apply(float intensity, bool refreshOriginal)
        {
            intensity = Mathf.Clamp01(intensity);

            if (SpriteRenderer != null)
            {
                if (intensity <= 0f)
                {
                    SpriteRenderer.color = SpriteOriginalColor;
                    if (refreshOriginal)
                    {
                        SpriteOriginalColor = SpriteRenderer.color;
                    }
                }
                else
                {
                    Color dimmedColor = SpriteOriginalColor;
                    float brightness = Mathf.Lerp(1f, 0.22f, intensity);
                    dimmedColor.r *= brightness;
                    dimmedColor.g *= brightness;
                    dimmedColor.b *= brightness;
                    dimmedColor.a = SpriteOriginalColor.a;
                    SpriteRenderer.color = dimmedColor;
                }
                return;
            }

            if (Renderer == null || !HasMaterialProperties) return;

            // The track is a solid gameplay surface. Video dimming must lower
            // its brightness rather than convert it to a transparent material.
            // Otherwise the marble texture disappears as soon as video mode is active.
            RestoreOriginalMaterial();

            PropertyBlock ??= new MaterialPropertyBlock();

            Renderer.GetPropertyBlock(PropertyBlock, MaterialIndex);
            if (PropertyBlock == null)
            {
                PropertyBlock = new MaterialPropertyBlock();
                Renderer.GetPropertyBlock(PropertyBlock, MaterialIndex);
            }

            if (refreshOriginal)
            {
                try
                {
                    var sharedMats = Renderer.sharedMaterials;
                    if (sharedMats != null && MaterialIndex >= 0 && MaterialIndex < sharedMats.Length)
                    {
                        var sharedMat = sharedMats[MaterialIndex];
                        if (sharedMat != null)
                        {
                            foreach (var slot in _colorProperties)
                            {
                                try
                                {
                                    if (sharedMat.HasProperty(slot.PropertyId))
                                    {
                                        slot.OriginalColor = sharedMat.GetColor(slot.PropertyId);
                                    }
                                }
                                catch { }
                            }
                        }
                    }
                }
                catch { }
            }

            foreach (var slot in _colorProperties)
            {
                Color targetColor = slot.OriginalColor;
                float brightness = Mathf.Lerp(1f, 0.22f, intensity);
                targetColor.r *= brightness;
                targetColor.g *= brightness;
                targetColor.b *= brightness;
                targetColor.a = slot.OriginalColor.a;
                try
                {
                    PropertyBlock.SetColor(slot.PropertyId, targetColor);
                }
                catch { }
            }

            try
            {
                Renderer.SetPropertyBlock(PropertyBlock, MaterialIndex);
            }
            catch { }
        }

        private void UpdateMaterialTransparency(float intensity)
        {
            bool needsTransparent = intensity > 0.001f;
            if (needsTransparent)
            {
                ActivateTransparentMaterial();
            }
            else
            {
                RestoreOriginalMaterial();
            }
        }

        private void ActivateTransparentMaterial()
        {
            if (Renderer == null) return;
            if (_transparentMaterialApplied && _transparentMaterial != null) return;

            Material sharedMat = null;
            try
            {
                var sharedMats = Renderer.sharedMaterials;
                if (sharedMats == null || MaterialIndex < 0 || MaterialIndex >= sharedMats.Length)
                {
                    return;
                }

                sharedMat = sharedMats[MaterialIndex];
                if (_originalSharedMaterial == null)
                {
                    _originalSharedMaterial = sharedMat;
                }
            }
            catch
            {
                return;
            }

            if (sharedMat == null && _originalSharedMaterial == null)
            {
                return;
            }

            if (_transparentMaterial == null)
            {
                var source = sharedMat != null ? sharedMat : _originalSharedMaterial;
                if (source == null) return;
                _transparentMaterial = new Material(source)
                {
                    name = source.name + " (TrackDimmer)"
                };
                ConfigureMaterialForTransparency(_transparentMaterial);
                if (_originalRenderQueue >= 0)
                {
                    _transparentMaterial.renderQueue = _originalRenderQueue;
                }
            }

            try
            {
                var sharedMats = Renderer.sharedMaterials;
                if (sharedMats == null || MaterialIndex < 0 || MaterialIndex >= sharedMats.Length) return;
                if (ReferenceEquals(sharedMats[MaterialIndex], _transparentMaterial))
                {
                    _transparentMaterialApplied = true;
                    return;
                }

                var newMats = (Material[])sharedMats.Clone();
                newMats[MaterialIndex] = _transparentMaterial;
                Renderer.sharedMaterials = newMats;
                _transparentMaterialApplied = true;
            }
            catch { }
        }

        private void RestoreOriginalMaterial()
        {
            if (!_transparentMaterialApplied) return;
            if (Renderer == null) return;

            try
            {
                var sharedMats = Renderer.sharedMaterials;
                if (sharedMats != null && MaterialIndex >= 0 && MaterialIndex < sharedMats.Length)
                {
                    var newMats = (Material[])sharedMats.Clone();
                    newMats[MaterialIndex] = _originalSharedMaterial != null ? _originalSharedMaterial : sharedMats[MaterialIndex];
                    Renderer.sharedMaterials = newMats;
                }
            }
            catch { }

            if (_transparentMaterial != null)
            {
                try { UnityEngine.Object.Destroy(_transparentMaterial); }
                catch { }
            }

            _transparentMaterial = null;
            _transparentMaterialApplied = false;
        }

        private void ConfigureMaterialForTransparency(Material material)
        {
            if (material == null) return;

            try
            {
                material.SetOverrideTag("RenderType", "Transparent");
                material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;

                if (material.HasFloat("_Surface"))
                {
                    material.SetFloat("_Surface", 1f); // Transparent
                    material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
                    material.DisableKeyword("_SURFACE_TYPE_OPAQUE");
                }

                if (material.HasFloat("_Blend")) material.SetFloat("_Blend", 0f);
                if (material.HasFloat("_AlphaClip")) material.SetFloat("_AlphaClip", 0f);
                if (material.HasFloat("_Mode")) material.SetFloat("_Mode", 3f); // Standard shader transparent

                material.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
                material.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
                if (material.HasInt("_SrcBlendAlpha")) material.SetInt("_SrcBlendAlpha", (int)UnityEngine.Rendering.BlendMode.One);
                if (material.HasInt("_DstBlendAlpha")) material.SetInt("_DstBlendAlpha", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);

                if (material.HasFloat("_ZWrite")) material.SetFloat("_ZWrite", 0f);

                material.DisableKeyword("_ALPHATEST_ON");
                material.DisableKeyword("_ALPHAPREMULTIPLY_ON");
                material.EnableKeyword("_ALPHABLEND_ON");
            }
            catch { }
        }

        public void LogState(int index, float intensity)
        {
            try
            {
                string rendererName = Renderer != null ? Renderer.name : "<null>";
                string spriteName = SpriteRenderer != null ? SpriteRenderer.name : "<null>";
                float spriteAlpha = SpriteRenderer != null ? SpriteRenderer.color.a : -1f;

                List<string> propertySummaries = null;
                bool transparentActive = _transparentMaterialApplied;
                if (Renderer != null && HasMaterialProperties)
                {
                    propertySummaries = new List<string>(_colorProperties.Count);
                    Material sharedMat = null;
                    try
                    {
                        var sharedMats = Renderer.sharedMaterials;
                        if (sharedMats != null && MaterialIndex >= 0 && MaterialIndex < sharedMats.Length)
                        {
                            sharedMat = sharedMats[MaterialIndex];
                        }
                    }
                    catch { sharedMat = null; }

                    try
                    {
                        PropertyBlock ??= new MaterialPropertyBlock();
                        Renderer.GetPropertyBlock(PropertyBlock, MaterialIndex);
                    }
                    catch { }

                    foreach (var slot in _colorProperties)
                    {
                        string propertyLabel = slot.PropertyName ?? slot.PropertyId.ToString();
                        float sharedAlpha = -1f;
                        if (sharedMat != null)
                        {
                            try
                            {
                                if (sharedMat.HasProperty(slot.PropertyId))
                                {
                                    sharedAlpha = sharedMat.GetColor(slot.PropertyId).a;
                                }
                            }
                            catch { sharedAlpha = -1f; }
                        }

                        string blockInfo = "<none>";
                        if (PropertyBlock != null)
                        {
                            try
                            {
                                var blockColor = PropertyBlock.GetColor(slot.PropertyId);
                                blockInfo = blockColor.ToString();
                            }
                            catch { blockInfo = "<error>"; }
                        }

                        propertySummaries.Add($"{propertyLabel}:orig={slot.OriginalColor.a:F3} block={blockInfo} sharedAlpha={(sharedAlpha >= 0f ? sharedAlpha.ToString("F3") : "<n/a>")}");
                    }
                }

                string propertySummaryText = propertySummaries != null && propertySummaries.Count > 0
                    ? string.Join(" | ", propertySummaries)
                    : "<none>";

                BuildLogger.Log($"GameBackgroundManager: entry[{index}] renderer={rendererName} sprite={spriteName} spriteAlpha={spriteAlpha:F3} intensity={intensity:F3} matIndex={MaterialIndex} transparent={transparentActive} props={propertySummaryText}");
            }
            catch { }
        }
    }

    // Helper to get the full hierarchy path for nicer diagnostics
    private string GetHierarchyPath(Transform t)
    {
        if (t == null) return "<null>";
        string path = t.name;
        var cur = t;
        while (cur.parent != null)
        {
            cur = cur.parent;
            path = cur.name + "/" + path;
        }
        return path;
    }

}
