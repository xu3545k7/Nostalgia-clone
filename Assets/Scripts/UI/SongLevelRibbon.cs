using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 從書頭垂下來的那條緞帶：這一份譜是哪一階、幾級。曲目卡和結算頁共用。
/// </summary>
/// <remarks>
/// **為什麼卡片上需要它。** 三張卡原本一個等級都沒有印：側卡的難度行在
/// <c>uniformCardStyling</c> 開著時會被關掉（見 <c>ClassicalBookUITheme.StyleCard</c>），
/// 而中央那張本來就不印。等級只在卡片底下那塊難度牌上，要低頭去找。
///
/// **為什麼是書籤而不是標籤或印記。** 這個專案的卡片是一本闔起來的樂譜，而夾在書裡、
/// 從書頭探出一截的絲帶，是這本書本來就有的語彙（<c>StyleCard</c> 的註解寫著書籤
/// 「hang off the edge of the book the way a real bookmark does」）。火漆印在這裡已經
/// 是**玩家印記**的意思（<c>PlayerProfileCard</c>），拿來講等級會和它打架。
///
/// **它跟著難度記憶走**，不是跟著這首歌最高的那一階：一個只打 REAL 的人捲過整個曲庫，
/// 看到的應該一直是 REAL 的等級。這條規則的唯一出處是
/// <see cref="SongDifficultyStrip.PreferredChart"/>，這裡不自己再判斷一次。
///
/// **每一張卡都有自己的一條**，不是只掛在中央那張。輪播是連續的，卡片會在兩個位置的
/// 中點交接下一首歌，而那個交接只有在三張卡長得一模一樣時才看不出來 —— 只有中央有
/// 緞帶的話，每次捲動都會看到它憑空出現又消失。
/// </remarks>
public sealed class SongLevelRibbon : MonoBehaviour
{
    private const string ObjectName = "~SongLevelRibbon";

    /// <summary>版面單位，和卡片同一把尺（中央卡 620x700）。</summary>
    private const float Width = 116f;
    /// <summary>
    /// 全長。**由內容決定，不是由「緞帶該多長」決定。**
    /// </summary>
    /// <remarks>
    /// 258 的時候等級底下還空著 86 單位的素緞帶，看起來像話沒講完。現在是
    /// 「難度名 ＋ 等級 ＋ 一點收尾 ＋ 燕尾」：等級那一行結束在 132，留 32 的呼吸，
    /// 164 開始收尾端。改字級的話這個數字要跟著走。
    /// </remarks>
    private const float Height = 204f;
    /// <summary>
    /// 探出卡片上緣多少。0 ＝ 上緣和書本的邊齊平。
    /// </summary>
    /// <remarks>
    /// 一開始讓它探出去 30 單位（參考圖那個標籤是這樣），但那是在它被卡片蓋掉、
    /// 只看得到露在外面那一截的時候看的。本體露出來之後，探出去的那一截就只是
    /// 一根戳在書頭上的東西 —— 書籤是**夾在書裡**的，所以它的上緣就是書的上緣。
    ///
    /// 要是實機上看起來還是差一點，差的就是卡片的 RectTransform 和畫出來的書板
    /// 之間那一點內縮，調這一個數字就好。
    /// </remarks>
    private const float Overhang = 0f;
    /// <summary>離卡片左緣多遠。書背佔掉 3.5%（約 22），所以要讓開它。</summary>
    private const float FromLeft = 54f;

    private static readonly List<SongLevelRibbon> live = new List<SongLevelRibbon>(4);

    private RibbonGraphic silk;
    private TextMeshProUGUI tierLabel;
    private TextMeshProUGUI levelLabel;
    private SongSelectionManager.SongOption song;
    /// <summary>直接指定的那一階（結算頁用）。<c>pinned</c> 開著時 song 不參與。</summary>
    private string pinnedTier;
    private int pinnedLevel;
    private bool pinned;

