using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

/// <summary>
/// 長條尾端處理：把長條的尾巴壓到「這隻手非放開不可的那一刻」之前。
/// </summary>
/// <remarks>
/// 這是製譜器那支「處理長條尾端」工具的遊戲端版本（qt_editor 的
/// <c>NoteModel.enforce_hold_tail_gap</c> / <c>release_deadline</c>），規則一條一條照搬，
/// 連「哪些情況不算衝突」都一樣 —— 兩邊對同一份譜面給出不同答案是最難追的那種分歧。
///
/// **為什麼不是「同一隻手後面有音就得放開」**：那正是分解和弦的樣子，手指按著前面的音、
/// 其它指頭繼續彈下去。製譜器那邊量過全曲庫 32286 顆長押，20896 顆和同手下一顆重疊，其中
/// 85.6% 一隻手完全按得住。所以只有三種情況算「非放開不可」：下一顆用到同一個鍵、同時要按
/// 的鍵超過五個、同時按著的跨度超過 14 個半音。
///
/// **和製譜器唯一的差別是隱藏音符**。隱藏音符（<c>hidden: true</c>）在遊戲裡不佔按鍵、玩家
/// 看不到也不用打，它只是寄主被打到時跟著響的聲音（見 <see cref="Chart.NormaliseHiddenNotes"/>）。
/// 一個玩家永遠不會按的音符不可能逼一隻手放開，所以這裡不把隱藏音符當成「同一隻手的下一顆」，
/// 也不裁隱藏音符自己的長度（裁它只會把那一聲鋼琴聲剪短）。製譜器那邊是全部算進去的，而這個
/// 差別**不小**：曲庫抽樣 53 份譜 11555 顆長押，算進去 5885 顆被裁（縮 329 秒）、不算進去
/// 3155 顆（縮 113 秒）—— 將近一半的裁切是玩家看不見的音符逼出來的。
///
/// 檔案是**原地動刀**，不是重新序列化：只把那幾個數字換掉，其餘的位元組一個都不碰。譜面 JSON
/// 有一堆遊戲端的 <see cref="Chart"/> 沒有的欄位（<c>bpm</c>、<c>beat_indices</c>、
/// <c>dynamics_data</c>、每顆音符的 <c>track</c> / <c>channel</c>…），走
/// <c>JsonUtility.ToJson</c> 會把它們全部洗掉；就算改用 Newtonsoft 重新寫出來，排版也會從
/// 「一顆音符一行」變成每個欄位一行，使用者手改 JSON 的習慣就沒了。
/// </remarks>
public static class HoldTailTool
{
    /// <summary>製譜器那支工具的預設間隔。</summary>
    public const int DefaultGapMs = 40;

    /// <summary>一隻手有幾根手指。同時要按的鍵超過這個數就非放開不可。</summary>
    private const int HandFingers = 5;

    /// <summary>一隻手撐得開幾個半音（大九度）。</summary>
    private const int HandReachSemitones = 14;

    /// <summary>
    /// 沒有音高的譜面改用鍵道算跨度。
    /// </summary>
    /// <remarks>
    /// 88 鍵壓成 28 條鍵道，所以不能直接拿半音數當鍵道數。製譜器那邊量過 11 萬組同時起音的
    /// 相鄰兩音，鍵道差 / 半音差的中位是 0.462，所以 14 個半音大約是 6.5 條鍵道。
    /// </remarks>
    private const float HandReachLanes = 7f;

    /// <summary>往回找「還按著的鍵」最多看多久以前。長押不會無限長。</summary>
    private const int HeldLookbackMs = 12000;

    /// <summary>純長條。帶顫音／滑奏／斷奏／弱音位元的不處理（和製譜器同一條界線）。</summary>
    private const int PureHoldType = 2;

    /// <summary>
    /// 原件備份的副檔名。
    /// </summary>
    /// <remarks>
    /// **不是 `.bak`。** 曲庫裡本來就有 78 份 `.json.bak`（共 62 MB，製譜器換檔案時留的，
    /// 見 <c>song_folder.py</c>），那些不是這支工具的原件。沿用 `.bak` 的話，「第一次才留、
    /// 之後不覆蓋」這條規則會把別人留的檔案當成自己的原件：那 78 份譜面會完全沒有備份，
    /// 而畫面上照樣寫著「原件留在旁邊」。帶自己的名字就不會認錯。
    /// </remarks>
    private const string BackupSuffix = ".holdtail.bak";

