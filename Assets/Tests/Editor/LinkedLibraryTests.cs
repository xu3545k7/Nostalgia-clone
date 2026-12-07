using System.Reflection;
using NUnit.Framework;

/// <summary>
/// 連結外部曲庫：路徑重疊的判斷，和「連結來的曲目不能改」這條界線。
/// </summary>
/// <remarks>
/// 這裡只碰純函式。<c>LinkLibrary</c> / <c>UnlinkLibrary</c> 會寫
/// <c>&lt;曲庫&gt;/links.json</c>，而在 Editor 裡那個曲庫就是**使用者真正的
/// UserSongs** —— 測試不該有辦法動到它。<c>Localize</c> 也不能碰：它會問
/// <c>SettingsManager.Instance</c>，而那個 getter 找不到就**自己建一個** GameObject
/// 丟進開著的場景。
///
/// 路徑一律用相對的片段（<c>Songs/Pack</c>），由 <c>Path.GetFullPath</c> 接到工作
/// 目錄上。寫死 <c>D:\\Songs</c> 的話這幾條在 macOS 上會因為「那不是絕對路徑」而全部
/// 失敗 —— 失敗的是測試的寫法，不是被測的東西。
/// </remarks>
[TestFixture]
public class LinkedLibraryTests
{
    private static readonly MethodInfo SameOrInsideMethod =
        typeof(ExternalSongLibrary).GetMethod("SameOrInside",
            BindingFlags.NonPublic | BindingFlags.Static);

    private static bool SameOrInside(string path, string parent)
    {
        Assert.IsNotNull(SameOrInsideMethod, "ExternalSongLibrary.SameOrInside 不見了");
        return (bool)SameOrInsideMethod.Invoke(null, new object[] { path, parent });
    }

    /// <summary>
    /// 一個連結不能和本機曲庫、或另一個連結重疊。
    /// </summary>
    /// <remarks>
    /// 重疊的後果是同一首被載兩次：資料夾名字相同，於是 id 也相同，而 id 是「重整
    /// 之後要停在哪一首」唯一的憑據。這條判斷就是擋在那之前的那一道。
    /// </remarks>
    [Test]
    public void AFolderInsideAnotherCountsAsOverlapping()
    {
        Assert.IsTrue(SameOrInside("Songs/Pack", "Songs"), "子資料夾");
        Assert.IsTrue(SameOrInside("Songs/Pack/Deeper", "Songs"), "再深一層也算");
        Assert.IsTrue(SameOrInside("Songs", "Songs"), "同一個");
        Assert.IsFalse(SameOrInside("Songs", "Songs/Pack"), "反方向要分開問一次");
        Assert.IsFalse(SameOrInside("Other", "Songs"));
    }

    /// <summary>
    /// 名字開頭一樣不算在裡面。
    /// </summary>
    /// <remarks>
    /// 單純比字串開頭的話，<c>Songs2</c> 會被判成在 <c>Songs</c> 裡面，於是一個完全
    /// 無關的曲庫連不進來，而錯誤訊息說的是「和本機曲庫重疊」—— 最難查的那一種訊息：
    /// 它講的事情聽起來完全合理。
    /// </remarks>
    [Test]
    public void ASiblingWithASharedPrefixIsNotInside()
    {
        Assert.IsFalse(SameOrInside("Songs2", "Songs"));
        Assert.IsFalse(SameOrInside("SongsBackup/Pack", "Songs"));
    }

    /// <summary>尾端的斜線和大小寫都不該改變答案。</summary>
    [Test]
    public void TrailingSlashesAndCaseDoNotMatter()
    {
        Assert.IsTrue(SameOrInside("Songs/", "Songs"));
        Assert.IsTrue(SameOrInside("songs/pack", "SONGS"));
    }

    /// <summary>
    /// 連結來的曲目認得出來 —— 修改與刪除就是靠這一條擋掉的。
    /// </summary>
    /// <remarks>
    /// 本機曲目的 id 是 <c>portable:&lt;資料夾&gt;</c> 或匯入時給的那一串，不會以
    /// linked: 開頭。認錯的代價不對稱：把本機的誤判成連結只是不能編輯，把連結的誤判
    /// 成本機會讓「刪除曲目」去刪別人硬碟上的資料夾。
    /// </remarks>
    [Test]
    public void LinkedIdsAreToldApart()
    {
        Assert.IsTrue(ExternalSongLibrary.IsLinkedId("linked:MySong"));
        Assert.IsTrue(ExternalSongLibrary.IsLinkedId("LINKED:MySong"));
        Assert.IsFalse(ExternalSongLibrary.IsLinkedId("portable:MySong"));
        Assert.IsFalse(ExternalSongLibrary.IsLinkedId("MySong"));
        Assert.IsFalse(ExternalSongLibrary.IsLinkedId(null));
        Assert.IsFalse(ExternalSongLibrary.IsLinkedId(string.Empty));
    }
}
