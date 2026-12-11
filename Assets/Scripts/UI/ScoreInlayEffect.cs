using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// The score's numerals: pressed into the paper, and gilt inside.
/// </summary>
/// <remarks>
/// **Why the colour lives inside the glyph.** A number in one flat colour is a
/// number that was typed. The score is the one figure on this page the player
/// came to see, and on a page where the rules are gilt and the frame is lit, a
/// flat block of ink is the one thing that never catches any light. Running the
/// fill from a deep green at the foot to a gold-touched green at the head makes
/// each numeral read as a cast object standing on the page rather than a mark
/// printed on it.
///
/// **Why it is one effect and not three components.** `Shadow` stacks by
/// duplicating whatever is already in the stream, so two of them give four
/// copies and the second one shadows the first one's shadow. Doing the press,
/// the lift and the gradient in a single pass means exactly three copies and
/// full control over their order.
///
/// **Why dark above and light below.** That is what a stamp leaves in paper:
/// the upper wall of the impression is in shadow, the lower lip catches the
/// light. Reverse them and the same two copies read as a drop shadow, which
/// says the number is lying on top of the page instead of being struck into it.
///
/// **為什麼漸層是一個字一條，而且是相對於這個字本來的顏色。**（2026-12-01 改）
/// 原本是整份網格共用一條 —— 結算頁一格一個數字、各自一顆 effect，所以那等於
/// 一個字一條；但 gameplay 右上的分數是**同一顆** Text 兩行字（`SCORE` 標籤 ＋
/// 數字），整份共用一條會讓上面那一行整行是亮端、下面那一行整行是暗端。而那
/// 一行字裡還有富文字指定的顏色（金色的 SCORE、設定預覽時藍／紅的 FAST/SLOW）
/// —— 直接把顏色換掉會把它們一起洗掉。所以改成：**一個字一條，而且是把那個字
/// 自己的顏色調亮調暗**。結算頁的每一格顏色本來就等於 <c>body</c>，所以那邊算
/// 出來一模一樣。
/// </remarks>
[DisallowMultipleComponent]
[AddComponentMenu("UI/Effects/Score Inlay")]
public sealed class ScoreInlayEffect : BaseMeshEffect
{
    /// <summary>上緣往這個顏色靠多少。</summary>
    [SerializeField] private Color sheen = new Color(0.93f, 0.79f, 0.47f, 1f);
    [SerializeField, Range(0f, 1f)] private float sheenMix = 0.44f;

    /// <summary>下緣壓暗之後再往這個顏色靠多少。0 ＝ 只壓暗，不換色。</summary>
    /// <remarks>
    /// 結算頁的分數是**壓進紙裡**的，暗端就是它自己調暗（<c>shadeMix</c> 0）。
    /// HUD 那一顆是**金屬**，暗端要帶暖色 —— 金屬的暗部反射的是環境，不是把
    /// 自己的顏色調暗。
    /// </remarks>
    [SerializeField] private Color shade = new Color(0.62f, 0.45f, 0.20f, 1f);
    [SerializeField, Range(0f, 1f)] private float shadeMix = 0f;
    [SerializeField, Range(0.1f, 1f)] private float footGain = 0.55f;

    /// <summary>髮線以上才開始上金。太低的話整顆字泛黃，看起來像褪色不像受光。</summary>
    [SerializeField, Range(0.1f, 0.9f)] private float waist = 0.60f;

    [SerializeField] private Color press = new Color(0.04f, 0.06f, 0.045f, 0.5f);
    [SerializeField] private Color lift = new Color(1f, 1f, 1f, 0.8f);
    [SerializeField] private float depth = 2f;

    private readonly List<UIVertex> source = new List<UIVertex>(64);
    private readonly List<UIVertex> output = new List<UIVertex>(192);

    public void Configure(Color bodyColour, Color sheenColour, Color liftColour, float pressDepth)
    {
        sheen = sheenColour;
        press = new Color(bodyColour.r * 0.4f, bodyColour.g * 0.4f, bodyColour.b * 0.4f, 0.5f);
        lift = liftColour;
        depth = Mathf.Max(0f, pressDepth);
        if (graphic != null) graphic.SetVerticesDirty();
    }

    /// <summary>暗端帶暖色（金屬），而不是單純把字自己的顏色調暗（壓進紙裡）。</summary>
    public void SetShade(Color shadeColour, float mix)
    {
        shade = shadeColour;
        shadeMix = Mathf.Clamp01(mix);
        if (graphic != null) graphic.SetVerticesDirty();
    }

    public override void ModifyMesh(VertexHelper vh)
    {
        if (!IsActive() || vh.currentVertCount == 0) return;
        source.Clear();
        vh.GetUIVertexStream(source);
        if (source.Count == 0) return;

        output.Clear();
        // 畫的順序就是疊的順序：先壓痕、再紙唇，最後才是字本身。
        if (depth > 0.01f)
        {
            Copy(output, source, new Vector2(0f, depth), press);
            Copy(output, source, new Vector2(0f, -depth), lift);
        }

        // 一個字六個頂點（兩個三角形）。這是 uGUI 文字網格的定法，LetterSpacing
        // 也是照這個數的 —— 它排在這之前跑，而且不會改變這件事。
        bool perGlyph = source.Count % 6 == 0;
        for (int start = 0; start < source.Count; start += perGlyph ? 6 : source.Count)
        {
            int end = perGlyph ? start + 6 : source.Count;
            float min = float.MaxValue, max = float.MinValue;
            for (int i = start; i < end; i++)
            {
                float y = source[i].position.y;
                if (y < min) min = y;
                if (y > max) max = y;
            }
            float span = Mathf.Max(0.001f, max - min);
            for (int i = start; i < end; i++)
            {
                UIVertex vertex = source[i];
                Color body = vertex.color;              // 這個字本來的顏色
                Color head = Color.Lerp(body, sheen, sheenMix);
                Color foot = Color.Lerp(
                    new Color(body.r * footGain, body.g * footGain, body.b * footGain, body.a),
                    shade, shadeMix);
                float t = (vertex.position.y - min) / span;
                Color ramp = t >= waist
                    ? Color.Lerp(body, head, (t - waist) / Mathf.Max(0.001f, 1f - waist))
                    : Color.Lerp(foot, body, t / Mathf.Max(0.001f, waist));
                // 原本那一層的 alpha 留著：整塊分數淡入淡出時還是跟著走。
                ramp.a = body.a;
                vertex.color = ramp;
                output.Add(vertex);
            }
        }

        vh.Clear();
        vh.AddUIVertexTriangleStream(output);
    }

    private static void Copy(List<UIVertex> into, List<UIVertex> from, Vector2 offset, Color colour)
    {
        if (colour.a <= 0.004f) return;
        for (int i = 0; i < from.Count; i++)
        {
            UIVertex vertex = from[i];
            Color tinted = colour;
            tinted.a *= vertex.color.a / 255f;
            vertex.position += new Vector3(offset.x, offset.y, 0f);
            vertex.color = tinted;
            into.Add(vertex);
        }
    }
}
