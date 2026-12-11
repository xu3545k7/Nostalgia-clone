using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 一條**棉質**緞帶的網格：橫斷面的受光、橫向羅紋、兩道滾邊、燕尾、折入端和投影。
/// 等級緞帶（<see cref="SongLevelRibbon"/>）和難度牌（<c>DifficultyBadgeGraphic</c>）共用這一份。
/// </summary>
/// <remarks>
/// **棉不是絲，差別不在顏色也不在亮度，在三件事。**
/// <list type="number">
/// <item>**沒有那一條窄高光。** 緞面的反光是鏡面，集中成一條；棉的纖維短又毛，光
/// 被散開 —— 有光澤，但那是一片很寬、很淡的暈，不是一條線。把
/// <see cref="SheenWidth"/> 從 0.12 放寬到三倍、<see cref="SheenGain"/> 砍到四分之一，
/// 這一條就從「緞」變成「棉」。只調亮度不調寬度是沒有用的。</item>
/// <item>**暗側沒那麼暗。** 棉纖維會把光散進去再漏出來，所以背光側托著一層底
/// （<see cref="Ambient"/> 抬高），整條的明暗比從 2.29 收到 1.7 上下。</item>
/// <item>**布面平滑，粗的是邊。** 棉緞帶織好之後是順的，但裁開的兩道長邊會起毛
/// —— 鬆掉的纖維翹出來、長短不一，而且因為它們四面受光，看起來比布身亮。
/// 2026-12-10 第一版把織紋（橫向羅紋）鋪滿整面，使用者說不對：「中間應該是絲滑的，
/// 邊緣粗糙」。真正讓人認出棉的是**邊**，不是面。見 <see cref="Fuzz"/>。</item>
/// </list>
///
/// **為什麼要抽成共用的一份。** 兩邊都要是「同一種料」。顏色本來就已經共用
/// （<c>ClassicalBookUITheme.GetDifficultyFace/Glow/Colour</c>），但材質不是 —— 一邊是
/// 圓身的布、另一邊是圓角的塑膠牌，顏色對得上也不會看成同一種東西。受光曲線、滾邊
/// 的明暗、燕尾的角度只要有兩份，調過一次之後就會分家。
///
/// **為什麼明暗要橫過緞帶、而不是沿著它。** 舊版是上亮下暗一條縱向漸層。緞帶的圓身
/// 是**橫過去**的——沿著它打明暗等於在一張平紙上做漸層，立體感完全不會出現。現在
/// 縱向只留一成的衰減（垂下去的那一頭光少一點），圓身全靠 <see cref="Shade"/>。
///
/// **為什麼不能只靠一條四頂點的漸層。** UI 的頂點色在一個 quad 上只能是線性的
/// （和 [[tmp-metal-text]] 的字一樣），而桶面是曲線：兩端暗、偏左四分之一處有一條窄
/// 高光。線性漸層畫不出「中間亮兩邊暗」。所以橫向切成 <see cref="Columns"/> 條，
/// 曲線由條與條之間的折線逼近。
///
/// **為什麼燕尾和本體在同一個迴圈裡。** 舊版燕尾是另外三個三角形，所以它接不到本體
/// 的橫向明暗，在小尺度上看起來像是另一塊貼上去的。改成「每一條的結束位置由
/// <see cref="EndAlong"/> 決定」之後，V 口只是把每一條切短一點，橫向受光自動連續。
/// </remarks>
internal static class RibbonMesh
{
    /// <summary>緞帶往哪一頭走。</summary>
    internal enum Flow
    {
        /// <summary>從上往下垂（等級緞帶）。受光的那一側是左邊。</summary>
        Down,
        /// <summary>從左往右躺（難度牌）。受光的那一側是上邊。</summary>
        Right,
    }

    /// <summary>一頭要怎麼收。</summary>
    internal enum End
    {
        /// <summary>平切。</summary>
        Flat,
        /// <summary>燕尾：中間咬進一個 V 口。</summary>
        Notch,
        /// <summary>折入：壓一道暗，讓它看起來是夾進書裡／壓在卡下面，不是斷在這裡。</summary>
        Fold,
    }

    internal struct Silk
    {
        public Flow flow;
        /// <summary>起點那一頭（緞帶的上緣、牌的左緣）。</summary>
        public End head;
        /// <summary>終點那一頭。</summary>
        public End tail;
        /// <summary>燕尾段有多長（版面單位）。<see cref="End.Notch"/> 才用得到。</summary>
        public float tailDepth;
        /// <summary>V 口從末端往回咬多深。一定要小於 <see cref="tailDepth"/>。</summary>
        public float notch;
        /// <summary>折入端那一道暗有多深。</summary>
        public float foldDepth;
        /// <summary>滾邊有多寬。一兩個像素的東西，太寬就變成金色邊框。</summary>
        public float edgeWidth;
        /// <summary>投影往右下偏多少。0 ＝ 不畫投影。</summary>
        public float shadow;

        /// <summary>布的本色。</summary>
        public Color face;
        /// <summary>滾邊的金色。</summary>
        public Color edge;
        /// <summary>高光偏向的色（這一階難度的亮色）。</summary>
        public Color tint;
    }

