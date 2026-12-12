using System;
using UnityEngine;

/// <summary>
/// Establishes a high-refresh gameplay cap before the first scene loads.
/// </summary>
public static class DisplaySync
{
    private const int GameplayTargetFrameRate = 120;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Init()
    {
        // Present at the monitor cadence. A forced unsynchronised 120 FPS cap
        // produces an uneven 5:6 / 8:11 cadence on 144/165 Hz displays; long
        // horizontal beat lines make that mismatch look like severe stutter.
        double refreshValue = Screen.currentResolution.refreshRateRatio.value;
        int nativeRefresh = refreshValue > 1.0
            ? Mathf.RoundToInt((float)refreshValue)
            : GameplayTargetFrameRate;
        // 上限只由 PerformanceSettings 決定，這裡先給預設那一格（跟著螢幕）；玩家
        // 自己選的那一格晚一點由 SettingsManager 套上來。走同一條路是為了讓「垂直
        // 同步沒生效就退到 targetFrameRate」那道後備對兩邊都成立 ——
        // 見 PerformanceSettings.ReportVSyncIgnored。
        PerformanceSettings.ApplyFrameCap(PerformanceSettings.FrameCapDisplay);
        Debug.Log($"[Display Sync] vSync={QualitySettings.vSyncCount} native={nativeRefresh}Hz " +
            $"target={Application.targetFrameRate} cap={PerformanceSettings.EffectiveCapFps}fps");

        MatchNativeResolution();

        // Keep a very small release-build frame-pacing sample. It performs no
        // hierarchy searches and emits only one line every 15 seconds, allowing
        // standalone Player.log to distinguish CPU/GC stalls from visual timing.
        var diagnostics = new GameObject("FramePacingProbe");
        UnityEngine.Object.DontDestroyOnLoad(diagnostics);
        diagnostics.hideFlags = HideFlags.HideInHierarchy;
        diagnostics.AddComponent<FramePacingProbe>();
        diagnostics.AddComponent<VSyncWatchdog>();
    }

    /// <summary>
    /// 用螢幕自己的解析度開，而不是上一次存下來的那個。
    /// </summary>
    /// <remarks>
    /// **為什麼需要這一段。** Unity 會把解析度記在登錄檔（Screenmanager Resolution
    /// Width/Height），而那一筆一旦被寫過就永遠優先於專案設定裡的「使用原生解析
    /// 度」。它可能來自很久以前的一次執行、來自 Editor 的 Game 視窗、或別台機器
    /// 的設定被帶過來 —— 玩家從來沒有選過 1280x720，但它會一直用 1280x720 開，
    /// 然後在 2K 螢幕上被放大成一片糊。
    ///
    /// **不能用 Screen.currentResolution 當來源。** 在無邊框全螢幕底下它回報的是
    /// 目前的**算圖**解析度，不是螢幕的 —— 拿它去比對永遠相等，這一段就成了空
    /// 轉。這正是第一版沒有生效的原因。
    ///
    /// 真正問螢幕的是 <c>Display.main.systemWidth/systemHeight</c>。再退一步是
    /// <c>Screen.resolutions</c> 的最後一筆（那份清單是遞增排序的全螢幕模式清
    /// 單），最後才輪到 currentResolution。
    ///
    /// **為什麼不做成設定項。** 這個遊戲的判定和視覺都綁在螢幕的更新率與像素上，
    /// 而玩家要的永遠是「和我的螢幕一樣」。與其給一個選項讓他去發現自己被設成
    /// 720p，不如直接用對的那一個。
    ///
    /// 全螢幕模式不碰：那是玩家可能真的會有偏好的東西（有人要視窗化開兩個螢幕）。
    /// </remarks>
    private static void MatchNativeResolution()
    {
        try
        {
            int width = 0;
            int height = 0;
            string source = "none";

            if (Display.main != null
                && Display.main.systemWidth > 0 && Display.main.systemHeight > 0)
            {
                width = Display.main.systemWidth;
                height = Display.main.systemHeight;
                source = "Display.main";
            }

            // Screen.resolutions 只在問不到螢幕的時候才用。它列的是「顯示卡肯送出的
            // 模式」，不是螢幕本身的像素：開了 NVIDIA DSR、或螢幕收得下 4K 訊號時，
            // 清單裡會有 3840x2160。以前拿「最大的那一筆」，在 1080p 螢幕上就用 4K
            // 算圖再縮回去 —— 每格四倍像素，而且 4K 模式最高只有 60Hz。
            Resolution[] modes = Screen.resolutions;
            if (width <= 0 && modes != null && modes.Length > 0)
            {
                Resolution largest = modes[modes.Length - 1];
                // 清單是遞增的，但不保證，所以還是掃一遍。
                for (int i = 0; i < modes.Length; i++)
                {
                    if ((long)modes[i].width * modes[i].height
                        > (long)largest.width * largest.height) largest = modes[i];
                }
                if ((long)largest.width * largest.height > (long)width * height)
                {
                    width = largest.width;
                    height = largest.height;
                    source = "Screen.resolutions";
                }
            }

            if (width <= 0 || height <= 0)
            {
                width = Screen.currentResolution.width;
                height = Screen.currentResolution.height;
                source = "currentResolution";
            }

            Debug.Log($"[Display Sync] window={Screen.width}x{Screen.height} "
                + $"current={Screen.currentResolution.width}x{Screen.currentResolution.height} "
                + $"display={(Display.main != null ? Display.main.systemWidth : 0)}"
                + $"x{(Display.main != null ? Display.main.systemHeight : 0)} "
                + $"modes={(modes != null ? modes.Length : 0)} "
                + $"mode={Screen.fullScreenMode} -> {width}x{height} via {source}");

            if (width <= 0 || height <= 0) return;
            if (Screen.width == width && Screen.height == height) return;

            Screen.SetResolution(width, height, Screen.fullScreenMode,
                Screen.currentResolution.refreshRateRatio);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[Display Sync] could not match the native resolution: {ex.Message}");
        }
    }
}