    public sealed class Options
    {
        /// <summary>尾端和下一顆之間至少要留多少毫秒。</summary>
        public int gapMs = DefaultGapMs;

        /// <summary>
        /// true＝只裁物理上按不住的；false＝一律裁到同手下一顆（分解和弦也會被砍掉）。
        /// </summary>
        public bool onlyConflicts = true;

        /// <summary>
        /// 同手下一顆和這條長押**時間上沒有重疊**時也留出間隔。
        /// </summary>
        /// <remarks>
        /// 沒有重疊就是前後關係，即使手按得住也該放開；有重疊的才是分解和弦。只靠物理衝突
        /// 的話，尾巴貼著下一顆（只差幾毫秒）也不會被處理 —— 那就是製譜器那邊「啥都不會裁」
        /// 的原因，所以那支工具的對話框預設也是打開的。
        /// </remarks>
        public bool sequentialGap = true;

        /// <summary>長押期間最多讓幾顆同手音進來，超過就放開。0 ＝ 不管。</summary>
        public int maxRingNotes;
    }

    /// <summary>跑完一次的結果。預覽和真的寫檔用同一份。</summary>
    public sealed class Summary
    {
        /// <summary>看過幾份譜面。</summary>
        public int charts;

        /// <summary>其中幾份有東西要改。</summary>
        public int chartsChanged;

        /// <summary>讀不起來或寫不進去的。</summary>
        public int failed;

        /// <summary>這些譜面一共有幾顆純長條（分母）。</summary>
        public int holds;

        /// <summary>幾顆的尾端被縮短。</summary>
        public int trimmed;

        /// <summary>一共縮短多少毫秒。</summary>
        public long shortenedMs;

        /// <summary>單一顆被砍掉最多的毫秒數。</summary>
        public int longestCutMs;

        /// <summary>幾顆音符的聲音長度（gateTime）跟著縮。</summary>
        public int soundFollowed;

        /// <summary>這次留下了幾份原件備份。</summary>
        public int backups;

        /// <summary>
        /// 這一輪會新留多少位元組的原件備份。
        /// </summary>
        /// <remarks>
        /// 預覽也算得出來，而這正是「整個曲庫」那一檔要先講的事：實測這個曲庫跑一次預設
        /// 參數會動到 270 份譜面，備份佔掉 249 MB。譜面 JSON 本身就大（469 份共 407 MB），
        /// 所以備份不是一個可以不提的細節。
        /// </remarks>
        public long backupBytes;

        /// <summary>第一個錯誤訊息，給狀態列印出來。</summary>
        public string firstError;

        public bool HasWork => trimmed > 0;
    }

    /// <summary>
    /// 處理一批譜面檔案。<paramref name="dryRun"/> 為 true 時只算不寫。
    /// </summary>
    public static Summary Run(IList<string> chartPaths, Options options, bool dryRun)
    {
        var summary = new Summary();
        if (chartPaths == null) return summary;
        if (options == null) options = new Options();

        for (int i = 0; i < chartPaths.Count; i++)
            ProcessOne(chartPaths[i], options, dryRun, summary);
        return summary;
    }

    /// <summary>
    /// 處理一份譜面，結果累加進 <paramref name="summary"/>。
    /// </summary>
    /// <remarks>
    /// 分出一份一份的入口是給「整個曲庫」那一檔用的：那是好幾百份譜面、好幾百 MB 的
    /// JSON，實測掃一遍 4.3 秒，寫檔還要再加上備份的複製。一口氣做完畫面就是黑著幾秒鐘
    /// 不動，所以呼叫的人要自己決定一幀做幾份、什麼時候讓出去。
    ///
    /// 一份讀不起來不該讓整批停下來，所以例外收在這裡，只記進 <see cref="Summary.failed"/>。
    /// </remarks>
    public static void ProcessOne(string chartPath, Options options, bool dryRun, Summary summary)
    {
        if (summary == null || string.IsNullOrEmpty(chartPath)) return;
        if (options == null) options = new Options();
        summary.charts++;
        try
        {
            RunOne(chartPath, options, dryRun, summary);
        }
        catch (Exception ex)
        {
            summary.failed++;
            if (string.IsNullOrEmpty(summary.firstError))
                summary.firstError = Path.GetFileName(chartPath) + "：" + ex.Message;
        }
    }