    /// <summary>
    /// 橫向切幾條。按寬度自己決定：太少會看成階梯，太多只是白花頂點。
    /// </summary>
    /// <remarks>
    /// 一條 8 單位試過，難度牌（橫過去只有 60 單位 ＝ 8 條）上看得到一條一條的帶子
    /// —— 折線逼近的誤差在高光附近最大，而高光正好是最會被看的地方。5 單位之後
    /// 牌是 12 條、緞帶是 24 條（吃到上限），兩邊都看不到接縫了。
    /// </remarks>
    private const int MinColumns = 10;
    private const int MaxColumns = 24;
    private const float UnitsPerColumn = 5f;

    /// <summary>投影疊幾層。見 <see cref="Build"/> 裡的說明。</summary>
    private const int ShadowLayers = 4;

    // ── 橫斷面的受光 ───────────────────────────────────────────────
    /// <summary>桶面轉過的總角度（弧度）。</summary>
    /// <remarks>
    /// 棉緞帶比絲挺，身子撐得比較飽。這是幾何不是材質 —— 它負責「這是一條圓的帶子」。
    /// 1.9 比第一版的 1.45 又多轉了一些，因為**背光側要真的轉得開**：主光打不到那裡，
    /// 補光才佔得到便宜，色溫的分離才做得出來（見 <see cref="Incoming"/>）。
    /// </remarks>
    private const float Barrel = 1.9f;
    /// <summary>光的方向，調成讓最亮處落在 <see cref="SheenAt"/>。</summary>
    private const float LightAngle = 0.2875f;
    /// <summary>
    /// 主光的收束：<c>cos</c> 再取這個次方。
    /// </summary>
    /// <remarks>
    /// 純 <c>cos</c> 在邊緣還有五成，於是整條都是主光在管 —— 補光永遠只是個配角，
    /// 暗處跟著亮處同一個色溫。取 1.8 次方之後邊緣只剩一成多，暗處才換補光作主。
    /// **這一步不做，底下三盞燈給什麼顏色都沒用。**
    ///
    /// 上限也是有的：2.2 試過，色溫分得更開，但橫斷面的明暗比衝到 2.17 —— 那是
    /// 緞面的數字，棉沒有那麼亮的亮面。1.8 搭 <see cref="Ambient"/> 0.54 收在 1.76。
    /// </remarks>
    private const float KeyFocus = 1.8f;
    private const float DiffuseGain = 0.52f;
    /// <summary>最亮處落在橫向的哪裡（0 ＝ 受光側的邊）。</summary>
    private const float SheenAt = 0.30f;
    /// <summary>
    /// 光澤帶多寬。**這個數字是棉和絲的分界。**
    /// </summary>
    /// <remarks>
    /// 絲是 0.12 ＝ 一條線：緞面是鏡面反射，入射角和出射角對上的只有很窄一帶。
    /// 棉的纖維短、表面有毛羽，光被散成一大片 —— 0.36 之後它蓋住橫斷面的三分之一，
    /// 讀起來是「這面料有一點點光澤」而不是「這面料在反光」。
    ///
    /// **只把亮度調低、不放寬是沒有用的**：一條暗掉的窄高光讀起來是「髒了的緞面」，
    /// 不是棉。寬度先改，亮度才跟著改。
    /// </remarks>
    private const float SheenWidth = 0.36f;
    /// <summary>光澤打多亮。加上去的光，不是本色的倍率。見 <see cref="Sheen"/>。</summary>
    private const float SheenGain = 0.085f;
    /// <summary>
    /// 絨面散射：棉的纖維表面把燈光散成薄薄一層白。
    /// </summary>
    /// <remarks>
    /// **跟著直射光走，不是一個常數。** 常數版整條加一樣多的白，等於整條一起掉彩度；
    /// 跟著主光之後，受光處被白洗淡、暗處留住染料的濃度 —— **亮部彩度低、暗部彩度高**，
    /// 那是真的布，而且和色相的冷暖各管一半、疊起來才夠。
    ///
    /// 這一層也不能靠「把染料調淡」來做：灰掉的緞帶一定讀成廉價（絲那一版踩過）。
    /// 棉的粉是一層**加在上面的白**，底下的染料照樣濃。
    /// </remarks>
    private const float Chalk = 0.055f;
    /// <summary>紙反彈回來的那一道落在橫向的哪裡、多寬、多亮。</summary>
    /// <remarks>
    /// 貼著背光側的邊（0.98）而且很窄。擺在 0.88 試過：回光把整個暗面填滿，於是
    /// 暗面又變回「主光的暗版」—— 三段式的讀法（暖的亮面／冷的暗面／暖的反光邊）
    /// 就只剩兩段。要讓暗面和反光邊**分開**，回光只能是邊上那一條。
    /// </remarks>
    private const float BounceAt = 0.98f;
    private const float BounceWidth = 0.09f;
    private const float BounceGain = 0.32f;
    /// <summary>
    /// 補光。棉要托得比絲高，而且**是冷的**。
    /// </summary>
    /// <remarks>
    /// 托高的理由是材質：棉纖維半透，光打進去散幾次再從別處漏出來，所以背光側永遠
    /// 有一層底 —— 緞面沒有這回事，它的暗側是真的暗。
    ///
    /// 冷的理由是「看起來是不是真的」。見 <see cref="FillLight"/>。
    /// </remarks>
    private const float Ambient = 0.54f;
    /// <summary>經線的不齊有多深。見 <see cref="Weave"/>。</summary>
    /// <remarks>
    /// 棉紗比絲粗、撚得也不勻，所以抖得比絲那一版（0.022）明顯一點點。但**只是一點點**：
    /// 使用者要的是「中間絲滑、邊緣粗糙」，粗糙全部交給 <see cref="Fuzz"/>，面上留著
    /// 的這一點只是不讓它看起來像擠出來的塑膠。
    /// </remarks>
    private const float WeaveDepth = 0.024f;

