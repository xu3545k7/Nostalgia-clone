using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 「MIDI（自適應）」的刷鍵畫面：玩家把琴從頭刷到尾，這裡從刷到的鍵裡挑出 28 顆，
/// 一鍵一道，並且在一張鍵盤圖上標出是哪 28 顆。
/// </summary>
/// <remarks>
/// **為什麼是刷鍵，不是「按最低、按最高」。** 刷一遍是彈琴的人最自然的動作，而且
/// 一次就同時告訴我們「琴有多寬」和「哪些鍵真的會送訊息」——壞掉、沒接好的鍵根本
/// 不會出現在刷到的那一串裡，自然就不會被選上。
///
/// **為什麼要把 28 顆畫出來。** 一鍵一道代表琴上有一大半的鍵不屬於任何一道；不告訴
/// 玩家是哪 28 顆，他只會覺得「有些鍵沒反應」。鍵盤圖上金色的就是用到的鍵，底下
/// 的數字是第幾道。
///
/// **可以重複刷。** 兩次音之間停超過 <see cref="SweepGapSeconds"/> 就算新的一次；每
/// 一次刷完（停下來）就重新挑、立刻存檔。刷歪了、漏了幾顆，再刷一次就好。
///
/// 開著的時候所有 MIDI note-on 都只送到這裡（見 <c>MIDIInputManager</c>），底下的
/// 設定頁不會被刷鍵操作到。
/// </remarks>
public sealed class MidiSweepCalibrationOverlay : MonoBehaviour
{
    private static MidiSweepCalibrationOverlay instance;

    public static bool IsOpen => instance != null;

    /// <summary>兩個音隔這麼久就算這一次刷完了。</summary>
    private const float SweepGapSeconds = 0.7f;

    /// <summary>按住任一鍵這麼久就完成（手不用離開琴）。</summary>
    private const float HoldToFinishSeconds = 1.5f;

    /// <summary>鍵盤圖至少畫 88 鍵（A0–C8）；琴更寬就跟著變寬。</summary>
    private const int DiagramLow = 21, DiagramHigh = 108;

    private static readonly Color Ink = new Color(0.95f, 0.90f, 0.78f, 1f);
    private static readonly Color InkDim = new Color(0.80f, 0.74f, 0.62f, 0.75f);
    private static readonly Color Warn = new Color(0.93f, 0.52f, 0.40f, 1f);
    private static readonly Color WhiteIdle = new Color(0.36f, 0.34f, 0.31f, 1f);
    private static readonly Color WhiteSwept = new Color(0.70f, 0.67f, 0.60f, 1f);
    private static readonly Color BlackIdle = new Color(0.08f, 0.07f, 0.07f, 1f);
    private static readonly Color BlackSwept = new Color(0.30f, 0.28f, 0.25f, 1f);
    private static readonly Color Chosen = ClassicalBookUITheme.Gold;
    private static readonly Color Pressed = new Color(1f, 0.93f, 0.62f, 1f);

    private readonly HashSet<int> sweep = new HashSet<int>();
    private readonly HashSet<int> lastSweep = new HashSet<int>();
    private readonly Dictionary<int, float> heldSince = new Dictionary<int, float>();
    private float lastNoteOnTime = -10f;
    private bool sweepOpen;

    /// <summary>現在畫出來的 28 道：刷的途中是預覽，刷完是存下來的那一份。</summary>
    private int[] shownLanes;
    private bool shownIsPreview;
    private string statusOverride;

    private RectTransform keyArea;
    private int diagramLow = DiagramLow, diagramHigh = DiagramHigh;
    private readonly Dictionary<int, Image> keyImages = new Dictionary<int, Image>();
    private readonly Dictionary<int, TextMeshProUGUI> laneLabels = new Dictionary<int, TextMeshProUGUI>();
    private TextMeshProUGUI statusText;
    private bool dirty = true;
    private int openedFrame;

    public static void Open()
    {
        if (instance != null) return;
        var root = new GameObject("MidiSweepCalibrationOverlay");
        instance = root.AddComponent<MidiSweepCalibrationOverlay>();
        instance.Build();
    }

    public static void Close()
    {
        if (instance != null) Destroy(instance.gameObject);
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }

