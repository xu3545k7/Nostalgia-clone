using System;
using System.Collections.Generic;
using System.Reflection;

// ───────────────────────────────────────────────────────────────────────────
// HitchProbe 的報告邏輯離線測試。
//
// 同一招（見 tools/MidiInputFilterTest.cs、tools/FrameCapTest.cs）：補一層假的
// Unity API，把**真正的** Assets/Scripts/Diagnostics/HitchProbe.cs 編成 console
// 程式跑。那個檔一個字都沒改。
//
// 為什麼值得測：這是整個效能調校唯一的尺。尺本身量錯的話，所有結論都跟著錯 ——
// 而這次就真的找到一個：Report() 邊印邊把 prevMs 歸零當「已印」的記號，而
// AccumulateSlowFrames 排在它後面讀同一份陣列，於是**超過 40ms 的格子，區段時間
// 全部以 0 進入慢幀統計**。
//
// 跑法：bash tools/run_hitch_probe_test.sh
// ───────────────────────────────────────────────────────────────────────────

namespace UnityEngine
{
    public class Object
    {
        public static void DontDestroyOnLoad(Object o) { }
        public static T FindAnyObjectByType<T>() where T : class => null;
    }

    public class MonoBehaviour : Object { public bool enabled = true; }

    public enum HideFlags { None = 0, HideInHierarchy = 1 }

    public sealed class GameObject : Object
    {
        public HideFlags hideFlags;
        public string name;
        public GameObject(string n) { name = n; }
        public T AddComponent<T>() where T : MonoBehaviour, new() => new T();
    }

    public static class Debug
    {
        public static readonly List<string> Lines = new List<string>();
        public static bool Verbose;
        public static void Log(object m) => Keep(m);
        public static void LogWarning(object m) => Keep(m);
        public static void LogError(object m) => Keep(m);
        private static void Keep(object m)
        {
            Lines.Add(m.ToString());
            if (Verbose) Console.WriteLine("  | " + m);
        }

        /// <summary>最後一行含有這段文字的紀錄。</summary>
        public static string Last(string contains)
        {
            for (int i = Lines.Count - 1; i >= 0; i--)
                if (Lines[i].Contains(contains)) return Lines[i];
            return null;
        }
    }

    public static class Mathf
    {
        public static int Max(int a, int b) => a > b ? a : b;
        public static float Max(float a, float b) => a > b ? a : b;
        public static float Abs(float v) => v < 0f ? -v : v;
    }

    public static class Time
    {
        public static double Now;
        public static float FrameMs = 1f;
        public static float unscaledDeltaTime => FrameMs * 0.001f;
        public static float deltaTime => unscaledDeltaTime;
        public static float unscaledTime => (float)Now;
        public static double realtimeSinceStartupAsDouble => Now;
        public static float timeScale = 1f;
    }

    public struct RefreshRate { public double value; }

    public struct Resolution
    {
        public int width;
        public int height;
        public RefreshRate refreshRateRatio;
    }

    public static class Screen
    {
        public static Resolution currentResolution =
            new Resolution { width = 2560, height = 1440, refreshRateRatio = new RefreshRate { value = 144d } };
    }

    public class RuntimeInitializeOnLoadMethodAttribute : Attribute
    {
        public RuntimeInitializeOnLoadMethodAttribute(RuntimeInitializeLoadType t) { }
    }

    public enum RuntimeInitializeLoadType { AfterSceneLoad, BeforeSceneLoad }

    public class DefaultExecutionOrder : Attribute { public DefaultExecutionOrder(int o) { } }
    public class SerializeField : Attribute { }
}

public static class BuildLogger
{
    public static void Log(string s) { }
    public static void LogWarning(string s) { }
}

// ── 測試骨架 ──────────────────────────────────────────────────────────────

internal static class HitchProbeTest
{
    private static int passed, failed;

    private static readonly Type T = typeof(HitchProbe);

    private static readonly MethodInfo BeginFrameM =
        T.GetMethod("BeginFrame", BindingFlags.Static | BindingFlags.NonPublic);
    private static readonly MethodInfo AccumulateM =
        T.GetMethod("Accumulate", BindingFlags.Static | BindingFlags.NonPublic);