    // ── 三盞燈 ─────────────────────────────────────────────────────
    /// <summary>主光：檯燈，暖。</summary>
    private static readonly Color KeyLight = new Color(1f, 0.86f, 0.60f, 1f);
    /// <summary>反光：米色的紙彈回來的，更暖更黃。</summary>
    private static readonly Color PaperLight = new Color(1f, 0.80f, 0.46f, 1f);
    /// <summary>
    /// 補光：房間的散光，**冷的**。
    /// </summary>
    /// <remarks>
    /// **這三個顏色就是「分色」。** 在這之前三盞燈都是白的，於是
    /// <c>本色 × 純量</c> —— 從最亮到最暗**色相一模一樣**，只有明度在動。那正是
    /// 塑膠和向量圖的長相：真的東西，亮面帶著燈的顏色、暗面帶著環境的顏色，兩者
    /// **不同色溫**。暖光配冷影是畫畫的老規矩，不是風格選擇。
    ///
    /// 配出來的三段（入射光實測，和染料無關）：
    /// 亮面 (0.941, 0.911, 0.852) 暖 → 暗面 (0.654, 0.663, 0.676) 冷 →
    /// 最邊上那條反光 (0.795, 0.768, 0.722) 又回暖。用 (R−B)/亮度 來講是
    /// **+0.097 → −0.033 → +0.095**；純量受光那一版這三個數字**完全相等**，
    /// 那就是「材質像塑膠」的數字版。
    ///
    /// 四階難度色都驗過：沒有一個點撞到 1.0 被夾平，明暗比 1.68～1.84。
    /// </remarks>
    private static readonly Color FillLight = new Color(0.78f, 0.86f, 1f, 1f);

    // ── 毛邊 ───────────────────────────────────────────────────────
    /// <summary>毛邊總共佔多寬（版面單位）。布會先縮這麼多，讓出位置。</summary>
    /// <remarks>
    /// **絕對值，不是寬度的比例**：起毛的長短是紗決定的，同一卷帶子裁寬裁窄，毛一樣
    /// 長。只有在緞帶窄到讓毛邊吃掉太多寬度時才按比例收。
    ///
    /// 5.5 是量出來的，不是喜好。2.6 試過：量下來毛只佔三個像素、輪廓的歪斜不到兩個
    /// —— 讀起來是「這條邊沒對齊」，不是「這條邊起毛了」。
    /// </remarks>
    private const float FuzzReach = 5.5f;
    /// <summary>沿著邊每隔多少取一根纖維的長度。</summary>
    private const float FuzzPitch = 2.6f;
    /// <summary>
    /// 撕口佔 <see cref="FuzzReach"/> 多少；剩下的是散毛。
    /// </summary>
    /// <remarks>
    /// **毛邊要兩層，而且第一層必須是不透明的。**
    ///
    /// 第一版兩層都是半透明的，根部就只有 0.5 —— 於是真正「實心到透明」的那一刀還是
    /// 落在布自己那條筆直的邊上，外面那一圈半透明的東西只是把它糊掉。模糊 ≠ 粗糙。
    ///
    /// 現在撕口是**實心的布**，只是外緣歪歪扭扭：布先縮進去一整個 <see cref="FuzzReach"/>，
    /// 撕口再長回來 0 到 <see cref="FuzzTorn"/> 之間 —— 所以輪廓有凹有凸，那一刀本身
    /// 就是歪的。散毛接在撕口外面、很淡、換一組亂數，負責翹出去的那幾根。
    /// </remarks>
    private const float FuzzTorn = 0.70f;
    /// <summary>撕口外緣還剩多少不透明度。整個 1.0 的話撕口會是一塊色塊、沒有薄的感覺。</summary>
    private const float FuzzTornTip = 0.80f;
    /// <summary>散毛根部的不透明度。</summary>
    private const float FuzzHair = 0.45f;
    /// <summary>纖維長度的偏斜。小於 1 ＝ 偏長，邊才不會大部分是凹的。</summary>
    private const float FuzzSkew = 0.70f;
    /// <summary>撕口／散毛比布身亮多少。見 <see cref="FiberTone"/>。</summary>
    private const float FuzzLift = 1.06f;
    private const float FuzzHairLift = 1.22f;
    private const float FuzzSheen = 0.05f;

    /// <summary>
    /// 橫過緞帶的那一點**收到多少光、什麼顏色的光**。
    /// <paramref name="u"/> 0 ＝ 受光側的邊、1 ＝ 背光側的邊。
    /// </summary>
    /// <remarks>
    /// 三盞燈各自上色再相加，最後才乘染料（<see cref="Cloth"/>）。這和「本色乘一個
    /// 純量」只差一步，但那一步就是材質像不像真的分水嶺 —— 乘純量的話色相從頭到尾
    /// 不動，只有明度在變，讀起來是塑膠。見 <see cref="FillLight"/>。
    ///
    /// **為什麼背光側還有第二盞。** 緞帶躺在一張米色的紙上，轉過去的那一頭接到的是
    /// 紙反彈回來的光。少了它，桶面從最亮處一路暗到底邊 —— 那讀起來是一塊帶漸層的
    /// 平面，不是一個圓身。「兩頭亮、中間一條暗」才是圓的。
    ///
    /// 倍率而不是往白色插值：難度色裡有紅有紫，往白插會洗成粉色；乘法只改亮度和色溫。
    /// </remarks>
    internal static Color Incoming(float u)
    {
        float key = Key(u);
        float b = (u - BounceAt) / BounceWidth;
        float bounce = BounceGain * Mathf.Exp(-b * b);
        return new Color(
            KeyLight.r * key + PaperLight.r * bounce + FillLight.r * Ambient,
            KeyLight.g * key + PaperLight.g * bounce + FillLight.g * Ambient,
            KeyLight.b * key + PaperLight.b * bounce + FillLight.b * Ambient, 1f);
    }

