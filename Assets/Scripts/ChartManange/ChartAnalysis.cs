using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using UnityEngine;

/// <summary>
/// What a chart is actually like to play, summarised from its notes.
/// </summary>
/// <remarks>
/// Everything here is derived, never authored, so it stays correct when a chart
/// is edited or re-imported.  Charts are ~700 KB of JSON with a couple of
/// thousand notes, far too much to touch on the main thread, so this is built by
/// <see cref="ChartAnalysisCache"/> over several frames and kept for the session.
/// </remarks>
public sealed class ChartAnalysis
{
    /// <summary>Columns in the density graph. Enough shape to read, few enough to stay legible small.</summary>
    public const int BucketCount = 48;

    public int noteCount;
    /// <summary>按了幾次：滑奏鏈收成一次之後的筆數。</summary>
    /// <remarks>
    /// noteCount 是「譜上有幾顆」（連段數和計分用的），這一個是「玩家做了幾個
    /// 動作」。密度、速度、耐力、技法比例全部走這一邊，見 CollapseSlideChains。
    /// </remarks>
    public int pressedNoteCount;
    public int holdCount;
    public int slideCount;
    public int trillCount;
    /// <summary>Notes that share their start time with at least one other note.</summary>
    public int chordNoteCount;
    /// <summary>Distinct start times, so the average chord size can be reported.</summary>
    public int onsetCount;
    public int rightHandCount;
    public int leftHandCount;
    /// <summary>Notes that carried usable pitch data. Some converted charts carry none.</summary>
    public int pitchedNoteCount;
    public int lowestPitch;
    public int highestPitch;
    public float lengthSeconds;
    /// <summary>Notes per second across the playable span.</summary>
    public float averageDensity;
    /// <summary>Notes in the busiest one-second window.</summary>
    public float peakDensity;

    /// <summary>False when too few notes carry pitch for technique detection to mean anything.</summary>
    public bool hasTechniqueData;
    /// <summary>Quick same-hand moves that jump or reach an octave or more.</summary>
    public float leapRatio;
    /// <summary>Notes inside a run of same-direction chord-tone steps.</summary>
    public float arpeggioRatio;
    /// <summary>Notes inside a fast, near-stepwise run.</summary>
    public float fingerRunRatio;
    /// <summary>Notes inside a detected two-pitch alternation.</summary>
    public float trillRatio;
    /// <summary>Simultaneous two-hand moments where the left hand sits above the right.</summary>
    public float handCrossRatio;
    /// <summary>Seconds the chart spends above twelve notes a second.</summary>
    /// <remarks>
    /// 雷達的耐力軸已經不看這個了（改看 <see cref="staminaLoad"/>），這裡留著是因為
    /// 技階第 10 級「無窮動」的門檻是用秒數寫的（SyllabusLadder），而「至少持續十秒
    /// 每秒 12 顆」本身是個說得通的門檻。
    /// </remarks>
    public float sustainedSeconds;

    /// <summary>
    /// How much the chart asks you to keep paying: notes beyond a rate you could
    /// hold indefinitely, weighted up the longer a stretch runs unbroken.
    /// </summary>
    /// <remarks>
    /// **三件事和 <see cref="sustainedSeconds"/> 不同。**
    ///
    /// 一、**沒有開關。** 舊的量是「密度 ≥ 12 顆/秒的秒數」，11.9 擐四分鐘得 0、
    /// 12.1 擐十秒得 10。而曲庫的密度中位只有 7～8 顆/秒，那條線架得太高，
    /// **半數的譜拿到 0**，那一軸對它們等於不存在。現在從休息水位起算超出量。
    ///
    /// 二、**連續時間超線性。** 一段連續 120 秒和分散的四段 30 秒，舊的算法給一樣的
    /// 分數，可是前者累得多。現在每一段各自乘上「這段有多長」的加權。
    ///
    /// 三、**固定一秒一格。** 顯示用的 48 個密度桶是 lengthSeconds/48，最短的曲子 0.8
    /// 秒一桶、最長的 20 秒一桶 —— 拿那個去量「連續擐了多久」是量不準的。
    ///
    /// 強度算的是**音符**不是節奏點：高速單點吃運指、連續砸和弦吃手臂，兩種都累。
    /// 這一點和速度軸相反 —— 速度軸必須把和弦併成一個拍點。
    ///
    /// 和難度等級的秩相關：0.909，舊的硬門檻是 0.839；拿到 0 的從 51% 降到 6%。
    /// </remarks>
    public float staminaLoad;
    /// <summary>
    /// Notes that begin while an earlier note of the same hand is still held --
    /// one finger sustaining while the others move.  Needs no pitch, so it works
    /// on charts that carry none.
    /// </summary>
    public float independenceRatio;
    /// <summary>Moments a hand grabs exactly an octave.</summary>
    public float octaveRatio;
    /// <summary>Notes inside a run of the same pitch struck again and again.</summary>
    public float repeatRatio;

    /// <summary>
    /// A real passage from the busiest part of the piece, so the score book can
    /// engrave the actual music instead of decorative filler.  Parallel arrays:
    /// start time in ms, MIDI pitch, and 0 for the right hand.
    /// </summary>
    public int[] excerptTimes;
    public int[] excerptPitches;
    public byte[] excerptHands;

    public bool HasExcerpt => excerptPitches != null && excerptPitches.Length > 0;
    /// <summary>
    /// The most rhythm points the chart has in one second, both hands together.
    /// </summary>
    /// <remarks>
    /// **這是雷達「速度」軸畫的量。** 對玩家來說快慢是「拍點來得多密」，和每一下
    /// 用幾根手指、由哪隻手接都無關：一串在兩手之間分工的音階，和同一串全給右手，
    /// 讀起來一樣快；而一個厚和弦是**一個**拍點，不是五個。
    ///
    /// 之前這一軸畫的是 <see cref="peakHandRate"/>（單手擊鍵），兩者的差別在兩手
    /// 分工的譜上可以差到 8 下/秒。和難度等級的秩相關：節奏點 0.655、單手 0.622。
    /// </remarks>
    public float peakOnsetRate;

    /// <summary>
    /// Speed as the player feels it: rhythm points a second, each weighted up
    /// when the hand has barely any time to travel into it.
    /// </summary>
    /// <remarks>
    /// **密度低不代表不快。** 空隙如果被大跳吃掉，給你跳的時間就很少，手還是
    /// 得動得很快。Grievous Lady 就是這樣：純節奏點 25/秒（全庫第七成），可是它
    /// 的空間有很大一部分在大跳上，加權後 57.5（第 96 百分位）。
    ///
    /// 同一隻手相鄰兩個發聲點，距離 D 半音、間隔 dt 秒，手必須以 D/dt 移動；超過
    /// <see cref="ComfortableTravel"/> 就按比例加重。
    ///
    /// **和跨度軸不是同一件事。** 跨度問「跳得多不多」，這裡問「跳得急不急」
    /// —— 和 fastLeapRatio 的秩相關只有 0.43。和難度等級的相關 0.655 → 0.714。
    /// </remarks>
    public float speedLoad;

    /// <summary>
    /// The most strikes one hand makes in a second, counting a chord as one
    /// strike.  Raw finger speed, separate from how thick the writing is.
    /// </summary>
    /// <remarks>
    /// 留著不是給速度軸用的，是給 <see cref="ChordLoad"/> 當被減數 —— 和弦軸問的
    /// 是「同一隻手最忙的一秒，音符比擊鍵多出多少」，兩邊都必須是同一隻手。
    /// </remarks>
    public float peakHandRate;

    /// <summary>
    /// Busiest second of one hand counted in notes, chord members included.
    /// </summary>
    /// <remarks>
    /// <see cref="peakHandRate"/> counts strikes, so a hand hammering four-note
    /// chords scores the same as one playing single notes at the same tempo --
    /// right for "how fast are the hands moving", wrong for "how much is the
    /// hand being asked to do". Notes per onset has the opposite fault: a slow
    /// chorale of six-note chords tops it and is easy to play.
    /// </remarks>
    public float peakChordRate;

    /// <summary>Notes inside runs taken at roughly fourteen a second or faster.</summary>
    public float fastRunRatio;

    /// <summary>
    /// Doubled onsets inside fast passagework: 1-5 and 3 together in the middle
    /// of a scale, at the tempo of the single notes around it.
    /// </summary>
    public float thickRunRatio;

    /// <summary>
    /// The busiest and the quietest twelve seconds of the chart, measured the
    /// same way, so the radar can show the spread instead of only the average.
    /// </summary>
    /// <remarks>
    /// Only the fields the radar reads are filled in. Stamina is projected --
    /// "how many busy seconds if the whole piece ran like this stretch" --
    /// because a count of seconds cannot reach a chart-scale threshold inside a
    /// twelve second window; everything else the radar plots is a rate or a
    /// ratio and carries over unchanged.
    ///
    /// Null on charts analysed in-game rather than from the cache: the fallback
    /// path measures the whole chart only, so the overlay simply does not draw.
    /// </remarks>
    public ChartAnalysis peakSection;
    public ChartAnalysis quietSection;
    /// <summary>Onsets inside a run of consecutive octaves taken at speed.</summary>
    public float octaveRunRatio;
    /// <summary>Of the moves a hand makes inside 120ms, how many are octave jumps.</summary>
    public float fastLeapRatio;

    public readonly float[] rightDensity = new float[BucketCount];
    public readonly float[] leftDensity = new float[BucketCount];

    /// <summary>
    /// Tempo across the piece, one value per bucket, so it lines up with the
    /// density graph above it.
    /// </summary>
    /// <remarks>
    /// Empty on a chart analysed in-game rather than from the cache: the
    /// in-game parse skips <c>beat_timings</c> on purpose -- decoding it is most
    /// of what makes reading a chart slow -- so there is nothing to derive a
    /// tempo from. The graph simply does not draw.
    /// </remarks>
    public readonly float[] bpmCurve = new float[BucketCount];

