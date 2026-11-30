using UnityEngine;

/// <summary>
/// 全連的印記：一圈金月桂。曲目卡和結算頁共用。
/// </summary>
/// <remarks>
/// **為什麼兩個畫面都需要它。** 全連本來只有兩個地方講得出來：練習室那份清單裡的
/// 月桂，和結算頁底下那行字裡的「全連擊」三個字。也就是說，在**選曲畫面**上，一首
/// 全連過的曲子和一首沒打過的曲子長得一模一樣 —— 玩家要知道自己清到哪裡，只能一首
/// 一首點進去看樂譜書。而結算頁那三個字夾在「本機前三名新紀錄 · #1 · 全連擊」中間，
/// 是整頁字級最小的一行。做到了一件難的事，而畫面用最小的字提了一句。
///
/// **為什麼和書籤同一個位置語彙。** <see cref="SongLevelRibbon"/> 掛在左上角，這枚印記
/// 掛在右上角，兩個畫面都是。選曲時看到的那枚印記，打完之後在同一頁的同一個角落 ——
/// 這是等級書籤已經在用的那條規則，印記只是接著用。
///
/// **為什麼不是只做一個。** 卡片那枚和結算頁那枚問的不是同一個問題：
/// <list type="bullet">
/// <item>卡片：<see cref="Show(SongSelectionManager.SongOption)"/> ——「這張譜**曾經**全連過」。
/// 做到過就算，所以刷分之後不會失去它（規則的出處是
/// <see cref="LocalScoreRecords.EverFullCombo"/>，這裡不自己判斷）。</item>
/// <item>結算頁：<see cref="Show(bool)"/> ——「**剛剛這一局**全連了」。那一頁在報一局的
/// 結果，印「曾經」的話，第二次打崩了也會看到月桂，變成一枚假的獎章。</item>
/// </list>
/// 兩個語意，一個圖形、一個位置規則、一份顏色。
/// </remarks>
public sealed class FullComboSeal : MonoBehaviour
{
    private const string ObjectName = "~FullComboSeal";

    /// <summary>掛在哪一種版面上。尺寸和位置是這裡唯一的差別。</summary>
    public enum Spot
    {
        /// <summary>選曲畫面的曲目卡（620x700），右上角、曲繪上緣那條空白帶裡。</summary>
        SongCard,

        /// <summary>結算頁的左頁（715x780），右上角，和左上的等級書籤對望。</summary>
        ResultsPage,
    }

    /// <summary>
    /// 卡片上那枚：60，擺在距右上角 (42, 20) 的地方。
    /// </summary>
    /// <remarks>
    /// 這組數字是從卡片本來的留白量出來的，不是挑的：曲繪的上緣在卡片高度的 0.88
    /// （= 616），卡片上緣 700，中間那條帶子只有 84 單位寬。60 的印記放進去上下各
    /// 剩 12 —— 再大就會壓到曲繪，再小就讀不出是月桂（<see cref="LaurelGraphic"/> 的
    /// 註解量過，三片葉在 32 以下一定糊）。
    /// </remarks>
    private const float CardSize = 60f;
    private static readonly Vector2 CardCorner = new Vector2(-42f, -20f);

    /// <summary>
    /// 結算頁那枚：64，距右上角 (54, 40)。
    /// </summary>
    /// <remarks>
    /// 54 是**照書籤鏡射過來的**（<c>SongLevelRibbon.FromLeft</c> 也是 54），所以兩個
    /// 角落的留白一樣寬。40 不能再小：這一頁有一圈畫出來的頁框
    /// （<see cref="PageRuleGraphic"/>，內縮 855 x 0.040 ≈ 28.6 版面單位），印記的上緣
    /// 壓到那條橫線的話，看起來會像月桂掛在框上，而不是蓋在紙上。
    /// </remarks>
    private const float PageSize = 64f;
    private static readonly Vector2 PageCorner = new Vector2(-54f, -40f);

    /// <summary>
    /// 金的那一階和整個畫面共用（<c>ClassicalBookUITheme.Gold</c>），不透明度 0.95。
    /// </summary>
    /// <remarks>
    /// 和練習室那枚同一個值。印記在深色的卡片上和淺色的紙上都是這一個金 —— 兩邊
    /// 各挑一個「在這個底色上好看」的金，結果會是同一枚章在兩個畫面裡像兩種東西。
    /// </remarks>
    private static readonly Color Ink = new Color(0.78f, 0.58f, 0.22f, 0.95f);

