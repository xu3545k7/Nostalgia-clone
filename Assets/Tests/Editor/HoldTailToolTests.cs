using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// 長條尾端處理：哪些尾巴該裁、哪些是分解和弦該留，以及動刀之後檔案裡其他東西不能變。
/// </summary>
/// <remarks>
/// 規則是從製譜器那支工具（<c>qt_editor</c> 的 <c>enforce_hold_tail_gap</c>）照搬的，而且
/// 離線拿兩邊對同一批譜面比過：60 份譜面、6 組參數，被裁的音符和新的尾端完全一樣。這裡的
/// 測試鎖的是**每一條規則各自的樣子**，壞掉的時候才看得出壞在哪一條。
///
/// 兩件事走的是真的檔案，不是記憶體裡的結構：原地動刀（只換那幾個數字）和原件備份。那是這支
/// 工具最容易出事的地方 —— 它改的是使用者的譜面。
/// </remarks>
[TestFixture]
public class HoldTailToolTests
{
    private string folder;

    [SetUp]
    public void SetUp()
    {
        folder = Path.Combine(Path.GetTempPath(), "holdtail-" + Path.GetRandomFileName());
        Directory.CreateDirectory(folder);
    }

    [TearDown]
    public void TearDown()
    {
        try { if (Directory.Exists(folder)) Directory.Delete(folder, true); }
        catch (IOException) { /* 清不掉就留著，不要讓測試因為暫存檔失敗 */ }
    }

    // ── 工具 ────────────────────────────────────────────────────────────

    /// <summary>一顆音符。<paramref name="gate"/> 給 -1 表示「聲音長度就是長度」。</summary>
    private static string Note(int start, int end, int lane, int pitch, int hand, int type,
        bool hidden = false, int gate = -1, int laneWidth = 0)
    {
        string hiddenPart = hidden ? ", \"hidden\": true" : string.Empty;
        return "{\"startTime\": " + start + ", \"endTime\": " + end +
               ", \"gateTime\": " + (gate >= 0 ? gate : end - start) +
               ", \"startLane\": " + lane + ", \"endLane\": " + (lane + laneWidth) +
               ", \"pitch\": " + pitch + ", \"scale_piano\": " + (pitch - 20) +
               ", \"type\": \"" + (type == 2 ? "long" : "tap") + "\"" +
               ", \"note_type\": " + type + ", \"hand\": " + hand +
               ", \"track\": 1, \"velocity\": 90, \"channel\": 0" + hiddenPart + "}";
    }

    private string WriteChart(params string[] notes)
    {
        string path = Path.Combine(folder, "chart.json");
        File.WriteAllText(path,
            "{\n  \"bpm\": 120.0,\n  \"first_bpm\": 120.0,\n" +
            "  \"music_finish_time_msec\": 10000,\n  \"pitch_encoding\": \"midi\",\n" +
            "  \"editor_precise_beat_grid\": true,\n  \"beat_timings\": [0, 500, 1000],\n" +
            "  \"notes\": [\n    " + string.Join(",\n    ", notes) + "\n  ]\n}\n");
        return path;
    }

    private static HoldTailTool.Summary Run(string path, bool dryRun = false,
        HoldTailTool.Options options = null)
    {
        return HoldTailTool.Run(new List<string> { path },
            options ?? new HoldTailTool.Options(), dryRun);
    }

    private static Chart Read(string path)
    {
        return JsonUtility.FromJson<Chart>(File.ReadAllText(path));
    }

    // ── 該裁的 ──────────────────────────────────────────────────────────

    [Test]
    public void SameKey_TailIsPulledBack()
    {
        // 下一顆用到同一個鍵（鍵道範圍重疊）：沒放開就按不下去。
        string path = WriteChart(
            Note(0, 1000, 10, 60, 0, 2, laneWidth: 2),
            Note(500, 600, 11, 62, 0, 0, laneWidth: 2));

        HoldTailTool.Summary summary = Run(path);

        Assert.AreEqual(1, summary.trimmed);
        Assert.AreEqual(460, Read(path).notes[0].endTime);
    }

    [Test]
    public void SequentialNote_GetsTheGap()
    {
        // 時間上完全沒有重疊 ＝ 前後關係。手按得住也該放開，不然尾巴貼著下一顆。
        string path = WriteChart(
            Note(0, 1000, 0, 60, 0, 2),
            Note(1000, 1100, 8, 64, 0, 0));

        Assert.AreEqual(1, Run(path).trimmed);
        Assert.AreEqual(960, Read(path).notes[0].endTime);
    }