    /// <summary>主光打在這一點上的強度。見 <see cref="KeyFocus"/>。</summary>
    private static float Key(float u)
    {
        float n = Mathf.Cos((u - 0.5f) * Barrel + LightAngle);
        return n <= 0f ? 0f : DiffuseGain * Mathf.Pow(n, KeyFocus);
    }

    /// <summary>純量版：只要「這一點有多亮」的地方用（折痕的濃度、毛邊的包絡）。</summary>
    internal static float Shade(float u) => Luma(Incoming(u));

    private static float Luma(Color c) => c.r * 0.299f + c.g * 0.587f + c.b * 0.114f;

    /// <summary>
    /// 橫過緞帶的**光澤加絨面的粉**。要**加**在本色上面，不是乘。
    /// </summary>
    /// <remarks>
    /// **為什麼是加的、而且帶的是燈的顏色。** 乘出來的亮部和帶身同一個色相，那是
    /// 「一顆自己會發該色光的塑膠」；布面的反光發生在表面，帶的是燈的顏色 —— 紅緞帶
    /// 的亮部是暖白的，不是亮紅的。
    ///
    /// 順帶解決了夾色：乘法版的 1.24 倍會讓亮的難度色（黃、綠）在亮部撞到 1.0 被夾
    /// 平，於是最該凸起來的那一條反而是一片死白（和 [[hdr-bloom-pipeline]] 同一類）。
    /// </remarks>
    internal static float Sheen(float u)
    {
        float d = (u - SheenAt) / SheenWidth;
        return SheenGain * Mathf.Exp(-d * d)
             + Chalk * Mathf.Min(1f, Key(u) / DiffuseGain);
    }

    /// <summary>經線：每一條的邊界各自偏一點點。</summary>
    /// <remarks>
    /// 完全均勻的桶面讀起來是擠出來的塑膠管。真的布面有沿著長度的細紋，因為經線本來
    /// 就不齊 —— 棉紗比絲粗、撚得也不勻，所以這裡抖得比絲那一版明顯，但超過四五個
    /// 百分點就會變成髒。
    ///
    /// 抖動綁在**條的編號**上而不是 <paramref name="boundary"/> 對應的 u：條數會隨寬度
    /// 變（10～24 條），綁在 u 上的高頻波在條數少的那一邊會混疊成雜訊。綁編號的話相鄰
    /// 兩塊共用同一個邊界值，接縫一定連續。
    /// </remarks>
    private static float Weave(int boundary)
    {
        float h = Mathf.Sin(boundary * 12.9898f) * 43758.5453f;
        return 1f + WeaveDepth * (2f * (h - Mathf.Floor(h)) - 1f);
    }

    /// <summary>染料 × 收到的光 ＋ 燈色 × 光澤。</summary>
    private static Color Cloth(Color face, Color light, float gloss)
    {
        return new Color(
            Mathf.Clamp01(face.r * light.r + KeyLight.r * gloss),
            Mathf.Clamp01(face.g * light.g + KeyLight.g * gloss),
            Mathf.Clamp01(face.b * light.b + KeyLight.b * gloss),
            face.a);
    }

    /// <summary>金屬用的純量版：滾邊是一條銅線，它的明暗是自己調出來的一組倍率。</summary>
    /// <remarks>
    /// 金屬不跟著布的三盞燈走 —— 它幾乎全是鏡面，顏色由自己的色相決定（而且那一組
    /// 倍率是上一輪照著「一條圓的繩」調好的，拆掉重配沒有好處）。
    /// </remarks>
    private static Color Cloth(Color face, float body, float gloss)
        => Cloth(face, new Color(body, body, body, 1f), gloss);

    /// <summary>收到的光整體調暗（經線的不齊、沿向的衰減）。</summary>
    private static Color Dim(Color light, float k)
        => new Color(light.r * k, light.g * k, light.b * k, 1f);

    /// <summary>
    /// 沿著緞帶的衰減。<paramref name="s"/> 0 ＝ 起點那一頭、1 ＝ 末端。
    /// </summary>
    /// <remarks>
    /// 本體只衰減一成——這是「垂下去的那一頭離燈遠一點」，不是立體感的來源（立體
    /// 感在 <see cref="Shade"/>）。一成以上就會變成一條沿著緞帶的漸層，又把橫向的
    /// 圓身壓掉。
    ///
    /// 燕尾那一段先更暗（它垂在本體前面、自己擋住光），**最末端再亮回來**：真的緞帶
    /// 尾巴會翹起來迎著光。那一下回亮是「這一截不貼在卡片上」最便宜的線索。
    /// </remarks>
    internal static float Along(float s, float bodyEnd)
    {
        if (bodyEnd <= 0f) bodyEnd = 1f;
        if (s <= bodyEnd) return 1f - 0.10f * (s / bodyEnd);
        float at = 0.90f;
        float t = Mathf.Clamp01((s - bodyEnd) / Mathf.Max(0.0001f, 1f - bodyEnd));
        return at * (1f - 0.18f * t + 0.26f * t * t);
    }