    private static void RunOne(string path, Options options, bool dryRun, Summary summary)
    {
        byte[] raw = File.ReadAllBytes(path);
        bool bom = raw.Length >= 3 && raw[0] == 0xEF && raw[1] == 0xBB && raw[2] == 0xBF;
        int offset = bom ? 3 : 0;
        string text = new UTF8Encoding(false).GetString(raw, offset, raw.Length - offset);

        List<Note> notes = ParseNotes(text);
        for (int i = 0; i < notes.Count; i++)
            if (!notes[i].hidden && notes[i].noteType == PureHoldType) summary.holds++;

        int trimmed = PlanTrims(notes, options);
        if (trimmed == 0) return;

        summary.chartsChanged++;
        summary.trimmed += trimmed;
        string backupPath = path + BackupSuffix;
        bool needsBackup = !File.Exists(backupPath);
        if (needsBackup) summary.backupBytes += raw.Length;
        for (int i = 0; i < notes.Count; i++)
        {
            Note note = notes[i];
            int cut = note.endOriginal - note.end;
            if (cut <= 0) continue;
            summary.shortenedMs += cut;
            if (cut > summary.longestCutMs) summary.longestCutMs = cut;
            if (note.soundFollows) summary.soundFollowed++;
        }
        if (dryRun) return;

        // 第一次動這份檔案就留一份原件。**只在備份還不存在時寫**：跑第二次的時候覆蓋掉的話，
        // 手上剩的就只有「上一次處理過的樣子」，再也回不到沒被動過的那一份。
        if (needsBackup)
        {
            File.Copy(path, backupPath);
            summary.backups++;
        }

        // 先寫到旁邊再換過去：寫到一半斷電的話，壞掉的是那個暫存檔，不是譜面。
        //
        // **換過去要一步到位。** 「整個曲庫」那一檔會跑好幾秒，中間使用者可能關掉設定、
        // 進去玩一首歌 —— 那會把跑著的 coroutine 連同這個迴圈一起結束掉。如果寫法是
        // 「先刪掉原檔、再把暫存檔搬過去」，剛好停在那兩步中間的譜面就直接不見了。
        // File.Replace 在 NTFS 上是一步換過去的。
        string temporary = path + ".tmp";
        File.WriteAllText(temporary, Rewrite(text, notes), new UTF8Encoding(bom));
        try
        {
            File.Replace(temporary, path, null);
        }
        catch (PlatformNotSupportedException)
        {
            // 不支援的檔案系統（網路磁碟機之類）只好退回兩步。原件已經在備份裡了。
            File.Delete(path);
            File.Move(temporary, path);
        }
    }

    // =====================================================================
    // 規則
    // =====================================================================

