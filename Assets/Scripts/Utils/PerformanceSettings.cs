using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

/// <summary>
/// 玩家可調的效能選項：幀率上限、渲染解析度、光暈品質、鋼琴同時發聲數。
/// </summary>
/// <remarks>
/// 值存在 <see cref="SettingsManager"/>，這裡只負責「把值套到引擎上」。
/// 未設定（-1）時用平台預設：桌機照原本的行為（跟螢幕、全解析度、高品質光暈、
/// 全部聲部），手機／平板保守一點（60 fps、一般光暈、128 聲部）——
/// 玩家覺得機器跑得動再往上調。
/// </remarks>
public static class PerformanceSettings
{
    // ── 幀率上限 ───────────────────────────────────────────────────────
    public const int FrameCap30 = 0;
    public const int FrameCap60 = 1;
    public const int FrameCapDisplay = 2;
    public static int DefaultFrameCap => Application.isMobilePlatform ? FrameCap60 : FrameCapDisplay;

    // ── 光暈 ───────────────────────────────────────────────────────────
    public const int BloomOff = 0;
    public const int BloomNormal = 1;
    public const int BloomHigh = 2;
    public static int DefaultBloom => Application.isMobilePlatform ? BloomNormal : BloomHigh;

    // ── 渲染解析度 ─────────────────────────────────────────────────────
    public const float MinRenderScale = 0.5f;
    public const float MaxRenderScale = 1f;
    public static float DefaultRenderScale => 1f;

    // ── 鋼琴發聲數 ─────────────────────────────────────────────────────
    /// <summary>選項對應的聲部數；最後一格 0 ＝ 不設上限（用整個聲部池）。</summary>
    public static readonly int[] VoiceOptions = { 32, 64, 128, 0 };
    public static int DefaultVoiceOption => Application.isMobilePlatform ? 2 : 3;

    public static void Apply(int frameCap, float renderScale, int bloom, int voiceOption)
    {
        ApplyFrameCap(frameCap);
        ApplyRenderScale(renderScale);
        ApplyBloom(bloom);
        ApplyVoiceLimit(voiceOption);
    }

    /// <summary>玩家選的那一格。-1 ＝ 還沒套過任何一格。</summary>
    private static int appliedFrameCap = -1;

    /// <summary>算出來的目標幀率，只拿來印訊息。</summary>
    public static int WantedFrameRate { get; private set; }

    /// <summary>
    /// 現在這組設定實際上會讓幀率停在哪裡。
    /// </summary>
    /// <remarks>
    /// 不等於 <see cref="WantedFrameRate"/>：開著垂直同步時真正的上限是
    /// 「刷新率 ÷ vSyncCount」，而 vSyncCount 是整數，所以 144 Hz 選 60 得到的是
    /// 72。<see cref="VSyncWatchdog"/> 要拿這個值來比，拿 WantedFrameRate 比會在
    /// 「讀不到刷新率」的那種機器上誤判成「垂直同步沒生效」。
    ///
    /// **0 ＝ 不知道，看到 0 就不要下定論。** 讀不到刷新率時退路值是 60，於是
    /// vSyncCount 算出來是 1 —— 那其實是「每次刷新都畫」，在 144 Hz 的螢幕上真實
    /// 幀率就是 144。拿 60 去比會得到「超過 1.25 倍」這個結論，然後把一台完全正常
    /// 的機器壓到 60 fps。這一格就是為了那個情況留白的。
    /// </remarks>
    public static int EffectiveCapFps { get; private set; }

    /// <summary>上限每改一次就 +1，讓 watchdog 重新量一輪。</summary>
    public static int FrameCapGeneration { get; private set; }

    /// <summary>已經確認 vSyncCount 沒有被理會。單向，不會再翻回去。</summary>
    public static bool VSyncIgnored { get; private set; }

    public static void ApplyFrameCap(int option)
    {
        appliedFrameCap = option;
        FrameCapGeneration++;
        ApplyCurrentFrameCap();
    }

