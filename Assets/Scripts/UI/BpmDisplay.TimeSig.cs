using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 拍號的變更預告，以及速度／拍號兩邊的「剩餘 N 小節」。
/// </summary>
/// <remarks>
/// 2026-12-06 使用者：「拍號放大一點，並且改變拍號也採用改 bpm 一樣的特效方式，
/// 只是不需要有快慢之分」「改 bpm 和改拍號都加上小節數倒數（放在改動後數值的
/// 下方，也要有質感，以剩餘 x 小節 的方式，有改語言也要被翻譯）」。
///
/// **為什麼拍號不分快慢。** 速度的藍／紅講的是「等一下會更快還是更慢」，那是一個
/// 有方向的量。拍號沒有方向 —— 6/8 不比 4/4「大」。所以它只有一組中性的銀，
/// 而「等一下要換了」這件事改由形狀和倒數去講。銀和速度的藍／紅也剛好分得開：
/// 同時預告的時候，兩個數字一眼就知道誰是誰。
///
/// **為什麼倒數是小節不是秒。** 這一塊已經有一個以秒為單位的倒數了 —— 金屬的
/// 明暗交界（見記憶 bpm-change-cue）。那條線是連續的、好看但讀不出確切的量；
/// 小節數是離散的、讀得出來，而且**小節才是玩家數拍子的單位**。兩個講同一件事
/// 但精度不同，放在一起不衝突：線是餘光看的，數字是真的要知道時看的。
///
/// 這一支是 <see cref="BpmDisplay"/> 的 partial。拆檔只是因為那邊已經 2400 行；
/// 金屬漸層、描邊、影子、交接的時間常數全部沿用那邊的同一份。
/// </remarks>
public partial class BpmDisplay
{
    // ── 拍號預告的銀：沒有方向，所以只有一組 ──────────────────────
    //
    // **暗的那一半不能真的暗。** 第一版照藍／紅的寫法把 foot 壓到 0.098，結果在
    // 離線預覽上整顆字消失在 HUD 的深色背景裡 —— 藍和紅就算壓得很暗也還有色相
    // 撐著，灰沒有色相可撐，暗下去就只是背景。所以銀的暗部停在中灰（0.247），
    // 硬邊的落差改由亮的那一半（0.98）去拉。
    private static readonly Color TimeSigFoot = new Color(0.247f, 0.243f, 0.231f, 1f);
    private static readonly Color TimeSigBreakLow = new Color(0.525f, 0.506f, 0.467f, 1f);
    private static readonly Color TimeSigBreakHigh = new Color(0.980f, 0.969f, 0.937f, 1f);
    private static readonly Color TimeSigTop = new Color(0.675f, 0.651f, 0.604f, 1f);

    /// <summary>倒數那一行的字級，和它與讀數之間的距離。</summary>
    /// <remarks>
    /// **兩邊的倒數是同一個字級，不跟著自己上面那個讀數縮放。** 一開始寫成
    /// 「讀數字高的 0.34 倍」，結果拍號那一邊（30pt）算出來只有 10pt —— 同一句話
    /// 在畫面上兩個大小，看起來像排版出錯，而且中文到那個尺寸會糊成一團。
    ///
    /// 13 是量出來的上限不是喜好：拍號和 BPM 兩行之間只有 16 像素左右的空隙
    /// （見記憶 tmp-metal-text 最後一節），而倒數要整句塞進那裡。
    ///
    /// 間距還是照讀數的字高算，這樣兩邊的倒數各自貼著自己的值。
    /// </remarks>
    private const float CountdownPoints = 13f;
    private const float CountdownGap = 0.34f;

    /// <summary>中文字面佔整個 em 的比例，用來估倒數那一行佔多高。</summary>
    /// <remarks>數字只用到七成左右，中文幾乎填滿 —— 這個數字只是地板的安全邊。</remarks>
    private const float CountdownInkRatio = 0.92f;

    /// <summary>倒數自己那一條金屬，比讀數暗一階。</summary>
    /// <remarks>它是註腳，不該和它說明的那個數字一樣亮。</remarks>
    /// <remarks>
    /// 暗端壓得比讀數還低，因為**倒數沒有描邊也沒有影子**（見 NewDigitLayer 的
    /// withOutline）。少了那兩樣就只剩漸層本身能撐對比，所以它得自己從接近黑走到
    /// 接近白 —— 深背景上看得到上半、淺背景上看得到下半，兩邊都不會整行消失。
    /// </remarks>
    private static readonly Color CountdownFoot = new Color(0.180f, 0.129f, 0.063f, 1f);
    private static readonly Color CountdownHead = new Color(0.961f, 0.933f, 0.855f, 1f);

    /// <summary>倒數背後那一層影子的顏色和偏移。</summary>
    /// <remarks>
    /// **為什麼要這一層。** 沒有描邊也沒有材質 underlay（兩者都會把材質複製一份
    /// 出來、害動態圖集的中文取樣到別的字，見記憶 tmp-dynamic-atlas），所以亮端
    /// 落在淺背景上就只剩漸層自己撐。一層深色的同字同位同字型、往右下挪一點點，
    /// 效果等於描邊的下半邊，而且完全不碰材質。
    ///
    /// 偏移的單位是畫布單位，不是字級的百分比（那是 underlay 的單位）。倒數的
    /// 字級是固定的，所以寫絕對值就夠。
    /// </remarks>
    private static readonly Color CountdownShade = new Color(0.047f, 0.031f, 0.020f, 0.85f);
    private const float CountdownShadeX = 1.1f;
    private const float CountdownShadeY = -1.1f;