    public bool HasBpmCurve
    {
        get
        {
            for (int i = 0; i < BucketCount; i++) if (bpmCurve[i] > 0.01f) return true;
            return false;
        }
    }
    /// <summary>Tallest combined column, for normalising the graph.</summary>
    public float peakBucketTotal;

    public float ChordRatio => noteCount > 0 ? (float)chordNoteCount / noteCount : 0f;
    /// <summary>
    /// Average notes per start time.  This is the chord metric worth reporting:
    /// across this library the "fraction of notes in a chord" sits at 0.77 for a
    /// median chart, so it separates nothing, while this ranges 1.0 to 2.7.
    /// </summary>
    /// <summary>每一個節奏點平均幾顆音 ＝ 和弦有多厚。</summary>
    /// <remarks>
    /// 分子是 <see cref="pressedNoteCount"/> 不是 <see cref="noteCount"/>：onsetCount
    /// 已經把滑奏鏈收成一次了，配上整份的音符數會讓一條 46 顆的刮奏讀成「一個
    /// 節奏點 46 顆音」—— 全庫最厚的和弦。兩個數字要來自同一把尺。
    /// </remarks>
    public float NotesPerOnset
        => onsetCount > 0 ? (float)Mathf.Max(pressedNoteCount, 1) / onsetCount : 0f;
    public float RightHandRatio => noteCount > 0 ? (float)rightHandCount / noteCount : 0f;
    public float HoldRatio => noteCount > 0 ? (float)holdCount / noteCount : 0f;
    public float TechnicalRatio => noteCount > 0 ? (float)(trillCount + slideCount) / noteCount : 0f;
    /// <summary>How far the hand split departs from even, 0 to 0.5.</summary>
    public float HandBias => Mathf.Abs(RightHandRatio - 0.5f);
    /// <summary>How spiky the chart is: 1 means perfectly even, 3 means the peaks are three times the average.</summary>
    public float Burstiness => averageDensity > 0.01f ? peakDensity / averageDensity : 0f;

    /// <summary>
    /// Notes per second the chords add on top of the bare striking speed.
    /// </summary>
    /// <remarks>
    /// Measured across the library, peak chord rate and peak hand rate correlate
    /// at 0.83 -- as a radar axis of its own it would be the speed axis drawn
    /// twice. The difference correlates at -0.16, so this asks only the part
    /// speed does not already answer: how much thicker the hand's busiest second
    /// is than the notes it strikes.
    /// </remarks>
    public float ChordLoad => Mathf.Max(0f, peakChordRate - peakHandRate);
    public bool HasPitchData => pitchedNoteCount > 0;
}

/// <summary>
/// Parses charts into <see cref="ChartAnalysis"/> a slice at a time and keeps the
/// result for the rest of the session.
/// </summary>
public static class ChartAnalysisCache
{
    /// <summary>Budget per frame. Small enough that a hover never costs a dropped frame.</summary>
    private const double MillisecondsPerFrame = 2.0;
    private const int NotesBetweenTimeChecks = 256;
    /// <summary>Bump when the cache file's shape changes, so stale files are ignored.</summary>
    // 15：滑奏鏈改成算一次動作，不再照顆算（見 CollapseSlideChains）。
    private const int CacheVersion = 15;

    /// <summary>
    /// 執行期這一支分析器自己的世代，和 <see cref="CacheVersion"/> 分開。
    /// </summary>
    /// <remarks>
    /// 快取有兩個來源：<c>qt_editor/build_chart_analysis.py</c>（正式的產生器）和
    /// 這裡（曲目加進來之後、腳本還沒跑過時的退路）。檔案格式沒變、只有執行期這一支
    /// 算錯或少算的時候，不能動 <see cref="CacheVersion"/> —— 那會把腳本寫的那
    /// 幾百份一起作廢，而它們帶著執行期算不出來的東西（bpm_curve）。
    ///
    /// 2：補上最忙／最輕那兩段（<see cref="PickSections"/>）。在這之前執行期寫的
    /// 快取兩段都是 null，雷達只畫得出一個顏色。
    /// </remarks>
    private const int RuntimePass = 2;

    /// <summary>一段「值得畫」的長度。和 build_chart_analysis.py 的 SECTION_SECONDS 同值。</summary>
    private const float SectionSeconds = 12f;

    /// <summary>
    /// 一段至少要有幾顆才畫。太稀疏的話分母太小，一串跑動就能把比例撐到滿分；
    /// 而且每一首都有前奏和尾奏，不擋掉的話「最輕的一段」永遠是靜音。
    /// </summary>
    private const int MinSectionNotes = 24;

    /// <summary>一秒幾顆以上算「忙」。和 build_chart_analysis.py 的 BUSY_DENSITY 同值。</summary>
    private const float SectionBusyDensity = 12f;

    /// <summary>
    /// 沒有 param1／param2 鏈結資訊時，連續滑奏相隔多久以內算同一條。
    /// </summary>
    /// <remarks>
    /// 真的刮奏相鄰兩顆差 15～30 毫秒，150 給足了餘裕，又遠小於兩條分開的滑奏
    /// 之間。和 build_chart_analysis.py 的 SLIDE_CHAIN_GAP_MS 同一個值。
    /// </remarks>
    private const int SlideChainGapMs = 150;
    private const string CacheSuffix = ".analysis.json";

    private static readonly Dictionary<string, ChartAnalysis> completed =
        new Dictionary<string, ChartAnalysis>(StringComparer.OrdinalIgnoreCase);
    private static readonly HashSet<string> failed =
        new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The analysis right now, from memory or straight off disk.  Reading the
    /// precomputed file is a kilobyte and needs no coroutine, so callers that
    /// cannot wait a frame -- a page turn, for instance -- can just ask.
    /// </summary>
    public static ChartAnalysis GetImmediate(string chartFileName)
    {
        if (TryGet(chartFileName, out ChartAnalysis cached)) return cached;
        ChartAnalysis loaded = TryLoadPrecomputed(chartFileName);
        if (loaded != null) completed[chartFileName] = loaded;
        return loaded;
    }

    public static bool TryGet(string chartFileName, out ChartAnalysis analysis)
    {
        analysis = null;
        return !string.IsNullOrWhiteSpace(chartFileName) &&
               completed.TryGetValue(chartFileName, out analysis);
    }

    /// <summary>True once a chart has been tried and cannot be read; stops the caller retrying forever.</summary>
    public static bool HasFailed(string chartFileName)
    {
        return !string.IsNullOrWhiteSpace(chartFileName) && failed.Contains(chartFileName);
    }

    /// <summary>
    /// 這份譜面的內容變了：把算好的數字全部丟掉，下次重新算。
    /// </summary>
    /// <remarks>
    /// 快取檔案自己有一道「原始檔案大小變了就不信」的檢查（見 <see cref="TryLoadPrecomputed"/>），
    /// 但那道檢查擋不住長條尾端處理這種改動：<c>"endTime": 1500</c> 改成 <c>"endTime": 1460</c>
    /// 的位元組數一模一樣，檔案大小一個字節都沒變，於是雷達圖和密度曲線會繼續印上一版的數字。
    ///
    /// 記憶體那一份也要丟，而且不能只比字串：快取的鍵是 <c>external://</c> 開頭的譜面路徑，
    /// 而會呼叫這裡的人手上拿的是本機路徑。兩邊都還原成本機完整路徑再比。
    /// </remarks>
    public static void Forget(string localChartPath)
    {
        if (string.IsNullOrWhiteSpace(localChartPath)) return;
        string full = SafeFullPath(localChartPath);

        var stale = new List<string>();
        foreach (string key in completed.Keys)
            if (SamePath(key, full)) stale.Add(key);
        for (int i = 0; i < stale.Count; i++) completed.Remove(stale[i]);
        stale.Clear();
        foreach (string key in failed)
            if (SamePath(key, full)) stale.Add(key);
        for (int i = 0; i < stale.Count; i++) failed.Remove(stale[i]);

        try
        {
            string cachePath = full.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                ? full.Substring(0, full.Length - 5) + CacheSuffix
                : full + CacheSuffix;
            if (File.Exists(cachePath)) File.Delete(cachePath);
        }
        catch (Exception ex)
        {
            // 刪不掉也只是下次讀到舊數字，不值得讓呼叫的人失敗。
            BuildLogger.LogWarning($"ChartAnalysisCache: could not drop the cache for " +
                                   $"'{full}': {ex.Message}");
        }
    }

    private static bool SamePath(string chartFileName, string localFullPath)
    {
        if (string.IsNullOrWhiteSpace(chartFileName)) return false;
        string local = ExternalSongLibrary.ToLocalPath(chartFileName) ?? chartFileName;
        return string.Equals(SafeFullPath(local), localFullPath, StringComparison.OrdinalIgnoreCase);
    }

    private static string SafeFullPath(string path)
    {
        try { return Path.GetFullPath(path); }
        catch (Exception) { return path; }
    }