internal sealed class FramePacingProbe : MonoBehaviour
{
    private const float ReportInterval = 15f;
    private bool tracking;
    private int frames;
    private int over120Budget;
    private int over60Budget;
    private int over30Budget;
    private float elapsed;
    private float maxFrameMs;
    private int gc0AtStart;
    private GameManager cachedGameManager;
    private float nextManagerLookup;
    private float maxVisualClockDeltaMs;

    private void Update()
    {
        using var _hp = HitchProbe.Measure("dispSync");
        if (cachedGameManager == null && Time.unscaledTime >= nextManagerLookup)
        {
            cachedGameManager = GameManager.Instance;
            nextManagerLookup = Time.unscaledTime + 1f;
        }
        Conductor conductor = cachedGameManager != null ? cachedGameManager.Conductor : null;
        bool gameplayActive = conductor != null && conductor.isActive && Time.timeScale > 0f;
        if (!gameplayActive)
        {
            if (tracking) Report("end");
            tracking = false;
            return;
        }

        if (!tracking)
        {
            tracking = true;
            ResetSample();
        }

        float dt = Time.unscaledDeltaTime;
        if (dt <= 0f || dt > 0.5f) return;
        frames++;
        elapsed += dt;
        float ms = dt * 1000f;
        if (ms > maxFrameMs) maxFrameMs = ms;
        if (ms > 8.75f) over120Budget++;
        if (ms > 17.25f) over60Budget++;
        if (ms > 34f) over30Budget++;
        float visualDelta = Mathf.Abs(conductor.RenderJudgmentDeltaMs);
        if (visualDelta > maxVisualClockDeltaMs) maxVisualClockDeltaMs = visualDelta;

        if (elapsed >= ReportInterval)
            Report("interval");
    }

    private void ResetSample()
    {
        frames = 0;
        elapsed = 0f;
        maxFrameMs = 0f;
        over120Budget = 0;
        over60Budget = 0;
        over30Budget = 0;
        gc0AtStart = GC.CollectionCount(0);
        maxVisualClockDeltaMs = 0f;
    }