    /// <summary>
    /// 這一條在 <paramref name="u"/> 處結束於沿向的哪裡（0~1）。V 口就是靠它切出來的。
    /// </summary>
    /// <remarks>
    /// V 口的尖端在中線、從**末端**往回咬 <c>notch</c>。寫成「從本體往下幾單位」的話
    /// 差一個正負號就變成尖端戳進本體裡，而那在小尺度上只看起來「尾巴怪怪的」，
    /// 不會讓人想到是符號錯了。
    /// </remarks>
    internal static float EndAlong(float u, float notchFraction)
    {
        // |u-0.5| = 0.5（兩側）→ 1.0；= 0（中線）→ 1 - notchFraction。
        float toEdge = Mathf.Abs(u - 0.5f) * 2f;
        return 1f - notchFraction * (1f - toEdge);
    }

    /// <summary>把整條緞帶放進 <paramref name="vh"/>。<paramref name="r"/> 是版面矩形。</summary>
    internal static void Build(VertexHelper vh, Rect r, Silk silk)
    {
        bool down = silk.flow == Flow.Down;
        if ((down ? r.height : r.width) < 12f || (down ? r.width : r.height) < 6f) return;

        // ── 毛邊要佔的地方，布先讓出來 ────────────────────────
        // 纖維長在布的外面，但**不能畫到版面矩形外面**：卡片上隨時可能多一層遮罩，
        // 而被切掉的毛邊會變成一條筆直的硬邊 —— 比沒有毛邊還糟（同 [[ui-soft-edges]]：
        // uGUI 沒有抗鋸齒，被切出來的那一條是真的硬）。所以布本身先縮進來一圈，
        // 毛剛好長到原本的邊界為止，整塊的外框一個像素都沒變。
        float fray = Mathf.Min(FuzzReach, (down ? r.width : r.height) * 0.09f);
        // 頭那一端是折進書裡的，不收 —— 收了會在摺線上露出一條背景。
        r = Inset(r, down, fray, silk.head == End.Fold ? 0f : fray,
            silk.tail == End.Fold ? 0f : fray);

        float length = down ? r.height : r.width;
        float breadth = down ? r.width : r.height;

        int columns = Mathf.Clamp(Mathf.RoundToInt(breadth / UnitsPerColumn),
            MinColumns, MaxColumns);

        // 燕尾：要有地方開才開。放不下就平切 —— 一個被壓到剩兩三單位的 V 口看起來
        // 只是末端髒了一塊（同 [[plate-slice-minimum]] 那種悄悄壓爛）。
        bool notched = silk.tail == End.Notch
            && silk.tailDepth > 6f && silk.notch > 2f
            && silk.tailDepth < length * 0.5f && silk.notch < silk.tailDepth;
        float bodyEnd = notched ? 1f - silk.tailDepth / length : 1f;
        float notchFraction = notched ? silk.notch / length : 0f;

        // ── 投影：先畫，才會在緞帶底下 ──────────────────────────
        // 同一個 Graphic 裡後畫的蓋在先畫的上面，所以投影一定要排在最前面。
        if (silk.shadow > 0.5f)
        {
            // **一塊位移過去的同形色塊就是「圖層特效」最明顯的招牌。** 兩層的版本在
            // 右下留下一道等寬的灰階梯，而 uGUI 沒有抗鋸齒（見 [[ui-soft-edges]]），
            // 那道硬邊會讀成「底下還壓著一塊深色的東西」，不是影子。
            //
            // 改成四層遞增的位移、每一層都很淡：疊起來靠近緞帶的地方濃、往外一圈一圈
            // 退掉，而每一層自己的硬邊都被下一層蓋住。累積的不透明度是 0.37 / 0.24 /
            // 0.12 / 0.03 —— 一條曲線，不是等高的階。
            for (int layer = ShadowLayers; layer >= 1; layer--)
            {
                float t = layer / (float)ShadowLayers;
                float spread = silk.shadow * (0.45f + 2.05f * t);
                float alpha = 0.17f * (1f - 0.80f * t * t);
                Silhouette(vh, r, silk, columns, notchFraction, spread,
                    new Color(0f, 0f, 0f, alpha));
            }
        }

        // ── 帶身 ＋ 燕尾：同一個迴圈 ────────────────────────────
        float pipe = breadth > silk.edgeWidth * 6f
            ? Mathf.Clamp01(silk.edgeWidth / breadth) : 0f;
        for (int i = 0; i < columns; i++)
        {
            float u0 = i / (float)columns;
            float u1 = (i + 1f) / columns;
            float e0 = EndAlong(u0, notchFraction);
            float e1 = EndAlong(u1, notchFraction);

            // 經線的抖動要同時乘在受光和高光上：只抖其中一個的話，細紋會在高光那
            // 一條上消失，於是最會被看的地方反而是唯一平的。
            float w0 = Weave(i);
            float w1 = Weave(i + 1);
            float head = Along(0f, bodyEnd);
            float t0 = Along(e0, bodyEnd);
            float t1 = Along(e1, bodyEnd);
            Color a = Cloth(silk.face, Dim(Incoming(u0), w0 * head), Sheen(u0) * w0 * head);
            Color b = Cloth(silk.face, Dim(Incoming(u1), w1 * head), Sheen(u1) * w1 * head);
            Color c = Cloth(silk.face, Dim(Incoming(u1), w1 * t1), Sheen(u1) * w1 * t1);
            Color d = Cloth(silk.face, Dim(Incoming(u0), w0 * t0), Sheen(u0) * w0 * t0);
            Quad(vh,
                At(r, down, 0f, u0), At(r, down, 0f, u1),
                At(r, down, e1, u1), At(r, down, e0, u0),
                a, b, c, d);
        }

        // ── V 口的切邊：剪開的那一道會迎光 ────────────────────────
        if (notched)
        {
            // 沿著 EndAlong 貼一條很窄的亮邊。跟著斜邊走，所以它在 V 的兩斜面上
            // 各自是一條線，不是一個三角形。
            float lipAlong = Mathf.Min(3.0f, silk.notch * 0.22f) / length;
            for (int i = 0; i < columns; i++)
            {
                float u0 = i / (float)columns;
                float u1 = (i + 1f) / columns;
                float e0 = EndAlong(u0, notchFraction);
                float e1 = EndAlong(u1, notchFraction);
                // 切邊跟著橫向受光走，只是更亮：寫死一個亮度的話，剪口在背光側會
                // 比它旁邊的布還亮，看起來像是鑲了一圈白框。
                float um = (u0 + u1) * 0.5f;
                Color lip = Cloth(silk.face, Dim(Incoming(um), 1.12f), Sheen(um) + 0.16f);
                Color fade = Cloth(silk.face, Incoming(um), Sheen(um));
                fade.a = 0f;
                Quad(vh,
                    At(r, down, e0 - lipAlong, u0), At(r, down, e1 - lipAlong, u1),
                    At(r, down, e1, u1), At(r, down, e0, u0),
                    fade, fade, lip, lip);
            }
        }

        // ── 兩道滾邊 ────────────────────────────────────────────
        if (pipe > 0f)
        {
            // 受光側：外半轉開了所以暗、頂上最亮、內半收進布裡。三個值 ＝ 兩條，
            // 一條金色畫不出圓的繩（見 [[tmp-metal-text]] 的描邊兩層）。
            //
            // 繩頂那一下帶**自己的**高光。只給亮度的話，滾邊的最亮處（本色 × 1.28）
            // 比帶身的光澤還暗，於是整條金線正好在最該看見它的地方消失 —— 讀起來像
            // 是鑲邊只鑲了下半截。
            Pipe(vh, r, down, 0f, pipe * 0.5f, silk.edge, 0.66f, 0f, 1.12f, 0.30f,
                notchFraction);
            Pipe(vh, r, down, pipe * 0.5f, pipe, silk.edge, 1.12f, 0.30f, 0.90f, 0.05f,
                notchFraction);
            // 背光側：整條在暗處，外半最暗。**要比它旁邊的布還暗**：滾邊的本色
            // （Dim() ＝ 難度色 × 0.70）比帶身（× 0.60）亮，照受光側那組倍率給的話
            // 背光邊會冒出一條比布亮的細線 —— 那讀起來是一圈描邊，不是一條轉過去的
            // 繩。留一點點高光，否則它又會黑成另一種描邊。
            Pipe(vh, r, down, 1f - pipe, 1f - pipe * 0.5f, silk.edge, 0.52f, 0.03f,
                0.40f, 0.015f, notchFraction);
            Pipe(vh, r, down, 1f - pipe * 0.5f, 1f, silk.edge, 0.40f, 0.015f, 0.30f, 0f,
                notchFraction);
        }

        // ── 毛邊：最後畫 ────────────────────────────────────────
        // 排在滾邊後面，纖維的根部才壓得到滾邊的外緣。先畫的話滾邊會把根切齊，
        // 於是毛看起來是「貼在一條直線外面」的一排鬚，不是從布裡長出來的。
        Fuzz(vh, r, silk, down, length, fray, columns, notchFraction, bodyEnd);

        // ── 折入端：壓一道暗，讓它看起來是壓在底下不是斷在這裡 ──────
        if (silk.head == End.Fold && silk.foldDepth > 1f)
        {
            float fold = Mathf.Min(silk.foldDepth, length * 0.25f) / length;
            for (int i = 0; i < columns; i++)
            {
                float u0 = i / (float)columns;
                float u1 = (i + 1f) / columns;
                // 暗的濃度照橫向受光走：光澤那一片底下也要跟著暗，不然折痕會在
                // 亮部上斷掉。
                //
                // 2026-12-10：預覽上這一排曾經出現「二十四條從上緣垂下來的暗線」，
                // 一度以為是這裡的問題。**不是**，是離線光柵器把共用邊的像素算給了
                // 兩邊，半透明的黑疊了兩次（見 preview.py 的 edge_bias）。GPU 用的
                // 是 top-left 規則，不會這樣。改這裡等於照著預覽的錯去改真的東西。
                Color near0 = Dark(0.34f * Mathf.Clamp01(Shade(u0)));
                Color near1 = Dark(0.34f * Mathf.Clamp01(Shade(u1)));
                Color gone0 = near0; gone0.a = 0f;
                Color gone1 = near1; gone1.a = 0f;
                Quad(vh,
                    At(r, down, 0f, u0), At(r, down, 0f, u1),
                    At(r, down, fold, u1), At(r, down, fold, u0),
                    near0, near1, gone1, gone0);
            }
            // 折痕本身：最上面一條細的亮線 ＝ 布翻過去的那道摺。
            float crease = Mathf.Min(1.6f, length * 0.01f) / length;
            Quad(vh,
                At(r, down, 0f, 0f), At(r, down, 0f, 1f),
                At(r, down, crease, 1f), At(r, down, crease, 0f),
                Tone(silk.tint, 0.9f), Tone(silk.tint, 0.5f),
                Clear(silk.tint), Clear(silk.tint));
        }
    }