    /// <summary>
    /// 算出每顆長條的新尾端，回傳改了幾顆。改過的音符 <see cref="Note.end"/> 會小於
    /// <see cref="Note.endOriginal"/>。
    /// </summary>
    internal static int PlanTrims(List<Note> notes, Options options)
    {
        if (notes == null || notes.Count == 0) return 0;
        if (options == null) options = new Options();
        int gap = Math.Max(0, options.gapMs);

        // 每隻手一條時間軸，照起音排。**只看 hand，不看 track** —— 同一隻手的音符常被拆在
        // 不同的 MIDI track（分部軌、踏板軌），在演奏上仍然是同一隻手。
        var byHand = new Dictionary<int, List<Note>>();
        for (int i = 0; i < notes.Count; i++)
        {
            Note note = notes[i];
            if (note.hidden) continue;          // 玩家不會按它，它不佔手指
            if (!byHand.TryGetValue(note.hand, out List<Note> list))
            {
                list = new List<Note>();
                byHand[note.hand] = list;
            }
            list.Add(note);
        }

        var startsByHand = new Dictionary<int, int[]>();
        var onsetsByHand = new Dictionary<int, int[]>();
        foreach (KeyValuePair<int, List<Note>> pair in byHand)
        {
            List<Note> list = pair.Value;
            // 排序用的是**原本的**尾端（製譜器那邊也是一開始排一次就不再動）；迴圈裡讀到的
            // end 則是最新的，所以前面被裁過的長條會影響後面那顆的判斷。
            list.Sort(CompareByStartThenEnd);
            var starts = new int[list.Count];
            for (int i = 0; i < list.Count; i++) starts[i] = list[i].start;
            startsByHand[pair.Key] = starts;
            onsetsByHand[pair.Key] = DistinctSorted(starts);
        }

        int changed = 0;
        for (int i = 0; i < notes.Count; i++)
        {
            Note hold = notes[i];
            if (hold.hidden || hold.noteType != PureHoldType) continue;
            if (!byHand.TryGetValue(hold.hand, out List<Note> hand) || hand.Count == 0) continue;

            int[] onsets = onsetsByHand[hold.hand];
            int deadline;
            if (options.onlyConflicts)
            {
                deadline = ReleaseDeadline(hold, hand, startsByHand[hold.hand], options.maxRingNotes);
                if (options.sequentialGap)
                {
                    int next = NextOnset(onsets, hold.start);
                    if (next >= 0 && hold.end <= next)
                        deadline = deadline < 0 ? next : Math.Min(deadline, next);
                }
            }
            else deadline = NextOnset(onsets, hold.start);

            if (deadline < 0) continue;
            if (hold.end + gap <= deadline) continue;        // 間距本來就夠
            int newEnd = Math.Max(hold.start + 1, deadline - gap);
            if (newEnd >= hold.end) continue;                // 只縮短，不拉長

            hold.end = newEnd;
            changed++;
        }
        return changed;
    }

    /// <summary>
    /// 這顆長條**非放開不可**的時間點；整段都按得住就回 -1。
    /// </summary>
    private static int ReleaseDeadline(Note hold, List<Note> notes, int[] starts, int maxRingNotes)
    {
        int index = UpperBound(starts, hold.start);   // 同時起音的算和弦，不算下一顆
        int end = hold.end;
        int rung = 0;                                 // 長押期間已經進來幾顆
        var keys = new List<Note>(8);
        var distinct = new HashSet<int>();

        while (index < notes.Count)
        {
            Note next = notes[index];
            if (next.start >= end) return -1;         // 已經超過尾端，沒有衝突
            if (SameKey(hold, next)) return next.start;
            if (maxRingNotes > 0 && rung >= maxRingNotes) return next.start;
            rung++;

            // 這一刻這隻手同時按著的鍵：往回找「起音比它早、而且還沒放開」的音符。
            int moment = next.start;
            keys.Clear();
            for (int back = index - 1; back >= 0; back--)
            {
                Note other = notes[back];
                if (moment - other.start > HeldLookbackMs) break;
                if (other.end > moment) keys.Add(other);
            }
            keys.Add(next);

            distinct.Clear();
            bool allPitched = true;
            for (int k = 0; k < keys.Count; k++)
            {
                Note note = keys[k];
                distinct.Add(note.hasPitch ? note.pitch : -note.minKey - 1);
                if (!note.hasPitch) allPitched = false;
            }
            if (distinct.Count > HandFingers) return moment;

            if (allPitched)
            {
                int low = int.MaxValue, high = int.MinValue;
                for (int k = 0; k < keys.Count; k++)
                {
                    int pitch = keys[k].pitch;
                    if (pitch < low) low = pitch;
                    if (pitch > high) high = pitch;
                }
                if (high - low > HandReachSemitones) return moment;
            }
            else
            {
                float low = float.MaxValue, high = float.MinValue;
                for (int k = 0; k < keys.Count; k++)
                {
                    float centre = (keys[k].minKey + keys[k].maxKey) * 0.5f;
                    if (centre < low) low = centre;
                    if (centre > high) high = centre;
                }
                if (high - low > HandReachLanes) return moment;
            }
            index++;
        }
        return -1;
    }

