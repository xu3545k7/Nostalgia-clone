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
/// </remarks>
[DisallowMultipleComponent]
[AddComponentMenu("UI/Effects/Score Inlay")]
public sealed class ScoreInlayEffect : BaseMeshEffect
{
    [SerializeField] private Color head = new Color(0.46f, 0.43f, 0.26f, 1f);
    [SerializeField] private Color body = new Color(0.075f, 0.145f, 0.098f, 1f);
    [SerializeField] private Color foot = new Color(0.04f, 0.08f, 0.055f, 1f);
    /// <summary>髮線以上才開始上金。太低的話整顆字泛黃，看起來像褪色不像受光。</summary>
    [SerializeField, Range(0.1f, 0.9f)] private float waist = 0.60f;

    [SerializeField] private Color press = new Color(0.04f, 0.06f, 0.045f, 0.5f);
    [SerializeField] private Color lift = new Color(1f, 1f, 1f, 0.8f);
    [SerializeField] private float depth = 2f;

    private readonly List<UIVertex> source = new List<UIVertex>(64);
    private readonly List<UIVertex> output = new List<UIVertex>(192);

    public void Configure(Color bodyColour, Color sheen, Color liftColour, float pressDepth)
    {
        body = bodyColour;
        head = Color.Lerp(bodyColour, sheen, 0.44f);
        foot = new Color(bodyColour.r * 0.55f, bodyColour.g * 0.55f, bodyColour.b * 0.55f, bodyColour.a);
        press = new Color(bodyColour.r * 0.4f, bodyColour.g * 0.4f, bodyColour.b * 0.4f, 0.5f);
        lift = liftColour;
        depth = Mathf.Max(0f, pressDepth);
        if (graphic != null) graphic.SetVerticesDirty();
    }

    public override void ModifyMesh(VertexHelper vh)
    {
        if (!IsActive() || vh.currentVertCount == 0) return;
        source.Clear();
        vh.GetUIVertexStream(source);
        if (source.Count == 0) return;

        float min = float.MaxValue;
        float max = float.MinValue;
        for (int i = 0; i < source.Count; i++)
        {
            float y = source[i].position.y;
            if (y < min) min = y;
            if (y > max) max = y;
        }
        float span = Mathf.Max(0.001f, max - min);

        output.Clear();
        // 畫的順序就是疊的順序：先壓痕、再紙唇，最後才是字本身。
        if (depth > 0.01f)
        {
            Copy(output, source, new Vector2(0f, depth), press);
            Copy(output, source, new Vector2(0f, -depth), lift);
        }
        for (int i = 0; i < source.Count; i++)
        {
            UIVertex vertex = source[i];
            float t = (vertex.position.y - min) / span;
            Color ramp = t >= waist
                ? Color.Lerp(body, head, (t - waist) / Mathf.Max(0.001f, 1f - waist))
                : Color.Lerp(foot, body, t / Mathf.Max(0.001f, waist));
            // 原本那一層的 alpha 留著：整塊分數淡入淡出時還是跟著走。
            ramp.a *= vertex.color.a / 255f;
            vertex.color = ramp;
            output.Add(vertex);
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
