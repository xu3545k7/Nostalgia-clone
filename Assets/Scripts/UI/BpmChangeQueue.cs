using System.Collections.Generic;

/// <summary>
/// 變速預告的排程：整首歌的變速點照時間排成一列，游標只往前走。
/// </summary>
/// <remarks>
/// **為什麼要有這個東西。** 原本「現在要預告哪一次變速」是每一幀各自去掃兩份
/// 清單（拍速變化、整首放慢放快的速度事件），各取最近的一筆再比大小；而「剛剛
/// 越過變速點了沒」是**用猜的** —— 看預告值是不是在這一幀消失了。兩個毛病：
///
/// 1. **兩份清單沒有合在同一條時間軸上。** 各自取最近的一筆再比，等於每一幀重
///    算一次順序；兩種事件靠在一起時，誰先誰後要靠兩段 if 的寫法去保證。
/// 2. **「預告值消失」不等於「越過了」。** 暫停、倒帶、換歌、拍點表重算都會讓
///    它消失。原本靠一串附加條件（conductor 在跑、距離變速點 600ms 以內）去擋，
///    但那是在事後反推一件本來就知道的事。
///
/// 排成一列之後，「下一次是哪一筆」就是 <see cref="TryPeek"/>，「越過了」就是
/// <see cref="TryCross"/> 真的吐出一筆 —— 而且**一次一筆、照順序**，跳過的那幾
/// 筆（倒帶、跳段）也還是一筆一筆吐，呼叫端自己決定要不要演。
///
/// **沒有 UnityEngine。** 這一段是純粹的順序邏輯，不碰場景也不碰時間；所以它
/// 可以在 Editor 之外直接跑起來驗（見 BpmChangeQueueTests 與記憶
/// unity-offline-compile-check 最後那一節）。
/// </remarks>
public sealed class BpmChangeQueue
{
    /// <summary>一次要預告的變速。</summary>
    public struct Cue
    {
        /// <summary>變速點。越過它就演交接動畫。</summary>
        /// <remarks>
        /// 漸快是**一整串**併成一次事件的，所以這裡是整串的**終點**
        /// （<c>settleTimeMs</c>），不是起點 —— 爬坡期間讀數照實跟著爬，到頂了
        /// 才交接。
        /// </remarks>
        public int atMs;

        /// <summary>這一次變化從哪裡開始。預告窗是從它往前推四小節的。</summary>
        public int startMs;

        /// <summary>預告從什麼時候掛上畫面。</summary>
        /// <remarks>
        /// 建表時就夾在**前一筆的 atMs** 之後：四小節在慢曲上是好幾秒，而兩次
        /// 變速之間可能只隔一兩小節 —— 不夾的話上一次還在交接，下一次的預告就
        /// 已經蓋上來了。
        /// </remarks>
        public float warnFromMs;

        /// <summary>變完之後的拍速。**0 ＝ 這是速度事件**，拍速不變、變的是倍率。</summary>
        public float afterBpm;

        /// <summary>這一刻之後的播放倍率。</summary>
        public float factor;

        /// <summary>+1 變快、-1 變慢。0 的不會進這張表。</summary>
        public int direction;
    }

    private readonly List<Cue> cues = new List<Cue>();
    private int head;
    private bool synced;
    private float lastSyncMs;

    public int Count { get { return cues.Count; } }

    /// <summary>游標：前面那幾筆都已經越過了。</summary>
    public int Head { get { return head; } }

    public void Clear()
    {
        cues.Clear();
        head = 0;
        synced = false;
        lastSyncMs = 0f;
    }

    /// <summary>
    /// 重建整張表：照 <see cref="Cue.atMs"/> 排序，並把每一筆的預告窗夾在前一筆
    /// 的變速點之後，然後把游標放到 <paramref name="songNowMs"/> 該在的位置。
    /// </summary>
    public void Rebuild(List<Cue> source, float songNowMs)
    {
        cues.Clear();
        if (source != null)
        {
            for (int i = 0; i < source.Count; i++)
                if (source[i].direction != 0) cues.Add(source[i]);
        }
        cues.Sort(CompareByTime);
        for (int i = 0; i < cues.Count; i++)
        {
            Cue cue = cues[i];
            if (i > 0 && cue.warnFromMs < cues[i - 1].atMs)
                cue.warnFromMs = cues[i - 1].atMs;
            if (cue.warnFromMs > cue.atMs) cue.warnFromMs = cue.atMs;
            cues[i] = cue;
        }
        Seek(songNowMs);
    }

    /// <summary>把游標放到這個時間點該在的位置。這之前的都當成已經越過。</summary>
    public void Seek(float songNowMs)
    {
        head = 0;
        while (head < cues.Count && songNowMs >= cues[head].atMs) head++;
        synced = true;
        lastSyncMs = songNowMs;
    }

    /// <summary>
    /// 每一幀第一件事。歌曲時間往回跳（倒帶、重來、跳段）就自己重新定位。
    /// </summary>
    /// <remarks>
    /// 只認**往回**跳：往前跳（卡頓、載入）照樣一筆一筆越過，呼叫端會看到那幾
    /// 筆、自己判斷距離太遠就不演動畫。悄悄跳過才是真的會出錯的那一種。
    /// </remarks>
    public void Sync(float songNowMs)
    {
        if (!synced) { Seek(songNowMs); return; }
        if (songNowMs < lastSyncMs - 1f) Seek(songNowMs);
        else lastSyncMs = songNowMs;
    }

    /// <summary>越過了就吐一筆出來，一次一筆。要用 while 把它排乾。</summary>
    public bool TryCross(float songNowMs, out Cue crossed)
    {
        if (head < cues.Count && songNowMs >= cues[head].atMs)
        {
            crossed = cues[head];
            head++;
            return true;
        }
        crossed = default(Cue);
        return false;
    }

    /// <summary>下一次是哪一筆。</summary>
    public bool TryPeek(out Cue next)
    {
        if (head < cues.Count)
        {
            next = cues[head];
            return true;
        }
        next = default(Cue);
        return false;
    }

    /// <summary>剛剛越過的那一筆（游標前面那一筆）。</summary>
    public bool TryLastCrossed(out Cue previous)
    {
        if (head > 0 && head - 1 < cues.Count)
        {
            previous = cues[head - 1];
            return true;
        }
        previous = default(Cue);
        return false;
    }

    /// <summary>現在生效的播放倍率；還沒越過任何一筆就回傳 <paramref name="fallback"/>。</summary>
    public float FactorNow(float fallback)
    {
        Cue previous;
        if (TryLastCrossed(out previous) && previous.factor > 0f) return previous.factor;
        return fallback;
    }

    private static int CompareByTime(Cue a, Cue b)
    {
        int byTime = a.atMs.CompareTo(b.atMs);
        return byTime != 0 ? byTime : a.startMs.CompareTo(b.startMs);
    }
}