    private TextMeshProUGUI tsPending;
    private TextMeshProUGUI tsSheen;
    private RectMask2D tsSheenMask;
    private BpmChangeArrow tsArrow;
    private Color tsGildLow = Color.clear;
    private Color tsGildHigh = Color.clear;
    /// <summary>圖層上現在寫著的那一串（避免每個 tick 重新 SetText）。</summary>
    private string tsPendingShown;
    /// <summary>上一個 tick 有沒有在預告 —— 越過的那一刻要靠它決定演不演交接。</summary>
    private string tsLastPending;
    private float tsDigitsMinX, tsDigitsMaxX, tsDigitsCentreY, tsDigitsHeight;

    private HandoverPhase tsHandover;
    private float tsHandoverStart;
    private string tsHandoverTo;
    /// <summary>交接途中讀數上還掛著的那個舊拍號。</summary>
    /// <remarks>
    /// **速度那邊有個 override 鎖，這邊不需要。** BPM 的讀數是往回看一整個窗的
    /// 中位數，越過變速點之後它還會回報舊速度好一陣子，所以要鎖住宣告過的新值。
    /// 拍號是直接從 <c>time_signature_changes</c> 查出來的，越過的那一刻就是新的
    /// —— 反而要記住舊的那一個，交接動畫才有東西可以淡出。
    /// </remarks>
    private string tsHandoverFrom;
    private float tsFlashStart = -1f;
    private float tsFlashLength = 1f;
    private float tsFlashAlpha = 1f;

    private int tsCursor;
    private float tsLastSyncMs = float.MinValue;
    private int tsScheduleCount = -1;

    // PeekTimeSig 的答案只在游標前進（或換譜、換倍率、換拍號）時才會變，
    // 而它裡面的 GetMeasureWarningStart 要往回掃 beat_timings（最多 757 筆，
    // 見記憶 bpm-change-cue 的效能那一節）。整個 20Hz 都掃一次是白工。
    private int tsPeekKeyCursor = -1;
    private int tsPeekKeyCount = -1;
    private float tsPeekKeyFactor = float.MinValue;
    private string tsPeekKeyTs;
    private bool tsPeekHas;
    private string tsPeekValue;
    private int tsPeekAtMs;
    private float tsPeekWarnFrom;

    /// <summary>倒數那一行：字本身，加它後面那一層深色的影子。</summary>
    /// <remarks>
    /// **影子是另一顆文字物件，不是材質上的 underlay。** underlay 和描邊都寫在
    /// 材質上，而動一下材質 TMP 就會把它複製一份出來；複製出來的那一份不跟著
    /// 動態字型的圖集走，落在第二張圖集上的字會拿第一張去取樣，畫出來是別的字
    /// （見記憶 tmp-dynamic-atlas）。這一層是中日韓，只能走共用材質。
    ///
    /// 影子要先建，階層順序就是畫面順序 —— 後建的會蓋在前面。
    /// </remarks>
    private sealed class CountdownLine
    {
        public string Name;
        public TextMeshProUGUI Text;
        public TextMeshProUGUI Shade;
        public string Shown;
        public AppLanguage Language = (AppLanguage)(-1);
    }

    private readonly CountdownLine bpmCountdown = new CountdownLine();
    private readonly CountdownLine tsCountdown = new CountdownLine();

    /// <summary>換譜、倒帶、停播都要把拍號這一套收乾淨。</summary>
    private void ResetTimeSigCue()
    {
        tsCursor = 0;
        tsLastSyncMs = float.MinValue;
        tsScheduleCount = -1;
        tsPeekKeyCursor = -1;
        tsPeekKeyCount = -1;
        tsPeekKeyFactor = float.MinValue;
        tsPeekKeyTs = null;
        tsPeekHas = false;
        tsHandover = HandoverPhase.None;
        tsHandoverTo = null;
        tsHandoverFrom = null;
        tsLastPending = null;
        tsPendingShown = null;
        tsFlashStart = -1f;
        ShowTimeSigPending(false);
        ShowCountdown(bpmCountdown, false);
        ShowCountdown(tsCountdown, false);
    }

    /// <summary>
    /// 「剩餘 N 小節」。
    /// </summary>
    /// <remarks>
    /// 繁簡英寫在這裡，日韓拿**繁體那一串當鍵**去查 <c>Resources/Locale/*.json</c>
    /// （見 <see cref="Localize"/>）—— 所以 ja.json / ko.json 裡要有
    /// 「剩餘 {0} 小節」這一條，漏掉會退成英文。
    ///
    /// 洞留在格式字串裡而不是用內插：內插算出來的字串當不了查表的鍵。
    /// </remarks>
    private static string CountdownLabel(int bars)
    {
        return Localize.F("剩餘 {0} 小節", "剩余 {0} 小节", "{0} BARS LEFT", bars);
    }

    /// <summary>還有幾小節到 <paramref name="atMs"/>。</summary>
    /// <remarks>
    /// **小節長度是從預告窗反推的，不是重新量的。**
    /// <see cref="GetMeasureWarningStart"/> 的定義就是「變速點往前四小節」，所以
    /// <c>(atMs - warnFromMs) / 4</c> 正是那一段的小節長度 —— 而它已經處理了
    /// 「beat_timings 有的一小節一筆、有的一拍一筆」那件事（見記憶
    /// beat-timings-two-meanings）。直接再呼叫一次 <c>GetMeasureDurationMs</c> 會
    /// 往回掃一遍拍點表，而那個答案這裡本來就有。
    ///
    /// 預告窗就是四小節，所以這個數字從 4 數到 1。**不讓它變成 0**：變速點那一刻
    /// 演的是交接動畫，不是倒數。歌曲開頭那四小節內的變化，窗會被
    /// <c>Mathf.Max(0f, ...)</c> 夾短，於是小節長度被高估、倒數少報一點 —— 那一段
    /// 本來就放不滿四小節，沒有正確答案可報。
    /// </remarks>
    private static int BarsUntil(int atMs, float songNowMs, float warnFromMs)
    {
        float window = atMs - warnFromMs;
        if (window <= 4f) return 1;
        float measureMs = window * 0.25f;
        return Mathf.Clamp(Mathf.CeilToInt((atMs - songNowMs) / measureMs), 1, 4);
    }