    /// <summary><c>MIDIInputManager</c> 把每一下 note-on / note-off 交到這裡。</summary>
    public static void Feed(int note, bool on)
    {
        if (instance == null || note < 0 || note > 127) return;
        instance.OnNote(note, on);
    }

    private void OnNote(int note, bool on)
    {
        float now = Time.unscaledTime;
        if (!on)
        {
            heldSince.Remove(note);
            dirty = true;
            return;
        }

        if (!sweepOpen || now - lastNoteOnTime > SweepGapSeconds)
        {
            sweep.Clear();
            sweepOpen = true;
        }
        sweep.Add(note);
        heldSince[note] = now;
        lastNoteOnTime = now;
        statusOverride = null;

        if (note < diagramLow || note > diagramHigh)
        {
            diagramLow = Mathf.Min(diagramLow, note);
            diagramHigh = Mathf.Max(diagramHigh, note);
            BuildKeys();
        }

        // 刷的途中就先預覽：手還在琴上，眼睛已經看得到哪幾顆會被選上。
        if (sweep.Count >= MidiNoteToKeyMapper.MinSweepKeys)
        {
            shownLanes = MidiNoteToKeyMapper.ChooseLaneNotes(sweep);
            shownIsPreview = true;
        }
        dirty = true;
    }

    private void Update()
    {
        using var _hp = HitchProbe.Measure("sweepCal");
        float now = Time.unscaledTime;

        // 開起來的那一幀不聽鍵盤：打開它的那一下不該順手把它關掉。
        var keyboard = UnityEngine.InputSystem.Keyboard.current;
        if (Time.frameCount > openedFrame && keyboard != null &&
            keyboard.escapeKey.wasPressedThisFrame)
        {
            Close();
            return;
        }

        foreach (KeyValuePair<int, float> held in heldSince)
        {
            if (now - held.Value >= HoldToFinishSeconds)
            {
                Close();
                return;
            }
        }

        if (sweepOpen && now - lastNoteOnTime > SweepGapSeconds) FinishSweep();

        if (dirty)
        {
            dirty = false;
            Refresh();
        }
    }

    private void FinishSweep()
    {
        sweepOpen = false;
        if (sweep.Count >= MidiNoteToKeyMapper.MinSweepKeys)
        {
            int[] lanes = MidiNoteToKeyMapper.ChooseLaneNotes(sweep);
            SettingsManager.Instance?.SetMidiAdaptiveLaneNotes(lanes);
            lastSweep.Clear();
            lastSweep.UnionWith(sweep);
            shownLanes = lanes;
            shownIsPreview = false;
            Debug.Log($"[MIDI Adaptive] 刷到 {sweep.Count} 鍵，用 {Describe(lanes)}");
        }
        else
        {
            // 按太少：不蓋掉原本的校正，畫面回到存著的那一份。
            statusOverride = Localize.T(
                $"這次只刷到 {sweep.Count} 顆鍵，至少要 {MidiNoteToKeyMapper.MinSweepKeys} 顆。請從最左刷到最右。",
                $"这次只刷到 {sweep.Count} 个键，至少要 {MidiNoteToKeyMapper.MinSweepKeys} 个。请从最左刷到最右。",
                $"Only {sweep.Count} keys that time; need at least {MidiNoteToKeyMapper.MinSweepKeys}. Sweep from the lowest key to the highest.");
            shownLanes = SettingsManager.Instance?.MidiAdaptiveLaneNotes;
            shownIsPreview = false;
            sweep.Clear();
            sweep.UnionWith(lastSweep);
        }
        dirty = true;
    }

    // ── 文字 ─────────────────────────────────────────────────────────────

    private static string Describe(int[] lanes)
    {
        int first = -1, last = -1, used = 0;
        bool allWhite = true;
        foreach (int n in lanes)
        {
            if (n < 0) continue;
            if (first < 0) first = n;
            last = n;
            used++;
            if (!MidiNoteToKeyMapper.IsWhiteKey(n)) allWhite = false;
        }
        if (used == 0) return "-";
        string range = $"{MidiNoteToKeyMapper.NoteName(first)} – {MidiNoteToKeyMapper.NoteName(last)}";
        string kind = allWhite
            ? Localize.T("個白鍵", "个白键", "white keys")
            : Localize.T("個鍵（含黑鍵）", "个键（含黑键）", "keys (black keys included)");
        return Localize.T($"{range} 的 {used} {kind}", $"{range} 的 {used} {kind}", $"{used} {kind}, {range}");
    }

