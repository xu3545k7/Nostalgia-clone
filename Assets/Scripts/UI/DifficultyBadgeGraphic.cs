using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 遊玩畫面上的難度牌：一段躺著的棉緞帶，整條都是該難度的顏色。
/// </summary>
/// <remarks>
/// **為什麼整塊上色，而不是只把字染成難度色。** 這一塊要在一眼掃過去的時候就答完
/// 「這是什麼難度」，而字的面積太小 —— 一行有顏色的字和一塊有顏色的牌，後者在餘光
/// 裡還讀得到。字本身改成白的，讓顏色只由底板負責：兩個都帶色的話，深色難度（紅、
/// 紫）上的同色字會糊掉。
///
/// **為什麼是緞帶而不是圓角牌。** 選曲畫面的等級是一條書籤緞帶
/// （<see cref="SongLevelRibbon"/>），這一塊講的是同一件事（這一份譜是哪一階、幾級），
/// 所以要是同一種東西。原本兩邊顏色早就共用同一份配色了，但材質不是 —— 一邊圓身
/// 的布、一邊圓角的塑膠牌，顏色對得上也不會看成一家。形狀和明暗現在全部走
/// <see cref="RibbonMesh"/>，調一次兩邊一起動。
///
/// **為什麼本色還是要壓一點。** 高光已經改成加上去的燈光而不是本色的倍率
/// （<c>RibbonMesh.Sheen</c>），所以舊的理由（亮的難度色乘到 1.24 會撞頂被夾成
/// 一片死白）不再成立，壓暗兩成也就太多了 —— 那讓整塊牌比它代表的那個難度色暗一
/// 階。現在只壓一成：帶身要留在光澤底下，不然那片光澤沒有東西可以凸。
///
/// **為什麼燕尾要自己開。** 考場那一排的徽章只有 74×32，V 口在那個尺寸上會把中間
/// 的字咬掉，而且一個被壓到剩兩三單位的 V 口看起來只是末端髒了一塊
/// （同 [[plate-slice-minimum]]）。所以燕尾是 <see cref="Tail"/> 明講才有，不是看尺寸
/// 猜 —— 猜錯的那一邊會悄悄變醜，而不會報錯。
/// </remarks>
[RequireComponent(typeof(CanvasRenderer))]
public sealed class DifficultyBadgeGraphic : MaskableGraphic
{
    /// <summary>燕尾段有多長。</summary>
    private const float TailDepth = 26f;
    /// <summary>V 口咬進來多深。</summary>
    private const float Notch = 17f;
    /// <summary>左緣折入的那一道暗有多深。</summary>
    private const float FoldDepth = 10f;
    /// <summary>滾邊寬度。和緞帶同一個值。</summary>
    private const float EdgeWidth = 2.0f;
    /// <summary>投影往右下偏多少。</summary>
    private const float Shadow = 3f;

    /// <summary>本色要壓暗多少，高光才凸得出來。見備註。</summary>
    private const float FaceGain = 0.90f;

    [SerializeField] private Color ink = new Color(0.78f, 0.22f, 0.24f, 1f);
    [SerializeField] private bool tail;

    /// <summary>這一階難度的顏色。整條帶子由它決定。</summary>
    public Color Ink
    {
        get => ink;
        set
        {
            if (ink == value) return;
            ink = value;
            SetVerticesDirty();
        }
    }

    /// <summary>
    /// 右端要不要開燕尾。預設不開。
    /// </summary>
    /// <remarks>
    /// 開了就要留出 <see cref="TailDepth"/> 的空間，不然字會被 V 口咬到。
    /// 遊玩畫面那張資訊卡上的牌是開著的（它的寬度為此留了位置）。
    /// </remarks>
    public bool Tail
    {
        get => tail;
        set
        {
            if (tail == value) return;
            tail = value;
            SetVerticesDirty();
        }
    }

    protected override void OnPopulateMesh(VertexHelper vh)
    {
        vh.Clear();
        Rect r = rectTransform.rect;
        if (r.width < 8f || r.height < 8f) return;

        RibbonMesh.Build(vh, r, new RibbonMesh.Silk
        {
            // 躺著的緞帶：左端是「接上去」的那一頭，右端收尾。
            flow = RibbonMesh.Flow.Right,
            head = RibbonMesh.End.Fold,
            tail = tail ? RibbonMesh.End.Notch : RibbonMesh.End.Flat,
            tailDepth = TailDepth,
            notch = Notch,
            foldDepth = FoldDepth,
            edgeWidth = EdgeWidth,
            shadow = Shadow,
            face = Scale(ink, FaceGain),
            // 滾邊比帶身亮 ＝ 一條緞面的繩。緞帶那邊的本色是 Face()（很深的）、
            // 滾邊是 Dim()（亮的），關係一樣，所以兩邊讀起來是同一種鑲邊。
            edge = Color.Lerp(ink, Color.white, 0.42f),
            tint = ink,
        });
    }

    private static Color Scale(Color colour, float k)
    {
        return new Color(Mathf.Clamp01(colour.r * k), Mathf.Clamp01(colour.g * k),
            Mathf.Clamp01(colour.b * k), colour.a);
    }
}