    // ═══════════════════════════════════════════════════════════════
    // 排程：下一次換拍號是哪一筆
    // ═══════════════════════════════════════════════════════════════

    private static string FormatTimeSig(TimeSigChange change)
    {
        if (change == null || change.numerator <= 0 || change.denominator <= 0) return null;
        return change.numerator + "/" + change.denominator;
    }

    /// <summary>
    /// 把游標推到 <paramref name="songNowMs"/> 該在的位置，並回報剛剛越過了哪一筆。
    /// </summary>
    /// <remarks>
    /// 和 <see cref="BpmChangeQueue"/> 同一個規矩：**只認往回跳**（倒帶、重來）
    /// 才重新定位；往前跳照樣一筆一筆越過，呼叫端看時間差自己決定要不要演。
    /// 悄悄跳過才是真的會出錯的那一種。
    ///
    /// <c>time_signature_changes</c> 在譜裡本來就是照時間排好的，所以不用自己排。
    /// </remarks>
    private bool CrossTimeSigSchedule(float songNowMs, out int crossedAtMs, out string crossedTo)
    {
        crossedAtMs = int.MinValue;
        crossedTo = null;
        List<TimeSigChange> list = chart != null ? chart.time_signature_changes : null;
        int count = list != null ? list.Count : 0;
        if (count != tsScheduleCount || songNowMs < tsLastSyncMs - 1f)
        {
            tsScheduleCount = count;
            tsCursor = 0;
            while (tsCursor < count && list[tsCursor] != null &&
                   songNowMs >= list[tsCursor].time_ms) tsCursor++;
            tsLastSyncMs = songNowMs;
            return false;
        }
        tsLastSyncMs = songNowMs;
        bool any = false;
        while (tsCursor < count && list[tsCursor] != null &&
               songNowMs >= list[tsCursor].time_ms)
        {
            string value = FormatTimeSig(list[tsCursor]);
            if (value != null)
            {
                crossedAtMs = list[tsCursor].time_ms;
                crossedTo = value;
                any = true;
            }
            tsCursor++;
        }
        return any;
    }

    /// <summary>下一次換拍號：是什麼、什麼時候、從什麼時候開始預告。</summary>
    private bool PeekTimeSig(string currentTs, float factor,
        out string value, out int atMs, out float warnFromMs)
    {
        List<TimeSigChange> all = chart != null ? chart.time_signature_changes : null;
        int total = all != null ? all.Count : 0;
        if (tsPeekKeyCursor == tsCursor && tsPeekKeyCount == total &&
            tsPeekKeyFactor == factor && tsPeekKeyTs == currentTs)
        {
            value = tsPeekValue;
            atMs = tsPeekAtMs;
            warnFromMs = tsPeekWarnFrom;
            return tsPeekHas;
        }
        tsPeekKeyCursor = tsCursor;
        tsPeekKeyCount = total;
        tsPeekKeyFactor = factor;
        tsPeekKeyTs = currentTs;
        tsPeekHas = PeekTimeSigUncached(currentTs, factor,
            out tsPeekValue, out tsPeekAtMs, out tsPeekWarnFrom);
        value = tsPeekValue;
        atMs = tsPeekAtMs;
        warnFromMs = tsPeekWarnFrom;
        return tsPeekHas;
    }

    private bool PeekTimeSigUncached(string currentTs, float factor,
        out string value, out int atMs, out float warnFromMs)
    {
        value = null;
        atMs = 0;
        warnFromMs = 0f;
        List<TimeSigChange> list = chart != null ? chart.time_signature_changes : null;
        int count = list != null ? list.Count : 0;
        for (int i = tsCursor; i < count; i++)
        {
            string next = FormatTimeSig(list[i]);
            if (next == null) continue;
            // 和現在一樣就不是「變化」。譜裡每小節重寫一次拍號是常見的
            // （和 phantom-bpm-changes 同一類），預告一個一樣的數字只是噪音。
            if (!string.IsNullOrEmpty(currentTs) && next == currentTs) continue;
            value = next;
            atMs = list[i].time_ms;
            warnFromMs = GetMeasureWarningStart(atMs, factor);
            // 前一筆變化之後才開始預告：兩次換拍號可能只隔一兩小節，不夾的話
            // 上一次還在交接，下一次的預告就蓋上來了（和 BpmChangeQueue 同理）。
            if (i > 0 && list[i - 1] != null && warnFromMs < list[i - 1].time_ms)
                warnFromMs = list[i - 1].time_ms;
            return true;
        }
        return false;
    }

    // ═══════════════════════════════════════════════════════════════
    // 圖層
    // ═══════════════════════════════════════════════════════════════