    /// <summary>
    /// Builds the analysis for one chart, spreading the work over frames.  Safe to
    /// start again for a chart already cached: it completes immediately.
    /// </summary>
    public static IEnumerator Build(string chartFileName, Action<ChartAnalysis> onComplete)
    {
        if (string.IsNullOrWhiteSpace(chartFileName)) yield break;
        if (completed.TryGetValue(chartFileName, out ChartAnalysis cached))
        {
            onComplete?.Invoke(cached);
            yield break;
        }
        if (failed.Contains(chartFileName))
        {
            onComplete?.Invoke(null);
            yield break;
        }

        // Almost always the answer is already on disk next to the chart, written
        // by qt_editor/build_chart_analysis.py.  Reading a kilobyte beats reading
        // 700, and it returns before this coroutine ever yields, so the panel
        // fills in on the same frame the pointer arrives.
        ChartAnalysis precomputed = TryLoadPrecomputed(chartFileName);
        if (precomputed != null)
        {
            completed[chartFileName] = precomputed;
            onComplete?.Invoke(precomputed);
            yield break;
        }

        // Reading the asset is the one part that has to happen on the main thread.
        string json = null;
        try
        {
            TextAsset asset = GameManager.LoadChartJsonAsset(chartFileName);
            json = asset != null ? asset.text : null;
        }
        catch (Exception ex)
        {
            BuildLogger.LogWarning($"ChartAnalysisCache: could not read '{chartFileName}': {ex.Message}");
        }

        if (string.IsNullOrEmpty(json))
        {
            failed.Add(chartFileName);
            onComplete?.Invoke(null);
            yield break;
        }

        var times = new List<int>(2048);
        var hands = new List<byte>(2048);
        var pitches = new List<int>(2048);
        var ends = new List<int>(2048);
        var indices = new List<int>(2048);
        var slideParents = new List<int>(2048);
        var isSlide = new List<bool>(2048);
        var holds = new List<bool>(2048);
        var analysis = new ChartAnalysis();
        int finishMs = 0;
        bool parsed = true;

        var stopwatch = Stopwatch.StartNew();
        using (var textReader = new StringReader(json))
        using (var reader = new JsonTextReader(textReader))
        {
            int sinceCheck = 0;
            while (true)
            {
                bool more;
                try
                {
                    more = reader.Read();
                }
                catch (Exception ex)
                {
                    BuildLogger.LogWarning($"ChartAnalysisCache: '{chartFileName}' is not readable JSON: {ex.Message}");
                    parsed = false;
                    break;
                }
                if (!more) break;

                if (reader.TokenType != JsonToken.PropertyName) continue;
                string property = reader.Value as string;

                if (string.Equals(property, "music_finish_time_msec", StringComparison.Ordinal))
                {
                    finishMs = reader.ReadAsInt32() ?? 0;
                    continue;
                }
                if (!string.Equals(property, "notes", StringComparison.Ordinal))
                {
                    // Skip() on a property name consumes its whole value, which is
                    // what keeps beat_timings and pedal_data from being decoded.
                    reader.Skip();
                    continue;
                }

                if (!reader.Read() || reader.TokenType != JsonToken.StartArray) break;
                while (reader.Read() && reader.TokenType != JsonToken.EndArray)
                {
                    if (reader.TokenType != JsonToken.StartObject) continue;
                    ReadOneNote(reader, analysis, times, hands, pitches, ends,
                        indices, slideParents, isSlide, holds);

                    if (++sinceCheck < NotesBetweenTimeChecks) continue;
                    sinceCheck = 0;
                    if (stopwatch.Elapsed.TotalMilliseconds < MillisecondsPerFrame) continue;
                    yield return null;
                    stopwatch.Restart();
                }
            }
        }

        if (!parsed || times.Count == 0)
        {
            failed.Add(chartFileName);
            onComplete?.Invoke(null);
            yield break;
        }

        // **曲長要在收鏈之前定案。** 鏈尾被收掉之後 times 的最後一顆會往前跳，
        // 一首以刮奏收尾的曲子會短掉幾百毫秒 —— 而密度是除以曲長的。
        for (int i = 0; i < times.Count; i++)
            if (times[i] > finishMs) finishMs = times[i];
        CollapseSlideChains(times, hands, pitches, ends, indices, slideParents,
            isSlide, holds);

        Summarise(analysis, times, hands, ends, finishMs);
        AnalyseTechnique(analysis, times, hands, pitches);
        PickSections(analysis, times, hands, pitches, holds);
        completed[chartFileName] = analysis;
        // A song imported after the script last ran pays this once, never again.
        WritePrecomputed(chartFileName, analysis);
        onComplete?.Invoke(analysis);
    }

    // ---- the precomputed cache ---------------------------------------------

    /// <summary>
    /// The cache sits beside its chart rather than in one index, so it cannot go
    /// out of step with a song that was moved, renamed or re-imported.  Charts
    /// that live in Resources have no file path and simply fall back to parsing.
    /// </summary>
    private static string GetCachePath(string chartFileName)
    {
        string local = ExternalSongLibrary.ToLocalPath(chartFileName);
        if (string.IsNullOrEmpty(local)) return null;
        return local.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
            ? local.Substring(0, local.Length - 5) + CacheSuffix
            : local + CacheSuffix;
    }

    private static ChartAnalysis TryLoadPrecomputed(string chartFileName)
    {
        string cachePath = GetCachePath(chartFileName);
        if (string.IsNullOrEmpty(cachePath) || !File.Exists(cachePath)) return null;

        try
        {
            JObject json = JObject.Parse(File.ReadAllText(cachePath));
            if ((int?)json["version"] != CacheVersion) return null;

            // 執行期自己的世代：只作廢執行期寫的那幾份，腳本寫的沒有這個欄位。
            int? runtimePass = (int?)json["runtime_pass"];
            if (runtimePass.HasValue && runtimePass.Value != RuntimePass) return null;
            // RuntimePass 之前執行期寫的快取沒有欄位可認，靠兩件事一起認：段落是
            // 空的，而且 bpm 曲線整條是 0（執行期算不出 bpm，腳本算得出）。稀疏到
            // 本來就挑不出段落的譜，腳本寫的那一份仍然帶著真的 bpm 曲線，不會誤判。
            // 重算一次之後就有 runtime_pass，不會再走到這裡。
            if (!runtimePass.HasValue && IsNullToken(json["peak_section"]) &&
                IsFlatCurve(json["bpm_curve"] as JArray))
                return null;

            // An edited chart must not keep reporting the old numbers.
            string chartPath = ExternalSongLibrary.ToLocalPath(chartFileName);
            if (!string.IsNullOrEmpty(chartPath) && File.Exists(chartPath) &&
                new FileInfo(chartPath).Length != ((long?)json["source_bytes"] ?? -1L))
                return null;

            var analysis = new ChartAnalysis
            {
                noteCount = (int?)json["note_count"] ?? 0,
                // 舊快取沒有這個欄位；版本號已經擋掉舊快取，退回 note_count 只是
                // 為了讓「少一個欄位」不會變成和弦厚度直接歸零。
                pressedNoteCount = (int?)json["pressed_note_count"]
                    ?? (int?)json["note_count"] ?? 0,
                holdCount = (int?)json["hold_count"] ?? 0,
                slideCount = (int?)json["slide_count"] ?? 0,
                trillCount = (int?)json["trill_count"] ?? 0,
                chordNoteCount = (int?)json["chord_note_count"] ?? 0,
                onsetCount = (int?)json["onset_count"] ?? 0,
                rightHandCount = (int?)json["right_hand_count"] ?? 0,
                leftHandCount = (int?)json["left_hand_count"] ?? 0,
                pitchedNoteCount = (int?)json["pitched_note_count"] ?? 0,
                lowestPitch = (int?)json["lowest_pitch"] ?? 0,
                highestPitch = (int?)json["highest_pitch"] ?? 0,
                lengthSeconds = (float?)json["length_seconds"] ?? 0f,
                averageDensity = (float?)json["average_density"] ?? 0f,
                peakDensity = (float?)json["peak_density"] ?? 0f,
                peakBucketTotal = (float?)json["peak_bucket_total"] ?? 0f,
                hasTechniqueData = (bool?)json["has_technique"] ?? false,
                leapRatio = (float?)json["leap_ratio"] ?? 0f,
                arpeggioRatio = (float?)json["arpeggio_ratio"] ?? 0f,
                fingerRunRatio = (float?)json["finger_run_ratio"] ?? 0f,
                trillRatio = (float?)json["trill_ratio"] ?? 0f,
                handCrossRatio = (float?)json["hand_cross_ratio"] ?? 0f,
                sustainedSeconds = (float?)json["sustained_seconds"] ?? 0f,
                staminaLoad = (float?)json["stamina_load"] ?? 0f,
                independenceRatio = (float?)json["independence_ratio"] ?? 0f,
                octaveRatio = (float?)json["octave_ratio"] ?? 0f,
                repeatRatio = (float?)json["repeat_ratio"] ?? 0f,
                peakHandRate = (float?)json["peak_hand_rate"] ?? 0f,
                peakOnsetRate = (float?)json["peak_onset_rate"] ?? 0f,
                speedLoad = (float?)json["speed_load"] ?? 0f,
                peakChordRate = (float?)json["peak_chord_rate"] ?? 0f,
                fastRunRatio = (float?)json["fast_run_ratio"] ?? 0f,
                thickRunRatio = (float?)json["thick_run_ratio"] ?? 0f,
                octaveRunRatio = (float?)json["octave_run_ratio"] ?? 0f,
                fastLeapRatio = (float?)json["fast_leap_ratio"] ?? 0f,
            };
            if (analysis.noteCount <= 0) return null;

            analysis.peakSection = ReadSection(json["peak_section"] as JObject);
            analysis.quietSection = ReadSection(json["quiet_section"] as JObject);
            ReadExcerpt(json["excerpt"] as JArray, analysis);
            ReadDensity(json["right_density"] as JArray, analysis.rightDensity);
            ReadDensity(json["left_density"] as JArray, analysis.leftDensity);
            ReadDensity(json["bpm_curve"] as JArray, analysis.bpmCurve);
            return analysis;
        }
        catch (Exception ex)
        {
            BuildLogger.LogWarning($"ChartAnalysisCache: ignoring unreadable cache '{cachePath}': {ex.Message}");
            return null;
        }
    }

