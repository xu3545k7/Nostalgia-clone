using TMPro;
using UnityEngine;

/// <summary>
/// 把一行 TMP 字裡的**讀數**染成直立的金屬漸層：下緣暗、上緣亮。
/// </summary>
/// <remarks>
/// 原本這整套只長在 <see cref="BpmDisplay"/> 裡面（速度那一塊的讀數和預告值）。
/// 2026-12-06 使用者要 combo 和拍號也有同一個質感，所以搬出來共用 ——
/// 三個地方各寫一份的話，遲早有一份的端點顏色或「被清掉要重寫」的哨兵沒跟上。
///
/// **為什麼是改頂點顏色，不是 TMP 的 <c>colorGradient</c>。** 那個是整顆文字
/// 物件的設定，而這幾顆字裡都還有標籤（TIME SIGNATURE、BPM、COMBO）—— 它們是
/// 說明不是讀數，跟著變成金屬會把視線拉散。這裡只挑**指定那一行裡的讀數字元**。
///
/// **為什麼每次 UI 更新都叫一次，卻不怕貴。** TMP 一重建網格就會把頂點顏色清回
/// 本色，而重建不一定伴隨著字串改變（字型圖集長大、畫布重排、語言切換都會）。
/// 所以這支要能自己發現「被清掉了」：問**一個**頂點的顏色就夠，對不上才重寫。
///
/// **文字物件的本色要是白的。** TMP 會把本色乘進頂點顏色裡，留著米色會讓金屬的
/// 亮部偏黃。標籤自己帶 <c>&lt;color&gt;</c> 標籤，所以不受影響。
/// </remarks>
public static class MetalDigits
{
    /// <summary>主讀數那一條鎏金：下緣暖銅、上緣近白。</summary>
    public static readonly Color ReadoutFoot = new Color(0.620f, 0.451f, 0.200f, 1f);
    public static readonly Color ReadoutHead = new Color(1f, 0.973f, 0.882f, 1f);

    /// <summary>讀數的描邊。金屬要有一圈暗邊才不會糊進背景。</summary>
    public static readonly Color ReadoutOutline = new Color(0.04f, 0.02f, 0.01f, 0.96f);

    /// <summary>算不算讀數的一部分。</summary>
    /// <remarks>
    /// 拍號是「4/4」—— 斜線不染的話中間會留一條本色的槓，讀起來像兩個數字而
    /// 不是一個拍號。數字以外的符號只在呼叫端說要的時候才算。
    /// </remarks>
    private static bool IsValueGlyph(char ch, Scope scope)
    {
        if (scope == Scope.Everything) return !char.IsWhiteSpace(ch);
        if (ch >= '0' && ch <= '9') return true;
        if (scope == Scope.Digits) return false;
        return ch == '/' || ch == '.' || ch == ',' || ch == ':' || ch == '-';
    }

    /// <summary>這一行裡哪些字元算讀數。</summary>
    public enum Scope
    {
        /// <summary>只有數字。這一行裡還有標籤時用這個。</summary>
        Digits,
        /// <summary>數字加上斜線、小數點那一類（拍號「4/4」要）。</summary>
        WithSeparators,
        /// <summary>整行，包含中文。整顆字只有讀數、沒有標籤時用這個。</summary>
        Everything,
    }

    /// <param name="lineIndex"><c>int.MaxValue</c> ＝ 最後一行。</param>
    /// <param name="scope">這一行裡哪些字元算讀數。</param>
    public static void Gild(TMP_Text text, int lineIndex, Color foot, Color head,
        Scope scope = Scope.Digits)
    {
        if (text == null) return;
        TMP_TextInfo info = text.textInfo;
        if (info == null || info.characterCount <= 0 || info.lineCount <= 0) return;
        if (info.meshInfo == null || info.lineInfo == null) return;
        int line = lineIndex >= info.lineCount ? info.lineCount - 1
            : Mathf.Max(0, lineIndex);
        TMP_LineInfo lineInfo = info.lineInfo[line];
        int first = Mathf.Max(0, lineInfo.firstCharacterIndex);
        int last = Mathf.Min(lineInfo.lastCharacterIndex, info.characterCount - 1);
        if (last < first) return;

        float minY = float.MaxValue, maxY = float.MinValue;
        int probe = -1;
        for (int i = first; i <= last; i++)
        {
            TMP_CharacterInfo c = info.characterInfo[i];
            if (!c.isVisible || !IsValueGlyph(c.character, scope)) continue;
            if (probe < 0) probe = i;
            minY = Mathf.Min(minY, c.bottomLeft.y);
            maxY = Mathf.Max(maxY, c.topRight.y);
        }
        if (probe < 0) return;
        float span = maxY - minY;
        if (span <= 0.01f) return;

        // 已經是這個樣子了就不要再寫一次 —— 這支每一次 UI 更新都會被叫到。
        if (!NeedsGilding(info, probe, minY, span, foot, head)) return;

        for (int i = first; i <= last; i++)
        {
            TMP_CharacterInfo c = info.characterInfo[i];
            if (!c.isVisible || !IsValueGlyph(c.character, scope)) continue;
            int mat = c.materialReferenceIndex;
            if (mat < 0 || mat >= info.meshInfo.Length) continue;
            Color32[] colours = info.meshInfo[mat].colors32;
            Vector3[] vertices = info.meshInfo[mat].vertices;
            if (colours == null || vertices == null) continue;
            int at = c.vertexIndex;
            if (at < 0 || at + 3 >= colours.Length || at + 3 >= vertices.Length) continue;
            for (int k = 0; k < 4; k++)
            {
                // **不要夾 t。** 網格的四邊形比字本身大一圈（SDF 的 padding），
                // 所以字的上下緣落在 0 和 1 之間、而頂點在外面。讓它外插，字身上
                // 看到的就正好是整條漸層；夾住的話字只拿得到中間七八成，對比先
                // 被削掉兩成。
                Color ramp = Color.LerpUnclamped(foot, head,
                    (vertices[at + k].y - minY) / span);
                // 原本那一層的 alpha 留著：淡出是靠 <alpha> 標籤寫在字串裡的。
                ramp.a = colours[at + k].a / 255f;
                colours[at + k] = ramp;
            }
        }
        text.UpdateVertexData(TMP_VertexDataUpdateFlags.Colors32);
    }