    private void EnsureTimeSigLayers()
    {
        if (tsPending != null || bpmText == null) return;
        try
        {
            // 和速度預告同一套三層：本體、切在交界上的高光、以及裝高光的遮罩。
            // 一個字元在 TMP 的網格裡只有四個頂點，筆畫裡的顏色只能線性內插，
            // 硬邊非得靠兩層加一個遮罩不可（見記憶 tmp-metal-text）。
            tsPending = NewDigitLayer("TimeSigPendingValue", GildLow);
            tsPending.color = Color.white;
            ApplyMetalShadow(tsPending, 0.60f, -0.60f, 0.78f);
            tsPending.SetText("4/4");
            tsPending.ForceMeshUpdate();

            var maskHost = new GameObject("TimeSigPendingSheen", typeof(RectTransform));
            maskHost.layer = bpmText.gameObject.layer;
            RectTransform maskRect = maskHost.GetComponent<RectTransform>();
            maskRect.SetParent(bpmText.rectTransform, false);
            maskRect.anchorMin = new Vector2(0.5f, 0.5f);
            maskRect.anchorMax = new Vector2(0.5f, 0.5f);
            maskRect.pivot = new Vector2(0.5f, 0f);
            maskRect.sizeDelta = new Vector2(4000f, 2000f);
            tsSheenMask = maskHost.AddComponent<RectMask2D>();

            tsSheen = NewDigitLayer("Digits", GildHigh, maskRect);
            // 遮罩只對 maskable 的圖形有用 —— 關掉的話硬邊會悄悄消失。
            tsSheen.maskable = true;
            tsSheen.color = Color.white;
            tsSheen.SetText("4/4");
            tsSheen.ForceMeshUpdate();

            var arrowHost = new GameObject("TimeSigPendingArrow", typeof(RectTransform));
            arrowHost.layer = bpmText.gameObject.layer;
            RectTransform arrowRect = arrowHost.GetComponent<RectTransform>();
            arrowRect.SetParent(bpmText.rectTransform, false);
            arrowRect.anchorMin = new Vector2(0.5f, 0.5f);
            arrowRect.anchorMax = new Vector2(0.5f, 0.5f);
            arrowRect.pivot = new Vector2(0.5f, 0.5f);
            tsArrow = arrowHost.AddComponent<BpmChangeArrow>();
            tsArrow.PointsLeft = false;
            tsArrow.color = new Color(0.851f, 0.737f, 0.463f, 1f);
            tsArrow.raycastTarget = false;
            tsArrow.maskable = false;

            ShowTimeSigPending(false);
            tsPendingShown = null;
            tsDigitsHeight = 0f;
        }
        catch (System.Exception ex)
        {
            try { BuildLogger.LogWarning($"[BpmDisplay] time-sig layers: {ex.Message}"); } catch { }
        }
    }

    private void ShowTimeSigPending(bool show)
    {
        if (tsPending != null && tsPending.gameObject.activeSelf != show)
            tsPending.gameObject.SetActive(show);
        if (tsSheenMask != null && tsSheenMask.gameObject.activeSelf != show)
            tsSheenMask.gameObject.SetActive(show);
        if (tsArrow != null && tsArrow.gameObject.activeSelf != show)
            tsArrow.gameObject.SetActive(show);
    }

    /// <summary>倒數那一行。沒有標籤，整行都是讀數。</summary>
    /// <remarks>影子先建、字後建：階層順序就是畫面順序。</remarks>
    private void EnsureCountdown(CountdownLine line, string name)
    {
        if (line == null || line.Text != null || bpmText == null) return;
        try
        {
            line.Name = name;
            line.Shade = NewCountdownLayer(name + "Shade");
            line.Shade.color = CountdownShade;
            line.Text = NewCountdownLayer(name);
            line.Text.color = Color.white;
            line.Language = Localize.Current;
            ShowCountdown(line, false);
        }
        catch (System.Exception ex)
        {
            try { BuildLogger.LogWarning($"[BpmDisplay] countdown: {ex.Message}"); } catch { }
        }
    }

    /// <summary>倒數的一層。**建完就不准再碰材質**（見 CountdownLine）。</summary>
    private TextMeshProUGUI NewCountdownLayer(string name)
    {
        // withOutline: false —— 描邊的 setter 會把材質複製一份出來。
        TextMeshProUGUI label = NewDigitLayer(name, ReadoutOutline, null, false);
        label.alignment = TextAlignmentOptions.Midline;
        // 字級是絕對點數、縮放永遠是 1：見 CountdownPoints。
        label.fontSize = CountdownPoints;
        label.SetText(CountdownLabel(4));
        // 中文要靠語言字型，主讀數的字型是拉丁的（見 ui-languages）。
        try { ClassicalBookUITheme.ApplyLocalizedFont(label); } catch { }
        label.ForceMeshUpdate();
        label.gameObject.SetActive(false);
        return label;
    }

    private static void ShowCountdown(CountdownLine line, bool show)
    {
        if (line == null) return;
        if (line.Text != null && line.Text.gameObject.activeSelf != show)
            line.Text.gameObject.SetActive(show);
        if (line.Shade != null && line.Shade.gameObject.activeSelf != show)
            line.Shade.gameObject.SetActive(show);
        if (!show) line.Shown = null;
    }

    private static void SetCountdownAlpha(CountdownLine line, float alpha)
    {
        if (line == null) return;
        SetRendererAlpha(line.Text, alpha);
        SetRendererAlpha(line.Shade, alpha);
    }

    // ═══════════════════════════════════════════════════════════════
    // 量測與定位
    // ═══════════════════════════════════════════════════════════════