    /// <summary>One stretch of the chart, carrying only what the radar plots.</summary>
    private static ChartAnalysis ReadSection(JObject json)
    {
        if (json == null) return null;
        var section = new ChartAnalysis
        {
            noteCount = (int?)json["note_count"] ?? 0,
            holdCount = (int?)json["hold_count"] ?? 0,
            peakHandRate = (float?)json["peak_hand_rate"] ?? 0f,
            peakOnsetRate = (float?)json["peak_onset_rate"] ?? 0f,
            speedLoad = (float?)json["speed_load"] ?? 0f,
            peakChordRate = (float?)json["peak_chord_rate"] ?? 0f,
            sustainedSeconds = (float?)json["sustained_seconds"] ?? 0f,
            staminaLoad = (float?)json["stamina_load"] ?? 0f,
            fastLeapRatio = (float?)json["fast_leap_ratio"] ?? 0f,
            octaveRunRatio = (float?)json["octave_run_ratio"] ?? 0f,
            handCrossRatio = (float?)json["hand_cross_ratio"] ?? 0f,
            fingerRunRatio = (float?)json["finger_run_ratio"] ?? 0f,
            arpeggioRatio = (float?)json["arpeggio_ratio"] ?? 0f,
            trillRatio = (float?)json["trill_ratio"] ?? 0f,
            repeatRatio = (float?)json["repeat_ratio"] ?? 0f,
            thickRunRatio = (float?)json["thick_run_ratio"] ?? 0f,
            hasTechniqueData = true,
        };
        return section.noteCount > 0 ? section : null;
    }

    private static JObject WriteSection(ChartAnalysis section)
    {
        if (section == null) return null;
        return new JObject
        {
            ["note_count"] = section.noteCount,
            ["hold_count"] = section.holdCount,
            ["peak_hand_rate"] = section.peakHandRate,
            ["peak_onset_rate"] = section.peakOnsetRate,
            ["speed_load"] = section.speedLoad,
            ["peak_chord_rate"] = section.peakChordRate,
            ["sustained_seconds"] = section.sustainedSeconds,
            ["stamina_load"] = section.staminaLoad,
            ["fast_leap_ratio"] = section.fastLeapRatio,
            ["octave_run_ratio"] = section.octaveRunRatio,
            ["hand_cross_ratio"] = section.handCrossRatio,
            ["finger_run_ratio"] = section.fingerRunRatio,
            ["arpeggio_ratio"] = section.arpeggioRatio,
            ["trill_ratio"] = section.trillRatio,
            ["repeat_ratio"] = section.repeatRatio,
            ["thick_run_ratio"] = section.thickRunRatio,
        };
    }

    private static JArray WriteExcerpt(ChartAnalysis analysis)
    {
        var array = new JArray();
        if (!analysis.HasExcerpt) return array;
        for (int i = 0; i < analysis.excerptPitches.Length; i++)
            array.Add(new JArray(analysis.excerptTimes[i], analysis.excerptPitches[i],
                (int)analysis.excerptHands[i]));
        return array;
    }

    private static void ReadExcerpt(JArray source, ChartAnalysis analysis)
    {
        if (source == null || source.Count == 0) return;

        int count = source.Count;
        analysis.excerptTimes = new int[count];
        analysis.excerptPitches = new int[count];
        analysis.excerptHands = new byte[count];
        for (int i = 0; i < count; i++)
        {
            if (!(source[i] is JArray entry) || entry.Count < 3) continue;
            analysis.excerptTimes[i] = (int)entry[0];
            analysis.excerptPitches[i] = (int)entry[1];
            analysis.excerptHands[i] = (byte)(int)entry[2];
        }
    }

    private static bool IsNullToken(JToken token)
    {
        return token == null || token.Type == JTokenType.Null;
    }

    /// <summary>整條都是 0 的 bpm 曲線＝執行期寫的（它根本不讀速度事件）。</summary>
    private static bool IsFlatCurve(JArray curve)
    {
        if (curve == null || curve.Count == 0) return true;
        for (int i = 0; i < curve.Count; i++)
            if (Mathf.Abs((float)curve[i]) > 0.0001f) return false;
        return true;
    }

    private static void ReadDensity(JArray source, float[] target)
    {
        if (source == null) return;
        int count = Mathf.Min(source.Count, target.Length);
        for (int i = 0; i < count; i++) target[i] = (float)source[i];
    }

    private static void WritePrecomputed(string chartFileName, ChartAnalysis analysis)
    {
        string cachePath = GetCachePath(chartFileName);
        if (string.IsNullOrEmpty(cachePath)) return;

        try
        {
            string chartPath = ExternalSongLibrary.ToLocalPath(chartFileName);
            long sourceBytes = !string.IsNullOrEmpty(chartPath) && File.Exists(chartPath)
                ? new FileInfo(chartPath).Length
                : -1L;

            var json = new JObject
            {
                ["version"] = CacheVersion,
                ["runtime_pass"] = RuntimePass,
                ["source_bytes"] = sourceBytes,
                ["note_count"] = analysis.noteCount,
                ["pressed_note_count"] = analysis.pressedNoteCount,
                ["hold_count"] = analysis.holdCount,
                ["slide_count"] = analysis.slideCount,
                ["trill_count"] = analysis.trillCount,
                ["chord_note_count"] = analysis.chordNoteCount,
                ["onset_count"] = analysis.onsetCount,
                ["right_hand_count"] = analysis.rightHandCount,
                ["left_hand_count"] = analysis.leftHandCount,
                ["pitched_note_count"] = analysis.pitchedNoteCount,
                ["lowest_pitch"] = analysis.lowestPitch,
                ["highest_pitch"] = analysis.highestPitch,
                ["length_seconds"] = analysis.lengthSeconds,
                ["average_density"] = analysis.averageDensity,
                ["peak_density"] = analysis.peakDensity,
                ["peak_bucket_total"] = analysis.peakBucketTotal,
                ["has_technique"] = analysis.hasTechniqueData,
                ["leap_ratio"] = analysis.leapRatio,
                ["arpeggio_ratio"] = analysis.arpeggioRatio,
                ["finger_run_ratio"] = analysis.fingerRunRatio,
                ["trill_ratio"] = analysis.trillRatio,
                ["hand_cross_ratio"] = analysis.handCrossRatio,
                ["sustained_seconds"] = analysis.sustainedSeconds,
                ["stamina_load"] = analysis.staminaLoad,
                ["independence_ratio"] = analysis.independenceRatio,
                ["octave_ratio"] = analysis.octaveRatio,
                ["repeat_ratio"] = analysis.repeatRatio,
                ["peak_hand_rate"] = analysis.peakHandRate,
                ["peak_onset_rate"] = analysis.peakOnsetRate,
                ["speed_load"] = analysis.speedLoad,
                ["peak_chord_rate"] = analysis.peakChordRate,
                ["fast_run_ratio"] = analysis.fastRunRatio,
                ["thick_run_ratio"] = analysis.thickRunRatio,
                ["peak_section"] = WriteSection(analysis.peakSection),
                ["quiet_section"] = WriteSection(analysis.quietSection),
                ["octave_run_ratio"] = analysis.octaveRunRatio,
                ["fast_leap_ratio"] = analysis.fastLeapRatio,
                ["excerpt"] = WriteExcerpt(analysis),
                ["right_density"] = new JArray(analysis.rightDensity),
                ["left_density"] = new JArray(analysis.leftDensity),
                ["bpm_curve"] = new JArray(analysis.bpmCurve),
            };
            File.WriteAllText(cachePath, json.ToString(Formatting.None));
        }
        catch (Exception ex)
        {
            // Not being able to cache is not a reason to fail the analysis.
            BuildLogger.LogWarning($"ChartAnalysisCache: could not write '{cachePath}': {ex.Message}");
        }
    }