    private string StatusLine()
    {
        if (statusOverride != null) return statusOverride;
        if (shownLanes == null)
            return Localize.T("還沒刷過鍵。現在按的鍵暫時照「MIDI 鍵盤」對應。",
                "还没刷过键。现在按的键暂时照「MIDI 键盘」对应。",
                "Not calibrated yet. Keys use the MIDI Keyboard layout until you sweep.");
        int used = 0;
        foreach (int n in shownLanes) if (n >= 0) used++;
        string head = shownIsPreview
            ? Localize.T("刷鍵中… 預計使用 ", "刷键中… 预计使用 ", "Sweeping… will use ")
            : Localize.T("已存好：使用 ", "已存好：使用 ", "Saved: using ");
        string tail = used < MidiNoteToKeyMapper.LaneCount
            ? Localize.T($"（琴不夠 28 鍵，兩邊 {MidiNoteToKeyMapper.LaneCount - used} 道空著）",
                $"（琴不够 28 键，两边 {MidiNoteToKeyMapper.LaneCount - used} 道空着）",
                $" ({MidiNoteToKeyMapper.LaneCount - used} lanes at the edges have no key)")
            : "";
        return head + Describe(shownLanes) + tail;
    }

    // ── 畫面 ─────────────────────────────────────────────────────────────

    private void Build()
    {
        Canvas canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        // 設定頁自己是一張 overrideSorting 的畫布，排在 30000（見
        // SimpleCarouselSettings）—— 而刷鍵校正**就是從設定頁叫出來的**。原本的
        // 26100 排在它底下，於是整個校正畫面連那層 0.9 的黑幕一起被設定頁蓋住：
        // 刷鍵有反應、琴鍵圖在動，可是玩家一個字都看不到，只覺得設定頁壞了。
        //
        // 31500 是琴鍵說明條，校正開著的時候它會自己收起來（SelectionKeyControl
        // 整支讓開），所以壓在它上面不會遮到任何還有用的東西；32500 的布幕是場景
        // 轉場，那個要留在最上面。
        canvas.sortingOrder = 31800;
        CanvasScaler scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        gameObject.AddComponent<GraphicRaycaster>();
        openedFrame = Time.frameCount;

        Image shade = AddImage(transform, "Shade", new Color(0.01f, 0.008f, 0.01f, 0.9f));
        Stretch(shade.rectTransform);
        shade.raycastTarget = true;   // 吃掉點擊，不穿到底下的設定頁

        RectTransform panel = AddRect(transform, "Panel", new Vector2(1640f, 640f), Vector2.zero);
        Image panelImage = panel.gameObject.AddComponent<Image>();
        panelImage.color = new Color(0.11f, 0.05f, 0.035f, 1f);
        panelImage.raycastTarget = true;
        Image rule = AddImage(panel, "Rule", Chosen);
        rule.rectTransform.anchorMin = new Vector2(0.03f, 1f);
        rule.rectTransform.anchorMax = new Vector2(0.97f, 1f);
        rule.rectTransform.sizeDelta = new Vector2(0f, 3f);
        rule.rectTransform.anchoredPosition = new Vector2(0f, -120f);

        TextMeshProUGUI title = AddText(panel, Localize.T("刷鍵校正", "刷键校正", "Key Sweep"),
            52f, Chosen, FontStyles.Bold, TextAlignmentOptions.Center);
        Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(1500f, 70f), new Vector2(0f, -50f));

        TextMeshProUGUI hint = AddText(panel, Localize.T(
                "在琴上從最左邊刷到最右邊。系統會挑出 28 顆鍵，一鍵一道。不滿意就再刷一次。",
                "在琴上从最左边刷到最右边。系统会挑出 28 个键，一键一道。不满意就再刷一次。",
                "Sweep your keyboard from the lowest key to the highest. 28 keys are picked, one per lane. Sweep again any time."),
            26f, Ink, FontStyles.Normal, TextAlignmentOptions.Center);
        Place(hint.rectTransform, new Vector2(0.5f, 1f), new Vector2(1560f, 40f), new Vector2(0f, -100f));