    [Test]
    public void MoreKeysThanFingers_ForcesARelease()
    {
        // 一隻手只有五根手指：第六個鍵按下去的那一刻就得放開。
        string path = WriteChart(
            Note(0, 1000, 0, 60, 0, 2),
            Note(100, 1000, 2, 62, 0, 2),
            Note(200, 1000, 4, 64, 0, 2),
            Note(300, 1000, 6, 66, 0, 2),
            Note(400, 1000, 8, 68, 0, 2),
            Note(500, 1000, 10, 70, 0, 2));

        string before = File.ReadAllText(path);
        HoldTailTool.Summary summary = Run(path, dryRun: true);

        Assert.Greater(summary.trimmed, 0, "六個鍵同時按著，至少第一顆該被裁");
        Assert.AreEqual(before, File.ReadAllText(path), "預覽不准改檔案");
    }

    [Test]
    public void WiderThanTheHandCanReach_ForcesARelease()
    {
        // 跨度超過大九度：手撐不開，所以前面那顆非放開不可。
        string path = WriteChart(
            Note(0, 1000, 0, 48, 0, 2),
            Note(500, 1000, 12, 70, 0, 2));

        Assert.AreEqual(1, Run(path).trimmed);
        Assert.AreEqual(460, Read(path).notes[0].endTime);
    }

    // ── 不該裁的 ────────────────────────────────────────────────────────

    [Test]
    public void BrokenChord_IsLeftAlone()
    {
        // 手指按著前面的音、其它指頭繼續彈下去 —— 那正是分解和弦，不是衝突。
        string path = WriteChart(
            Note(0, 1000, 0, 60, 0, 2),
            Note(200, 450, 6, 64, 0, 0),
            Note(400, 650, 12, 67, 0, 0));

        Assert.AreEqual(0, Run(path).trimmed);
        Assert.AreEqual(1000, Read(path).notes[0].endTime);
    }

    [Test]
    public void BrokenChord_IsCutWhenEverythingIsCut()
    {
        // 「一律裁到同手下一顆」就是明知會砍掉分解和弦還要砍，所以它是個選項。
        string path = WriteChart(
            Note(0, 1000, 0, 60, 0, 2),
            Note(200, 450, 6, 64, 0, 0));

        HoldTailTool.Summary summary = Run(path, options: new HoldTailTool.Options
        {
            onlyConflicts = false
        });

        Assert.AreEqual(1, summary.trimmed);
        Assert.AreEqual(160, Read(path).notes[0].endTime);
    }

    [Test]
    public void TheOtherHand_DoesNotForceARelease()
    {
        // 另一隻手彈什麼都和這條長押無關。
        string path = WriteChart(
            Note(0, 1000, 10, 60, 0, 2, laneWidth: 2),
            Note(500, 600, 11, 62, 1, 0, laneWidth: 2));

        Assert.AreEqual(0, Run(path).trimmed);
    }

    [Test]
    public void AGapThatIsAlreadyBigEnough_IsLeftAlone()
    {
        string path = WriteChart(
            Note(0, 900, 0, 60, 0, 2),
            Note(1000, 1100, 8, 64, 0, 0));

        Assert.AreEqual(0, Run(path).trimmed);
        Assert.AreEqual(900, Read(path).notes[0].endTime);
    }

    [Test]
    public void OnlyPlainHolds_AreTouched()
    {
        // 滑奏長條（LONG | SLIDE）和斷奏不是這支工具的事，和製譜器同一條界線。
        string path = WriteChart(
            Note(0, 1000, 0, 60, 0, 6),
            Note(0, 1000, 20, 72, 1, 3),
            Note(1000, 1100, 8, 64, 0, 0),
            Note(1000, 1100, 24, 76, 1, 0));

        Assert.AreEqual(0, Run(path).trimmed);
        Assert.AreEqual(0, Run(path).holds, "帶其他位元的不算純長條");
    }

    // ── 隱藏音符 ────────────────────────────────────────────────────────