    /// <summary>
    /// Reads only the five fields that matter and skips the rest of the note,
    /// including its sub_notes, which is most of the file's bulk.
    /// </summary>
    private static void ReadOneNote(JsonTextReader reader, ChartAnalysis analysis,
        List<int> times, List<byte> hands, List<int> pitches, List<int> ends,
        List<int> indices, List<int> slideParents, List<bool> isSlide,
        List<bool> holds)
    {
        int startTime = 0;
        int endTime = 0;
        int pitch = 0;
        int scalePiano = 0;
        int hand = 0;
        int noteType = 0;
        int index = -1;
        int param1 = -1;
        bool hidden = false;

        while (reader.Read() && reader.TokenType != JsonToken.EndObject)
        {
            if (reader.TokenType != JsonToken.PropertyName) continue;
            switch (reader.Value as string)
            {
                case "startTime": startTime = reader.ReadAsInt32() ?? 0; break;
                case "endTime": endTime = reader.ReadAsInt32() ?? 0; break;
                case "pitch": pitch = reader.ReadAsInt32() ?? 0; break;
                case "scale_piano": scalePiano = reader.ReadAsInt32() ?? 0; break;
                case "hand": hand = reader.ReadAsInt32() ?? 0; break;
                case "note_type": noteType = reader.ReadAsInt32() ?? 0; break;
                // 滑奏鏈：param1 是前一顆的 index，-1 ＝ 鏈頭。
                case "index": index = reader.ReadAsInt32() ?? -1; break;
                case "param1": param1 = reader.ReadAsInt32() ?? -1; break;
                case "hidden": hidden = reader.ReadAsBoolean() ?? false; break;
                default: reader.Skip(); break;
            }
        }

        // 隱藏音符在遊戲裡沒有按鍵——`Chart.NormaliseHiddenNotes` 會把它們折進
        // 寄主的 sub_note，只發聲、不用打。算進分析的話難度雷達就是拿**完整的
        // 事件集**去算，而同一首歌的四個難度事件集本來就完全相同：normal 和
        // real 會畫出一模一樣的雷達圖。實測鬼火的 normal 只有 833 顆要打，
        // 檔案裡卻有 3474 顆。
        if (hidden) return;

        // Legacy charts index the keyboard 1..88 instead of by MIDI number.
        if (pitch <= 0 && scalePiano > 0) pitch = scalePiano + 20;

        analysis.noteCount++;
        // The bitmask vocabulary: 0x02 long, 0x04 slide, 0x40 trill.
        if ((noteType & 0x02) != 0) analysis.holdCount++;
        if ((noteType & 0x04) != 0) analysis.slideCount++;
        if ((noteType & 0x40) != 0) analysis.trillCount++;

        // hand 0 is the right hand; anything else (including the "both" value 2)
        // is drawn on the left side.
        if (hand == 0) analysis.rightHandCount++;
        else analysis.leftHandCount++;

        if (pitch > 0)
        {
            analysis.pitchedNoteCount++;
            if (analysis.lowestPitch == 0 || pitch < analysis.lowestPitch) analysis.lowestPitch = pitch;
            if (pitch > analysis.highestPitch) analysis.highestPitch = pitch;
        }

        times.Add(startTime);
        hands.Add((byte)(hand == 0 ? 0 : 1));
        pitches.Add(pitch);
        ends.Add(Mathf.Max(endTime, startTime));
        indices.Add(index);
        // 非滑奏一律記 -1：鏈結只在滑奏之間有意義。
        slideParents.Add((noteType & 0x04) != 0 ? param1 : -1);
        isSlide.Add((noteType & 0x04) != 0);
        // 長押要逐顆記下來：分段的 HoldRatio 分母是那一段的音符數，不是整首的。
        // **看 0x02，不要拿 endTime 比。** 被修過長度的長條會留下 endTime == startTime。
        holds?.Add((noteType & 0x02) != 0);
    }

    /// <summary>One moment of one hand: the lowest and highest note it plays there.</summary>
    /// <summary>從容的移動速度（半音/秒）と60 = 八度跳躍給你 200 毫秒。</summary>
    private const float ComfortableTravel = 60f;
    /// <summary>一個發聲點最多算幾個。沒上限的話一次極端移動就能獨占整整一秒。</summary>
    private const float TravelWeightCap = 3f;

    /// <summary>See <see cref="ChartAnalysis.speedLoad"/>.</summary>
    private static float MeasureSpeedLoad(List<int> times, List<Onset> right, List<Onset> left)
    {
        var urgency = new Dictionary<int, float>();
        for (int h = 0; h < 2; h++)
        {
            List<Onset> seq = h == 0 ? right : left;
            for (int i = 1; i < seq.Count; i++)
            {
                float gap = (seq[i].time - seq[i - 1].time) / 1000f;
                if (gap <= 0f || gap > 1f) continue;   // 超過一秒就不是被逼的
                float travel = Mathf.Abs(seq[i].Centre - seq[i - 1].Centre) / gap;
                if (!urgency.TryGetValue(seq[i].time, out float best) || travel > best)
                    urgency[seq[i].time] = travel;
            }
        }

        var pointTimes = new List<int>(times.Count);
        var weights = new List<float>(times.Count);
        int previous = int.MinValue;
        for (int i = 0; i < times.Count; i++)
        {
            if (previous != int.MinValue && times[i] - previous < ChordWindowMs) continue;
            previous = times[i];
            urgency.TryGetValue(times[i], out float travel);
            pointTimes.Add(times[i]);
            weights.Add(Mathf.Clamp(travel / ComfortableTravel, 1f, TravelWeightCap));
        }

        float peak = 0f;
        float running = 0f;
        int start = 0;
        for (int i = 0; i < pointTimes.Count; i++)
        {
            running += weights[i];
            while (pointTimes[i] - pointTimes[start] > 1000)
            {
                running -= weights[start];
                start++;
            }
            if (running > peak) peak = running;
        }
        return peak;
    }

    private struct Onset
    {
        public int time;
        public int low;
        public int high;
        public float Centre => (low + high) * 0.5f;
    }

    /// <summary>
    /// What the hands actually have to do, read from pitch rather than from the
    /// authored note flags.  The gesture bits (slide, trill) are set in only 14
    /// of this library's 121 charts, so on their own they describe almost
    /// nothing; leaps, arpeggios, finger runs and hand crossings are all visible
    /// in the pitch line of any chart that carries pitch at all.
    /// </summary>
    /// <summary>
    /// 只針對一段時間算一份技法分析。
    /// </summary>
    /// <remarks>
    /// 練習室要標出「這一段難在哪一種」，用的必須是**和譜面分析同一套判準**：同樣
    /// 的雙音跑動、高速八度、琶音、顫音定義，同樣的門檻。自己另外寫一套近似的指標
    /// 只會得到兩份互相矛盾的說法 —— 整首說「靠雙音跑動」，某一段卻說「靠和弦」，
    /// 使用者不知道該信哪一個。
    ///
    /// 回傳的分析只填得出技法相關的欄位（密度那幾項需要整首的長度才有意義）。
    /// </remarks>
    public static ChartAnalysis AnalyseWindow(IReadOnlyList<NoteData> notes,
        float fromMs, float toMs)
    {
        if (notes == null || notes.Count == 0) return null;

        var analysis = new ChartAnalysis();
        var times = new List<int>();
        var hands = new List<byte>();
        var pitches = new List<int>();
        var indices = new List<int>();
        var slideParents = new List<int>();
        var isSlide = new List<bool>();

        for (int i = 0; i < notes.Count; i++)
        {
            NoteData note = notes[i];
            if (note == null) continue;
            if (note.startTime < fromMs || note.startTime >= toMs) continue;

            int pitch = note.pitch >= PianoVisualLayout.PianoMidiMin &&
                        note.pitch <= PianoVisualLayout.PianoMidiMax
                ? note.pitch
                : (note.scale_piano >= 1 && note.scale_piano <= PianoVisualLayout.PianoKeyCount
                    ? PianoVisualLayout.PianoMidiMin + note.scale_piano - 1
                    : 0);

            times.Add(Mathf.RoundToInt(note.startTime));
            hands.Add((byte)(note.hand == 0 ? 0 : 1));
            pitches.Add(pitch);
            indices.Add(note.index);
            slideParents.Add((note.note_type & 0x04) != 0 ? note.param1 : -1);
            isSlide.Add((note.note_type & 0x04) != 0);
            analysis.noteCount++;
            if (pitch > 0) analysis.pitchedNoteCount++;
            if (note.hand == 0) analysis.rightHandCount++; else analysis.leftHandCount++;
        }

        if (analysis.noteCount == 0) return null;
        CollapseSlideChains(times, hands, pitches, new List<int>(), indices,
            slideParents, isSlide);
        analysis.pressedNoteCount = times.Count;
        AnalyseTechnique(analysis, times, hands, pitches);
        return analysis;
    }

    /// <summary>
    /// 把每一條滑奏鏈收成一次動作，就地改四條平行清單。
    /// </summary>
    /// <remarks>
    /// 滑奏（note_type 的 0x04）在檔案裡是一串音符，靠 param1／param2 串成鏈
    /// （前一顆／後一顆的 index，-1 ＝ 鏈頭／鏈尾）。遊戲裡玩家做的是**一次持續
    /// 接觸** —— <c>JudgmentManager</c> 的滑奏分支只問「手指在不在範圍內」，整條鏈
    /// 靠同一次滑過去滿足。照顆算的話一條 46 顆、400 毫秒的下行刮奏會變成「最忙
    /// 一秒 38 個節奏點」，而那個數字單手不可能做到。
    ///
    /// **只收難度那一邊。** <c>noteCount</c>／連段數／計分照顆算（每一顆滑奏各自
    /// <c>ResolveGesture</c> 一次），所以它們在 <c>ReadOneNote</c> 裡就已經加完，
    /// 不經過這裡。
    ///
    /// 這一份要和 <c>qt_editor/build_chart_analysis.py</c> 的 <c>collapse_slide_chains</c>
    /// 完全一致 —— 那一支是正式的產生器，這裡只是沒有快取時的退路，兩邊算出不同的
    /// 數字的話，同一份譜會因為「有沒有快取」而顯示不同的難度。
    /// </remarks>
    private static void CollapseSlideChains(List<int> times, List<byte> hands,
        List<int> pitches, List<int> ends, List<int> indices, List<int> slideParents,
        List<bool> isSlide, List<bool> holds = null)
    {
        int count = times.Count;
        if (count == 0) return;

        var slideIndices = new HashSet<int>();
        for (int i = 0; i < count; i++)
            if (isSlide[i] && indices[i] >= 0) slideIndices.Add(indices[i]);

        var drop = new bool[count];
        bool linked = false;
        for (int i = 0; i < count; i++)
        {
            if (!isSlide[i]) continue;
            int parent = slideParents[i];
            if (parent < 0 || !slideIndices.Contains(parent)) continue;
            drop[i] = true;
            linked = true;
        }

        if (!linked)
        {
            // 整份譜都沒有鏈結資訊（手寫的、或從別的格式轉進來的）：退回
            // 「同一手、相隔 SlideChainGapMs 以內的連續滑奏算同一條」。
            int lastRight = int.MinValue, lastLeft = int.MinValue;
            bool haveRight = false, haveLeft = false;
            for (int i = 0; i < count; i++)
            {
                if (!isSlide[i]) continue;
                bool right = hands[i] == 0;
                bool have = right ? haveRight : haveLeft;
                int last = right ? lastRight : lastLeft;
                if (have && times[i] - last <= SlideChainGapMs) drop[i] = true;
                if (right) { lastRight = times[i]; haveRight = true; }
                else { lastLeft = times[i]; haveLeft = true; }
            }
        }

        int write = 0;
        for (int read = 0; read < count; read++)
        {
            if (drop[read]) continue;
            times[write] = times[read];
            hands[write] = hands[read];
            pitches[write] = pitches[read];
            if (ends.Count == count) ends[write] = ends[read];
            if (holds != null && holds.Count == count) holds[write] = holds[read];
            write++;
        }
        if (write == count) return;
        times.RemoveRange(write, count - write);
        hands.RemoveRange(write, count - write);
        pitches.RemoveRange(write, count - write);
        if (ends.Count == count) ends.RemoveRange(write, count - write);
        if (holds != null && holds.Count == count) holds.RemoveRange(write, count - write);
    }