        keyArea = AddRect(panel, "Keys", new Vector2(1560f, 230f), new Vector2(0f, 20f));
        BuildKeys();

        statusText = AddText(panel, "", 30f, Ink, FontStyles.Bold, TextAlignmentOptions.Center);
        Place(statusText.rectTransform, new Vector2(0.5f, 0f), new Vector2(1560f, 44f), new Vector2(0f, 150f));

        TextMeshProUGUI legend = AddText(panel, Localize.T(
                "<color=#C7943A>■</color> 用到的鍵（數字是第幾道）　<color=#B3AB99>■</color> 刷到但沒用到",
                "<color=#C7943A>■</color> 用到的键（数字是第几道）　<color=#B3AB99>■</color> 刷到但没用到",
                "<color=#C7943A>■</color> used (number = lane)   <color=#B3AB99>■</color> swept, not used"),
            22f, InkDim, FontStyles.Normal, TextAlignmentOptions.Center);
        Place(legend.rectTransform, new Vector2(0.5f, 0f), new Vector2(1560f, 32f), new Vector2(0f, 105f));

        TextMeshProUGUI foot = AddText(panel, Localize.T(
                "長按任一鍵 1.5 秒、按 Esc，或點「完成」離開",
                "长按任一键 1.5 秒、按 Esc，或点「完成」离开",
                "Hold any key for 1.5 s, press Esc, or click Done to finish"),
            22f, InkDim, FontStyles.Normal, TextAlignmentOptions.Left);
        Place(foot.rectTransform, new Vector2(0f, 0f), new Vector2(1100f, 32f), new Vector2(50f, 40f));

        BuildDoneButton(panel);