    private void Report(string reason)
    {
        if (frames > 0 && elapsed > 0f)
        {
            float averageFps = frames / elapsed;
            int gc0 = GC.CollectionCount(0) - gc0AtStart;
            Debug.Log($"[Frame Pacing] {reason} avg={averageFps:F1}fps max={maxFrameMs:F1}ms " +
                $">8.75ms={over120Budget}/{frames} >17.25ms={over60Budget} >34ms={over30Budget} " +
                $"gc0={gc0} visualDeltaMax={maxVisualClockDeltaMs:F2}ms");
        }
        ResetSample();
    }
}

/// <summary>
/// 看垂直同步到底有沒有生效；沒有的話叫 PerformanceSettings 換一道上限。
/// </summary>
/// <remarks>
/// **沒有 API 可以問。** <c>QualitySettings.vSyncCount</c> 是「我們要求了什麼」，
/// 不是「驅動照做了沒」—— 顯卡控制台裡的「垂直同步：關閉」會直接覆蓋應用程式的
/// 要求，而 Unity 這一側完全看不出來。唯一問得到的地方是實際幀率：量到的幀數明顯
/// 超過「刷新率 ÷ vSyncCount」就只有一個解釋。
///
/// 門檻放到 1.25 倍、而且要連續兩秒：驅動真的關掉時幀率是往上衝好幾倍（144 Hz 的
/// 螢幕上常見三四百），不會卡在 1.1 倍這種模糊地帶。往上誤判的代價也不大
/// （vSyncCount=0 ＋ targetFrameRate 等於同一個上限），但誤判會印一行警告，所以
/// 還是留足餘裕。
///
/// 下定論之後就停住，不再量。設定頁改過上限會讓 <c>FrameCapGeneration</c> 變動，
/// 那時重新量一輪 —— 玩家從「跟螢幕」改成 30 fps 的時候，這才是上限第一次真的
/// 會不會生效的時刻。沒有掛 HitchProbe：下定論之前每幀是幾個浮點運算，之後是一次
/// 整數比較，掛一支探針比它本身貴。
/// </remarks>
internal sealed class VSyncWatchdog : MonoBehaviour
{
    /// <summary>一輪量多久。</summary>
    private const float WindowSeconds = 2f;
    /// <summary>超過上限這個倍數才算「垂直同步沒生效」。</summary>
    private const float OvershootShare = 1.25f;
    /// <summary>一輪至少要這麼多幀才算數（30 fps 上限時兩秒也只有 60 幀）。</summary>
    private const int MinSamples = 30;
    /// <summary>連續這麼多輪都正常就不用再看了。</summary>
    private const int CleanWindowsBeforeGivingUp = 5;
    /// <summary>剛改過上限的這段時間不算：引擎要幾幀才穩定下來。</summary>
    private const float SettleSeconds = 1f;

    private float elapsed;
    private int frames;
    private int cleanWindows;
    private int generation = -1;
    private float settledAt;
    private bool done;

    private void Update()
    {
        if (generation != PerformanceSettings.FrameCapGeneration)
        {
            generation = PerformanceSettings.FrameCapGeneration;
            cleanWindows = 0;
            done = false;
            elapsed = 0f;
            frames = 0;
            settledAt = Time.unscaledTime + SettleSeconds;
        }
        if (done) return;
        if (Application.isMobilePlatform || PerformanceSettings.VSyncIgnored)
        {
            // 手機上 vSyncCount 本來就被忽略、上限本來就走 targetFrameRate；
            // 已經下過定論的也不用再看。
            done = true;
            enabled = false;
            return;
        }
        if (Time.unscaledTime < settledAt) return;

        float dt = Time.unscaledDeltaTime;
        // 載入、alt-tab、斷點那幾幀不算（太慢的幀只會把平均往下拉，不會造成誤判，
        // 但會讓一輪的長度失去意義）。
        if (dt <= 0.00002f || dt > 0.05f) return;
        frames++;
        elapsed += dt;
        if (elapsed < WindowSeconds || frames < MinSamples) return;

        float fps = frames / elapsed;
        int cap = PerformanceSettings.EffectiveCapFps;
        if (cap > 0 && fps > cap * OvershootShare)
        {
            PerformanceSettings.ReportVSyncIgnored(fps);
            done = true;
            enabled = false;
            return;
        }

        elapsed = 0f;
        frames = 0;
        if (++cleanWindows >= CleanWindowsBeforeGivingUp) done = true;
    }
}