    /// <summary>
    /// 挑出最忙和最輕的十二秒，算成兩份只給雷達用的分析。
    /// </summary>
    /// <remarks>
    /// 雷達上三個顏色：整首（墨色）、最忙十二秒（紅）、最輕十二秒（藍）。沒有這兩段
    /// 的話圖上只剩一個顏色 —— 曲庫裡 7 份譜就是這樣，它們是在腳本上次跑過之後才加
    /// 進來的，只走得到執行期這條退路，而這條退路以前根本不算段落。
    ///
    /// **幾乎空的窗要先丟掉。** 每一首都有前奏或尾奏，不丟的話「最輕的一段」永遠是
    /// 靜音，畫出來是一個點，對寫法沒有任何說明。門檻 <see cref="MinSectionNotes"/>
    /// 顆，而且至少要留下兩個窗才畫（只剩一個的話最忙和最輕是同一段）。稀疏的譜
    /// （曲庫裡 1 顆/秒上下的那幾份）本來就不會有兩個合格的窗，那是刻意的。
    ///
    /// 這一份要和 <c>build_chart_analysis.py</c> 的 <c>pick_sections</c> 給出同樣的
    /// 答案：同一首譜不該因為「快取是誰寫的」而畫出不同的雷達。
    /// </remarks>
    private static void PickSections(ChartAnalysis analysis, List<int> times,
        List<byte> hands, List<int> pitches, List<bool> holds)
    {
        if (analysis == null || times.Count == 0 || analysis.lengthSeconds <= 0f) return;

        int window = Mathf.RoundToInt(SectionSeconds * 1000f);
        var buckets = new Dictionary<int, List<int>>();
        var order = new List<int>();
        for (int i = 0; i < times.Count; i++)
        {
            int key = Mathf.FloorToInt(times[i] / (float)window);
            if (!buckets.TryGetValue(key, out List<int> group))
            {
                group = new List<int>();
                buckets[key] = group;
                order.Add(key);
            }
            group.Add(i);
        }

        order.Sort();
        var usable = new List<List<int>>();
        for (int i = 0; i < order.Count; i++)
        {
            List<int> group = buckets[order[i]];
            if (group.Count >= MinSectionNotes) usable.Add(group);
        }
        if (usable.Count < 2) return;

        // 平手取最後一個忙的、最前一個輕的 —— 和 Python 那邊 sort(key=len) 之後
        // 取頭尾的結果一致（穩定排序）。
        int busiest = 0;
        int quietest = 0;
        for (int i = 1; i < usable.Count; i++)
        {
            if (usable[i].Count >= usable[busiest].Count) busiest = i;
            if (usable[i].Count < usable[quietest].Count) quietest = i;
        }

        analysis.peakSection = SectionOf(usable[busiest], times, hands, pitches, holds,
            analysis.lengthSeconds);
        analysis.quietSection = SectionOf(usable[quietest], times, hands, pitches, holds,
            analysis.lengthSeconds);
    }

    /// <summary>一段的雷達指標。</summary>
    /// <remarks>
    /// 雷達畫的東西除了耐力以外都是**強度量**（速率、比例），一段和整首可以直接比。
    /// 耐力是秒數的累計，十二秒的窗再怎麼硬也到不了整首的水位，所以它要投影：
    /// 「整首都照這一段的樣子彈的話會累成怎樣」。這樣讀出來的分段雷達回答的是
    /// 「整首都是這一段會變成什麼譜」，那才是值得疊在整首形狀上比的東西。
    /// </remarks>
    private static ChartAnalysis SectionOf(List<int> members, List<int> times,
        List<byte> hands, List<int> pitches, List<bool> holds, float projectionSeconds)
    {
        int count = members.Count;
        if (count == 0) return null;

        var sectionTimes = new List<int>(count);
        var sectionHands = new List<byte>(count);
        var sectionPitches = new List<int>(count);
        var section = new ChartAnalysis();
        bool haveHolds = holds != null && holds.Count == times.Count;
        for (int i = 0; i < count; i++)
        {
            int at = members[i];
            sectionTimes.Add(times[at]);
            sectionHands.Add(hands[at]);
            sectionPitches.Add(pitches[at]);
            if (pitches[at] > 0) section.pitchedNoteCount++;
            if (haveHolds && holds[at]) section.holdCount++;
            if (hands[at] == 0) section.rightHandCount++; else section.leftHandCount++;
        }

        // 這裡的 noteCount 已經是「按了幾次」：進來的清單收過滑奏鏈了。
        //
        // **只填快取讀得回來的欄位。** WriteSection／ReadSection 只來回十六個欄位，
        // 填了別的（pressedNoteCount、lengthSeconds）會讓「這一次算出來的」和
        // 「下次從快取讀回來的」是兩份不同的東西，雷達就會在重開之後變形。
        section.noteCount = count;
        float span = Mathf.Max(0.5f,
            (sectionTimes[count - 1] - sectionTimes[0]) / 1000f);
        section.peakHandRate = MeasurePeakHandRate(sectionTimes, sectionHands);
        section.peakOnsetRate = MeasurePeakOnsetRate(sectionTimes);
        section.peakChordRate = MeasurePeakChordRate(sectionTimes, sectionHands);
        section.sustainedSeconds = SectionBusyFraction(sectionTimes, span) * projectionSeconds;
        section.staminaLoad = ProjectStaminaLoad(count, span, projectionSeconds);
        // 速度和那八個技法比例都在這裡面算，用的是和整首完全同一套判準。
        AnalyseTechnique(section, sectionTimes, sectionHands, sectionPitches);
        return section;
    }

    /// <summary>這一段有多少比例的秒數在忙線以上。</summary>
    private static float SectionBusyFraction(List<int> times, float spanSeconds)
    {
        if (spanSeconds <= 0f || times.Count == 0) return 0f;

        int origin = times[0];
        var seconds = new Dictionary<int, int>();
        for (int i = 0; i < times.Count; i++)
        {
            int at = (times[i] - origin) / 1000;
            seconds.TryGetValue(at, out int had);
            seconds[at] = had + 1;
        }

        int total = Mathf.Max(1, Mathf.FloorToInt(spanSeconds + 0.999f));
        int busy = 0;
        for (int i = 0; i < total; i++)
            if (seconds.TryGetValue(i, out int had) && had >= SectionBusyDensity) busy++;
        return (float)busy / total;
    }

    /// <summary>一小段的耐力，換算成「整首都這樣的話」。</summary>
    private static float ProjectStaminaLoad(int noteCount, float spanSeconds,
        float projectionSeconds)
    {
        if (noteCount <= 0 || spanSeconds <= 0f || projectionSeconds <= 0f) return 0f;
        float excess = noteCount / spanSeconds - StaminaRest;
        if (excess <= 0f) return 0f;
        return Mathf.Pow(excess, StaminaAlpha) * projectionSeconds *
               Mathf.Pow(projectionSeconds / StaminaReferenceSeconds, StaminaGamma - 1f);
    }