    private static void SetPrivate(string field, object value) =>
        T.GetField(field, BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, value);

    private static object GetPrivate(string field) =>
        T.GetField(field, BindingFlags.Static | BindingFlags.NonPublic).GetValue(null);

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

    /// <summary>把靜態狀態清回開機的樣子。</summary>
    private static void Reset()
    {
        UnityEngine.Debug.Lines.Clear();
        UnityEngine.Time.Now = 100d;
        UnityEngine.Time.FrameMs = 7f;
        SetPrivate("stageCount", 0);
        SetPrivate("prevCount", -1);
        SetPrivate("sawFirstFrame", false);
        SetPrivate("prevTotalMs", 0d);
        SetPrivate("markCount", 0);
        SetPrivate("prevMarkCount", 0);
        SetPrivate("summaryStartedAt", -1d);
        SetPrivate("summaryCount", 0);
        SetPrivate("summaryFrames", 0);
        SetPrivate("summarySlowFrames", 0);
        SetPrivate("summaryGc", 0);
        SetPrivate("summarySlowGc", 0);
        SetPrivate("summarySlowFrameMs", 0d);
        SetPrivate("summarySlowCsMs", 0d);
        SetPrivate("summarySlowStagesMs", 0d);
        SetPrivate("summaryAllFrameMs", 0d);
        SetPrivate("summaryAllCsMs", 0d);
        SetPrivate("worstFrameMs", 0d);
        SetPrivate("worstCsMs", 0d);
        SetPrivate("worstStagesMs", 0d);
        SetPrivate("worstCount", 0);
        SetPrivate("worstGc", 0);
        SetPrivate("slowThresholdMs", 0d);
    }

    /// <summary>
    /// 跑一格：這一格標了哪些區段、C# 總共花多久、這一格多長。
    /// </summary>
    /// <remarks>
    /// HitchProbe 報告的一律是**上一格**（unscaledDeltaTime 描述的是上一格有多長），
    /// 所以這裡的順序是「先標區段 → 設 cs → 設這一格的長度 → BeginFrame」。
    /// </remarks>
    private static void Frame(double frameMs, double csMs, params (string stage, double ms)[] stages)
    {
        foreach (var st in stages) AccumulateM.Invoke(null, new object[] { st.stage, st.ms });
        SetPrivate("scriptWallMs", csMs);
        UnityEngine.Time.FrameMs = (float)frameMs;
        UnityEngine.Time.Now += frameMs * 0.001;
        BeginFrameM.Invoke(null, null);
    }