        shownLanes = SettingsManager.Instance?.MidiAdaptiveLaneNotes;
        shownIsPreview = false;
        dirty = true;
    }

    private void BuildDoneButton(RectTransform panel)
    {
        RectTransform rect = AddRect(panel, "Done", new Vector2(220f, 64f), Vector2.zero);
        Place(rect, new Vector2(1f, 0f), new Vector2(220f, 64f), new Vector2(-50f, 26f));
        Image bg = rect.gameObject.AddComponent<Image>();
        bg.color = Chosen;
        Button button = rect.gameObject.AddComponent<Button>();
        button.onClick.AddListener(Close);
        TextMeshProUGUI label = AddText(rect, Localize.T("完成", "完成", "Done"), 30f,
            new Color(0.12f, 0.06f, 0.03f, 1f), FontStyles.Bold, TextAlignmentOptions.Center);
        Stretch(label.rectTransform);
    }

    /// <summary>照 <see cref="diagramLow"/>–<see cref="diagramHigh"/> 重畫整排琴鍵。</summary>
    private void BuildKeys()
    {
        for (int i = keyArea.childCount - 1; i >= 0; i--) Destroy(keyArea.GetChild(i).gameObject);
        keyImages.Clear();
        laneLabels.Clear();

        int whiteCount = 0;
        for (int n = diagramLow; n <= diagramHigh; n++)
            if (MidiNoteToKeyMapper.IsWhiteKey(n)) whiteCount++;
        float width = keyArea.sizeDelta.x;
        float height = keyArea.sizeDelta.y - 40f;   // 底下 40 留給道的編號
        float whiteW = width / Mathf.Max(1, whiteCount);
        float blackW = whiteW * 0.62f;

        // 先畫白鍵、再畫黑鍵，黑鍵才會蓋在上面。
        int whiteIndex = 0;
        var whiteLeft = new Dictionary<int, float>();
        for (int n = diagramLow; n <= diagramHigh; n++)
        {
            if (!MidiNoteToKeyMapper.IsWhiteKey(n)) continue;
            float x = whiteIndex * whiteW;
            whiteLeft[n] = x;
            RectTransform key = AddRect(keyArea, "W" + n, Vector2.zero, Vector2.zero);
            key.anchorMin = key.anchorMax = key.pivot = new Vector2(0f, 1f);
            key.sizeDelta = new Vector2(whiteW - 2f, height);
            key.anchoredPosition = new Vector2(x + 1f, 0f);
            keyImages[n] = key.gameObject.AddComponent<Image>();
            keyImages[n].raycastTarget = false;

            TextMeshProUGUI label = AddText(keyArea, "", Mathf.Clamp(whiteW * 0.62f, 11f, 20f), Chosen,
                FontStyles.Bold, TextAlignmentOptions.Center);
            RectTransform lr = label.rectTransform;
            lr.anchorMin = lr.anchorMax = lr.pivot = new Vector2(0f, 1f);
            lr.sizeDelta = new Vector2(whiteW + 6f, 34f);
            lr.anchoredPosition = new Vector2(x - 3f, -height - 4f);
            laneLabels[n] = label;
            whiteIndex++;
        }
        for (int n = diagramLow; n <= diagramHigh; n++)
        {
            if (MidiNoteToKeyMapper.IsWhiteKey(n)) continue;
            if (!whiteLeft.TryGetValue(n - 1, out float leftX)) continue;
            RectTransform key = AddRect(keyArea, "B" + n, Vector2.zero, Vector2.zero);
            key.anchorMin = key.anchorMax = key.pivot = new Vector2(0f, 1f);
            key.sizeDelta = new Vector2(blackW, height * 0.6f);
            key.anchoredPosition = new Vector2(leftX + whiteW - blackW * 0.5f, 0f);
            keyImages[n] = key.gameObject.AddComponent<Image>();
            keyImages[n].raycastTarget = false;

            // 黑鍵被選上（琴太小的時候）時，編號寫在黑鍵上。
            TextMeshProUGUI label = AddText(key, "", Mathf.Clamp(blackW * 0.7f, 9f, 16f),
                new Color(0.12f, 0.06f, 0.03f, 1f), FontStyles.Bold, TextAlignmentOptions.Bottom);
            Stretch(label.rectTransform);
            laneLabels[n] = label;
        }
        dirty = true;
    }

    private void Refresh()
    {
        var laneOf = new Dictionary<int, int>();
        if (shownLanes != null)
            for (int lane = 0; lane < shownLanes.Length; lane++)
                if (shownLanes[lane] >= 0) laneOf[shownLanes[lane]] = lane;

        HashSet<int> swept = sweepOpen ? sweep : lastSweep;
        foreach (KeyValuePair<int, Image> pair in keyImages)
        {
            int n = pair.Key;
            bool white = MidiNoteToKeyMapper.IsWhiteKey(n);
            Color c;
            if (heldSince.ContainsKey(n)) c = Pressed;
            else if (laneOf.ContainsKey(n)) c = Chosen;
            else if (swept.Contains(n)) c = white ? WhiteSwept : BlackSwept;
            else c = white ? WhiteIdle : BlackIdle;
            pair.Value.color = c;

            if (laneLabels.TryGetValue(n, out TextMeshProUGUI label))
                label.text = laneOf.TryGetValue(n, out int lane) ? (lane + 1).ToString() : "";
        }

        statusText.text = StatusLine();
        statusText.color = statusOverride != null ? Warn : Ink;
    }

    // ── 小工具（和其他疊加畫面同一套） ─────────────────────────────────────

    private static RectTransform AddRect(Transform parent, string name, Vector2 size, Vector2 position)
    {
        var go = new GameObject(name, typeof(RectTransform));
        go.layer = parent.gameObject.layer;
        RectTransform rect = go.GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0.5f, 0.5f);
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
        return rect;
    }

    private static Image AddImage(Transform parent, string name, Color colour)
    {
        Image image = AddRect(parent, name, Vector2.zero, Vector2.zero).gameObject.AddComponent<Image>();
        image.color = colour;
        image.raycastTarget = false;
        return image;
    }

    private static TextMeshProUGUI AddText(Transform parent, string value, float size, Color colour,
        FontStyles style, TextAlignmentOptions alignment)
    {
        var text = AddRect(parent, "Text", Vector2.zero, Vector2.zero).gameObject.AddComponent<TextMeshProUGUI>();
        text.text = value;
        text.fontSize = size;
        text.color = colour;
        text.fontStyle = style;
        text.alignment = alignment;
        text.raycastTarget = false;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        ClassicalBookUITheme.ApplyLocalizedFont(text);
        return text;
    }

    private static void Stretch(RectTransform rect)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;
    }

    private static void Place(RectTransform rect, Vector2 anchor, Vector2 size, Vector2 position)
    {
        rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
        rect.sizeDelta = size;
        rect.anchoredPosition = position;
    }
}