    private static void AnalyseTechnique(ChartAnalysis analysis,
        List<int> times, List<byte> hands, List<int> pitches)
    {
        // Below half coverage the pitch line is too patchy to draw conclusions from.
        if (analysis.noteCount == 0 || analysis.pitchedNoteCount < analysis.noteCount / 2) return;

        // 技法比例的分母是「按了幾次」，不是「譜上有幾顆」：times 進來時滑奏鏈
        // 已經收過（見 CollapseSlideChains），而一條刮奏會同時觸發音階跑動、
        // 琶音和跨度三個偵測器 —— 照顆算會把靈巧和跨度兩軸整個灌爆。
        int pressedCount = Mathf.Max(1, times.Count);

        var right = new List<Onset>(times.Count / 2 + 1);
        var left = new List<Onset>(times.Count / 2 + 1);
        for (int i = 0; i < times.Count; i++)
        {
            if (pitches[i] <= 0) continue;
            List<Onset> target = hands[i] == 0 ? right : left;
            // The note list is time-ordered, so a repeat of the last time is a chord.
            if (target.Count > 0 && target[target.Count - 1].time == times[i])
            {
                Onset last = target[target.Count - 1];
                if (pitches[i] < last.low) last.low = pitches[i];
                if (pitches[i] > last.high) last.high = pitches[i];
                target[target.Count - 1] = last;
                continue;
            }
            target.Add(new Onset { time = times[i], low = pitches[i], high = pitches[i] });
        }

        int leaps = 0;
        int quickMoves = 0;
        int arpeggioNotes = 0;
        int runNotes = 0;
        int fastRunNotes = 0;
        int thickRunOnsets = 0;
        int trillNotes = 0;
        for (int h = 0; h < 2; h++)
        {
            List<Onset> seq = h == 0 ? right : left;
            CountLeaps(seq, ref leaps, ref quickMoves);
            arpeggioNotes += CountArpeggioNotes(seq);
            runNotes += CountFingerRunNotes(seq, 110, 5);
            fastRunNotes += CountFingerRunNotes(seq, 70, 6);
            thickRunOnsets += CountThickRunOnsets(seq);
            trillNotes += CountTrillNotes(seq);
        }

        analysis.speedLoad = MeasureSpeedLoad(times, right, left);
        analysis.hasTechniqueData = true;
        analysis.leapRatio = quickMoves > 0 ? (float)leaps / quickMoves : 0f;
        analysis.arpeggioRatio = (float)arpeggioNotes / pressedCount;
        analysis.fingerRunRatio = (float)runNotes / pressedCount;
        analysis.fastRunRatio = (float)fastRunNotes / pressedCount;
        analysis.thickRunRatio = (float)thickRunOnsets / pressedCount;
        analysis.trillRatio = (float)trillNotes / pressedCount;
        analysis.handCrossRatio = MeasureHandCrossing(right, left);

        int octaveGrabs = 0;
        int onsets = 0;
        int repeated = 0;
        for (int h = 0; h < 2; h++)
        {
            List<Onset> seq = h == 0 ? right : left;
            onsets += seq.Count;
            for (int i = 0; i < seq.Count; i++)
                if (seq[i].high - seq[i].low == 12) octaveGrabs++;
            repeated += CountRepeatedNotes(seq);
        }
        analysis.octaveRatio = onsets > 0 ? (float)octaveGrabs / onsets : 0f;
        analysis.repeatRatio = (float)repeated / pressedCount;

        int octaveRun = 0;
        int fastLeaps = 0;
        for (int h = 0; h < 2; h++)
        {
            List<Onset> seq = h == 0 ? right : left;
            octaveRun += CountOctaveRunOnsets(seq);
            fastLeaps += CountFastLeaps(seq);
        }
        analysis.octaveRunRatio = (float)octaveRun / pressedCount;
        // 分母和 leapRatio 同一個。除以「快到那個程度的移動」會讓它變成條件機率，
        // 見 CountFastLeaps。
        analysis.fastLeapRatio = quickMoves > 0 ? (float)fastLeaps / quickMoves : 0f;
    }

    /// <summary>
    /// Three or more octaves in a row taken at speed -- an octave passage, which
    /// is a different job from reaching one octave now and then.
    /// </summary>
    private static int CountOctaveRunOnsets(List<Onset> seq)
    {
        int total = 0;
        int i = 0;
        while (i < seq.Count - 1)
        {
            int j = i;
            int length = 1;
            while (j < seq.Count - 1)
            {
                if (seq[j + 1].time - seq[j].time > 180) break;
                if (seq[j].high - seq[j].low != 12) break;
                if (seq[j + 1].high - seq[j + 1].low != 12) break;
                j++;
                length++;
            }
            if (length >= 3 && seq[i].high - seq[i].low == 12) total += length;
            i = Mathf.Max(j, i + 1);
        }
        return total;
    }

    /// <summary>Octave jumps taken inside 120ms, against every move that fast.</summary>
    /// <summary>
    /// Octave jumps taken inside 120ms.
    /// </summary>
    /// <remarks>
    /// Counted, not divided: the caller measures these against every move, the
    /// same denominator <see cref="CountLeaps"/> uses. Dividing by "moves that
    /// fast" instead made this a conditional probability -- among the moves you
    /// happen to take quickly, how many were leaps -- so a sparse chart with
    /// eleven fast moves, three of them jumps, outscored a chart that leaps at
    /// speed the whole way through. It also let the fast ratio exceed the plain
    /// one, which made the pair read as unrelated measures rather than as a
    /// subset of the same thing.
    /// </remarks>
    private static int CountFastLeaps(List<Onset> seq)
    {
        int leaps = 0;
        for (int i = 1; i < seq.Count; i++)
        {
            if (seq[i].time - seq[i - 1].time > 120) continue;
            if (Mathf.Abs(seq[i].Centre - seq[i - 1].Centre) >= 12f) leaps++;
        }

        return leaps;
    }

    /// <summary>
    /// One finger holding while the others keep moving.  A note only counts when
    /// a note that started strictly earlier is still sounding, so the members of
    /// a block chord do not count each other.
    /// </summary>
    private static float MeasureIndependence(List<int> times, List<byte> hands, List<int> ends)
    {
        if (times.Count == 0) return 0f;

        int overlapping = 0;
        for (int h = 0; h < 2; h++)
        {
            // The note list is time-ordered, so each hand's slice is too.
            int cursor = 0;
            int latestEnd = int.MinValue;
            for (int i = 0; i < times.Count; i++)
            {
                if (hands[i] != h) continue;
                // times is globally sorted, so this pointer only ever moves forward.
                while (cursor < times.Count && times[cursor] < times[i])
                {
                    if (hands[cursor] == h && ends[cursor] > latestEnd) latestEnd = ends[cursor];
                    cursor++;
                }
                // 30ms of slack: a chord released a hair late is not independence.
                if (latestEnd > times[i] + 30) overlapping++;
            }
        }
        return (float)overlapping / times.Count;
    }

    /// <summary>
    /// Busiest second of a single hand, counted in strikes rather than notes: a
    /// four-note chord is one movement, not four, so this stays a speed measure
    /// and does not just repeat how chord-heavy the chart is.
    /// </summary>
    /// <summary>Busiest second of one hand counted in notes, not in strikes.</summary>
    private static float MeasurePeakChordRate(List<int> times, List<byte> hands)
    {
        int peak = 0;
        var notes = new List<int>(times.Count / 2 + 1);
        for (int h = 0; h < 2; h++)
        {
            notes.Clear();
            for (int i = 0; i < times.Count; i++)
                if (hands[i] == h) notes.Add(times[i]);

            int start = 0;
            for (int i = 0; i < notes.Count; i++)
            {
                while (notes[i] - notes[start] > 1000) start++;
                int inWindow = i - start + 1;
                if (inWindow > peak) peak = inWindow;
            }
        }
        return peak;
    }

    /// <summary>
    /// 和弦要併成一次擊鍵，允許的誤差。
    /// </summary>
    /// <remarks>
    /// **是容差，不是相等。** 原本用「時間完全相等」去重，只併得掉寫在同一毫秒上
    /// 的和弦。曲庫有 19% 的譜把和弦攤在 1～7 毫秒內，其中 8% 的譜光是這樣就足以
    /// 改變尖峰值 —— 中位差 9 下/秒、最糟 24。那等於「譜很厚」被讀成「譜很快」，
    /// 正是數擊鍵這件事要避免的。
    /// </remarks>
    private const int ChordWindowMs = 8;

    /// <summary>可以無限撐下去的水位（每秒音符數）。低於這個不累積疲勞。</summary>
    private const float StaminaRest = 6f;
    /// <summary>連續時間的指數。1 = 線性，大於 1 = 連續的更貴。</summary>
    private const float StaminaGamma = 1.3f;
    /// <summary>
    /// 強度的指數。
    /// </summary>
    /// <remarks>
    /// 線性的話，「5 秒的高密度」永遠贏不了「60 秒的中密度」—— 可是密度夠高
    /// 的話五秒就受不了了。1.6 是這個曲庫裡和難度相關最高的值（0.914），也剛好
    /// 是那個比較翻轉的地方：5 秒 30 顆/秒得 383、60 秒 8 顆/秒得 182；1.3 時兩者
    /// 打平，1.0 時耐久贏。
    /// </remarks>
    private const float StaminaAlpha = 1.6f;
    /// <summary>喘幾秒不算中斷。</summary>
    private const int StaminaGapSeconds = 2;
    /// <summary>把時長加權換成看得懂的單位：以一分鐘為基準的「額外音符數」。</summary>
    private const float StaminaReferenceSeconds = 60f;

    /// <summary>See <see cref="ChartAnalysis.staminaLoad"/>.</summary>
    private static float MeasureStaminaLoad(List<int> times)
    {
        if (times.Count == 0) return 0f;

        int slots = times[times.Count - 1] / 1000 + 1;
        var curve = new int[slots];
        for (int i = 0; i < times.Count; i++)
        {
            int slot = times[i] / 1000;
            if (slot >= 0 && slot < slots) curve[slot]++;
        }

        float total = 0f;
        int at = 0;
        while (at < slots)
        {
            if (curve[at] - StaminaRest <= 0f) { at++; continue; }

            int lastBusy = at;
            float excess = 0f;
            for (int j = at; j < slots; j++)
            {
                if (curve[j] - StaminaRest > 0f)
                {
                    excess += Mathf.Pow(curve[j] - StaminaRest, StaminaAlpha);
                    lastBusy = j;
                }
                else if (j - lastBusy >= StaminaGapSeconds) break;
            }
            float seconds = lastBusy - at + 1;
            total += excess * Mathf.Pow(seconds / StaminaReferenceSeconds, StaminaGamma - 1f);
            at = lastBusy + 1;
        }
        return total;
    }

    /// <summary>Busiest second in rhythm points, both hands together.</summary>
    /// <remarks>times 已照時間排序（呼叫處和底下的滑動窗都這樣假設）。</remarks>
    private static float MeasurePeakOnsetRate(List<int> times)
    {
        var onsets = new List<int>(times.Count);
        int previous = int.MinValue;
        for (int i = 0; i < times.Count; i++)
        {
            if (previous != int.MinValue && times[i] - previous < ChordWindowMs) continue;
            previous = times[i];
            onsets.Add(times[i]);
        }

        int peak = 0;
        int start = 0;
        for (int i = 0; i < onsets.Count; i++)
        {
            while (onsets[i] - onsets[start] > 1000) start++;
            int inWindow = i - start + 1;
            if (inWindow > peak) peak = inWindow;
        }
        return peak;
    }

