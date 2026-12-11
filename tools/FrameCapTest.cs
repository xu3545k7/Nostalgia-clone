using System;
using System.Collections.Generic;
using System.Reflection;

// ───────────────────────────────────────────────────────────────────────────
// 幀率上限與「垂直同步沒生效」後備的離線測試。
//
// 和 MidiInputFilterTest 同一招：補一層最小的假 Unity API，把**真正的**
// Assets/Scripts/Utils/PerformanceSettings.cs 和 Assets/Scripts/DisplaySync.cs
// 一起編成 console 程式跑。那兩個檔一個字都沒有改。
//
// 為什麼非這樣不可：VSyncWatchdog 只在「顯卡驅動把垂直同步強制關掉」的機器上才
// 會真的做事，而開發這台不是那種機器。最重要的那條性質是**不要誤判**（誤判會把
// 一台正常的機器從 144 Hz 壓到 60），而那條在正常機器上永遠看不到。
//
// 跑法：bash tools/run_frame_cap_test.sh
// ───────────────────────────────────────────────────────────────────────────

namespace UnityEngine
{
    public class Object
    {
        public static void Destroy(Object o) { }
        public static void DontDestroyOnLoad(Object o) { }
        public static T[] FindObjectsByType<T>(FindObjectsInactive inactive) where T : class
            => new T[0];
    }

    public enum FindObjectsInactive { Exclude, Include }

    public class MonoBehaviour : Object
    {
        public bool enabled = true;
        public bool isActiveAndEnabled = true;
    }

    public enum HideFlags { None = 0, HideInHierarchy = 1 }

    public sealed class GameObject : Object
    {
        private readonly List<MonoBehaviour> parts = new List<MonoBehaviour>();
        public HideFlags hideFlags;
        public string name;
        public GameObject(string n) { name = n; }
        public T AddComponent<T>() where T : MonoBehaviour, new()
        {
            var c = new T();
            parts.Add(c);
            return c;
        }
    }

    public static class Debug
    {
        public static readonly List<string> Lines = new List<string>();
        public static bool Verbose;
        public static void Log(object m) => Keep("log", m);
        public static void LogWarning(object m) => Keep("warn", m);
        public static void LogError(object m) => Keep("error", m);
        private static void Keep(string kind, object m)
        {
            Lines.Add(kind + ": " + m);
            if (Verbose) Console.WriteLine("  [" + kind + "] " + m);
        }
    }

    public static class Mathf
    {
        public static int Max(int a, int b) => a > b ? a : b;
        public static float Max(float a, float b) => a > b ? a : b;
        public static int Min(int a, int b) => a < b ? a : b;
        public static float Min(float a, float b) => a < b ? a : b;
        public static float Abs(float v) => v < 0f ? -v : v;
        public static int Clamp(int v, int lo, int hi) => v < lo ? lo : (v > hi ? hi : v);
        public static float Clamp(float v, float lo, float hi) => v < lo ? lo : (v > hi ? hi : v);
        public static int RoundToInt(float v) => (int)Math.Round((double)v, MidpointRounding.AwayFromZero);
    }

    /// <summary>測試握著時鐘和每幀的長度。</summary>
    public static class Time
    {
        public static float Now;
        public static float Delta = 1f / 144f;
        public static float unscaledTime => Now;
        public static float realtimeSinceStartup => Now;
        public static double realtimeSinceStartupAsDouble => Now;
        public static float unscaledDeltaTime => Delta;
        public static float deltaTime => Delta;
        public static float timeScale = 1f;
    }

    public struct RefreshRate { public double value; }

    public struct Resolution
    {
        public int width;
        public int height;
        public RefreshRate refreshRateRatio;
    }

    public enum FullScreenMode { ExclusiveFullScreen, FullScreenWindow, MaximizedWindow, Windowed }

    /// <summary>測試自己擺一台螢幕。</summary>
    public static class Screen
    {
        public static int width = 2560;
        public static int height = 1440;
        public static Resolution currentResolution;
        public static Resolution[] resolutions = new Resolution[0];
        public static FullScreenMode fullScreenMode = FullScreenMode.Windowed;
        public static void SetResolution(int w, int h, FullScreenMode mode, RefreshRate rate)
        {
            width = w;
            height = h;
            fullScreenMode = mode;
        }