    private static int Main(string[] args)
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }
        UnityEngine.Debug.Verbose = Array.IndexOf(args, "-v") >= 0;

        Console.WriteLine("HitchProbe 報告邏輯的離線測試（真的 HitchProbe.cs ＋ 假的 Unity）");

        ThresholdTests();
        WorstFrameTests();
        ReportSideEffectTests();

        Console.WriteLine();
        Console.WriteLine("=== " + passed + " 過, " + failed + " 失敗 ===");
        return failed == 0 ? 0 : 1;
    }

    // ── 門檻 ──────────────────────────────────────────────────────────────
    private static void ThresholdTests()
    {
        Section("門檻");

        Reset();
        // 144Hz → 慢幀門檻 1.25 × 6.94 = 8.68ms
        Frame(7.0, 2.0, ("notes", 0.3));
        Frame(7.0, 2.0, ("notes", 0.3));
        UnityEngine.Time.Now += 6d;
        Frame(7.0, 2.0, ("notes", 0.3));
        Check("一輪裡慢幀不到 3 格就不報告",
            UnityEngine.Debug.Last("[SlowFrames]") == null,
            UnityEngine.Debug.Last("[SlowFrames]") ?? "");

        Reset();
        for (int i = 0; i < 6; i++) Frame(12.0, 2.0, ("notes", 0.3));
        UnityEngine.Time.Now += 6d;
        Frame(12.0, 2.0, ("notes", 0.3));
        Check("慢幀夠多就報告", UnityEngine.Debug.Last("[SlowFrames]") != null, "");

        Reset();
        Frame(7.0, 2.0, ("notes", 0.3));   // 暖一格：第一格的 frameMs 不屬於探針
        UnityEngine.Debug.Lines.Clear();
        Frame(50.0, 3.0, ("notes", 2.0));
        Check("超過 40ms 的單格會印逐格明細 [Hitch]",
            UnityEngine.Debug.Last("[Hitch]") != null, "");
        Check("  而且把區段列出來",
            (UnityEngine.Debug.Last("[Hitch]") ?? "").Contains("notes=2.0ms"),
            UnityEngine.Debug.Last("[Hitch]") ?? "");
    }

    // ── 這一輪最糟的那一格 ───────────────────────────────────────────────
    private static void WorstFrameTests()
    {
        Section("這一輪最糟的那一格（新加的）");

        Reset();
        // 一輪：五格普通的慢幀 ＋ 一格 37.6ms（剛好在 40ms 門檻底下，逐格明細不會印）
        for (int i = 0; i < 5; i++) Frame(9.9, 2.1, ("echoTrail", 0.40), ("notes", 0.21));
        Frame(37.6, 2.4, ("echoTrail", 0.41), ("notes", 0.33), ("hitParticles", 0.90));
        UnityEngine.Time.Now += 6d;
        Frame(9.9, 2.1, ("echoTrail", 0.40));

        string line = UnityEngine.Debug.Last("[SlowFrames]") ?? "";
        Check("37.6ms 那一格不會觸發 [Hitch]（40ms 門檻以下）",
            UnityEngine.Debug.Last("[Hitch]") == null, UnityEngine.Debug.Last("[Hitch]") ?? "");
        Check("但 [SlowFrames] 現在會附上它", line.Contains("worst=37.6ms"), line);
        Check("  帶著 cs／marked／engine 的拆解",
            line.Contains("worst=37.6ms cs=2.4") && line.Contains("engine=35.2"), line);
        Check("  以及那一格各區段的明細",
            line.Contains("hitParticles=0.90") && line.Contains("echoTrail=0.41"), line);
        // 三段都要照大小排，不是只有第一名對。只比前兩名的話「照索引反向印」
        // 也會過 —— 那是個真的會發生的壞法。
        Check("  明細是由大到小排的（0.90 → 0.41 → 0.33）",
            line.IndexOf("hitParticles=0.90") < line.IndexOf("echoTrail=0.41")
            && line.IndexOf("echoTrail=0.41") < line.IndexOf("notes=0.33"), line);
        Check("  平均那一段還是原本的意思（avg 不會被尖峰取代）",
            line.Contains("avg=") && line.IndexOf("avg=") < line.IndexOf("worst="), line);

        // 下一輪要重新算，不能把上一輪的尖峰留著。
        UnityEngine.Debug.Lines.Clear();
        for (int i = 0; i < 5; i++) Frame(9.9, 2.1, ("echoTrail", 0.40));
        UnityEngine.Time.Now += 6d;
        Frame(9.9, 2.1, ("echoTrail", 0.40));
        line = UnityEngine.Debug.Last("[SlowFrames]") ?? "";
        Check("下一輪不會沿用上一輪的尖峰",
            line.Contains("worst=9.9ms") && !line.Contains("37.6"), line);
    }

    // ── Report 的副作用（這次修掉的那個 bug） ────────────────────────────
    private static void ReportSideEffectTests()
    {
        Section("Report 不可以動到 prevMs（修掉的 bug）");

        Reset();
        Frame(7.0, 2.0, ("notes", 0.3));   // 暖一格
        // 一輪裡放三格 50ms —— 每一格都會觸發 [Hitch]（印完舊版會把 prevMs 歸零），
        // 而慢幀統計緊接在後面讀同一份陣列。
        for (int i = 0; i < 3; i++) Frame(50.0, 3.0, ("notes", 2.0));
        UnityEngine.Time.Now += 6d;
        Frame(50.0, 3.0, ("notes", 2.0));

        string line = UnityEngine.Debug.Last("[SlowFrames]") ?? "";
        Check("超過 40ms 的格子，區段時間仍然進得了慢幀統計",
            line.Contains("notes=2.00"), line);
        Check("  marked 也不是 0", !line.Contains("marked=0.0"), line);
        Check("  最糟那一格的明細也還在", line.Contains("worst=50.0") && line.Contains("notes=2.00"), line);
    }
}