    /// <summary>問一個頂點就知道漸層還在不在。</summary>
    private static bool NeedsGilding(TMP_TextInfo info, int index, float minY, float span,
        Color foot, Color head)
    {
        TMP_CharacterInfo c = info.characterInfo[index];
        int mat = c.materialReferenceIndex;
        if (mat < 0 || mat >= info.meshInfo.Length) return false;
        Color32[] colours = info.meshInfo[mat].colors32;
        Vector3[] vertices = info.meshInfo[mat].vertices;
        if (colours == null || vertices == null) return false;
        int at = c.vertexIndex + 1;      // 1 ＝ 左上角
        if (at < 0 || at >= colours.Length || at >= vertices.Length) return false;
        Color32 want = Color.LerpUnclamped(foot, head, (vertices[at].y - minY) / span);
        Color32 have = colours[at];
        return have.r != want.r || have.g != want.g || have.b != want.b;
    }

    /// <summary>過這兩點的那條直線，在 <paramref name="t"/> 上是什麼顏色。</summary>
    public static Color Extend(Color a, float ta, Color b, float tb, float t)
    {
        float span = Mathf.Abs(tb - ta) < 0.0001f ? 0.0001f : tb - ta;
        return Color.LerpUnclamped(a, b, (t - ta) / span);
    }

    /// <summary>換描邊的顏色，顏色沒變就不要碰材質。</summary>
    /// <remarks>
    /// <c>outlineColor</c> 的 setter 會去動 <c>fontMaterial</c>。顏色本身只是一次
    /// <c>SetColor</c>（不像 <c>outlineWidth</c> 還要重算網格的留白），但它多數
    /// 時間根本不會變，沒必要每幀打一次。
    /// </remarks>
    public static void SetOutlineTint(TMP_Text text, ref Color cache, Color want)
    {
        if (text == null || text.fontSharedMaterial == null) return;
        if (Mathf.Abs(cache.r - want.r) < 0.004f && Mathf.Abs(cache.g - want.g) < 0.004f &&
            Mathf.Abs(cache.b - want.b) < 0.004f && cache.a > 0f) return;
        cache = want;
        text.outlineColor = want;
    }

    /// <summary>
    /// 讓字在底下投一道影子，看起來是**貼在**背景上而不是印在背景上。
    /// </summary>
    /// <remarks>
    /// 用 TMP 材質自己的 underlay，不是再疊一層文字物件：它由 shader 畫在字的下
    /// 面，所以不必管階層順序，也不用跟著同步字串和位置。偏移的單位是**字級的
    /// 百分比**（shader 裡除以 _ScaleRatio），字級改了影子會跟著縮放。
    ///
    /// **只能做一次**：<c>fontMaterial</c> 的 getter 會複製一份材質出來，每幀叫
    /// 等於每幀都在動材質。
    /// </remarks>
    public static void ApplyShadow(TMP_Text text, float offsetX, float offsetY,
        float strength)
    {
        if (text == null) return;
        try
        {
            ShaderUtilities.GetShaderPropertyIDs();
            Material material = text.fontMaterial;
            if (material == null) return;
            material.EnableKeyword("UNDERLAY_ON");
            material.SetColor(ShaderUtilities.ID_UnderlayColor,
                new Color(0.055f, 0.031f, 0.016f, Mathf.Clamp01(strength)));
            material.SetFloat(ShaderUtilities.ID_UnderlayOffsetX, offsetX);
            material.SetFloat(ShaderUtilities.ID_UnderlayOffsetY, offsetY);
            material.SetFloat(ShaderUtilities.ID_UnderlayDilate, 0.08f);
            material.SetFloat(ShaderUtilities.ID_UnderlaySoftness, 0.06f);
            // 影子畫在字框外面，所以網格要留得出位置給它；材質是在第一次排版之後
            // 才換的，不補這一下影子會被四邊切掉。
            text.UpdateMeshPadding();
        }
        catch (System.Exception ex)
        {
            try { BuildLogger.LogWarning($"[MetalDigits] underlay: {ex.Message}"); } catch { }
        }
    }
}