    private LaurelGraphic laurel;
    private SongSelectionManager.SongOption song;
    /// <summary>直接指定的答案（結算頁用）。開著時 <see cref="song"/> 不參與。</summary>
    private bool pinned;
    private bool pinnedFullCombo;

    /// <summary>掛一枚在這張卡（或這一頁）上，當它的子物件。</summary>
    /// <remarks>
    /// 子物件而不是每幀追著卡片跑：追是永遠慢一幀的，而輪播捲動時那一幀看得見。
    /// 當子物件的話，卡片的位移、縮放和淡入淡出全部免費跟著走。和難度牌、等級書籤
    /// 同一個做法。
    /// </remarks>
    public static FullComboSeal Attach(RectTransform host, Spot spot)
    {
        if (host == null) return null;
        Transform existing = host.Find(ObjectName);
        if (existing != null) return existing.GetComponent<FullComboSeal>();

        var go = new GameObject(ObjectName, typeof(RectTransform), typeof(CanvasRenderer),
            typeof(LaurelGraphic), typeof(FullComboSeal));
        go.layer = host.gameObject.layer;
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(host, false);
        // 錨在右上角，往左下長。
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(1f, 1f);
        float size = spot == Spot.SongCard ? CardSize : PageSize;
        rect.sizeDelta = new Vector2(size, size);
        rect.anchoredPosition = spot == Spot.SongCard ? CardCorner : PageCorner;

        FullComboSeal seal = go.GetComponent<FullComboSeal>();
        seal.laurel = go.GetComponent<LaurelGraphic>();
        seal.laurel.color = Ink;
        seal.laurel.raycastTarget = false;
        seal.laurel.enabled = false;
        return seal;
    }

    private void OnEnable()
    {
        // 卡片那枚跟著難度記憶走，所以換階的時候要重算 —— 一個只打 REAL 的人把
        // 難度切到 NORMAL，看到的應該是 NORMAL 清到哪裡。
        SongDifficultyStrip.PreferenceChanged += Refresh;
    }

    private void OnDisable()
    {
        SongDifficultyStrip.PreferenceChanged -= Refresh;
    }

    /// <summary>這張卡拿到哪一首歌了。傳 null 就收起來。</summary>
    public void Show(SongSelectionManager.SongOption option)
    {
        song = option;
        pinned = false;
        // **每次都要再推到最上面。** 卡片上還有書背、書口、內框和金線，那些各自
        // 會 SetAsLastSibling，所以掛上來的順序不保證（等級書籤踩過這個坑：它被
        // 板子蓋掉，只剩露在卡片外的一條看得見，而那看起來像「沒對齊」不像「被
        // 蓋住」）。
        transform.SetAsLastSibling();
        Refresh();
    }

    /// <summary>直接指定要不要蓋章（結算頁用）。</summary>
    /// <remarks>
    /// 結算頁不查存檔：那一頁講的是剛剛那一局，而這一局的 Miss 數只有判定系統知道。
    /// 查存檔會答出「曾經」，那是另一個問題的答案。
    /// </remarks>
    public void Show(bool fullCombo)
    {
        pinned = true;
        pinnedFullCombo = fullCombo;
        transform.SetAsLastSibling();
        Refresh();
    }

    private void Refresh()
    {
        bool show;
        if (pinned)
        {
            show = pinnedFullCombo;
        }
        else
        {
            // 跟著難度記憶那一階，和等級書籤看的是同一張譜：書籤寫 REAL 15 的時候，
            // 這枚印記講的就該是 REAL 那一張全連過沒有。
            SongSelectionManager.SongOption chart = song != null
                ? SongDifficultyStrip.PreferredChart(song)
                : null;
            // 選曲畫面讀的是演奏會那本，和卡片上那個最佳分數同一本
            // （<c>SongDifficultyStrip</c> 的 GetBestScore 也是預設值）。分數是演奏會
            // 的、月桂是練習室的，那種組合沒有人看得懂。
            show = chart != null && SafeEverFullCombo(chart);
        }

        if (laurel != null && laurel.enabled != show) laurel.enabled = show;
    }

    /// <summary>
    /// 存檔讀不出來就當沒全連。
    /// </summary>
    /// <remarks>
    /// 這裡每捲一張卡就會被呼叫一次，而它碰的是檔案。練習室那邊也是包起來的 ——
    /// 一個壞掉的紀錄檔不該讓選曲畫面停住。
    /// </remarks>
    private static bool SafeEverFullCombo(SongSelectionManager.SongOption chart)
    {
        try { return LocalScoreRecords.EverFullCombo(chart); }
        catch { return false; }
    }
}
