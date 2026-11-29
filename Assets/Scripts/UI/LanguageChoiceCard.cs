using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 第一次開遊戲的第一個問題：用哪一種語言。
/// </summary>
/// <remarks>
/// **為什麼排在報上名來之前。** 那張卡問的是名字，而它自己是用某一種語言寫的 ——
/// 一個看不懂繁體中文的人，第一眼看到的是一句看不懂的話加一個輸入框，連「這是在
/// 問什麼」都不知道。語言是所有其他字的前提，所以它得是第一個。
///
/// **只在沒有設定檔的時候出現**（<see cref="SettingsManager.FirstRun"/>）。按下任
/// 何一種語言都會立刻存檔，所以這張卡一台機器只會看到一次；之後要改在設定頁。
/// 已經有演奏者資料的人也不會看到：設定檔不見了不代表他是新玩家。
///
/// **每一列都寫自己那一種語言的名字，而且用自己那一套字型。** 這是整個遊戲唯一
/// 一個「目前介面語言」決定不了字型的畫面 —— 五種語言同時在畫面上，所以字型要
/// 一列一列指定（<see cref="ClassicalBookUITheme.ApplyFontFor"/>）。「English」
/// 寫成「英文」是沒有意義的：看不懂中文的人正是要找那一列的人。
/// </remarks>
internal sealed class LanguageChoiceCard : MonoBehaviour
{
    /// <summary>比報上名來那張卡（27000）再高一層：它排在它前面。</summary>
    private const int SortingOrder = 27100;

    /// <summary>照 <see cref="AppLanguage"/> 的順序，一列一種。</summary>
    private static readonly (AppLanguage language, string name)[] Choices =
    {
        (AppLanguage.TraditionalChinese, "繁體中文"),
        (AppLanguage.English, "English"),
        (AppLanguage.SimplifiedChinese, "简体中文"),
        (AppLanguage.Japanese, "日本語"),
        (AppLanguage.Korean, "한국어"),
    };

    private static LanguageChoiceCard instance;

    /// <summary>這張卡在畫面上（見 <see cref="PlayerProfileCard.IsOpen"/>）。</summary>
    internal static bool IsOpen => instance != null;

    private CanvasGroup group;
    private Action closed;

    /// <summary>叫出這張卡。已經在畫面上就不重複開。</summary>
    public static void Show(Action onClosed = null)
    {
        if (instance != null)
        {
            instance.closed = onClosed;
            return;
        }
        var host = new GameObject("LanguageChoiceCard");
        instance = host.AddComponent<LanguageChoiceCard>();
        instance.closed = onClosed;
    }

    /// <summary>
    /// 第一次開遊戲才問。不是的話直接往下走，呼叫端不必自己判斷。
    /// </summary>
    public static void ShowIfFirstRun(Action onClosed = null)
    {
        if (!SettingsManager.FirstRun || PlayerProfile.Exists)
        {
            onClosed?.Invoke();
            return;
        }
        Show(onClosed);
    }

    private void Awake()
    {
        instance = this;
        Build();
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    private void Build()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = SortingOrder;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        gameObject.AddComponent<GraphicRaycaster>();
        group = gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;

        RectTransform root = Rect("Root", transform);
        Stretch(root);
        var shade = root.gameObject.AddComponent<Image>();
        shade.color = new Color(0.05f, 0.028f, 0.014f, 0.78f);
        shade.raycastTarget = true;

        const float rowHeight = 78f;
        const float rowGap = 12f;
        float rows = Choices.Length * rowHeight + (Choices.Length - 1) * rowGap;

        RectTransform card = Rect("Card", root);
        card.anchorMin = card.anchorMax = new Vector2(0.5f, 0.5f);
        card.pivot = new Vector2(0.5f, 0.5f);
        card.anchoredPosition = Vector2.zero;
        card.sizeDelta = new Vector2(620f, rows + 206f);
        var face = card.gameObject.AddComponent<Image>();
        ClassicalBookUITheme.StylePlate(face, false);
        ClassicalBookUITheme.AddShadow(card.gameObject, new Color(0f, 0f, 0f, 0.55f),
            new Vector2(12f, -12f));

        // 標題只用拉丁字：這一刻畫面上還沒有「玩家懂的語言」這種東西，而
        // LANGUAGE 這個字在任何語言的介面裡都認得出是在問語言。底下那一行把五種
        // 語言的「語言」各寫一次，是給完全不讀拉丁字的人的第二個線索。
        TextMeshProUGUI title = Label(card, "Title", "LANGUAGE", 36f,
            new Vector2(0.5f, 1f), new Vector2(0f, -34f), new Vector2(540f, 50f),
            TextAlignmentOptions.Center);
        title.fontStyle = FontStyles.Bold;
        title.color = new Color(0.96f, 0.90f, 0.76f, 1f);
        title.characterSpacing = 8f;

        Label(card, "Hint", "語言 · 语言 · 言語 · 언어", 22f,
            new Vector2(0.5f, 1f), new Vector2(0f, -80f), new Vector2(560f, 32f),
            TextAlignmentOptions.Center).color = new Color(0.82f, 0.76f, 0.64f, 0.85f);

        for (int i = 0; i < Choices.Length; i++)
        {
            AppLanguage language = Choices[i].language;
            Button row = MakeButton(card, "Lang" + i, Choices[i].name,
                new Vector2(0.5f, 1f),
                new Vector2(0f, -126f - i * (rowHeight + rowGap)),
                new Vector2(460f, rowHeight), out TextMeshProUGUI label);
            ClassicalBookUITheme.ApplyFontFor(label, language);
            row.onClick.AddListener(() => Choose(language));
        }

        StartCoroutine(FadeIn());
    }

