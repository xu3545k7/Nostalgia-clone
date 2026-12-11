using System.Collections.Generic;
using NUnit.Framework;

/// <summary>
/// 變速預告的排程：順序、游標、倒帶重新定位，以及預告窗的夾法。
/// </summary>
/// <remarks>
/// 這一支鎖的是「越過變速點」這件事本身。原本它是**猜**出來的（看預告值是不是
/// 在這一幀消失了），所以暫停、倒帶、換歌都會誤判；改成排程之後它是一個明確的
/// 事件，而這裡每一條測試就是一種以前會出錯的情況。
///
/// <c>BpmChangeQueue</c> 刻意不碰 UnityEngine，所以這些規則在 Editor 之外也跑得
/// 起來（見記憶 unity-offline-compile-check 最後那一節）。
/// </remarks>
[TestFixture]
public class BpmChangeQueueTests
{
    private static BpmChangeQueue.Cue Cue(int atMs, float warnFromMs, float afterBpm = 150f,
        int direction = 1, float factor = 1f, int startMs = -1)
    {
        return new BpmChangeQueue.Cue
        {
            atMs = atMs,
            startMs = startMs >= 0 ? startMs : atMs,
            warnFromMs = warnFromMs,
            afterBpm = afterBpm,
            factor = factor,
            direction = direction,
        };
    }

    private static BpmChangeQueue Build(params BpmChangeQueue.Cue[] cues)
    {
        var queue = new BpmChangeQueue();
        queue.Rebuild(new List<BpmChangeQueue.Cue>(cues), 0f);
        return queue;
    }

    [Test]
    public void It_puts_them_in_time_order_whatever_order_they_arrive_in()
    {
        BpmChangeQueue queue = Build(Cue(9000, 6000), Cue(3000, 1000), Cue(6000, 4000));
        BpmChangeQueue.Cue next;
        Assert.IsTrue(queue.TryPeek(out next));
        Assert.AreEqual(3000, next.atMs);
        BpmChangeQueue.Cue crossed;
        Assert.IsTrue(queue.TryCross(3500f, out crossed));
        Assert.AreEqual(3000, crossed.atMs);
        Assert.IsTrue(queue.TryPeek(out next));
        Assert.AreEqual(6000, next.atMs);
    }

    [Test]
    public void A_warning_window_never_reaches_back_past_the_previous_change()
    {
        // 第二筆想從 2000 開始預告，可是第一筆到 5000 才變完。
        BpmChangeQueue queue = Build(Cue(5000, 1000), Cue(7000, 2000));
        queue.TryCross(5000f, out _);
        BpmChangeQueue.Cue next;
        Assert.IsTrue(queue.TryPeek(out next));
        Assert.AreEqual(5000f, next.warnFromMs,
            "預告窗要被夾在上一次變速點之後，否則上一次還在交接、下一次就蓋上來了");
    }

    [Test]
    public void It_hands_them_over_one_at_a_time_even_when_several_are_already_past()
    {
        BpmChangeQueue queue = Build(Cue(1000, 0), Cue(2000, 1000), Cue(3000, 2000));
        var seen = new List<int>();
        BpmChangeQueue.Cue crossed;
        while (queue.TryCross(9000f, out crossed)) seen.Add(crossed.atMs);
        CollectionAssert.AreEqual(new[] { 1000, 2000, 3000 }, seen,
            "跳過去的也要一筆一筆吐出來，而且照順序 —— 呼叫端才有機會自己決定要不要演");
    }

    [Test]
    public void Crossing_the_same_point_twice_only_fires_once()
    {
        BpmChangeQueue queue = Build(Cue(1000, 0));
        BpmChangeQueue.Cue crossed;
        Assert.IsTrue(queue.TryCross(1000f, out crossed));
        Assert.IsFalse(queue.TryCross(1000f, out crossed));
        Assert.IsFalse(queue.TryCross(5000f, out crossed));
    }

    [Test]
    public void Rewinding_puts_the_cursor_back()
    {
        BpmChangeQueue queue = Build(Cue(1000, 0), Cue(5000, 3000));
        queue.Sync(0f);
        BpmChangeQueue.Cue crossed;
        queue.Sync(1200f);
        Assert.IsTrue(queue.TryCross(1200f, out crossed));
        Assert.AreEqual(1, queue.Head);

        queue.Sync(200f);                       // 倒帶
        Assert.AreEqual(0, queue.Head);
        Assert.IsTrue(queue.TryCross(1100f, out crossed),
            "倒帶之後同一個變速點要能再越過一次");
        Assert.AreEqual(1000, crossed.atMs);
    }

    [Test]
    public void Seeking_forward_does_not_silently_skip_them()
    {
        BpmChangeQueue queue = Build(Cue(1000, 0), Cue(2000, 1000));
        queue.Sync(0f);
        queue.Sync(9000f);                      // 往前跳
        BpmChangeQueue.Cue crossed;
        Assert.IsTrue(queue.TryCross(9000f, out crossed),
            "往前跳不重新定位 —— 那幾筆照樣吐出來，呼叫端看時間差自己擋");
        Assert.AreEqual(1000, crossed.atMs);
    }

    [Test]
    public void Rebuilding_mid_song_leaves_the_cursor_where_the_song_is()
    {
        var queue = new BpmChangeQueue();
        queue.Rebuild(new List<BpmChangeQueue.Cue>
        {
            Cue(1000, 0), Cue(5000, 3000), Cue(9000, 7000),
        }, 6000f);
        Assert.AreEqual(2, queue.Head, "6 秒的時候前兩筆早就過去了");
        BpmChangeQueue.Cue next;
        Assert.IsTrue(queue.TryPeek(out next));
        Assert.AreEqual(9000, next.atMs);
    }

    [Test]
    public void A_change_that_changes_nothing_never_enters_the_table()
    {
        BpmChangeQueue queue = Build(Cue(1000, 0, direction: 0), Cue(2000, 1000));
        Assert.AreEqual(1, queue.Count);
        BpmChangeQueue.Cue next;
        Assert.IsTrue(queue.TryPeek(out next));
        Assert.AreEqual(2000, next.atMs);
    }

    [Test]
    public void The_factor_in_force_is_the_last_one_crossed()
    {
        BpmChangeQueue queue = Build(
            Cue(1000, 0, afterBpm: 0f, factor: 1.2f),
            Cue(5000, 3000, afterBpm: 0f, factor: 0.8f));
        Assert.AreEqual(1f, queue.FactorNow(1f), 0.0001f);
        queue.TryCross(1000f, out _);
        Assert.AreEqual(1.2f, queue.FactorNow(1f), 0.0001f);
        queue.TryCross(5000f, out _);
        Assert.AreEqual(0.8f, queue.FactorNow(1f), 0.0001f);
    }

    [Test]
    public void Clearing_it_forgets_everything()
    {
        BpmChangeQueue queue = Build(Cue(1000, 0));
        queue.Clear();
        Assert.AreEqual(0, queue.Count);
        BpmChangeQueue.Cue any;
        Assert.IsFalse(queue.TryPeek(out any));
        Assert.IsFalse(queue.TryCross(99999f, out any));
    }

    [Test]
    public void A_warning_window_cannot_start_after_its_own_change()
    {
        BpmChangeQueue queue = Build(Cue(1000, 4000));
        BpmChangeQueue.Cue next;
        Assert.IsTrue(queue.TryPeek(out next));
        Assert.AreEqual(1000f, next.warnFromMs);
    }
}