        /// <summary>擺一台 refreshHz 的螢幕；refreshHz &lt;= 1 代表「讀不到刷新率」。</summary>
        public static void Use(int pixelWidth, int pixelHeight, double refreshHz)
        {
            width = pixelWidth;
            height = pixelHeight;
            currentResolution = new Resolution
            {
                width = pixelWidth,
                height = pixelHeight,
                refreshRateRatio = new RefreshRate { value = refreshHz },
            };
        }
    }

    public static class QualitySettings
    {
        public static int vSyncCount = 1;
    }

    public static class Application
    {
        public static int targetFrameRate = -1;
        public static bool isMobilePlatform;
        public static bool isPlaying = true;
        public static event Action quitting;
        public static void RaiseQuitting() => quitting?.Invoke();
    }

    public sealed class Display
    {
        public static Display main = new Display();
        public int systemWidth = 2560;
        public int systemHeight = 1440;
    }

    public class RuntimeInitializeOnLoadMethodAttribute : Attribute
    {
        public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType t) { }
    }

    public enum RuntimeInitializeLoadType { AfterSceneLoad, BeforeSceneLoad }

    public class SerializeField : Attribute { }
    public class RangeAttribute : Attribute { public RangeAttribute(float a, float b) { } }
    public class TooltipAttribute : Attribute { public TooltipAttribute(string t) { } }
    public class DefaultExecutionOrder : Attribute { public DefaultExecutionOrder(int o) { } }
}

namespace UnityEngine.Rendering
{
    public class RenderPipelineAsset { }

    public static class GraphicsSettings
    {
        public static RenderPipelineAsset currentRenderPipeline;
    }

    public sealed class VolumeProfile
    {
        public bool Has<T>() => false;
        public bool TryGet<T>(out T component) { component = default; return false; }
    }

    public sealed class Volume : MonoBehaviour
    {
        public VolumeProfile sharedProfile;
        public VolumeProfile profile;
    }
}

namespace UnityEngine.Rendering.Universal
{
    public sealed class UniversalRenderPipelineAsset : RenderPipelineAsset
    {
        public float renderScale = 1f;
    }

    public sealed class Bloom
    {
        public bool active;
        public BoolParameter highQualityFiltering = new BoolParameter();
    }

    public sealed class BoolParameter
    {
        public bool overrideState;
        public bool value;
    }
}

// ── 專案自己的相依：最小替身 ──────────────────────────────────────────────

public static class PianoVoiceManager
{
    public static int VoiceLimit;
}

public sealed class Conductor
{
    public bool isActive;
    public float RenderJudgmentDeltaMs;
}

public sealed class GameManager
{
    public static GameManager Instance;
    public Conductor Conductor;
}

public static class HitchProbe
{
    public struct Scope : IDisposable { public void Dispose() { } }
    public static Scope Measure(string stage) => new Scope();
}

// ── 測試骨架 ──────────────────────────────────────────────────────────────

internal static class FrameCapTest
{
    private static int passed, failed;

