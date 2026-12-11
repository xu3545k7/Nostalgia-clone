using System;
using System.Collections.Generic;
using System.Reflection;

// ───────────────────────────────────────────────────────────────────────────
// 誤觸防線的離線測試。
//
// 跟 ExternalSongLibrarySmokeTest 同一招：補一層最小的假 Unity API，把**真正的**
// Assets/Scripts/Input/MidiInputManager.cs 一起編進來當 console 程式跑。所以測到
// 的是出貨的那一份原始碼，不是複製品 —— 那份檔案一個字都不用改。
//
// 為什麼要這樣做：四層防線（力度地板、抖動、LooksLikeBrush、前瞻扣留）全部住在
// MonoBehaviour 裡、全部是 private、而且只有插著琴真的彈才會被執行到。於是它們
// 從寫完到今天沒有被任何東西驗過一次，[Mistouch] 的統計在三份 log 裡都是 0。
//
// 跑法：bash tools/run_midi_filter_test.sh
// ───────────────────────────────────────────────────────────────────────────

namespace UnityEngine
{
    public class Object
    {
        public static void Destroy(Object o) { }
        public static void Destroy(Object o, float t) { }
    }

    public class MonoBehaviour : Object
    {
        // 真的 MonoBehaviour 這是唯讀屬性；這裡做成欄位，好讓測試可以把上一個
        // rig「關掉」，模擬 GameplayRoot 被關的那一份（Awake 的讓位規則靠它）。
        public bool isActiveAndEnabled = true;
    }

    public static class Debug
    {
        public static bool Verbose;
        public static void Log(object m) { if (Verbose) Console.WriteLine("  [log] " + m); }
        public static void LogWarning(object m) { if (Verbose) Console.WriteLine("  [warn] " + m); }
        public static void LogError(object m) { Console.WriteLine("  [error] " + m); }
    }

    public static class Mathf
    {
        public const float Epsilon = 1.401298E-45f;
        public static int Max(int a, int b) => a > b ? a : b;
        public static float Max(float a, float b) => a > b ? a : b;
        public static int Min(int a, int b) => a < b ? a : b;
        public static float Min(float a, float b) => a < b ? a : b;
        public static float Abs(float v) => v < 0f ? -v : v;
        public static int Abs(int v) => v < 0 ? -v : v;
        public static int Clamp(int v, int lo, int hi) => v < lo ? lo : (v > hi ? hi : v);
        public static float Clamp(float v, float lo, float hi) => v < lo ? lo : (v > hi ? hi : v);
        public static float Clamp01(float v) => Clamp(v, 0f, 1f);
        public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        public static int RoundToInt(float v) => (int)Math.Round((double)v, MidpointRounding.AwayFromZero);
        public static bool Approximately(float a, float b) => Abs(b - a) < 1E-05f;
    }

    /// <summary>測試自己握著時鐘。四層防線全部看時間差，所以這是最重要的一塊。</summary>
    public static class Time
    {
        public static double Now;
        public static float unscaledTime => (float)Now;
        public static float realtimeSinceStartup => (float)Now;
        public static double realtimeSinceStartupAsDouble => Now;
        public static float deltaTime = 1f / 60f;
        public static float unscaledDeltaTime = 1f / 60f;
    }

    public class SerializeField : Attribute { }
    public class RangeAttribute : Attribute { public RangeAttribute(float a, float b) { } }
    public class DefaultExecutionOrder : Attribute { public DefaultExecutionOrder(int o) { } }
    public class HeaderAttribute : Attribute { public HeaderAttribute(string h) { } }
    public class TooltipAttribute : Attribute { public TooltipAttribute(string t) { } }
}

namespace MidiJack
{
    public enum MidiChannel { Ch1 = 0, Ch2 = 1, All = 16 }

    public delegate void NoteOnDelegate(MidiChannel channel, int note, float velocity);
    public delegate void NoteOffDelegate(MidiChannel channel, int note);
    public delegate void KnobDelegate(MidiChannel channel, int knobNumber, float knobValue);