    /// <summary>主讀數第 0 行上，拍號那個值畫在哪裡。</summary>
    /// <remarks>
    /// 和 <see cref="ResolveLineAnchors"/> 同一個道理：字級是寫死的絕對點數、
    /// 對齊是 TopRight、拍號還會在「4/4」和「12/8」之間變寬 —— 任何「從右邊緣
    /// 往左推幾個像素」的算法都會在某一首歌上錯開。<c>textInfo</c> 裡每個字都帶
    /// 著自己畫出來的框，那是唯一不會錯的來源。
    /// </remarks>
    private bool ResolveTimeSigAnchors(out float labelLeft, out float valueRight,
        out float centreY, out float valueHeight, out float floorY)
    {
        labelLeft = valueRight = centreY = valueHeight = 0f;
        floorY = float.MinValue;
        TMP_TextInfo info = bpmText != null ? bpmText.textInfo : null;
        if (info == null || info.characterCount <= 0 || info.lineCount <= 0) return false;
        TMP_LineInfo line = info.lineInfo[0];
        // 倒數那一行要擺在拍號下面，而下面就是 BPM 那一行。兩行之間的空隙很窄
        // （見記憶 tmp-metal-text 最後一節），所以要交一條地板出去。
        //
        // **地板是下一行數字的墨跡上緣，不是 lineInfo.ascender。** ascender 比
        // 墨跡高出將近九個像素（44pt 的 ascender 是 39.6、數字只有 30.8），而
        // 那九個像素是空的 —— 拿 ascender 當地板，倒數會被擠回拍號身上。
        if (info.lineCount > 1)
        {
            TMP_LineInfo below = info.lineInfo[info.lineCount - 1];
            int from = Mathf.Max(0, below.firstCharacterIndex);
            int to = Mathf.Min(below.lastCharacterIndex, info.characterCount - 1);
            float top = float.MinValue;
            for (int i = from; i <= to; i++)
            {
                char ch = info.characterInfo[i].character;
                if (ch < '0' || ch > '9') continue;
                top = Mathf.Max(top, info.characterInfo[i].topRight.y);
            }
            floorY = top > float.MinValue ? top : below.ascender;
        }
        int first = Mathf.Max(0, line.firstCharacterIndex);
        int last = Mathf.Min(line.lastCharacterIndex, info.characterCount - 1);
        if (last < first) return false;

        labelLeft = info.characterInfo[first].bottomLeft.x;
        int firstDigit = -1, lastGlyph = -1;
        for (int i = first; i <= last; i++)
        {
            char ch = info.characterInfo[i].character;
            bool value = (ch >= '0' && ch <= '9') || ch == '/';
            if (!value) continue;
            if (firstDigit < 0 && ch >= '0' && ch <= '9') firstDigit = i;
            lastGlyph = i;
        }
        if (firstDigit < 0 || lastGlyph < 0) return false;

        TMP_CharacterInfo digit = info.characterInfo[firstDigit];
        valueRight = info.characterInfo[lastGlyph].topRight.x;
        centreY = (digit.topRight.y + digit.bottomLeft.y) * 0.5f;
        valueHeight = digit.topRight.y - digit.bottomLeft.y;
        return valueHeight > 0.01f;
    }

    /// <summary>預告值自己那幾個字實際畫出來的框（它自己的座標系）。</summary>
    private void MeasureTimeSigDigits()
    {
        tsDigitsMinX = tsDigitsMaxX = tsDigitsCentreY = tsDigitsHeight = 0f;
        TMP_TextInfo info = tsPending != null ? tsPending.textInfo : null;
        if (info == null || info.characterCount <= 0) return;
        float minX = float.MaxValue, maxX = float.MinValue;
        float minY = float.MaxValue, maxY = float.MinValue;
        for (int i = 0; i < info.characterCount; i++)
        {
            TMP_CharacterInfo c = info.characterInfo[i];
            if (!c.isVisible) continue;
            minX = Mathf.Min(minX, c.bottomLeft.x);
            maxX = Mathf.Max(maxX, c.topRight.x);
            // **高度只量數字。** 斜線比數字高也比數字低，拿它當字高的話，
            // 預告值會比主讀數矮一截 —— 兩邊的比例是靠字高對齊的。
            if (c.character < '0' || c.character > '9') continue;
            minY = Mathf.Min(minY, c.bottomLeft.y);
            maxY = Mathf.Max(maxY, c.topRight.y);
        }
        if (minX > maxX || minY > maxY) return;
        tsDigitsMinX = minX;
        tsDigitsMaxX = maxX;
        tsDigitsCentreY = (minY + maxY) * 0.5f;
        tsDigitsHeight = maxY - minY;
    }

    /// <summary>
    /// 拍號預告的兩層各要用哪一條漸層、哪一個描邊顏色。
    /// </summary>
    /// <remarks>
    /// 和 <c>MetalRamp</c> 同一套算法，只是**沒有快慢兩組顏色**可挑。交接途中
    /// 一樣要收成讀數自己的鎏金，不然會在到站那一幀直接跳色。
    /// </remarks>
    private static void TimeSigRamp(float move, float breakAt,
        out Color foot, out Color head, out Color sheenFoot, out Color sheenHead,
        out Color lowGild, out Color highGild)
    {
        Color low0 = TimeSigFoot;
        Color low1 = TimeSigBreakLow;
        Color high0 = TimeSigBreakHigh;
        Color high1 = TimeSigTop;
        lowGild = GildLow;
        highGild = GildHigh;
        if (move > 0.001f)
        {
            low0 = Color.Lerp(low0, ReadoutFoot, move);
            Color readoutMid = Color.Lerp(ReadoutFoot, ReadoutHead, Mathf.Clamp01(breakAt));
            low1 = Color.Lerp(low1, readoutMid, move);
            high0 = Color.Lerp(high0, readoutMid, move);
            high1 = Color.Lerp(high1, ReadoutHead, move);
            lowGild = Color.Lerp(lowGild, ReadoutOutline, move);
            highGild = Color.Lerp(highGild, ReadoutOutline, move);
        }
        float solve = Mathf.Clamp(breakAt, SheenSolveMin, SheenSolveMax);
        foot = low0;
        head = Extend(low0, 0f, low1, solve, 1f);
        sheenFoot = Extend(high0, solve, high1, 1f, 0f);
        sheenHead = high1;
    }

    // ═══════════════════════════════════════════════════════════════
    // 每一個 tick
    // ═══════════════════════════════════════════════════════════════