    /// <summary>版面矩形縮一圈，讓出毛邊要長的地方。</summary>
    private static Rect Inset(Rect r, bool down, float side, float head, float tail)
    {
        if (down)
            return new Rect(r.xMin + side, r.yMin + tail,
                r.width - side * 2f, r.height - head - tail);
        return new Rect(r.xMin + head, r.yMin + side,
            r.width - head - tail, r.height - side * 2f);
    }

    /// <summary>
    /// 毛邊：裁開的邊上翹出長短不一的纖維。
    /// </summary>
    /// <remarks>
    /// **棉和絲真正看得出來的地方是邊，不是面。** 緞面的裁口是乾淨的一刀，棉的短纖維
    /// 會鬆出來 —— 所以布面要平滑（第一版把織紋鋪滿整面是錯的），粗的只有兩道長邊
    /// 和尾端那一刀。
    ///
    /// **纖維比布身亮。** 它們翹離布面、四面受光，而且背後沒有東西擋 —— 所以毛邊讀
    /// 起來是淺淺發白的一圈。做成比布身暗的話會讀成一圈髒或一圈描邊。
    ///
    /// **長度要綁在「邊界」上，不是「段」上。** 綁在段上的話相鄰兩段各有各的外緣，
    /// 外輪廓是一排等寬的矩形 ＝ 梳子；綁邊界的話相鄰兩段共用同一個長度，外輪廓是
    /// 一條連續的折線 ＝ 毛。這和 <see cref="Weave"/> 是同一個理由。
    /// </remarks>
    private static void Fuzz(VertexHelper vh, Rect r, Silk silk, bool down,
        float length, float reach, int columns, float notchFraction, float bodyEnd)
    {
        if (reach < 0.4f) return;

        // ── 兩道長邊 ──
        // EndAlong(0) ＝ EndAlong(1) ＝ 1，所以長邊一路走到底，不必閃 V 口。
        Vector2 outLow = down ? new Vector2(-1f, 0f) : new Vector2(0f, 1f);
        Vector2 outHigh = down ? new Vector2(1f, 0f) : new Vector2(0f, -1f);
        Color tornLow = FiberTone(silk.face, 0f, FuzzLift);
        Color hairLow = FiberTone(silk.face, 0f, FuzzHairLift);
        Color tornHigh = FiberTone(silk.face, 1f, FuzzLift);
        Color hairHigh = FiberTone(silk.face, 1f, FuzzHairLift);
        int rows = Mathf.Clamp(Mathf.RoundToInt(length / FuzzPitch), 6, 200);
        for (int k = 0; k < rows; k++)
        {
            float s0 = k / (float)rows;
            float s1 = (k + 1f) / rows;
            float d0 = Along(s0, bodyEnd);
            float d1 = Along(s1, bodyEnd);
            Strand(vh, At(r, down, s0, 0f), At(r, down, s1, 0f), outLow, reach,
                tornLow, hairLow,
                Fiber(k, 11), Fiber(k + 1, 11), Fiber(k, 29), Fiber(k + 1, 29), d0, d1);
            Strand(vh, At(r, down, s0, 1f), At(r, down, s1, 1f), outHigh, reach,
                tornHigh, hairHigh,
                Fiber(k, 53), Fiber(k + 1, 53), Fiber(k, 71), Fiber(k + 1, 71), d0, d1);
        }

        // ── 尾端那一刀（含燕尾的兩道斜邊）──
        if (silk.tail == End.Fold) return;
        Vector2 outTail = down ? new Vector2(0f, -1f) : new Vector2(1f, 0f);
        for (int i = 0; i < columns; i++)
        {
            float u0 = i / (float)columns;
            float u1 = (i + 1f) / columns;
            float e0 = EndAlong(u0, notchFraction);
            float e1 = EndAlong(u1, notchFraction);
            // 顏色照橫斷面走：尾端的毛在背光側也要跟著暗，否則 V 口會鑲上一圈等亮的白。
            float um = (u0 + u1) * 0.5f;
            float fade = Along((e0 + e1) * 0.5f, bodyEnd);
            Strand(vh, At(r, down, e0, u0), At(r, down, e1, u1), outTail, reach,
                FiberTone(silk.face, um, FuzzLift),
                FiberTone(silk.face, um, FuzzHairLift),
                Fiber(i, 97), Fiber(i + 1, 97), Fiber(i, 131), Fiber(i + 1, 131),
                fade, fade);
        }
    }