    /// <summary>
    /// 兩顆音會不會搶到同一個鍵 —— **比鍵道範圍，不是比音高**。
    /// </summary>
    /// <remarks>
    /// 比音高太鬆：88 鍵壓成 28 條鍵道之後，不同音高常常落在重疊的鍵道上，那在遊戲裡就是同
    /// 一根手指的位置。製譜器那邊量過官方 real 難度 13175 顆長押，1019 顆的尾巴確實蓋過同手
    /// 的下一顆音，而那 1019 顆**沒有一顆**的鍵道範圍是重疊的 —— 官方的規則正是「可以壓過去，
    /// 但不准搶同一個鍵」。
    /// </remarks>
    private static bool SameKey(Note a, Note b)
    {
        return !(a.maxKey < b.minKey || b.maxKey < a.minKey);
    }

    private static int CompareByStartThenEnd(Note a, Note b)
    {
        if (a.start != b.start) return a.start.CompareTo(b.start);
        return a.end.CompareTo(b.end);
    }

    private static int[] DistinctSorted(int[] sorted)
    {
        if (sorted.Length == 0) return sorted;
        var unique = new List<int>(sorted.Length) { sorted[0] };
        for (int i = 1; i < sorted.Length; i++)
            if (sorted[i] != sorted[i - 1]) unique.Add(sorted[i]);
        return unique.ToArray();
    }

    /// <summary>第一個大於 <paramref name="value"/> 的位置（bisect_right）。</summary>
    private static int UpperBound(int[] sorted, int value)
    {
        int low = 0, high = sorted.Length;
        while (low < high)
        {
            int mid = (low + high) / 2;
            if (sorted[mid] <= value) low = mid + 1;
            else high = mid;
        }
        return low;
    }

    /// <summary>同一隻手下一個起音時間；沒有就回 -1。</summary>
    private static int NextOnset(int[] onsets, int start)
    {
        int at = UpperBound(onsets, start);
        return at < onsets.Length ? onsets[at] : -1;
    }

    // =====================================================================
    // 原地動刀
    // =====================================================================

    internal sealed class Note
    {
        public int start;

        /// <summary>處理中的尾端。<see cref="PlanTrims"/> 會就地改它。</summary>
        public int end;

        /// <summary>檔案裡原本的尾端。</summary>
        public int endOriginal;

        public int minKey;
        public int maxKey;
        public int pitch;
        public bool hasPitch;
        public int hand;
        public int noteType;
        public bool hidden;

        /// <summary>
        /// 聲音長度要不要跟著縮。
        /// </summary>
        /// <remarks>
        /// 一顆音符有兩個長度：遊戲長度（<c>endTime</c>，長條畫到哪、判定撐到哪）和聲音長度
        /// （<c>gateTime</c>，演奏會模式的放鍵時刻）。檔案裡兩個一樣就表示「所見即所聽」，
        /// 那縮短長條時聲音要跟著縮；本來就不一樣的是使用者刻意把聲音留長的（製譜器的「綁定
        /// MIDI」關掉時就會這樣），這裡不該把它改回去。
        ///
        /// 縮短聲音不會變成斷奏：遊戲的制音器由踏板控制（<c>PianoVoiceManager</c> 讓踏板踩著
        /// 時放開的琴鍵繼續響），而要縮的這些音大多在踏板段落裡。
        /// </remarks>
        public bool soundFollows;

        /// <summary>endTime / gateTime 這兩個數字在原始文字裡的位置。</summary>
        public int endFrom = -1;
        public int endTo = -1;
        public int gateFrom = -1;
        public int gateTo = -1;
    }

