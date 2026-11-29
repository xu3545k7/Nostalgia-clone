using System.Diagnostics;

/// <summary>
/// 判定本身花多少 CPU：每一次按鍵、每一格判定更新。
/// </summary>
/// <remarks>
/// <see cref="HitchProbe"/> 只報超過 40ms 的格子，而 144Hz 下一格只有 6.9ms ——
/// 判定每次多花 3ms 就會掉一格，卻永遠到不了 40ms 的門檻，看起來「幀率正常但判定
/// 有點卡」。這裡把判定的成本單獨拿出來，每秒跟著 <c>[Mistouch]</c> 印一行：
///
/// <code>[JudgeCost] press n=48 avg=0.21ms max=1.90ms | update n=144 avg=0.35ms max=2.10ms</code>
///
/// press 包含這一下按鍵觸發的所有東西（判定、音效、特效），update 是
/// JudgmentManager 每格的例行工作（暫定判定、誤觸、長條、顫音）。
/// </remarks>
public static class JudgeCostProbe
{
    private static readonly double TicksToMs = 1000d / Stopwatch.Frequency;

    private static int pressCount;
    private static long pressTicks;
    private static long pressMaxTicks;

    private static int updateCount;
    private static long updateTicks;
    private static long updateMaxTicks;

    // ── 單一按鍵的分段 ──────────────────────────────────────────────────
    // max 只說「有一下很慢」，不說慢在哪。慢的那一下把各段花的時間記下來，
    // 跟著每秒的報告印一行 [JudgeCost slow]，下一次就知道該修哪一段。
    // 4ms 從來沒被踩到過，所以分段報告一次都沒印過 —— 而 144Hz 下一格只有 6.9ms，
    // 按一下花到 1ms 已經是一個和弦就吃掉半格。門檻設在這裡，慢的那一下才說得
    // 出它慢在哪一段。
    private const double SlowPressMs = 1.0;
    private const int MaxMarks = 12;
    private static readonly string[] markNames = new string[MaxMarks];
    private static readonly long[] markTicks = new long[MaxMarks];
    private static int markCount;
    private static long pressStartTicks;
    private static string slowReport;
    private static long slowReportTicks;

    public static long Begin() => Stopwatch.GetTimestamp();

    /// <summary>按鍵開始：清掉上一下的分段。</summary>
    public static long BeginPress()
    {
        markCount = 0;
        pressStartTicks = Stopwatch.GetTimestamp();
        return pressStartTicks;
    }

    /// <summary>標一個分段的結尾（從上一個標記或按鍵開始算起）。</summary>
    public static void Mark(string name)
    {
        if (markCount >= MaxMarks) return;
        markNames[markCount] = name;
        markTicks[markCount] = Stopwatch.GetTimestamp();
        markCount++;
    }

    public static void EndPress(long startTicks)
    {
        long now = Stopwatch.GetTimestamp();
        long spent = now - startTicks;
        pressCount++;
        pressTicks += spent;
        if (spent > pressMaxTicks) pressMaxTicks = spent;

        // 只留這一秒裡最慢的那一下。
        if (spent * TicksToMs >= SlowPressMs && spent > slowReportTicks && startTicks == pressStartTicks)
        {
            slowReportTicks = spent;
            var b = new System.Text.StringBuilder(160);
            b.Append("[JudgeCost slow] ").Append((spent * TicksToMs).ToString("0.00")).Append("ms =");
            long prev = startTicks;
            for (int i = 0; i < markCount; i++)
            {
                b.Append(' ').Append(markNames[i]).Append('=')
                 .Append(((markTicks[i] - prev) * TicksToMs).ToString("0.00"));
                prev = markTicks[i];
            }
            b.Append(" rest=").Append(((now - prev) * TicksToMs).ToString("0.00"));
            slowReport = b.ToString();
        }
    }

    public static void EndUpdate(long startTicks)
    {
        long spent = Stopwatch.GetTimestamp() - startTicks;
        updateCount++;
        updateTicks += spent;
        if (spent > updateMaxTicks) updateMaxTicks = spent;
    }

    /// <summary>讀出並清空。這一秒沒有按鍵時回傳 null，不洗版。</summary>
    public static string TakeReport()
    {
        if (pressCount == 0) return null;
        var b = new System.Text.StringBuilder(128);
        b.Append("[JudgeCost] press n=").Append(pressCount)
         .Append(" avg=").Append((pressTicks * TicksToMs / pressCount).ToString("0.00")).Append("ms")
         .Append(" max=").Append((pressMaxTicks * TicksToMs).ToString("0.00")).Append("ms");
        if (updateCount > 0)
        {
            b.Append(" | update n=").Append(updateCount)
             .Append(" avg=").Append((updateTicks * TicksToMs / updateCount).ToString("0.00")).Append("ms")
             .Append(" max=").Append((updateMaxTicks * TicksToMs).ToString("0.00")).Append("ms");
        }
        pressCount = updateCount = 0;
        pressTicks = pressMaxTicks = updateTicks = updateMaxTicks = 0;
        if (slowReport != null)
        {
            b.Append('\n').Append(slowReport);
            slowReport = null;
            slowReportTicks = 0;
        }
        return b.ToString();
    }
}