    [Test]
    public void AHiddenNote_DoesNotForceARelease()
    {
        // 隱藏音符玩家永遠不會按（它是寄主被打到時跟著響的聲音），所以它不佔手指。
        // 製譜器那邊會把它算進去，而曲庫抽樣顯示將近一半的裁切是這樣逼出來的。
        string path = WriteChart(
            Note(0, 1000, 0, 60, 0, 2),
            Note(1000, 1100, 8, 64, 0, 0, hidden: true));

        Assert.AreEqual(0, Run(path).trimmed);
        Assert.AreEqual(1000, Read(path).notes[0].endTime);
    }

    [Test]
    public void AHiddenHold_IsNotTrimmedItself()
    {
        // 裁一顆隱藏長條只會把那一聲鋼琴聲剪短，畫面上什麼都不會變。
        string path = WriteChart(
            Note(0, 1000, 10, 60, 0, 2, hidden: true, laneWidth: 2),
            Note(500, 600, 11, 62, 0, 0, laneWidth: 2));

        Assert.AreEqual(0, Run(path).trimmed);
        Assert.AreEqual(0, Run(path).holds);
    }

    // ── 聲音長度 ────────────────────────────────────────────────────────

    [Test]
    public void SoundLength_FollowsWhenItMatchedTheLength()
    {
        string path = WriteChart(
            Note(0, 1000, 0, 60, 0, 2),
            Note(1000, 1100, 8, 64, 0, 0));

        HoldTailTool.Summary summary = Run(path);
        Chart chart = Read(path);

        Assert.AreEqual(1, summary.soundFollowed);
        Assert.AreEqual(960, chart.notes[0].endTime);
        Assert.AreEqual(960, chart.notes[0].gateTime);
    }

    [Test]
    public void SoundLength_StaysWhenItWasDeliberatelyLonger()
    {
        // 聲音比長條長是使用者刻意留的（製譜器的「綁定 MIDI」關掉時就會這樣），
        // 縮長條不該把那個決定改回去。
        string path = WriteChart(
            Note(0, 1000, 0, 60, 0, 2, gate: 3000),
            Note(1000, 1100, 8, 64, 0, 0));

        HoldTailTool.Summary summary = Run(path);
        Chart chart = Read(path);

        Assert.AreEqual(1, summary.trimmed);
        Assert.AreEqual(0, summary.soundFollowed);
        Assert.AreEqual(960, chart.notes[0].endTime);
        Assert.AreEqual(3000, chart.notes[0].gateTime);
    }

    // ── 檔案 ────────────────────────────────────────────────────────────

    [Test]
    public void EverythingElseInTheFile_IsUntouched()
    {
        string path = WriteChart(
            Note(0, 1000, 0, 60, 0, 2),
            Note(1000, 1100, 8, 64, 0, 0));
        string before = File.ReadAllText(path);

        Run(path);
        string after = File.ReadAllText(path);

        // 唯一的差別就是那兩個數字。遊戲端的 Chart 沒有 bpm / track / channel 這些欄位，
        // 重新序列化的話它們會安靜地消失。
        Assert.AreEqual(before.Replace("\"endTime\": 1000, \"gateTime\": 1000",
                "\"endTime\": 960, \"gateTime\": 960"), after);
        StringAssert.Contains("\"bpm\": 120.0", after);
        StringAssert.Contains("\"editor_precise_beat_grid\": true", after);
        StringAssert.Contains("\"track\": 1", after);
    }

    [Test]
    public void RunningItTwice_ChangesNothingTheSecondTime()
    {
        string path = WriteChart(
            Note(0, 1000, 0, 60, 0, 2),
            Note(1000, 1100, 8, 64, 0, 0));

        Assert.AreEqual(1, Run(path).trimmed);
        string once = File.ReadAllText(path);
        Assert.AreEqual(0, Run(path).trimmed);
        Assert.AreEqual(once, File.ReadAllText(path));
    }

    [Test]
    public void TheBackup_IsTheUntouchedOriginal()
    {
        string path = WriteChart(
            Note(0, 1000, 0, 60, 0, 2),
            Note(1000, 1100, 8, 64, 0, 0));
        string original = File.ReadAllText(path);

        HoldTailTool.Summary first = Run(path);

        Assert.AreEqual(1, first.backups);
        Assert.AreEqual(original, File.ReadAllText(path + ".holdtail.bak"));

        // 跑第二次不准覆蓋：覆蓋掉的話手上只剩「上一次處理過的樣子」，再也回不到原件。
        File.WriteAllText(path, original);
        HoldTailTool.Summary second = Run(path);

        Assert.AreEqual(0, second.backups);
        Assert.AreEqual(original, File.ReadAllText(path + ".holdtail.bak"));
    }