    /// <summary>
    /// 驅動把垂直同步擋掉了：改用 targetFrameRate 當上限。
    /// </summary>
    /// <remarks>
    /// **為什麼需要這道後備。** 桌機的上限原本**完全**靠 vSyncCount 實作，而 Unity
    /// 的規則是「vSyncCount 不為 0 就不理 targetFrameRate」。於是玩家在顯卡驅動裡
    /// 把垂直同步設成「關閉」（那會覆蓋應用程式的要求）之後，兩道上限同時失效 ——
    /// 幀率跑到幾百，筆電發熱降頻，**降頻之後才是真的會卡**；而設定頁的 30／60 fps
    /// 從此靜靜地沒有任何作用。
    ///
    /// **退到 targetFrameRate 會不會重現那個「不整除的上限讓長拍子線一頓一頓」？**
    /// 不會。那個頓挫的成因是 present 被對齊到刷新邊界、而上限和刷新率不整除
    /// （見 <c>DisplaySync</c> 的註解）。垂直同步沒生效的時候就沒有那個對齊，而且
    /// 預設那一格的目標本來就是螢幕的刷新率，1:1。
    /// </remarks>
    public static void ReportVSyncIgnored(float measuredFps)
    {
        if (VSyncIgnored) return;
        VSyncIgnored = true;
        Debug.LogWarning($"[Frame Cap] 垂直同步沒有生效（量到 {measuredFps:F0} fps，" +
            $"上限應該是 {EffectiveCapFps}）：改用 targetFrameRate={WantedFrameRate} 當上限。");
        ApplyCurrentFrameCap();
    }

    /// <remarks>
    /// 桌機開著垂直同步時 Unity 不理 targetFrameRate，所以上限要用「每幾次刷新
    /// 畫一幀」來做（144 Hz 選 60 會是 72，這是故意的：不整除的上限會讓長拍子線
    /// 一頓一頓，見 DisplaySync）。手機上 vSyncCount 被忽略，只看 targetFrameRate。
    /// </remarks>
    public static void ApplyCurrentFrameCap()
    {
        int option = appliedFrameCap >= 0 ? appliedFrameCap : DefaultFrameCap;
        double refreshValue = Screen.currentResolution.refreshRateRatio.value;
        bool refreshKnown = refreshValue > 1.0;
        int refresh = refreshKnown ? Mathf.RoundToInt((float)refreshValue) : 60;
        int wanted = option == FrameCap30 ? 30 : option == FrameCap60 ? 60 : refresh;
        wanted = Mathf.Min(wanted, Mathf.Max(30, refresh));
        WantedFrameRate = wanted;

        if (Application.isMobilePlatform || VSyncIgnored)
        {
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = wanted;
            // targetFrameRate 不需要知道刷新率，所以這一條路上限是確定的。
            EffectiveCapFps = wanted;
            return;
        }

        int interval = Mathf.Max(1, Mathf.RoundToInt(refresh / (float)wanted));
        QualitySettings.vSyncCount = interval;
        Application.targetFrameRate = Mathf.Max(30, refresh / interval);
        EffectiveCapFps = refreshKnown ? Mathf.Max(1, refresh / interval) : 0;
    }

#if UNITY_EDITOR
    // 在 Editor 裡改 renderScale 會直接寫進 .asset 檔：記住原值，離開 Play 時還回去。
    private static readonly Dictionary<UniversalRenderPipelineAsset, float> editorOriginalScale =
        new Dictionary<UniversalRenderPipelineAsset, float>();
    private static bool editorRestoreHooked;
#endif

    public static void ApplyRenderScale(float scale)
    {
        var asset = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (asset == null) return;
#if UNITY_EDITOR
        if (!editorOriginalScale.ContainsKey(asset)) editorOriginalScale[asset] = asset.renderScale;
        if (!editorRestoreHooked)
        {
            editorRestoreHooked = true;
            Application.quitting += () =>
            {
                foreach (var pair in editorOriginalScale)
                    if (pair.Key != null) pair.Key.renderScale = pair.Value;
                editorOriginalScale.Clear();
            };
        }
#endif
        asset.renderScale = Mathf.Clamp(scale, MinRenderScale, MaxRenderScale);
    }

    /// <remarks>
    /// 用 <c>volume.profile</c>（會複製一份）而不是 <c>sharedProfile</c>：
    /// 改共用的那份在 Editor 裡會寫回 SampleSceneProfile.asset。
    /// </remarks>
    public static void ApplyBloom(int option)
    {
        var volumes = Object.FindObjectsByType<Volume>(FindObjectsInactive.Include);
        foreach (var volume in volumes)
        {
            if (volume == null || volume.sharedProfile == null) continue;
            if (!volume.sharedProfile.Has<Bloom>()) continue;
            if (!volume.profile.TryGet(out Bloom bloom)) continue;
            bloom.active = option != BloomOff;
            bloom.highQualityFiltering.overrideState = true;
            bloom.highQualityFiltering.value = option == BloomHigh;
        }
    }

    public static void ApplyVoiceLimit(int option)
    {
        int index = Mathf.Clamp(option, 0, VoiceOptions.Length - 1);
        PianoVoiceManager.VoiceLimit = VoiceOptions[index];
    }
}