    private static readonly FieldInfo DoneField =
        typeof(VSyncWatchdog).GetField("done", BindingFlags.Instance | BindingFlags.NonPublic);
    private static readonly MethodInfo UpdateM =
        typeof(VSyncWatchdog).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic);

    private static void Section(string name)
    {
        Console.WriteLine();
        Console.WriteLine("── " + name + " ──");
    }

    private static void Check(string what, bool ok, string detail)
    {
        if (ok) { passed++; Console.WriteLine("  PASS  " + what); }
        else
        {
            failed++;
            Console.WriteLine("  FAIL  " + what + (detail.Length > 0 ? "   → " + detail : ""));
        }
    }

    /// <summary>重新開一台機器：擺好螢幕、把 PerformanceSettings 的靜態狀態清掉。</summary>
    private static void Boot(int refreshHz, int frameCapOption, bool mobile = false)
    {
        UnityEngine.Screen.Use(2560, 1440, refreshHz);
        UnityEngine.Application.isMobilePlatform = mobile;
        UnityEngine.Application.targetFrameRate = -1;
        UnityEngine.QualitySettings.vSyncCount = 1;
        UnityEngine.Time.Now = 0f;
        UnityEngine.Debug.Lines.Clear();
        // VSyncIgnored 是單向的閂（private set），而測試要一台乾淨的機器：
        // 直接寫自動屬性的後備欄位。
        typeof(PerformanceSettings)
            .GetField("<VSyncIgnored>k__BackingField",
                BindingFlags.Static | BindingFlags.NonPublic)
            .SetValue(null, false);
        PerformanceSettings.ApplyFrameCap(frameCapOption);
    }

    private static VSyncWatchdog NewWatchdog()
    {
        var w = new VSyncWatchdog();
        // 第一次 Update 會對上 generation 並開始 settle 計時。
        Tick(w, 1);
        return w;
    }

    /// <summary>餵 seconds 秒、每秒 fps 幀。</summary>
    private static void Feed(VSyncWatchdog w, float fps, float seconds)
    {
        UnityEngine.Time.Delta = 1f / fps;
        int steps = (int)Math.Round(fps * seconds);
        for (int i = 0; i < steps; i++)
        {
            UnityEngine.Time.Now += UnityEngine.Time.Delta;
            UpdateM.Invoke(w, null);
        }
    }

    /// <summary>單純讓時間前進幾幀（給 settle 用）。</summary>
    private static void Tick(VSyncWatchdog w, int frames)
    {
        for (int i = 0; i < frames; i++)
        {
            UnityEngine.Time.Now += UnityEngine.Time.Delta;
            UpdateM.Invoke(w, null);
        }
    }

    private static bool Done(VSyncWatchdog w) => (bool)DoneField.GetValue(w);

    private static readonly FieldInfo FramesField =
        typeof(VSyncWatchdog).GetField("frames", BindingFlags.Instance | BindingFlags.NonPublic);

    /// <summary>這一輪已經收了幾幀樣本。</summary>
    private static int Samples(VSyncWatchdog w) => (int)FramesField.GetValue(w);

    private static int Main(string[] args)
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }
        UnityEngine.Debug.Verbose = Array.IndexOf(args, "-v") >= 0;

        Console.WriteLine("幀率上限 ＋ vsync 後備的離線測試（真的 PerformanceSettings／DisplaySync）");

        CapMathTests();
        NoFalsePositiveTests();
        FallbackTests();
        EdgeTests();

        Console.WriteLine();
        Console.WriteLine("=== " + passed + " 過, " + failed + " 失敗 ===");
        return failed == 0 ? 0 : 1;
    }

    // ── 上限怎麼算出來的 ─────────────────────────────────────────────────
    private static void CapMathTests()
    {
        Section("上限的算法");

        Boot(144, PerformanceSettings.FrameCapDisplay);
        Check("144Hz ＋「跟螢幕」→ vSyncCount 1、上限 144",
            UnityEngine.QualitySettings.vSyncCount == 1 && PerformanceSettings.EffectiveCapFps == 144,
            $"vSync={UnityEngine.QualitySettings.vSyncCount} cap={PerformanceSettings.EffectiveCapFps}");

        Boot(144, PerformanceSettings.FrameCap60);
        Check("144Hz ＋ 60fps → vSyncCount 2、上限 72（刻意：不整除會頓）",
            UnityEngine.QualitySettings.vSyncCount == 2 && PerformanceSettings.EffectiveCapFps == 72,
            $"vSync={UnityEngine.QualitySettings.vSyncCount} cap={PerformanceSettings.EffectiveCapFps}");

        Boot(60, PerformanceSettings.FrameCap60);
        Check("60Hz ＋ 60fps → vSyncCount 1、上限 60",
            UnityEngine.QualitySettings.vSyncCount == 1 && PerformanceSettings.EffectiveCapFps == 60,
            $"vSync={UnityEngine.QualitySettings.vSyncCount} cap={PerformanceSettings.EffectiveCapFps}");

        Boot(144, PerformanceSettings.FrameCap30);
        Check("144Hz ＋ 30fps → vSyncCount 5",
            UnityEngine.QualitySettings.vSyncCount == 5,
            $"vSync={UnityEngine.QualitySettings.vSyncCount} cap={PerformanceSettings.EffectiveCapFps}");

        Boot(60, PerformanceSettings.FrameCapDisplay);
        Check("選了比螢幕還高的上限不會超過螢幕",
            PerformanceSettings.WantedFrameRate == 60, "wanted=" + PerformanceSettings.WantedFrameRate);
    }

    // ── 最重要的一條：不要誤判 ───────────────────────────────────────────
    private static void NoFalsePositiveTests()
    {
        Section("不要誤判（誤判會把正常機器壓到 60fps）");

        Boot(144, PerformanceSettings.FrameCapDisplay);
        var w = NewWatchdog();
        Feed(w, 142f, 12f);
        Check("144 上限、實測 142fps（正常）→ 不動手",
            !PerformanceSettings.VSyncIgnored && UnityEngine.QualitySettings.vSyncCount == 1,
            "vSyncIgnored=" + PerformanceSettings.VSyncIgnored);
        Check("  連續幾輪都正常之後就停止再量", Done(w), "done=" + Done(w));

        Boot(144, PerformanceSettings.FrameCapDisplay);
        w = NewWatchdog();
        Feed(w, 170f, 12f);
        Check("超出 1.18 倍（170fps）還在容差內 → 不動手",
            !PerformanceSettings.VSyncIgnored, "vSyncIgnored=" + PerformanceSettings.VSyncIgnored);

        // 讀不到刷新率：上限是未知（0），這時候寧可什麼都不做。
        Boot(0, PerformanceSettings.FrameCapDisplay);
        Check("讀不到刷新率 → EffectiveCapFps 留白（0）",
            PerformanceSettings.EffectiveCapFps == 0, "cap=" + PerformanceSettings.EffectiveCapFps);
        w = NewWatchdog();
        Feed(w, 400f, 12f);
        Check("  上限未知時就算量到 400fps 也不動手（那可能是正常的 144Hz 螢幕）",
            !PerformanceSettings.VSyncIgnored, "vSyncIgnored=" + PerformanceSettings.VSyncIgnored);

        // 載入尖峰不該被當成一輪。
        Boot(144, PerformanceSettings.FrameCapDisplay);
        w = NewWatchdog();
        Feed(w, 4f, 20f);
        Check("只有很慢的幀（dt > 50ms）→ 一幀樣本都不收",
            Samples(w) == 0, "samples=" + Samples(w));
        Check("  所以也不會下任何結論",
            !PerformanceSettings.VSyncIgnored && !Done(w),
            "ignored=" + PerformanceSettings.VSyncIgnored + " done=" + Done(w));
    }

    // ── 真的關掉 vsync 的那種機器 ────────────────────────────────────────
    private static void FallbackTests()
    {
        Section("驅動把垂直同步關掉之後");

        Boot(144, PerformanceSettings.FrameCapDisplay);
        var w = NewWatchdog();
        Feed(w, 400f, 5f);
        Check("144 上限、實測 400fps → 判定垂直同步沒生效",
            PerformanceSettings.VSyncIgnored, "vSyncIgnored=" + PerformanceSettings.VSyncIgnored);
        Check("  改成 vSyncCount 0 ＋ targetFrameRate 144",
            UnityEngine.QualitySettings.vSyncCount == 0 && UnityEngine.Application.targetFrameRate == 144,
            $"vSync={UnityEngine.QualitySettings.vSyncCount} target={UnityEngine.Application.targetFrameRate}");
        Check("  有留下一行警告", UnityEngine.Debug.Lines.Exists(l => l.StartsWith("warn")),
            string.Join(" | ", UnityEngine.Debug.Lines));

        // 玩家選了 60fps 卻發現沒有用 —— 這就是這道後備要修的那個症狀。
        Boot(144, PerformanceSettings.FrameCap60);
        w = NewWatchdog();
        Feed(w, 144f, 5f);
        Check("選了 60fps、實測 144（上限 72）→ 判定垂直同步沒生效",
            PerformanceSettings.VSyncIgnored, "vSyncIgnored=" + PerformanceSettings.VSyncIgnored);
        Check("  60fps 這個選擇終於真的生效了",
            UnityEngine.QualitySettings.vSyncCount == 0 && UnityEngine.Application.targetFrameRate == 60,
            $"vSync={UnityEngine.QualitySettings.vSyncCount} target={UnityEngine.Application.targetFrameRate}");

        // 單向：下定論之後不會因為幀率回到正常就翻回去。
        Feed(w, 60f, 12f);
        Check("判定是單向的，不會翻回 vsync",
            PerformanceSettings.VSyncIgnored && UnityEngine.QualitySettings.vSyncCount == 0,
            $"vSync={UnityEngine.QualitySettings.vSyncCount}");

        // 閂鎖上之後再改設定，走的也是後備那條路。
        PerformanceSettings.ApplyFrameCap(PerformanceSettings.FrameCap30);
        Check("之後改成 30fps 也還是走 targetFrameRate",
            UnityEngine.QualitySettings.vSyncCount == 0 && UnityEngine.Application.targetFrameRate == 30,
            $"vSync={UnityEngine.QualitySettings.vSyncCount} target={UnityEngine.Application.targetFrameRate}");
    }

    private static void EdgeTests()
    {
        Section("邊角");

        // 停止再量之後，玩家改了上限 → 要重新量一輪。那是上限第一次真的會不會
        // 生效的時刻（從「跟螢幕」改成 30fps）。
        Boot(144, PerformanceSettings.FrameCapDisplay);
        var w = NewWatchdog();
        Feed(w, 142f, 12f);
        Check("先讓它停止再量", Done(w), "done=" + Done(w));
        PerformanceSettings.ApplyFrameCap(PerformanceSettings.FrameCap30);
        Tick(w, 1);
        Check("  改過上限之後重新開始量", !Done(w), "done=" + Done(w));
        Feed(w, 144f, 5f);
        Check("  於是抓到「選了 30fps 但其實沒有上限」",
            PerformanceSettings.VSyncIgnored && UnityEngine.Application.targetFrameRate == 30,
            $"ignored={PerformanceSettings.VSyncIgnored} target={UnityEngine.Application.targetFrameRate}");

        // 低上限也要下得了結論：一輪兩秒、30fps 的上限只有 60 幀，MinSamples 開太大
        // 就永遠湊不滿一輪 —— 那會讓這道後備在「選了 30fps」的機器上整個失效，
        // 而那正是最需要它的那一格。
        Boot(60, PerformanceSettings.FrameCap30);
        Check("60Hz ＋ 30fps → 上限 30", PerformanceSettings.EffectiveCapFps == 30,
            "cap=" + PerformanceSettings.EffectiveCapFps);
        w = NewWatchdog();
        Feed(w, 30f, 20f);
        Check("  30fps 正常跑也要量得完整幾輪、然後停住", Done(w),
            "done=" + Done(w) + " samples=" + Samples(w));
        Boot(60, PerformanceSettings.FrameCap30);
        w = NewWatchdog();
        Feed(w, 90f, 20f);
        Check("  選了 30fps 卻跑 90fps → 抓得到", PerformanceSettings.VSyncIgnored,
            "ignored=" + PerformanceSettings.VSyncIgnored);

        // 手機：vSyncCount 本來就被忽略，上限只看 targetFrameRate。
        Boot(120, PerformanceSettings.FrameCap60, mobile: true);
        Check("手機：vSyncCount 0 ＋ targetFrameRate 60",
            UnityEngine.QualitySettings.vSyncCount == 0 && UnityEngine.Application.targetFrameRate == 60,
            $"vSync={UnityEngine.QualitySettings.vSyncCount} target={UnityEngine.Application.targetFrameRate}");
        w = NewWatchdog();
        Feed(w, 400f, 12f);
        Check("  watchdog 在手機上直接退場，不會印警告",
            !PerformanceSettings.VSyncIgnored && Done(w),
            "ignored=" + PerformanceSettings.VSyncIgnored + " done=" + Done(w));
    }
}
