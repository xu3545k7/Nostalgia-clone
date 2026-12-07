using System.Reflection;
using NUnit.Framework;

/// <summary>
/// 刷鍵（滑奏）在選單上要被當成拖曳，而不是「一路按過去」。
/// </summary>
/// <remarks>
/// 照鍵位做事的話，往右刷一遍的意思是：先往回捲七格（左邊那塊是「上一首」），接著在中間
/// 那塊**按下決定**，然後掃過切模式那三格。所以刷鍵不看鍵位，只看手的方向。
///
/// **方向是反的，和觸控一樣**：手往右＝把名單往右拖＝看到的是前面的曲子。這剛好和區域條
/// 對得上，因為往右刷一定是從左邊那塊起手，而左邊那塊就是「上一首」—— 同一個手勢從頭到尾
/// 是同一個意思，不會在中途改變。
///
/// 這裡釘住的是「什麼才算刷鍵」那條判斷：同一個鍵連點不是刷鍵（連點「下一首」要一直往前，
/// 不能互相抵消），隔太久不是刷鍵（刷完停手再去點中間那塊，不該被當成延續），跨太多鍵不是
/// 刷鍵（兩隻手按在兩端不是刷）。
/// </remarks>
[TestFixture]
public class SelectionSweepTests
{
    private static readonly MethodInfo SweepMethod = typeof(SelectionKeyControl).GetMethod(
        "SweepDirection", BindingFlags.NonPublic | BindingFlags.Static);

    /// <summary>和 <c>SweepWindowSeconds</c> 一致。</summary>
    private const float Window = 0.15f;

    private static int Sweep(int key, int lastKey, float gap)
    {
        Assert.IsNotNull(SweepMethod, "SelectionKeyControl.SweepDirection 不見了");
        return (int)SweepMethod.Invoke(null, new object[] { key, lastKey, gap });
    }

    [Test]
    public void AdjacentKeyWithinTheWindowIsASweep()
    {
        Assert.AreEqual(1, Sweep(11, 10, 0.04f), "往右刷");
        Assert.AreEqual(-1, Sweep(10, 11, 0.04f), "往左刷");
    }

    [Test]
    public void TheFirstPressIsNeverASweep()
    {
        Assert.AreEqual(0, Sweep(10, -1, 0.04f));
    }

    [Test]
    public void SameKeyAgainIsNotASweep()
    {
        // 連點「下一首」要一直往前。當成刷鍵的話方向會變成 0 或互相抵消。
        Assert.AreEqual(0, Sweep(20, 20, 0.03f));
    }

    [Test]
    public void TooLongAfterTheLastKeyIsNotASweep()
    {
        Assert.AreEqual(1, Sweep(11, 10, Window - 0.01f));
        Assert.AreEqual(0, Sweep(11, 10, Window + 0.01f));
    }

    [Test]
    public void TooBigALeapIsNotASweep()
    {
        // 刷鍵一次一鍵；差四格還算（和弦），差五格以上是兩隻手。
        Assert.AreEqual(1, Sweep(14, 10, 0.03f));
        Assert.AreEqual(0, Sweep(15, 10, 0.03f));
        Assert.AreEqual(0, Sweep(0, 27, 0.01f));
    }

    /// <summary>
    /// 刷鍵與長按連發都走「左邊那塊／右邊那塊」的代表鍵，所以那兩個鍵必須真的落在
    /// 步進區塊裡。
    /// </summary>
    /// <remarks>
    /// 落在兩端的長按區（瀏覽時的 0–1、任何一層的 26–27）的話，各層的 Handle*Key 會在
    /// 開頭就 return，於是刷鍵和連發變成**完全沒反應**，而且不會有任何錯誤。
    /// </remarks>
    [Test]
    public void TheStepKeysAreInsideTheSteppingBlocks()
    {
        int left = (int)Field("LeftStepKey");
        int right = (int)Field("RightStepKey");
        int categoryLast = (int)Field("CategoryZoneLastKey");
        int settingsFirst = (int)Field("SettingsZoneFirstKey");
        int modeLast = (int)Field("ModeZoneLastKey");

        Assert.Greater(left, categoryLast, "左邊的代表鍵不能落在長按的分類區");
        Assert.LessOrEqual(left, 6, "每一層的左邊那塊都至少蓋到 6");
        Assert.Less(right, settingsFirst, "右邊的代表鍵不能落在長按的設定區");
        Assert.Greater(right, modeLast, "右邊的代表鍵不能落在切模式那三格");
        Assert.GreaterOrEqual(right, 21, "每一層的右邊那塊都從 21 之前開始");
    }

    /// <summary>
    /// 設定頁轉盤版面的中間那一塊不能吃掉代表鍵。
    /// </summary>
    /// <remarks>
    /// 轉盤那一層的分法和別層不同（兩端各 9 格、中間 9 格）。代表鍵落進中間那一塊
    /// 的話，刷鍵就變成「一直按進入」—— 每刷一次進去又出來，而且不會有任何錯誤。
    /// </remarks>
    [Test]
    public void TheStepKeysAreOutsideTheReelMiddleBlock()
    {
        int left = (int)Field("LeftStepKey");
        int right = (int)Field("RightStepKey");
        int middleFirst = (int)Field("ReelMiddleFirstKey");
        int middleLast = (int)Field("ReelMiddleLastKey");

        Assert.Less(left, middleFirst, "左邊的代表鍵要落在轉盤的左邊那一塊");
        Assert.Greater(right, middleLast, "右邊的代表鍵要落在轉盤的右邊那一塊");
        Assert.Less(middleFirst, middleLast, "中間那一塊至少要有兩格");
    }

    private static object Field(string name)
    {
        FieldInfo field = typeof(SelectionKeyControl).GetField(
            name, BindingFlags.NonPublic | BindingFlags.Static);
        Assert.IsNotNull(field, name + " 不見了");
        return field.GetValue(null);
    }
}