    /// <summary>掛一條在這張卡上，當它的子物件。</summary>
    /// <remarks>
    /// 子物件而不是每幀追著卡片跑：追是永遠慢一幀的，而輪播捲動時那一幀看得見。
    /// 當子物件的話，卡片的位移、縮放和淡入淡出全部免費跟著走。和難度牌同一個做法。
    /// </remarks>
    public static SongLevelRibbon Attach(RectTransform card)
    {
        if (card == null) return null;
        Transform existing = card.Find(ObjectName);
        if (existing != null) return existing.GetComponent<SongLevelRibbon>();

        var host = new GameObject(ObjectName, typeof(RectTransform), typeof(CanvasRenderer),
            typeof(RibbonGraphic), typeof(SongLevelRibbon));
        host.layer = card.gameObject.layer;
        RectTransform rect = host.GetComponent<RectTransform>();
        rect.SetParent(card, false);
        // 錨在卡片左上角，往下長。
        rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = new Vector2(FromLeft, Overhang);
        rect.sizeDelta = new Vector2(Width, Height);

        // 最後一個子物件 ＝ 畫在最上面。卡片上還有書背、書口、內框和金線，那些
        // 是在 StyleCard 裡建的、而且各自會 SetAsLastSibling，所以掛上來的順序
        // 不保證；每次拿到新歌時再推一次才穩（見 Show）。
        rect.SetAsLastSibling();

        SongLevelRibbon ribbon = host.GetComponent<SongLevelRibbon>();
        ribbon.silk = host.GetComponent<RibbonGraphic>();
        ribbon.silk.raycastTarget = false;
        ribbon.Build(rect);
        return ribbon;
    }

    private void Build(RectTransform rect)
    {
        // 難度名在探出來的那一截上：那一截是空的，而且它一眼就說明底下那個數字
        // 是什麼的等級。
        // 兩行字都在**卡片上的那一段**：探出去那 30 單位是空的絲帶，那一截露在
        // 卡片外面，印字上去會像是浮在半空中。
        tierLabel = AddLabel("Tier", 17f, FontStyles.Bold, new Vector2(Width - 10f, 30f),
            new Vector2(0f, -(Overhang + 14f)));
        tierLabel.enableAutoSizing = true;
        tierLabel.fontSizeMin = 11f;
        tierLabel.fontSizeMax = 17f;
        tierLabel.characterSpacing = 3f;

        levelLabel = AddLabel("Level", 62f, FontStyles.Bold, new Vector2(Width - 8f, 86f),
            new Vector2(0f, -(Overhang + 46f)));
        levelLabel.enableAutoSizing = true;
        levelLabel.fontSizeMin = 36f;
        levelLabel.fontSizeMax = 62f;
    }

    /// <summary>換字才重設字型：難度名是譜面自己的字，可能是日文。</summary>
    private static void SetText(TextMeshProUGUI label, string text)
    {
        if (label == null || label.text == text) return;
        label.text = text;
        ClassicalBookUITheme.ApplyContentFont(label);
    }