    /// <remarks>
    /// **選的那一種和目前的一樣時也要存。** <see cref="SettingsManager.SetLanguage"/>
    /// 在沒變的時候會直接 return（它不想為了沒發生的改變去重建整個畫面），而繁體
    /// 中文正好就是未設定時的值 —— 只靠它的話，按下「繁體中文」什麼都不會寫進
    /// PlayerPrefs，下一次開遊戲又會問一次。
    /// </remarks>
    private void Choose(AppLanguage language)
    {
        UiSfx.Select();
        SettingsManager manager = SettingsManager.Instance;
        if (manager != null)
        {
            manager.SetLanguage(language);
            manager.SaveSettings();
        }
        StartCoroutine(FadeOutAndClose());
    }

    private System.Collections.IEnumerator FadeIn()
    {
        float elapsed = 0f;
        const float span = 0.24f;
        while (elapsed < span)
        {
            elapsed += Time.unscaledDeltaTime;
            group.alpha = 1f - Mathf.Pow(1f - Mathf.Clamp01(elapsed / span), 3f);
            yield return null;
        }
        group.alpha = 1f;
    }

    private System.Collections.IEnumerator FadeOutAndClose()
    {
        // 還看得見就要繼續吃掉點擊，只關掉自己的按鈕。
        group.interactable = false;
        float elapsed = 0f;
        const float span = 0.18f;
        while (elapsed < span)
        {
            elapsed += Time.unscaledDeltaTime;
            group.alpha = Mathf.Pow(1f - Mathf.Clamp01(elapsed / span), 3f);
            yield return null;
        }
        Action done = closed;
        closed = null;
        Destroy(gameObject);
        done?.Invoke();
    }

    // ------------------------------------------------------------------
    // 小工具（和 PlayerProfileCard 同一套：這兩張卡是同一個開場的兩頁）
    // ------------------------------------------------------------------

    private static RectTransform Rect(string name, Transform parent)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = parent != null ? parent.gameObject.layer : 5;
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.localScale = Vector3.one;
        return rect;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero;
        rect.offsetMax = Vector2.zero;
    }

    private static TextMeshProUGUI Label(RectTransform parent, string name, string value, float size,
        Vector2 anchor, Vector2 position, Vector2 box, TextAlignmentOptions alignment)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer),
            typeof(TextMeshProUGUI));
        go.layer = parent.gameObject.layer;
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = anchor;
        rect.pivot = anchor;
        rect.anchoredPosition = position;
        rect.sizeDelta = box;
        var label = go.GetComponent<TextMeshProUGUI>();
        label.text = value;
        label.fontSize = size;
        label.alignment = alignment;
        label.color = new Color(0.94f, 0.90f, 0.80f, 1f);
        label.raycastTarget = false;
        // TMP 在「框高 < 字級 × 1.5」時整段不畫，所以一律用 Overflow。
        label.overflowMode = TextOverflowModes.Overflow;
        label.textWrappingMode = TextWrappingModes.NoWrap;
        ClassicalBookUITheme.ApplyContentFont(label);
        return label;
    }

    private static Button MakeButton(RectTransform parent, string name, string caption,
        Vector2 anchor, Vector2 position, Vector2 size, out TextMeshProUGUI label)
    {
        RectTransform rect = Rect(name, parent);
        rect.anchorMin = rect.anchorMax = anchor;
        rect.pivot = anchor;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        var face = rect.gameObject.AddComponent<Image>();
        ClassicalBookUITheme.StylePlate(face, true);
        label = Label(rect, "Label", caption, 30f, new Vector2(0.5f, 0.5f), Vector2.zero,
            new Vector2(size.x - 24f, size.y - 16f), TextAlignmentOptions.Center);
        label.fontStyle = FontStyles.Bold;
        label.color = new Color(0.22f, 0.13f, 0.06f, 1f);
        var button = rect.gameObject.AddComponent<Button>();
        button.targetGraphic = face;
        return button;
    }
}