    [Test]
    public void SomeoneElsesBackup_IsNotMistakenForOurs()
    {
        // 曲庫裡本來就有 78 份 .json.bak（共 62 MB，製譜器換檔案時留的）。沿用 .bak 的話，
        // 「第一次才留、之後不覆蓋」會把那些當成自己的原件：那幾份譜面會完全沒有備份，
        // 而畫面上照樣寫著「原件留在旁邊」。
        string path = WriteChart(
            Note(0, 1000, 0, 60, 0, 2),
            Note(1000, 1100, 8, 64, 0, 0));
        string original = File.ReadAllText(path);
        File.WriteAllText(path + ".bak", "someone else's file");

        HoldTailTool.Summary summary = Run(path);

        Assert.AreEqual(1, summary.backups);
        Assert.AreEqual(original, File.ReadAllText(path + ".holdtail.bak"));
        Assert.AreEqual("someone else's file", File.ReadAllText(path + ".bak"));
    }

    [Test]
    public void TheBackupSize_IsKnownBeforeAnythingIsWritten()
    {
        // 「整個曲庫」那一檔的確認訊息就印這個數字：實測這個曲庫跑一次要 200 MB。
        string path = WriteChart(
            Note(0, 1000, 0, 60, 0, 2),
            Note(1000, 1100, 8, 64, 0, 0));
        long size = new FileInfo(path).Length;

        Assert.AreEqual(size, Run(path, dryRun: true).backupBytes);
        Assert.AreEqual(size, Run(path).backupBytes);

        // 備份已經在了就不再算一次 —— 那一份不會再被寫。
        File.WriteAllText(path, File.ReadAllText(path + ".holdtail.bak"));
        Assert.AreEqual(0, Run(path).backupBytes);
    }

    [Test]
    public void APreview_WritesNothingAtAll()
    {
        string path = WriteChart(
            Note(0, 1000, 0, 60, 0, 2),
            Note(1000, 1100, 8, 64, 0, 0));
        string original = File.ReadAllText(path);

        HoldTailTool.Summary summary = Run(path, dryRun: true);

        Assert.AreEqual(1, summary.trimmed, "預覽還是要算出會改幾顆");
        Assert.AreEqual(original, File.ReadAllText(path));
        Assert.IsFalse(File.Exists(path + ".holdtail.bak"));
        Assert.IsFalse(File.Exists(path + ".tmp"));
    }

    [Test]
    public void ABrokenChart_IsReportedAndLeftAlone()
    {
        string path = Path.Combine(folder, "broken.json");
        File.WriteAllText(path, "{ \"notes\": [ {\"startTime\": 0, ");
        string original = File.ReadAllText(path);

        HoldTailTool.Summary summary = Run(path);

        Assert.AreEqual(1, summary.failed);
        Assert.AreEqual(0, summary.trimmed);
        Assert.IsNotEmpty(summary.firstError);
        Assert.AreEqual(original, File.ReadAllText(path));
    }

    [Test]
    public void SubNotes_AreSkippedWholesale()
    {
        // 子音符裡也有時間欄位（start_timing_msec / end_timing_msec）。掃描器要整塊跳過，
        // 不然寄主的 endTime 會被認錯一個。
        string path = Path.Combine(folder, "subs.json");
        File.WriteAllText(path,
            "{\n  \"notes\": [\n" +
            "    {\"startTime\": 0, \"endTime\": 1000, \"gateTime\": 1000, \"startLane\": 0," +
            " \"endLane\": 0, \"pitch\": 60, \"note_type\": 2, \"hand\": 0, \"subNotes\": [" +
            "{\"start_timing_msec\": 0, \"end_timing_msec\": 4000, \"scale_piano\": 40}]},\n" +
            "    {\"startTime\": 1000, \"endTime\": 1100, \"gateTime\": 100, \"startLane\": 8," +
            " \"endLane\": 8, \"pitch\": 64, \"note_type\": 0, \"hand\": 0}\n  ]\n}\n");

        HoldTailTool.Summary summary = Run(path);
        string after = File.ReadAllText(path);

        Assert.AreEqual(1, summary.trimmed);
        StringAssert.Contains("\"startTime\": 0, \"endTime\": 960, \"gateTime\": 960", after);
        StringAssert.Contains("\"end_timing_msec\": 4000", after, "子音符不該被動到");
    }
}