    /// <summary>
    /// 拍號的預告、交接和倒數。回傳讀數上那個拍號現在該有多淡（1 ＝ 不淡）。
    /// </summary>
    /// <remarks>
    /// <paramref name="tsText"/> 是 <c>ref</c>：交接途中讀數上掛的是**舊**拍號，
    /// 而呼叫端算出來的那一串在越過的那一刻就已經是新的了。
    /// </remarks>
    private float UpdateTimeSigCue(ref string tsText, float songNowMs, float now,
        float factor)
    {
        if (bpmText == null) return 1f;
        if (chart == null || conductor == null || !conductor.isActive)
        {
            if (tsHandover != HandoverPhase.None) FinishTimeSigHandover();
            ShowTimeSigPending(false);
            ShowCountdown(tsCountdown, false);
            tsFlashStart = -1f;
            tsLastPending = null;
            return 1f;
        }

        // 越過換拍號的那一刻由排程說，和速度那邊同一個道理（見記憶 bpm-change-cue）：
        // 「預告值這一幀消失了」會被暫停、倒帶、換歌、重算拍點表一起觸發。
        if (CrossTimeSigSchedule(songNowMs, out int crossedAtMs, out string crossedTo) &&
            tsHandover == HandoverPhase.None && tsLastPending != null &&
            songNowMs - crossedAtMs <= 600f)
        {
            BeginTimeSigHandover(
                string.IsNullOrEmpty(lastDisplayedTs) ? tsText : lastDisplayedTs,
                crossedTo, now);
        }

        bool moving = tsHandover == HandoverPhase.Moving;
        string pendingValue = null;
        int atMs = 0;
        float warnFromMs = 0f;
        if (!moving &&
            PeekTimeSig(tsText, factor, out string nextTs, out int nextAt,
                out float nextWarn) &&
            songNowMs >= nextWarn - 1f && songNowMs < nextAt)
        {
            pendingValue = nextTs;
            atMs = nextAt;
            warnFromMs = nextWarn;
        }

        if (moving && !string.IsNullOrEmpty(tsHandoverFrom)) tsText = tsHandoverFrom;

        float warnProgress = 1f;
        int bars = 0;
        if (pendingValue != null && atMs > warnFromMs + 1f)
        {
            warnProgress = Mathf.Clamp01(
                (songNowMs - warnFromMs) / (atMs - warnFromMs));
            bars = BarsUntil(atMs, songNowMs, warnFromMs);
        }

        // 最後一秒多閃兩下。長度是**實際時間**不是歌曲時間 —— 整首放慢的時候
        // 眼睛看到的節奏不該跟著慢（和速度那邊同一個常數）。
        if (pendingValue != null)
        {
            float speed = Mathf.Max(0.01f, factor);
            float remainReal = (atMs - songNowMs) / 1000f / speed;
            if (tsFlashStart < 0f && remainReal > 0f && remainReal <= FlashSeconds)
            {
                tsFlashStart = now;
                tsFlashLength = Mathf.Max(0.2f, remainReal);
            }
        }
        else tsFlashStart = -1f;

        float valueAlpha = 1f;
        try { valueAlpha = UpdateTimeSigVisual(pendingValue, bars, now, warnProgress); }
        catch (System.Exception ex)
        {
            try { BuildLogger.LogWarning($"[BpmDisplay] time-sig cue: {ex.Message}"); } catch { }
        }
        tsLastPending = pendingValue;
        return valueAlpha;
    }

    private void BeginTimeSigHandover(string from, string to, float now)
    {
        if (string.IsNullOrEmpty(to) || from == to) return;
        tsHandover = HandoverPhase.Moving;
        tsHandoverStart = now;
        tsHandoverFrom = from;
        tsHandoverTo = to;
        tsFlashStart = -1f;
    }

    private void FinishTimeSigHandover()
    {
        tsHandover = HandoverPhase.None;
        tsHandoverFrom = null;
        tsHandoverTo = null;
        ShowTimeSigPending(false);
        ShowCountdown(tsCountdown, false);
    }