    public static class MidiMaster
    {
        public static NoteOnDelegate noteOnDelegate;
        public static NoteOffDelegate noteOffDelegate;
        public static KnobDelegate knobDelegate;
        // 0 代表「沒有原生時間戳」，於是 GetHardwareEventTime 會退回
        // Time.realtimeSinceStartupAsDouble —— 也就是測試手上的時鐘。
        public static ulong lastEventTimestampQpc = 0UL;
        public static float GetKey(int noteNumber) => 0f;
        public static float GetKnob(int knobNumber, float defaultValue = 0f) => defaultValue;
    }

    public static class MidiDriver
    {
        public static int OpenDeviceCount => 1;
        public static string OpenDeviceName(int index) => "Offline Test Piano";
    }
}

// ── 專案自己的相依：全部用最小替身，但數值照真的預設值 ────────────────────

public enum InputModeType { Keyboard, MIDI, MidiKeyboard, MidiAdaptive }

/// <summary>只有 MidiInputManager 真的讀到的那幾個設定。預設值抄自 GameSettings。</summary>
public class SettingsManager
{
    public static SettingsManager Instance;

    public InputModeType InputMode = InputModeType.MIDI;
    public int MinNoteOnVelocity = 0;              // GameSettings.minNoteOnVelocity
    public bool BrushRejectionEnabled = true;      // brushRejection
    public float BrushVelocityRatio = 0.6f;        // brushVelocityRatio
    public float BrushWindowMs = 25f;              // brushWindowMs
    public int BrushSemitones = 2;                 // brushSemitones
    public bool BlockKeyChatter = true;            // blockKeyChatter
    public float BrushLookaheadMs = 0f;            // brushLookaheadMs
    public int BrushLookaheadMaxVelocity = 52;     // brushLookaheadMaxVelocity
    public float TouchAlignment = 1f;
    public int[] MidiAdaptiveLaneNotes = null;

    public static SettingsManager Fresh()
    {
        Instance = new SettingsManager();
        return Instance;
    }
}

public static class VelocityBands
{
    public static bool Measured => false;
    public static float Middle => 90f;
    public static float HalfSpan => 20f;
}

public static class MidiSweepCalibrationOverlay
{
    public static bool IsOpen = false;
    public static void Feed(int note, bool down) { }
}

public static class MistouchProbe
{
    public static int Accepts, FloorRejects, BrushRejects;
    public static void Accepted(int pitch, float velocity01, double timestamp) => Accepts++;
    public static void RejectedByFloor() => FloorRejects++;
    public static void RejectedByBrush() => BrushRejects++;
    public static void Matched() { }
    public static void StrayAbsorbed() { }
    public static void StraySounded(int pitch, float velocity01, double timestamp) { }
    public static void Reset() { Accepts = FloorRejects = BrushRejects = 0; }
}

public static class EatenInputProbe
{
    public enum Reason { Lock, Taken, ProvisionalDropped, InputChatter, InputBrush, InputHeldBrush }
}

public static class HitchProbe
{
    public struct Scope : IDisposable { public void Dispose() { } }
    public static Scope Measure(string stage) => new Scope();
}

namespace Judgment
{
    /// <summary>替身，但 Instance 是真的：這樣才收得到「這一下被哪一層丟掉」。</summary>
    public class JudgmentManager
    {
        public static JudgmentManager Instance;
        public readonly List<(int lane, EatenInputProbe.Reason reason)> Dropped =
            new List<(int, EatenInputProbe.Reason)>();
        public void ReportInputDropped(int lane, EatenInputProbe.Reason reason) =>
            Dropped.Add((lane, reason));
    }
}

// ── 測試骨架 ──────────────────────────────────────────────────────────────

internal sealed class Rig
{
    public MIDIInputManager Mgr;
    public SettingsManager Set;
    public Judgment.JudgmentManager Judge;
    public readonly List<(int note, int lane, float vel, double t)> On =
        new List<(int, int, float, double)>();
    public readonly List<(int note, int lane, float vel, double t)> Off =
        new List<(int, int, float, double)>();