    private static string Rewrite(string text, List<Note> notes)
    {
        // 照位置從後往前換，前面的位置才不會被長度變化推跑。
        var edits = new List<Edit>();
        for (int i = 0; i < notes.Count; i++)
        {
            Note note = notes[i];
            if (note.end >= note.endOriginal) continue;
            if (note.endFrom >= 0)
                edits.Add(new Edit(note.endFrom, note.endTo,
                    note.end.ToString(CultureInfo.InvariantCulture)));
            if (note.soundFollows && note.gateFrom >= 0)
                edits.Add(new Edit(note.gateFrom, note.gateTo,
                    (note.end - note.start).ToString(CultureInfo.InvariantCulture)));
        }
        edits.Sort((a, b) => b.from.CompareTo(a.from));

        var builder = new StringBuilder(text, text.Length + 64);
        for (int i = 0; i < edits.Count; i++)
        {
            Edit edit = edits[i];
            builder.Remove(edit.from, edit.to - edit.from);
            builder.Insert(edit.from, edit.text);
        }
        return builder.ToString();
    }

    private struct Edit
    {
        public readonly int from;
        public readonly int to;
        public readonly string text;

        public Edit(int from, int to, string text)
        {
            this.from = from;
            this.to = to;
            this.text = text;
        }
    }

    // =====================================================================
    // 只為了拿到「數字在檔案裡的哪個位置」而寫的 JSON 掃描
    // =====================================================================
    //
    // 既有的讀法（JsonUtility、Newtonsoft 的 JObject）都只給值，不給位置，而這支工具要的
    // 正是位置 —— 有位置才能只換那幾個數字、其餘位元組一個都不碰。所以這裡自己走一遍：
    // 需要的欄位記下值和位置，其他一律整塊跳過（subNotes 那一大塊也是這樣跳掉的，所以
    // 子音符裡的 start_timing_msec 之類的鍵永遠不會被誤認）。

    private static List<Note> ParseNotes(string text)
    {
        var notes = new List<Note>(1024);
        int at = 0;
        SkipSpace(text, ref at);
        Expect(text, ref at, '{');
        SkipSpace(text, ref at);
        if (At(text, at) == '}') return notes;

        while (true)
        {
            SkipSpace(text, ref at);
            string key = ReadString(text, ref at);
            SkipSpace(text, ref at);
            Expect(text, ref at, ':');
            SkipSpace(text, ref at);
            if (key == "notes" && At(text, at) == '[') ReadNoteArray(text, ref at, notes);
            else SkipValue(text, ref at);
            SkipSpace(text, ref at);
            char ch = At(text, at);
            at++;
            if (ch == ',') continue;
            if (ch == '}') break;
            throw new FormatException("譜面 JSON 在第 " + at + " 個字元壞了。");
        }
        return notes;
    }

    private static void ReadNoteArray(string text, ref int at, List<Note> notes)
    {
        Expect(text, ref at, '[');
        SkipSpace(text, ref at);
        if (At(text, at) == ']') { at++; return; }

        while (true)
        {
            SkipSpace(text, ref at);
            if (At(text, at) == '{') notes.Add(ReadNote(text, ref at));
            else SkipValue(text, ref at);
            SkipSpace(text, ref at);
            char ch = At(text, at);
            at++;
            if (ch == ',') continue;
            if (ch == ']') break;
            throw new FormatException("notes 陣列在第 " + at + " 個字元壞了。");
        }
    }

    private static Note ReadNote(string text, ref int at)
    {
        var note = new Note();
        bool hasGate = false;
        int gate = 0;
        Expect(text, ref at, '{');
        SkipSpace(text, ref at);
        if (At(text, at) == '}') { at++; return note; }

        while (true)
        {
            SkipSpace(text, ref at);
            string key = ReadString(text, ref at);
            SkipSpace(text, ref at);
            Expect(text, ref at, ':');
            SkipSpace(text, ref at);
            int from = at;
            SkipValue(text, ref at);
            int to = at;

            switch (key)
            {
                case "startTime": note.start = ReadInt(text, from, to); break;
                case "endTime":
                    note.end = note.endOriginal = ReadInt(text, from, to);
                    note.endFrom = from;
                    note.endTo = to;
                    break;
                case "gateTime":
                    gate = ReadInt(text, from, to);
                    hasGate = true;
                    note.gateFrom = from;
                    note.gateTo = to;
                    break;
                case "startLane": note.minKey = ReadInt(text, from, to); break;
                case "endLane": note.maxKey = ReadInt(text, from, to); break;
                case "note_type": note.noteType = ReadInt(text, from, to); break;
                case "hand": note.hand = ReadInt(text, from, to); break;
                case "hidden": note.hidden = IsTrue(text, from, to); break;
                case "pitch":
                    note.pitch = ReadInt(text, from, to);
                    // 沒有音高的譜面（XML 轉過來的官方譜）整個欄位不存在，而 0 在 MIDI 裡
                    // 是真的有意義的音高 —— 只是鋼琴用不到，所以兩種都當成「沒有」。
                    note.hasPitch = note.pitch > 0;
                    break;
            }

            SkipSpace(text, ref at);
            char ch = At(text, at);
            at++;
            if (ch == ',') continue;
            if (ch == '}') break;
            throw new FormatException("音符在第 " + at + " 個字元壞了。");
        }

        // 鍵道範圍寫反的話後面每一條規則都會算錯，而它不會自己報錯。
        if (note.minKey > note.maxKey)
        {
            int swap = note.minKey;
            note.minKey = note.maxKey;
            note.maxKey = swap;
        }
        note.soundFollows = hasGate && gate == note.endOriginal - note.start;
        return note;
    }