    private TextMeshProUGUI AddLabel(string name, float size, FontStyles style,
        Vector2 box, Vector2 position)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer),
            typeof(TextMeshProUGUI));
        go.layer = gameObject.layer;
        var rect = (RectTransform)go.transform;
        rect.SetParent(transform, false);
        rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 1f);
        rect.pivot = new Vector2(0.5f, 1f);
        rect.anchoredPosition = position;
        rect.sizeDelta = box;

        var label = go.GetComponent<TextMeshProUGUI>();
        label.fontSize = size;
        label.fontStyle = style;
        label.alignment = TextAlignmentOptions.Center;
        label.raycastTarget = false;
        // TMP 在「框高 < 字級 × 1.5」時整段不畫，所以一律 Overflow。
        label.overflowMode = TextOverflowModes.Overflow;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        ClassicalBookUITheme.ApplyLocalizedFont(label);
        return label;
    }

    private void OnEnable()
    {
        if (!live.Contains(this)) live.Add(this);
        SongDifficultyStrip.PreferenceChanged += Refresh;
    }

    private void OnDisable()
    {
        live.Remove(this);
        SongDifficultyStrip.PreferenceChanged -= Refresh;
    }

    /// <summary>這張卡拿到哪一首歌了。傳 null 就收起來。</summary>
    public void Show(SongSelectionManager.SongOption option)
    {
        song = option;
        pinned = false;
        // **每次都要再推到最上面。** 第一版只在 Attach 推一次，結果書籤被卡片的
        // 板子和金框蓋掉，只剩左邊露出卡片外的那一條看得見 —— 而那看起來像是
        // 「書籤沒對齊」，不像是「被蓋住了」。
        transform.SetAsLastSibling();
        Refresh();
    }

    /// <summary>
    /// 直接指定要寫哪一階、幾級。
    /// </summary>
    /// <remarks>
    /// 結算頁走這一條，**不走難度記憶**：那一頁講的是剛剛打完的那一份譜，
    /// 而慣用的那一階可以是另一個（自動演奏、或是臨時下去打一次簡單的）。
    /// 選曲畫面相反，它講的是「你要打的那一階」，所以才由
    /// <see cref="SongDifficultyStrip.PreferredChart"/> 決定。
    /// </remarks>
    public void Show(string tierName, int level)
    {
        pinned = true;
        pinnedTier = tierName;
        pinnedLevel = level;
        transform.SetAsLastSibling();
        Refresh();
    }

    private void Refresh()
    {
        string name;
        int level;
        if (pinned)
        {
            name = pinnedTier;
            level = pinnedLevel;
        }
        else
        {
            SongSelectionManager.SongOption chart = song != null
                ? SongDifficultyStrip.PreferredChart(song)
                : null;
            name = chart != null ? chart.difficultyName : null;
            level = chart != null ? chart.difficultyLevel : 0;
        }

        // 沒有等級的曲子（教學、還沒標級的匯入曲）不掛空緞帶：一條寫著 0 的書籤
        // 比沒有書籤難懂。
        if (level <= 0)
        {
            if (silk != null) silk.enabled = false;
            if (tierLabel != null) tierLabel.gameObject.SetActive(false);
            if (levelLabel != null) levelLabel.gameObject.SetActive(false);
            return;
        }

        if (silk != null) silk.enabled = true;
        if (tierLabel != null) tierLabel.gameObject.SetActive(true);
        if (levelLabel != null) levelLabel.gameObject.SetActive(true);

        Color tint = ClassicalBookUITheme.GetDifficultyColour(name, level);
        if (silk != null)
        {
            // 牌面和金線用的是整個畫面共用的那兩條規則（難度牌的寶石、樂譜書的紙條
            // 都走這兩個），所以緞帶的顏色和它們一定對得上。
            silk.Paint(ClassicalBookUITheme.GetDifficultyFace(name, level),
                ClassicalBookUITheme.GetDifficultyGlow(name, level), tint);
        }

        // 印譜面自己的難度名（MASTER、LUNATIC 這種也照印），不是正規化過的階名：
        // 玩家在樂譜書上看到的是哪一個字，這裡就該是哪一個字。
        SetText(tierLabel, string.IsNullOrWhiteSpace(name) ? "LV" : name);
        SetText(levelLabel, level.ToString());
        if (levelLabel != null) levelLabel.color = new Color(0.99f, 0.95f, 0.84f, 1f);
        if (tierLabel != null) tierLabel.color = new Color(0.98f, 0.94f, 0.82f, 0.88f);
    }
}

/// <summary>
/// 一條絲帶：長方的身體，尾端開一個 V 口，兩邊各一道金線，左三分之一有一條絲光。
/// </summary>
/// <remarks>
/// 一個程序網格而不是五張 Image 疊出來的：這個形狀每張卡上都有一條，而
/// <c>Image</c> 的九宮格在小於 40 單位的地方會被壓爛（見結算頁那次）。而且 V 口
/// 沒辦法用矩形拼出來。
/// </remarks>
[RequireComponent(typeof(CanvasRenderer))]
internal sealed class RibbonGraphic : MaskableGraphic
{
    /// <summary>尾端那一段（含 V 口）有多長。</summary>
    private const float TailDepth = 40f;
    /// <summary>V 口咬進來多深。</summary>
    private const float Notch = 30f;
    /// <summary>金線的寬度。一兩個像素的東西，太寬就變成金色的邊框。</summary>
    private const float EdgeWidth = 2.0f;