    private static Rig previous;

    private static readonly MethodInfo AwakeM = M("Awake");
    private static readonly MethodInfo EnableM = M("OnEnable");
    private static readonly MethodInfo DisableM = M("OnDisable");
    private static readonly MethodInfo UpdateM = M("Update");

    private static MethodInfo M(string name)
    {
        MethodInfo m = typeof(MIDIInputManager).GetMethod(name,
            BindingFlags.Instance | BindingFlags.NonPublic);
        if (m == null) throw new MissingMethodException("MIDIInputManager." + name);
        return m;
    }

    public static void RawAwake(MIDIInputManager m) => AwakeM.Invoke(m, null);

    public static Rig New()
    {
        if (previous != null)
        {
            // 讓位規則：Awake 只對「活著的」那一份讓位，所以要先把舊的關掉。
            previous.Mgr.isActiveAndEnabled = false;
            DisableM.Invoke(previous.Mgr, null);
        }

        PlayerTouch.Reset();
        MistouchProbe.Reset();
        UnityEngine.Time.Now = 10.0;

        var rig = new Rig();
        rig.Set = SettingsManager.Fresh();
        rig.Judge = new Judgment.JudgmentManager();
        rig.Mgr = new MIDIInputManager();
        Judgment.JudgmentManager.Instance = rig.Judge;

        AwakeM.Invoke(rig.Mgr, null);
        if (!ReferenceEquals(MIDIInputManager.Instance, rig.Mgr))
            throw new Exception("新的 rig 沒有接到 Instance");
        EnableM.Invoke(rig.Mgr, null);

        rig.Mgr.OnMidiNoteOnTimed += (note, lane, vel, t, id) => rig.On.Add((note, lane, vel, t));
        rig.Mgr.OnMidiNoteOffTimed += (note, lane, vel, t, id) => rig.Off.Add((note, lane, vel, t));

        // 第一格 Update 把 lastInputMode 從 Keyboard 換成 MIDI（那一次會 ResetMidiState）。
        rig.Tick(10.0);
        rig.On.Clear();
        rig.Off.Clear();

        previous = rig;
        return rig;
    }

    /// <summary>一個 note-on，力度 0..127，時間用毫秒。</summary>
    public void NoteOn(int note, int velocity127, double atMs)
    {
        UnityEngine.Time.Now = 10.0 + atMs * 0.001;
        MidiJack.MidiMaster.noteOnDelegate(MidiJack.MidiChannel.Ch1, note, velocity127 / 127f);
    }

    public void NoteOff(int note, double atMs)
    {
        UnityEngine.Time.Now = 10.0 + atMs * 0.001;
        MidiJack.MidiMaster.noteOffDelegate(MidiJack.MidiChannel.Ch1, note);
    }

    /// <summary>跑一格 Update（扣留項到期就在這裡放行）。</summary>
    public void TickMs(double atMs) => Tick(10.0 + atMs * 0.001);

    public void Tick(double absolute)
    {
        UnityEngine.Time.Now = absolute;
        UpdateM.Invoke(Mgr, null);
    }

    public string Notes()
    {
        var parts = new List<string>();
        foreach (var e in On) parts.Add(e.note + "@" + Math.Round((e.t - 10.0) * 1000.0) + "ms");
        return parts.Count == 0 ? "(沒有送出任何音)" : string.Join(" ", parts);
    }

    public bool Dispatched(int note)
    {
        foreach (var e in On) if (e.note == note) return true;
        return false;
    }

    public string Reasons()
    {
        var parts = new List<string>();
        foreach (var d in Judge.Dropped) parts.Add(d.reason.ToString());
        return parts.Count == 0 ? "(沒有通報)" : string.Join(" ", parts);
    }

    public bool DroppedBecause(EatenInputProbe.Reason reason)
    {
        foreach (var d in Judge.Dropped) if (d.reason == reason) return true;
        return false;
    }
}

internal static class MidiInputFilterTest
{
    private static int passed, failed;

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