    /// <summary>一段毛邊：裡面是撕口（實心）、外面是散毛（很淡）。</summary>
    private static void Strand(VertexHelper vh, Vector2 p0, Vector2 p1, Vector2 dir,
        float reach, Color torn, Color hair,
        float len0, float len1, float stray0, float stray1, float fade0, float fade1)
    {
        // 偏長：均勻分布的話一半以上的邊是凹進去的，整條會看起來比實際瘦一圈。
        float t0 = reach * FuzzTorn * Mathf.Pow(len0, FuzzSkew) * fade0;
        float t1 = reach * FuzzTorn * Mathf.Pow(len1, FuzzSkew) * fade1;
        Layer(vh, p0, p1, p0 + dir * t0, p1 + dir * t1, torn, 1f, 1f, FuzzTornTip);

        float h0 = t0 + reach * (1f - FuzzTorn) * stray0 * fade0;
        float h1 = t1 + reach * (1f - FuzzTorn) * stray1 * fade1;
        Layer(vh, p0 + dir * t0, p1 + dir * t1, p0 + dir * h0, p1 + dir * h1,
            hair, FuzzHair * stray0, FuzzHair * stray1, 0f);
    }

    /// <summary>毛邊的一層：內緣兩點、外緣兩點，不透明度從內往外收。</summary>
    private static void Layer(VertexHelper vh, Vector2 in0, Vector2 in1,
        Vector2 out0, Vector2 out1, Color tone, float a0, float a1, float tipRatio)
    {
        Color near0 = tone, near1 = tone, far0 = tone, far1 = tone;
        near0.a = a0; near1.a = a1;
        far0.a = a0 * tipRatio; far1.a = a1 * tipRatio;
        Quad(vh, in0, in1, out1, out0, near0, near1, far1, far0);
    }