    private static char At(string text, int at)
    {
        if (at < 0 || at >= text.Length)
            throw new FormatException("譜面 JSON 在結尾處斷掉了。");
        return text[at];
    }

    private static void SkipSpace(string text, ref int at)
    {
        while (at < text.Length)
        {
            char ch = text[at];
            if (ch == ' ' || ch == '\t' || ch == '\r' || ch == '\n') at++;
            else break;
        }
    }

    private static void Expect(string text, ref int at, char ch)
    {
        if (At(text, at) != ch)
            throw new FormatException("譜面 JSON 在第 " + at + " 個字元少了 " + ch + "。");
        at++;
    }

    private static string ReadString(string text, ref int at)
    {
        Expect(text, ref at, '"');
        var builder = new StringBuilder(16);
        while (true)
        {
            char ch = At(text, at);
            at++;
            if (ch == '"') return builder.ToString();
            if (ch != '\\')
            {
                builder.Append(ch);
                continue;
            }
            char escape = At(text, at);
            at++;
            switch (escape)
            {
                case 'n': builder.Append('\n'); break;
                case 'r': builder.Append('\r'); break;
                case 't': builder.Append('\t'); break;
                case 'b': builder.Append('\b'); break;
                case 'f': builder.Append('\f'); break;
                case 'u':
                    if (at + 4 > text.Length) throw new FormatException("\\u escape 不完整。");
                    builder.Append((char)ushort.Parse(text.Substring(at, 4),
                        NumberStyles.HexNumber, CultureInfo.InvariantCulture));
                    at += 4;
                    break;
                default: builder.Append(escape); break;
            }
        }
    }

    /// <summary>整塊跳過一個值（物件、陣列、字串、數字、true/false/null 都算）。</summary>
    private static void SkipValue(string text, ref int at)
    {
        char ch = At(text, at);
        if (ch == '"') { ReadString(text, ref at); return; }
        if (ch == '{' || ch == '[')
        {
            int depth = 0;
            while (at < text.Length)
            {
                char here = text[at];
                if (here == '"') { ReadString(text, ref at); continue; }
                if (here == '{' || here == '[') depth++;
                else if (here == '}' || here == ']')
                {
                    depth--;
                    if (depth == 0) { at++; return; }
                }
                at++;
            }
            throw new FormatException("譜面 JSON 有一塊沒有收尾。");
        }
        while (at < text.Length)
        {
            char here = text[at];
            if (here == ',' || here == '}' || here == ']' ||
                here == ' ' || here == '\t' || here == '\r' || here == '\n') return;
            at++;
        }
    }

    private static int ReadInt(string text, int from, int to)
    {
        string raw = text.Substring(from, to - from).Trim();
        if (raw.Length == 0) return 0;
        if (int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value))
            return value;
        // 手改過的檔案偶爾會寫成 1234.0。四捨五入總比整份檔案讀不起來好。
        if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double real))
            return (int)Math.Round(real);
        return 0;
    }

    private static bool IsTrue(string text, int from, int to)
    {
        return string.Equals(text.Substring(from, to - from).Trim(), "true",
            StringComparison.OrdinalIgnoreCase);
    }
}