    private static int Main(string[] args)
    {
        // 不設的話主控台會用系統的 cp950 輸出，中文全是問號。
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }
        UnityEngine.Debug.Verbose = Array.IndexOf(args, "-v") >= 0;

        Console.WriteLine("MIDI 誤觸防線離線測試（真的 MidiInputManager.cs ＋ 假的 Unity）");

        FloorTests();
        ChatterTests();
        BrushTests();
        LookaheadTests();
        TouchLevelTests();
        SingletonTests();

        Console.WriteLine();
        Console.WriteLine("=== " + passed + " 過, " + failed + " 失敗 ===");
        return failed == 0 ? 0 : 1;
    }

    // ── 第一層：力度地板 ──────────────────────────────────────────────────
    private static void FloorTests()
    {
        Section("力度地板（minNoteOnVelocity，預設 0 ＝ 關閉）");

        var r = Rig.New();
        r.NoteOn(60, 1, 0);
        Check("預設不擋：力度 1 也進得來", r.Dispatched(60), r.Notes());

        r = Rig.New();
        r.Set.MinNoteOnVelocity = 20;
        r.NoteOn(60, 15, 0);
        Check("地板 20：力度 15 被擋", !r.Dispatched(60), r.Notes());
        Check("  而且算在 floor 這一層", MistouchProbe.FloorRejects == 1,
            "floor=" + MistouchProbe.FloorRejects);
        Check("  地板擋掉的不會通報判定端（現況）", r.Judge.Dropped.Count == 0, r.Reasons());

        r = Rig.New();
        r.Set.MinNoteOnVelocity = 20;
        r.NoteOn(60, 25, 0);
        Check("地板 20：力度 25 過得去", r.Dispatched(60), r.Notes());

        r = Rig.New();
        r.NoteOn(60, 0, 0);
        Check("力度 0 的 note-on 一律丟掉（有些琴用它代替 note-off）",
            !r.Dispatched(60), r.Notes());
    }

    // ── 第二層：接點抖動 ──────────────────────────────────────────────────
    private static void ChatterTests()
    {
        Section("接點抖動（duplicateNoteOnWindowMs 8、softRepeatWindowMs 30）");

        var r = Rig.New();
        r.NoteOn(60, 100, 0);
        r.NoteOn(60, 100, 5);
        Check("同鍵 5ms 內的重複被擋", r.On.Count == 1, r.Notes());
        Check("  理由是 InputChatter",
            r.DroppedBecause(EatenInputProbe.Reason.InputChatter), r.Reasons());

        r = Rig.New();
        r.NoteOn(60, 100, 0);
        r.NoteOn(60, 100, 9);
        Check("同鍵 9ms（窗外）放行，快速重擊不該被吃掉", r.On.Count == 2, r.Notes());

        r = Rig.New();
        r.NoteOn(60, 100, 0);
        r.NoteOn(60, 50, 20);
        Check("明顯更輕的重複用 30ms 寬窗：20ms 被擋", r.On.Count == 1, r.Notes());

        r = Rig.New();
        r.NoteOn(60, 100, 0);
        r.NoteOn(60, 50, 35);
        Check("同一種重複 35ms 放行", r.On.Count == 2, r.Notes());

        r = Rig.New();
        r.NoteOn(60, 100, 0);
        r.NoteOn(60, 80, 20);
        Check("只輕兩成不算回彈（0.62 門檻），20ms 放行", r.On.Count == 2, r.Notes());

        // 註解說這道保護原本「只在這顆鍵還被認為按著時才檢查」，於是會送 off 邊緣
        // 的彈跳完全繞過它。這一條就是在守那個修法。
        r = Rig.New();
        r.NoteOn(60, 100, 0);
        r.NoteOff(60, 2);
        r.NoteOn(60, 100, 5);
        Check("on→off→on 的彈跳照樣擋得住（不靠 notePressed）", r.On.Count == 1, r.Notes());

        r = Rig.New();
        r.Set.BlockKeyChatter = false;
        r.NoteOn(60, 100, 0);
        r.NoteOn(60, 100, 5);
        Check("設定關掉之後就不擋（這個開關真的有人讀）", r.On.Count == 2, r.Notes());
    }

    // ── 第三層：LooksLikeBrush ────────────────────────────────────────────
    private static void BrushTests()
    {
        Section("擦碰判定 LooksLikeBrush（ratio 0.6、window 25ms、semitones 2）");

        var r = Rig.New();
        r.NoteOn(59, 100, 0);
        r.NoteOn(60, 30, 5);
        Check("重音之後 5ms、隔一個半音、很輕 → 擋掉", !r.Dispatched(60), r.Notes());
        Check("  理由是 InputBrush",
            r.DroppedBecause(EatenInputProbe.Reason.InputBrush), r.Reasons());

        r = Rig.New();
        r.NoteOn(59, 100, 0);
        r.NoteOn(60, 30, 30);
        Check("30ms（窗外）就不算擦碰", r.Dispatched(60), r.Notes());

        r = Rig.New();
        r.NoteOn(57, 100, 0);
        r.NoteOn(60, 30, 5);
        Check("差 3 個半音（semitones 2 罩不到）放行", r.Dispatched(60), r.Notes());

        r = Rig.New();
        r.NoteOn(59, 100, 0);
        r.NoteOn(60, 50, 5);
        Check("到得了自己手勁七成（50 ≥ 64×0.7）的那一下不是擦碰",
            r.Dispatched(60), r.Notes());

        // 三鍵和弦的中指：兩側都有剛被接受的音，不可能是蹭到的。
        r = Rig.New();
        r.NoteOn(59, 100, 0);
        r.NoteOn(61, 100, 1);
        r.NoteOn(60, 30, 5);
        Check("被兩側夾住的中間那一顆不擋（和弦中指）", r.Dispatched(60), r.Notes());

        // 結構上的盲點，照 mistouch-defenses 的記載：LooksLikeBrush 只往回看。
        r = Rig.New();
        r.NoteOn(60, 30, 0);
        r.NoteOn(59, 100, 5);
        Check("擦碰先到、正主後到 → 兩個都放行（已知盲點，靠前瞻或吸收補）",
            r.Dispatched(60) && r.Dispatched(59), r.Notes());

        r = Rig.New();
        r.Set.BrushRejectionEnabled = false;
        r.NoteOn(59, 100, 0);
        r.NoteOn(60, 30, 5);
        Check("關掉擦碰過濾就全部放行（類原型模式）", r.Dispatched(60), r.Notes());
    }

    // ── 第四層：前瞻扣留 ──────────────────────────────────────────────────
    private static void LookaheadTests()
    {
        Section("前瞻扣留（brushLookaheadMs 預設 0 ＝ 關；這裡開 22ms、上限 52）");

        var r = Rig.New();
        r.NoteOn(60, 30, 0);
        Check("預設關閉時輕音立刻送出，零延遲", r.Dispatched(60), r.Notes());

        r = Rig.New();
        r.Set.BrushLookaheadMs = 22f;
        r.NoteOn(60, 30, 0);
        Check("開啟後：輕音先扣住，當下不送出", r.On.Count == 0, r.Notes());
        r.TickMs(10);
        Check("  10ms 還沒到期，繼續扣著", r.On.Count == 0, r.Notes());
        r.TickMs(22);
        Check("  22ms 到期就放行", r.On.Count == 1, r.Notes());
        bool keptStamp = r.On.Count == 1 && Math.Abs(r.On[0].t - 10.0) < 0.0005;
        Check("  放行時帶的是原本的硬體時間戳（晚送出不等於晚判定）", keptStamp,
            r.On.Count == 1 ? "t=" + Math.Round((r.On[0].t - 10.0) * 1000.0, 2) + "ms" : "沒送出");

        r = Rig.New();
        r.Set.BrushLookaheadMs = 22f;
        r.NoteOn(60, 30, 0);
        r.NoteOn(59, 100, 5);
        Check("扣著的輕音被後來的重音揭穿 → 丟掉", !r.Dispatched(60), r.Notes());
        Check("  理由是 InputHeldBrush",
            r.DroppedBecause(EatenInputProbe.Reason.InputHeldBrush), r.Reasons());
        Check("  重音自己照樣過", r.Dispatched(59), r.Notes());
        r.TickMs(40);
        Check("  到期之後也不會又冒出來", !r.Dispatched(60), r.Notes());

        // 絕對條件在「追溯刪除」這條路上也要成立，否則真音會被下一顆重音回頭殺掉。
        r = Rig.New();
        r.Set.BrushLookaheadMs = 22f;
        r.NoteOn(60, 50, 0);
        r.NoteOn(59, 100, 5);
        r.TickMs(40);
        Check("扣著的音到得了手勁七成 → 不被追溯刪除", r.Dispatched(60), r.Notes());

        // 很短的觸鍵整個發生在扣留期內：note-off 先到，不能讓那顆音永遠按著。
        r = Rig.New();
        r.Set.BrushLookaheadMs = 22f;
        r.NoteOn(60, 30, 0);
        r.NoteOff(60, 5);
        Check("扣留期內就放開：先放行再處理放開", r.Dispatched(60), r.Notes());
        Check("  note-off 也送出去了", r.Off.Count == 1, "off=" + r.Off.Count);
        Check("  那條道沒有卡在按著", !r.Mgr.IsLanePressed(14),
            "lane14 pressed=" + r.Mgr.IsLanePressed(14));

        // 換輸入模式會把扣留中的直接丟掉（刻意：那些音已經沒有意義）。
        r = Rig.New();
        r.Set.BrushLookaheadMs = 22f;
        r.NoteOn(60, 30, 0);
        r.Set.InputMode = InputModeType.Keyboard;
        r.TickMs(5);
        r.Set.InputMode = InputModeType.MIDI;
        r.TickMs(40);
        Check("中途切到鍵盤模式：扣留中的音被丟掉而不是補送", !r.Dispatched(60), r.Notes());
    }

    // ── 絕對條件的尺：玩家自己的手勁 ──────────────────────────────────────
    private static void TouchLevelTests()
    {
        Section("絕對條件的尺（PlayerTouch.Level × 0.7）");

        var r = Rig.New();
        r.NoteOn(59, 100, 0);
        r.NoteOn(60, 55, 5);
        Check("還不認識玩家時用 64 當手勁：55 ≥ 44.8 → 當真音放行",
            r.Dispatched(60), r.Notes());

        // 輕手的人：門檻跟著降，擦碰過濾罩得到的範圍跟著變窄。
        r = Rig.New();
        PlayerTouch.Observe(37 / 127f);
        r.NoteOn(59, 100, 0);
        r.NoteOn(60, 30, 5);
        Check("輕手玩家（Level 37、門檻 25.9）：30 被當成真音放行",
            r.Dispatched(60), r.Notes());

        // 重手的人：門檻抬高，同一個力度就變成擦碰。
        r = Rig.New();
        PlayerTouch.Observe(100 / 127f);
        r.NoteOn(59, 100, 0);
        r.NoteOn(60, 55, 5);
        Check("重手玩家（Level 100、門檻 70）：同樣的 55 被擋掉",
            !r.Dispatched(60), r.Notes());
        Check("  同一個力度在兩種人身上結論相反，這把尺真的在動",
            r.DroppedBecause(EatenInputProbe.Reason.InputBrush), r.Reasons());
    }

    // ── 單例：只讓位給活著的那一份 ────────────────────────────────────────
    private static void SingletonTests()
    {
        Section("單例讓位規則");

        var a = Rig.New();
        var b = new MIDIInputManager();
        Rig.RawAwake(b);
        Check("第一份還活著時，第二份不搶 Instance",
            ReferenceEquals(MIDIInputManager.Instance, a.Mgr), "");

        a.Mgr.isActiveAndEnabled = false;
        var c = new MIDIInputManager();
        Rig.RawAwake(c);
        Check("第一份被關掉（GameplayRoot 關了）之後，新的接得手",
            ReferenceEquals(MIDIInputManager.Instance, c), "");
    }
}