    /// <summary>纖維的顏色。</summary>
    /// <remarks>
    /// 乘亮不是往白插：難度色裡有紅有紫，往白插會洗成粉色（同 <see cref="Shade"/>）。
    /// 另外多給一點 <see cref="Sheen"/> —— 鬆掉的纖維是圓的，各個角度都有一面迎著燈。
    /// </remarks>
    private static Color FiberTone(Color face, float u, float lift)
    {
        Color c = Cloth(face, Dim(Incoming(u), lift), Sheen(u) + FuzzSheen);
        c.a = 1f;
        return c;
    }

    /// <summary>第 <paramref name="k"/> 根纖維的隨機數（0~1）。</summary>
    private static float Fiber(int k, int salt)
    {
        float h = Mathf.Sin(k * 12.9898f + salt * 78.233f) * 43758.5453f;
        return h - Mathf.Floor(h);
    }

    /// <summary>整條的輪廓，單色。投影用。</summary>
    private static void Silhouette(VertexHelper vh, Rect r, Silk silk, int columns,
        float notchFraction, float offset, Color colour)
    {
        bool down = silk.flow == Flow.Down;
        // 光從左上來，所以影子往右下。兩個方向都一樣：影子是螢幕空間的事，
        // 不是緞帶自己的方向的事。
        var shift = new Vector2(offset, -offset);
        for (int i = 0; i < columns; i++)
        {
            float u0 = i / (float)columns;
            float u1 = (i + 1f) / columns;
            float e0 = EndAlong(u0, notchFraction);
            float e1 = EndAlong(u1, notchFraction);
            Quad(vh,
                At(r, down, 0f, u0) + shift, At(r, down, 0f, u1) + shift,
                At(r, down, e1, u1) + shift, At(r, down, e0, u0) + shift,
                colour, colour, colour, colour);
        }
    }

    /// <summary>
    /// 滾邊的一條：從 <paramref name="u0"/> 到 <paramref name="u1"/>，兩端各一組
    /// 「本色倍率＋高光」。
    /// </summary>
    private static void Pipe(VertexHelper vh, Rect r, bool down, float u0, float u1,
        Color gold, float k0, float g0, float k1, float g1, float notchFraction)
    {
        float e0 = EndAlong(u0, notchFraction);
        float e1 = EndAlong(u1, notchFraction);
        Color a = Cloth(gold, k0, g0);
        Color b = Cloth(gold, k1, g1);
        // 滾邊順著長度也收一點，和帶身同一條衰減，否則金線會比布還平。
        Color c = Cloth(gold, k1 * 0.90f, g1 * 0.90f);
        Color d = Cloth(gold, k0 * 0.90f, g0 * 0.90f);
        Quad(vh,
            At(r, down, 0f, u0), At(r, down, 0f, u1),
            At(r, down, e1, u1), At(r, down, e0, u0),
            a, b, c, d);
    }

    /// <summary>把「沿向 s、橫向 u」換成版面座標。</summary>
    /// <remarks>
    /// 兩個 <see cref="Flow"/> 的差別全部收在這裡：受光側永遠是 u＝0，而那一側
    /// 垂的時候是左邊、躺的時候是上邊 —— 光從左上來，兩者都對。
    /// </remarks>
    private static Vector2 At(Rect r, bool down, float s, float u)
    {
        if (down) return new Vector2(r.xMin + u * r.width, r.yMax - s * r.height);
        return new Vector2(r.xMin + s * r.width, r.yMax - u * r.height);
    }

    private static Color Tone(Color colour, float k)
    {
        return new Color(Mathf.Clamp01(colour.r * k), Mathf.Clamp01(colour.g * k),
            Mathf.Clamp01(colour.b * k), colour.a);
    }

    private static Color Dark(float alpha)
    {
        return new Color(0.04f, 0.02f, 0.03f, Mathf.Clamp01(alpha));
    }

    private static Color Clear(Color colour)
    {
        return new Color(colour.r, colour.g, colour.b, 0f);
    }

    private static void Quad(VertexHelper vh, Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3,
        Color c0, Color c1, Color c2, Color c3)
    {
        int at = vh.currentVertCount;
        Add(vh, p0, c0);
        Add(vh, p1, c1);
        Add(vh, p2, c2);
        Add(vh, p3, c3);
        vh.AddTriangle(at, at + 1, at + 2);
        vh.AddTriangle(at, at + 2, at + 3);
    }

    private static void Add(VertexHelper vh, Vector2 position, Color colour)
    {
        UIVertex vertex = UIVertex.simpleVert;
        vertex.position = position;
        vertex.color = colour;
        vh.AddVert(vertex);
    }
}
