using System.Collections.Generic;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// 曲庫管理那扇窗用琴鍵走訪時，控制項的順序。
/// </summary>
/// <remarks>
/// 這扇窗（設定頁的「新增／編輯／刪除曲目、建立分類」）原本整個不認琴鍵。它是從設定頁
/// 叫出來的，而設定頁自己在琴鍵下是活的，所以窗開著的時候，琴鍵移動的是**背後那張設定
/// 清單** —— 窗上看起來一點反應都沒有。
///
/// 接上之後，走訪順序是照螢幕幾何算的：一列一列由上往下，同一列由左往右。這扇窗是單欄
/// 的，所以照幾何走是對的（設定頁是兩欄的，照幾何走會在欄與欄之間跳）。
///
/// 這裡釘住的是那個比較子**必須遞移**。第一版寫成「Y 的差距在容差以內就算同一列」，
/// 那個條件不遞移（a≈b、b≈c，但 a 和 c 差得開），而 <c>List.Sort</c> 偵測到不一致會丟
/// <c>InvalidOperationException</c>：症狀是按一下琴鍵就炸一次，而且炸在一個和「排序」
/// 看起來毫無關係的地方。
/// </remarks>
[TestFixture]
public class LibraryPanelKeyFocusTests
{
    private static readonly MethodInfo CompareMethod = typeof(RuntimeSongLibraryPanel).GetMethod(
        "CompareRowThenColumn", BindingFlags.NonPublic | BindingFlags.Static);

    /// <summary>實際用的是窗高的 2.5%；這裡取整數方便寫出「剛好同列」和「差一列」。</summary>
    private const float Tolerance = 10f;

    private static int Compare(Vector3 a, Vector3 b)
    {
        Assert.IsNotNull(CompareMethod, "CompareRowThenColumn 不見了");
        return (int)CompareMethod.Invoke(null, new object[] { a, b, Tolerance });
    }

    [Test]
    public void SameRowReadsLeftToRight()
    {
        // 路徑欄和它右邊的「選擇…」是同一列：先停在欄位上，再停在按鈕上。
        Assert.Less(Compare(new Vector3(0f, 500f), new Vector3(300f, 500f)), 0);
        Assert.Greater(Compare(new Vector3(300f, 500f), new Vector3(0f, 500f)), 0);
    }

    [Test]
    public void HigherRowComesFirst()
    {
        // 畫面上比較高的先走到，和眼睛讀這張表單的方向一致 —— 即使它在最右邊。
        Assert.Less(Compare(new Vector3(900f, 500f), new Vector3(0f, 100f)), 0);
    }

    [Test]
    public void SmallHeightDifferenceStaysOneRow()
    {
        // 同一列裡的控制項不一定等高（按鈕比輸入欄矮一點點），差一點不該被拆成兩列，
        // 否則「往下」要按兩次才真的換一列。
        Assert.Less(Compare(new Vector3(0f, 500f), new Vector3(300f, 498f)), 0);
    }

    [Test]
    public void ShuffledFormSortsIntoReadingOrderWithoutThrowing()
    {
        // 真正要擋的是不遞移。這一串的 Y 刻意一格一格靠近（500、496、492、480），
        // 每一對相鄰的都在容差以內，頭尾卻差得開 —— 容差式的比較子就是在這種輸入上
        // 被 List.Sort 判定為不一致。
        var points = new List<Vector3>
        {
            new Vector3(300f, 480f),
            new Vector3(0f, 500f),
            new Vector3(0f, 492f),
            new Vector3(300f, 500f),
            new Vector3(0f, 480f),
            new Vector3(0f, 496f),
        };

        points.Sort(Compare);

        for (int i = 1; i < points.Count; i++)
        {
            Assert.LessOrEqual(Compare(points[i - 1], points[i]), 0,
                "第 " + i + " 筆排在前一筆之前");
        }
    }
}
