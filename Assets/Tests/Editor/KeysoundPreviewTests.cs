using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;

/// <summary>
/// 無背景音樂的曲子，選曲畫面要播哪一個檔。
/// </summary>
/// <remarks>
/// 這一組釘住的是一個**靜靜地壞掉**的功能。機制寫好了、檔案也放好了，但曲庫
/// （external://）的歌一首都沒生效，而症狀和「這首沒有試聽」完全一樣：沒有警告、
/// 沒有例外，就是沒聲音。
///
/// 原因是外部曲目的 `audioResourcePath` 被 <see cref="ExternalSongLibrary"/> 改寫成
/// `external://&lt;絕對路徑&gt;`，而且**帶副檔名**，後綴卻是直接接在字串尾巴的：接出來
/// 的是「X.wav_preview」，而 `EndsWith("_silent")` 對「X.wav」也永遠是 false。兩條路
/// 都落空，然後畫面播的是那條全零的軌。
///
/// 所以這裡每一條都用**帶副檔名**的路徑餵進去 —— 這正是當初漏掉的那個條件。
/// </remarks>
[TestFixture]
public class KeysoundPreviewTests
{
    private static readonly MethodInfo Candidates = typeof(SongSelectionManager).GetMethod(
        "PreviewOverrideCandidates", BindingFlags.NonPublic | BindingFlags.Static);

    private string folder;

    [SetUp]
    public void SetUp()
    {
        folder = Path.Combine(Path.GetTempPath(), "nos-preview-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
    }

    [TearDown]
    public void TearDown()
    {
        try
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
        catch (IOException)
        {
            // 暫存目錄清不掉不該讓測試變紅。
        }
    }

    private void Touch(string fileName)
    {
        File.WriteAllBytes(Path.Combine(folder, fileName), new byte[] { 0 });
    }

    private string External(string fileName)
    {
        return ExternalSongLibrary.ExternalPrefix + Path.Combine(folder, fileName);
    }

    private List<string> Resolve(string pathOrFileName)
    {
        Assert.That(Candidates, Is.Not.Null,
            "SongSelectionManager.PreviewOverrideCandidates 不見了（改名了就要一起改這裡）");
        bool external = pathOrFileName.StartsWith(ExternalSongLibrary.ExternalPrefix, StringComparison.Ordinal);
        string argument = external ? pathOrFileName : External(pathOrFileName);
        var sequence = (IEnumerable<string>)Candidates.Invoke(null, new object[] { argument });
        return sequence.ToList();
    }

    /// <summary>譜面合出來的那一段：X.wav 旁邊的 X_preview.wav。</summary>
    [Test]
    public void RenderedPreviewIsFoundBesideASilentTrack()
    {
        Touch("Flower Dance.wav");
        Touch("Flower Dance_preview.wav");

        Assert.That(Resolve("Flower Dance.wav"),
            Is.EqualTo(new[] { External("Flower Dance_preview.wav") }));
    }

    /// <summary>有真錄音就先用真錄音，而且副檔名由磁碟決定，不是沿用無聲軌的。</summary>
    [Test]
    public void RealRecordingBesideASilentNamedTrackComesFirst()
    {
        Touch("Prelude_silent.wav");
        Touch("Prelude.ogg");
        Touch("Prelude_silent_preview.wav");

        Assert.That(Resolve("Prelude_silent.wav"), Is.EqualTo(new[]
        {
            External("Prelude.ogg"),
            External("Prelude_silent_preview.wav"),
        }));
    }

    /// <summary>旁邊什麼都沒有的時候不要猜一個不存在的檔名出來。</summary>
    [Test]
    public void NothingBesideItYieldsNothing()
    {
        Touch("Alone.wav");

        Assert.That(Resolve("Alone.wav"), Is.Empty);
    }

    /// <summary>
    /// 曲名裡的點不是副檔名。`Path.HasExtension` 對「Etude Op.25 No.11」是 true，
    /// 這種曲名在這個曲庫裡很多。
    /// </summary>
    [Test]
    public void TitlesWithDotsKeepTheirWholeName()
    {
        Touch("Etude Op.25 No.11.wav");
        Touch("Etude Op.25 No.11_preview.wav");

        Assert.That(Resolve("Etude Op.25 No.11.wav"),
            Is.EqualTo(new[] { External("Etude Op.25 No.11_preview.wav") }));
    }

    /// <summary>
    /// Resources 的路徑不帶副檔名，照原本的接法；這一條沒有磁碟，所以兩個候選都會
    /// 出現，由呼叫端用 Resources.Load 判斷哪一個真的在。
    /// </summary>
    [Test]
    public void ResourcesPathsStillGetBothSuffixes()
    {
        var sequence = (IEnumerable<string>)Candidates.Invoke(
            null, new object[] { "songs/Demo/Demo_silent" });

        Assert.That(sequence.ToList(), Is.EqualTo(new[]
        {
            "songs/Demo/Demo",
            "songs/Demo/Demo_silent_preview",
        }));
    }
}