    /// <summary>
    /// 預告值的位置、金屬、箭頭和倒數。和速度那邊的 UpdatePendingVisual 同一套，
    /// 差別只有兩件：顏色沒有快慢兩組，而斜線要跟著數字一起染。
    /// </summary>
    private float UpdateTimeSigVisual(string pendingValue, int bars, float now,
        float warnProgress)
    {
        bool moving = tsHandover == HandoverPhase.Moving;
        if (pendingValue == null && !moving)
        {
            ShowTimeSigPending(false);
            ShowCountdown(tsCountdown, false);
            return 1f;
        }

        // 動畫跑到一半讀不到錨點（拍號變成「-」、文字還沒生成）就直接收掉。
        // 不收的話 tsHandover 會卡在 Moving，讀數被它鎖著淡。
        if (!ResolveTimeSigAnchors(out float labelLeft, out float valueRight,
                                   out float centreY, out float digitHeight,
                                   out float floorY))
        {
            if (moving) FinishTimeSigHandover();
            ShowTimeSigPending(false);
            ShowCountdown(tsCountdown, false);
            return 1f;
        }

        EnsureTimeSigLayers();
        EnsureCountdown(tsCountdown, "TimeSigCountdown");
        if (tsPending == null)
        {
            if (moving) FinishTimeSigHandover();
            return 1f;
        }

        string shown = moving ? tsHandoverTo : pendingValue;
        if (string.IsNullOrEmpty(shown))
        {
            if (moving) FinishTimeSigHandover();
            ShowTimeSigPending(false);
            ShowCountdown(tsCountdown, false);
            return 1f;
        }
        if (tsPendingShown != shown || tsDigitsHeight <= 0.01f)
        {
            tsPendingShown = shown;
            tsPending.SetText(shown);
            tsPending.ForceMeshUpdate();
            if (tsSheen != null)
            {
                tsSheen.SetText(shown);
                tsSheen.ForceMeshUpdate();
            }
            MeasureTimeSigDigits();
        }
        if (tsDigitsHeight <= 0.01f)
        {
            if (moving) FinishTimeSigHandover();
            ShowTimeSigPending(false);
            ShowCountdown(tsCountdown, false);
            return 1f;
        }

        // 預告的字高跟著讀數走：兩邊都是量出來的，所以字級哪天改了也不用重調。
        float scale = digitHeight / tsDigitsHeight;
        float gap = digitHeight * PlateGap;
        float arrowHeight = digitHeight * PlateArrowHeight;
        float arrowWidth = arrowHeight * 0.92f;
        float arrowRight = labelLeft - gap;
        float homeRight = arrowRight - arrowWidth - gap;

        float move = 0f, frameFade = 1f, valueAlpha = 1f;
        if (moving)
        {
            float t = Mathf.Clamp01((now - tsHandoverStart) / HandoverSeconds);
            move = 1f - Mathf.Pow(1f - t, 3f);
            frameFade = 1f - Mathf.Clamp01(t / 0.55f);
            valueAlpha = 1f - Mathf.Clamp01(t / 0.70f);
            if (t >= 1f) FinishTimeSigHandover();
        }

        float targetRight = Mathf.Lerp(homeRight, valueRight, move);
        RectTransform rect = tsPending.rectTransform;
        rect.localScale = Vector3.one * scale;
        rect.localPosition = new Vector3(
            targetRight - tsDigitsMaxX * scale,
            centreY - tsDigitsCentreY * scale,
            0f);

        float sweep = moving ? 1f : Mathf.Clamp01(warnProgress);
        float breakAt = Mathf.Lerp(1f + SheenMargin, -SheenMargin, sweep);
        TimeSigRamp(move, breakAt, out Color foot, out Color head,
            out Color sheenFoot, out Color sheenHead,
            out Color lowGild, out Color highGild);
        // **斜線要一起染**，不然「6/8」中間會留一條本色的槓，讀起來像兩個數字。
        MetalDigits.Gild(tsPending, int.MaxValue, foot, head,
            MetalDigits.Scope.WithSeparators);
        SetOutlineTint(tsPending, ref tsGildLow, lowGild);

        if (tsSheen != null && tsSheenMask != null)
        {
            float breakY = rect.localPosition.y +
                (tsDigitsCentreY + (breakAt - 0.5f) * tsDigitsHeight) * scale;
            RectTransform maskRect = tsSheenMask.rectTransform;
            maskRect.localPosition = new Vector3(0f, breakY, 0f);
            RectTransform sheen = tsSheen.rectTransform;
            sheen.localScale = rect.localScale;
            sheen.localPosition = new Vector3(rect.localPosition.x,
                rect.localPosition.y - breakY, 0f);
            MetalDigits.Gild(tsSheen, int.MaxValue, sheenFoot, sheenHead,
                MetalDigits.Scope.WithSeparators);
            SetOutlineTint(tsSheen, ref tsGildHigh, highGild);
        }

        if (tsArrow != null)
        {
            RectTransform arrow = tsArrow.rectTransform;
            arrow.sizeDelta = new Vector2(arrowWidth, arrowHeight);
            arrow.localPosition = new Vector3(arrowRight - arrowWidth * 0.5f, centreY, 0f);
            tsArrow.color = new Color(0.851f, 0.737f, 0.463f, frameFade);
            if (tsArrow.gameObject.activeSelf != frameFade > 0.01f)
                tsArrow.gameObject.SetActive(frameFade > 0.01f);
        }

        // 倒數在預告值的正下方。交接一開始就收掉 —— 那時候已經不是「還有幾小節」。
        PlaceCountdown(tsCountdown, moving ? 0 : bars,
            rect.localPosition.x + (tsDigitsMinX + tsDigitsMaxX) * 0.5f * scale,
            rect.localPosition.y + (tsDigitsCentreY - tsDigitsHeight * 0.5f) * scale,
            digitHeight, floorY);

        if (!tsPending.gameObject.activeSelf) tsPending.gameObject.SetActive(true);
        if (tsSheenMask != null && !tsSheenMask.gameObject.activeSelf)
            tsSheenMask.gameObject.SetActive(true);
        return valueAlpha;
    }

    /// <summary>
    /// 「剩餘 N 小節」擺在預告值的正下方。
    /// </summary>
    /// <remarks>
    /// 位置和大小全部從預告值自己的框推出來（<paramref name="scale"/> 就是預告值
    /// 的縮放），所以字級改了、拍號從兩位變三位，它都跟著走。
    /// </remarks>
    private void PlaceCountdown(CountdownLine line, int bars,
        float centreX, float bottomY, float digitHeight, float floorY)
    {
        if (line == null || line.Text == null) return;
        if (bars <= 0)
        {
            ShowCountdown(line, false);
            return;
        }
        // **先開起來再排版。** TMP 的 `ForceMeshUpdate()` 在物件關著的時候什麼
        // 也不做（`OnPreRenderCanvas` 第一行就是 `IsActive() == false` 就 return），
        // 所以「先排好再打開」那一幀是空的，而且 Gild 也拿不到頂點。
        if (!line.Text.gameObject.activeSelf) line.Text.gameObject.SetActive(true);
        if (line.Shade != null && !line.Shade.gameObject.activeSelf)
            line.Shade.gameObject.SetActive(true);
        string want = CountdownLabel(bars);
        bool changed = line.Shown != want;
        if (changed)
        {
            line.Shown = want;
            // 字型要在量之前換：換語言連字串長度一起變。
            RefreshCountdownFont(line);
            SetCountdownText(line.Text, want);
            SetCountdownText(line.Shade, want);
            // **排完一個字都畫不出來就是字型裡沒有這幾個字。** 主讀數的字型是
            // 拉丁的，中文落在它身上是一片空白，而且 TMP **不會為此報錯** ——
            // 所以不能等它講，只能自己量，然後換成語言字型再排一次。
            if (VisibleGlyphs(line.Text) == 0)
            {
                ApplyCountdownFont(line);
                SetCountdownText(line.Text, want);
                SetCountdownText(line.Shade, want);
            }
        }
        float boxHeight = CountdownPoints * CountdownInkRatio;
        float y = bottomY - digitHeight * CountdownGap - boxHeight * 0.5f;
        // **地板。** 拍號和 BPM 兩行之間只有十幾個像素（見記憶 tmp-metal-text
        // 最後一節）。擠不下的時候寧可貼著地板，也不要壓到下一行的數字上。
        if (floorY > float.MinValue) y = Mathf.Max(y, floorY + boxHeight * 0.5f);
        line.Text.rectTransform.localPosition = new Vector3(centreX, y, 0f);
        if (line.Shade != null)
            line.Shade.rectTransform.localPosition =
                new Vector3(centreX + CountdownShadeX, y + CountdownShadeY, 0f);
        // 整行都是讀數，所以連「剩餘」「小節」那幾個字一起染。影子不染：它是
        // 一塊單色的底，有漸層反而會在亮端跟著消失。
        MetalDigits.Gild(line.Text, int.MaxValue, CountdownFoot, CountdownHead,
            MetalDigits.Scope.Everything);
        // **只在它壞掉的時候講話。** 正常的時候一次預告會印四行（4→1），那是
        // 噪音；而「開著卻不見了」正是這一塊最難查的失敗（見記憶 player-log-first），
        // 所以留一支守望：畫不出字或被關掉才印。
        if (changed) WatchCountdown(line, bars, centreX, y);
    }