    private static float MeasurePeakHandRate(List<int> times, List<byte> hands)
    {
        int peak = 0;
        var onsets = new List<int>(times.Count / 2 + 1);
        for (int h = 0; h < 2; h++)
        {
            onsets.Clear();
            for (int i = 0; i < times.Count; i++)
            {
                if (hands[i] != h) continue;
                if (onsets.Count > 0 && times[i] - onsets[onsets.Count - 1] < ChordWindowMs) continue;
                onsets.Add(times[i]);
            }

            int start = 0;
            for (int i = 0; i < onsets.Count; i++)
            {
                while (onsets[i] - onsets[start] > 1000) start++;
                int inWindow = i - start + 1;
                if (inWindow > peak) peak = inWindow;
            }
        }
        return peak;
    }

    /// <summary>Four or more strikes of the same single pitch in quick succession.</summary>
    private static int CountRepeatedNotes(List<Onset> seq)
    {
        int total = 0;
        int i = 0;
        while (i < seq.Count - 1)
        {
            int j = i;
            int length = 1;
            while (j < seq.Count - 1)
            {
                if (seq[j + 1].time - seq[j].time > 160) break;
                if (seq[j].low != seq[j].high) break;
                if (seq[j + 1].low != seq[j].low || seq[j + 1].high != seq[j].high) break;
                j++;
                length++;
            }
            if (length >= 4) total += length;
            i = Mathf.Max(j, i + 1);
        }
        return total;
    }

    /// <summary>
    /// A leap is a quick move whose centre jumps an octave, or a single grab that
    /// spans one -- both are the same demand on the hand.
    /// </summary>
    private static void CountLeaps(List<Onset> seq, ref int leaps, ref int quickMoves)
    {
        for (int i = 1; i < seq.Count; i++)
        {
            if (seq[i].time - seq[i - 1].time > 250) continue;
            quickMoves++;
            if (Mathf.Abs(seq[i].Centre - seq[i - 1].Centre) >= 12f ||
                seq[i].high - seq[i].low >= 12) leaps++;
        }
    }

    /// <summary>Four or more chord-tone steps in one direction: a broken chord.</summary>
    private static int CountArpeggioNotes(List<Onset> seq)
    {
        int total = 0;
        int i = 0;
        while (i < seq.Count - 1)
        {
            int j = i;
            int direction = 0;
            int length = 1;
            while (j < seq.Count - 1)
            {
                if (seq[j + 1].time - seq[j].time > 200) break;
                float interval = seq[j + 1].Centre - seq[j].Centre;
                float size = Mathf.Abs(interval);
                if (size < 2f || size > 7f) break;
                int step = interval > 0f ? 1 : -1;
                if (direction == 0) direction = step;
                else if (step != direction) break;
                j++;
                length++;
            }
            if (length >= 4) total += length;
            i = Mathf.Max(j, i + 1);
        }
        return total;
    }

    /// <summary>
    /// Chords sitting inside a fast run: doubling that never slows down.
    /// </summary>
    /// <remarks>
    /// Playing 1-5 and 3 together in the middle of a scale or an arpeggio, at
    /// the same tempo as the single notes around it, is a different job from
    /// either the run or the chord alone: the hand has to keep the passage
    /// moving while some fingers are committed. Counted as the doubled onsets
    /// inside runs that already qualify as fast passagework.
    /// </remarks>
    private static int CountThickRunOnsets(List<Onset> seq)
    {
        int total = 0;
        int i = 0;
        while (i < seq.Count - 1)
        {
            int j = i;
            int length = 1;
            while (j < seq.Count - 1)
            {
                if (seq[j + 1].time - seq[j].time > 110) break;
                if (Mathf.Abs(seq[j + 1].Centre - seq[j].Centre) > 4f) break;
                j++;
                length++;
            }
            if (length >= 5)
                for (int k = i; k <= j; k++)
                    if (seq[k].high > seq[k].low) total++;
            i = Mathf.Max(j, i + 1);
        }
        return total;
    }

    /// <summary>
    /// Near-stepwise notes in a row: a scale or a finger passage.
    /// </summary>
    /// <remarks>
    /// <paramref name="gap"/> is the most time allowed between notes and
    /// <paramref name="minimum"/> the shortest run that counts, so one walk
    /// serves both the ordinary passage and the high-speed one: 110ms is about
    /// nine notes a second, 70ms about fourteen.
    /// </remarks>
    private static int CountFingerRunNotes(List<Onset> seq, int gap, int minimum)
    {
        int total = 0;
        int i = 0;
        while (i < seq.Count - 1)
        {
            int j = i;
            int length = 1;
            while (j < seq.Count - 1)
            {
                if (seq[j + 1].time - seq[j].time > gap) break;
                if (Mathf.Abs(seq[j + 1].Centre - seq[j].Centre) > 4f) break;
                j++;
                length++;
            }
            if (length >= minimum) total += length;
            i = Mathf.Max(j, i + 1);
        }
        return total;
    }

    /// <summary>Six or more fast alternations between the same two pitches.</summary>
    private static int CountTrillNotes(List<Onset> seq)
    {
        int total = 0;
        int i = 0;
        while (i < seq.Count - 2)
        {
            int j = i;
            int length = 1;
            while (j < seq.Count - 2)
            {
                if (seq[j + 1].time - seq[j].time > 140) break;
                if (seq[j + 2].low != seq[j].low || seq[j + 2].high != seq[j].high) break;
                if (seq[j + 1].low == seq[j].low) break;
                j++;
                length++;
            }
            if (length >= 6) total += length;
            i = Mathf.Max(j, i + 1);
        }
        return total;
    }

    /// <summary>
    /// Hand crossing: at a moment both hands play, the left hand's lowest note is
    /// above the right hand's highest.  Strict on purpose -- an overlap of a note
    /// or two is ordinary two-hand writing, not a crossing.
    /// </summary>
    private static float MeasureHandCrossing(List<Onset> right, List<Onset> left)
    {
        int together = 0;
        int crossed = 0;
        int r = 0;
        for (int l = 0; l < left.Count && r < right.Count; l++)
        {
            while (r < right.Count && right[r].time < left[l].time) r++;
            if (r >= right.Count || right[r].time != left[l].time) continue;
            together++;
            if (left[l].low > right[r].high) crossed++;
        }
        return together > 0 ? (float)crossed / together : 0f;
    }

    private static void Summarise(ChartAnalysis analysis, List<int> times, List<byte> hands,
        List<int> ends, int finishMs)
    {
        int lastTime = 0;
        for (int i = 0; i < times.Count; i++)
            if (times[i] > lastTime) lastTime = times[i];

        int spanMs = Mathf.Max(finishMs, lastTime);
        analysis.lengthSeconds = spanMs / 1000f;
        if (spanMs <= 0) return;

        // Chord notes: runs of equal start times.  The note list is written in
        // time order, so one pass over it is enough.
        int runLength = 1;
        for (int i = 1; i <= times.Count; i++)
        {
            bool sameAsPrevious = i < times.Count && times[i] == times[i - 1];
            if (sameAsPrevious)
            {
                runLength++;
                continue;
            }
            if (runLength >= 2) analysis.chordNoteCount += runLength;
            analysis.onsetCount++;
            runLength = 1;
        }

        for (int i = 0; i < times.Count; i++)
        {
            int bucket = Mathf.Clamp(
                Mathf.FloorToInt((float)times[i] / spanMs * ChartAnalysis.BucketCount),
                0, ChartAnalysis.BucketCount - 1);
            if (hands[i] == 0) analysis.rightDensity[bucket] += 1f;
            else analysis.leftDensity[bucket] += 1f;
        }

        // Turn the raw counts into notes per second so the graph is comparable
        // between a two minute song and a six minute one.
        float bucketSeconds = Mathf.Max(0.001f, analysis.lengthSeconds / ChartAnalysis.BucketCount);
        for (int i = 0; i < ChartAnalysis.BucketCount; i++)
        {
            analysis.rightDensity[i] /= bucketSeconds;
            analysis.leftDensity[i] /= bucketSeconds;
            float total = analysis.rightDensity[i] + analysis.leftDensity[i];
            if (total > analysis.peakBucketTotal) analysis.peakBucketTotal = total;
        }

        // Endurance is not "dense on average" but "dense for a long time", so
        // it is measured as the time actually spent above a busy threshold.
        for (int i = 0; i < ChartAnalysis.BucketCount; i++)
            if (analysis.rightDensity[i] + analysis.leftDensity[i] >= 12f)
                analysis.sustainedSeconds += bucketSeconds;

        analysis.independenceRatio = MeasureIndependence(times, hands, ends);
        analysis.peakHandRate = MeasurePeakHandRate(times, hands);
        analysis.peakOnsetRate = MeasurePeakOnsetRate(times);
        analysis.staminaLoad = MeasureStaminaLoad(times);
        analysis.peakChordRate = MeasurePeakChordRate(times, hands);
        // noteCount 是「譜上有幾顆」（連段數用的），times 是「按了幾次」。
        // 密度問的是後者 —— 一條刮奏是一個動作，不是三十次擊鍵。
        analysis.pressedNoteCount = times.Count;
        analysis.averageDensity = times.Count / Mathf.Max(0.001f, analysis.lengthSeconds);

        // Busiest one-second window, as a sliding window over the sorted times.
        int windowStart = 0;
        for (int i = 0; i < times.Count; i++)
        {
            while (times[i] - times[windowStart] > 1000) windowStart++;
            int inWindow = i - windowStart + 1;
            if (inWindow > analysis.peakDensity) analysis.peakDensity = inWindow;
        }
    }
}