    private Color face = new Color(0.30f, 0.16f, 0.26f, 1f);
    private Color edge = new Color(0.78f, 0.58f, 0.22f, 1f);
    private Color sheenTint = new Color(0.62f, 0.42f, 0.88f, 1f);

    public void Paint(Color faceColour, Color edgeColour, Color tint)
    {
        face = faceColour;
        edge = edgeColour;
        sheenTint = tint;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Rect r = GetPixelAdjustedRect();
        if (r.width < 6f || r.height < 20f) return;

        float top = r.yMax;
        float bodyBottom = r.yMin + TailDepth;
        float left = r.xMin;
        float right = r.xMax;

        // 絲的受光：左上亮、右下暗，和這個專案其他每一處的受光方向同一邊。
        Color lit = Scale(face, 1.18f);
        Color dim = Scale(face, 0.86f);

        Quad(vh, left, bodyBottom, right, top, lit, dim);

        // 尾端：左右兩邊往下掉 TailDepth，中間的 V 口只咬到 TailDepth - Notch。
        int baseIndex = vh.currentVertCount;
        AddVert(vh, new Vector2(left, bodyBottom), dim);
        AddVert(vh, new Vector2(right, bodyBottom), dim);
        AddVert(vh, new Vector2(right, r.yMin), Scale(face, 0.74f));
        // V 口的尖端：從尾端的**下緣**往上咬 Notch 深。寫成「身體往下幾單位」
        // 的話差一個正負號就變成尖端戳進身體裡，而那在小尺度上看起來只是「尾巴
        // 怪怪的」，不會讓人想到是符號錯了。
        AddVert(vh, new Vector2((left + right) * 0.5f, r.yMin + Notch), dim);
        AddVert(vh, new Vector2(left, r.yMin), Scale(face, 0.74f));
        vh.AddTriangle(baseIndex, baseIndex + 1, baseIndex + 3);
        vh.AddTriangle(baseIndex + 1, baseIndex + 2, baseIndex + 3);
        vh.AddTriangle(baseIndex, baseIndex + 3, baseIndex + 4);

        // 絲光：左邊三分之一一條窄的亮帶。真絲的高光是一條，不是整面。
        float sheenLeft = Mathf.Lerp(left, right, 0.18f);
        float sheenRight = Mathf.Lerp(left, right, 0.30f);
        Color sheen = new Color(sheenTint.r, sheenTint.g, sheenTint.b, 0.35f);
        Quad(vh, sheenLeft, bodyBottom, sheenRight, top, sheen, new Color(sheen.r, sheen.g, sheen.b, 0.12f));

        // 兩道金線壓在邊上。
        Quad(vh, left, r.yMin, left + EdgeWidth, top, edge, edge);
        Quad(vh, right - EdgeWidth, r.yMin, right, top, edge, edge);
    }

    private static void Quad(VertexHelper vh, float x0, float y0, float x1, float y1,
        Color topColour, Color bottomColour)
    {
        int at = vh.currentVertCount;
        AddVert(vh, new Vector2(x0, y0), bottomColour);
        AddVert(vh, new Vector2(x0, y1), topColour);
        AddVert(vh, new Vector2(x1, y1), topColour);
        AddVert(vh, new Vector2(x1, y0), bottomColour);
        vh.AddTriangle(at, at + 1, at + 2);
        vh.AddTriangle(at, at + 2, at + 3);
    }

    private static void AddVert(VertexHelper vh, Vector2 position, Color colour)
    {
        var vertex = UIVertex.simpleVert;
        vertex.position = position;
        vertex.color = colour;
        vh.AddVert(vertex);
    }

    private static Color Scale(Color colour, float k)
    {
        return new Color(Mathf.Clamp01(colour.r * k), Mathf.Clamp01(colour.g * k),
            Mathf.Clamp01(colour.b * k), colour.a);
    }
}