    /// <summary>換字串並立刻重排。開著才排得動（見 PlaceCountdown）。</summary>
    private static void SetCountdownText(TextMeshProUGUI label, string want)
    {
        if (label == null) return;
        label.SetText(want);
        label.ForceMeshUpdate();
    }

    /// <summary>這一行現在真的畫得出幾個字。</summary>
    private static int VisibleGlyphs(TextMeshProUGUI label)
    {
        TMP_TextInfo info = label != null ? label.textInfo : null;
        if (info == null) return 0;
        int visible = 0;
        for (int i = 0; i < info.characterCount; i++)
            if (info.characterInfo[i].isVisible) visible++;
        return visible;
    }

    /// <summary>倒數畫不出來的時候，一行講完它到底在哪、長什麼樣。</summary>
    /// <remarks>
    /// **用 LogWarning 不是 Log。** <c>BuildLogger.Log</c> 掛著
    /// <c>[Conditional("NOSTALGIA_VERBOSE_LOGGING")]</c>，沒開那個 define 的時候
    /// 整個呼叫在編譯期就被拿掉 —— 看起來會像程式根本沒跑到。警告不會被拿掉。
    /// </remarks>
    private static void WatchCountdown(CountdownLine line, int bars,
        float centreX, float centreY)
    {
        try
        {
            TextMeshProUGUI label = line.Text;
            TMP_TextInfo info = label.textInfo;
            int visible = VisibleGlyphs(label);
            float alpha = label.canvasRenderer.GetAlpha();
            // **alpha 不當判準**：最後一秒的閃爍本來就會把它壓到 0.16。
            if (visible > 0 && label.gameObject.activeInHierarchy) return;
            Vector3 world = label.rectTransform.position;
            BuildLogger.LogWarning(
                $"[BpmDisplay] 倒數畫不出來 bars={bars} text='{label.text}' " +
                $"local=({centreX:F0},{centreY:F0}) world=({world.x:F0},{world.y:F0}) " +
                $"lossy={label.rectTransform.lossyScale.x:F2} " +
                $"active={label.gameObject.activeInHierarchy} " +
                $"alpha={alpha:F2} " +
                $"size={label.fontSize:F1} colour={label.color} " +
                $"font={(label.font != null ? label.font.name : "null")} " +
                $"chars={(info != null ? info.characterCount : -1)} vis={visible} " +
                $"line={line.Name} shade={(line.Shade != null ? VisibleGlyphs(line.Shade) : -1)} " +
                $"parent={(label.transform.parent != null ? label.transform.parent.name : "null")}");
        }
        catch { }
    }

    /// <summary>換語言了就換字型。**只換字型，不碰材質。**</summary>
    private static void RefreshCountdownFont(CountdownLine line)
    {
        AppLanguage want = Localize.Current;
        if (line.Language == want) return;
        line.Language = want;
        ApplyCountdownFont(line);
    }

    /// <summary>兩層都換成現在這個語言的字型。影子要和字一樣，否則對不齊。</summary>
    private static void ApplyCountdownFont(CountdownLine line)
    {
        try { ClassicalBookUITheme.ApplyLocalizedFont(line.Text); } catch { }
        if (line.Shade != null)
        {
            try { ClassicalBookUITheme.ApplyLocalizedFont(line.Shade); } catch { }
        }
    }

    /// <summary>
    /// 拍號預告的閃爍。和 <see cref="UpdatePendingFlash"/> 同一套，所以一樣排在
    /// 20Hz 節流外面每幀跑 —— <c>SetAlpha</c> 是渲染時乘上去的，不碰網格。
    /// </summary>
    private void UpdateTimeSigFlash(float now)
    {
        float want = 1f;
        if (tsFlashStart >= 0f && tsPending != null &&
            tsPending.gameObject.activeSelf)
        {
            float k = Mathf.Clamp01((now - tsFlashStart) /
                Mathf.Max(0.05f, tsFlashLength));
            float pulse = 0.5f * (1f + Mathf.Cos(k * Mathf.PI * 4f));
            want = Mathf.Lerp(FlashFloor, 1f, pulse);
        }
        if (Mathf.Abs(want - tsFlashAlpha) < 0.002f) return;
        tsFlashAlpha = want;
        SetRendererAlpha(tsPending, want);
        SetRendererAlpha(tsSheen, want);
        // 倒數跟著預告值一起閃：它們是同一個東西的兩個部分。
        SetCountdownAlpha(tsCountdown, want);
        if (tsArrow != null) tsArrow.canvasRenderer.SetAlpha(want);
    }
}
