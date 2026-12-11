using System;
using System.Collections.Generic;
using Judgment;
using UnityEngine;

namespace Effects
{
    /// <summary>
    /// 判定線的反應。**彈了什麼，線就做什麼** —— 一種音符一種記號。
    /// </summary>
    /// <remarks>
    /// **為什麼要這個。** 判定線原本就有反應 —— <see cref="JudgmentLineGlow"/>
    /// 每一次打擊、每一條拍子線都會把整條線的 <c>_EmissionColor</c> 閃一下。問題是
    /// <c>TriggerGlow()</c> 連鍵道參數都沒有：不管打第 3 格還是第 25 格，整條線
    /// 一模一樣地亮。**一個每次都一樣的反應不帶任何資訊**，眼睛幾幀之內就會把它
    /// 當成背景過濾掉；而它偏偏又很亮（shader 的 <c>_PulseStrength</c> 是 3.5，
    /// 拍子那一下的強度是 1.35，乘起來 4.7），所以過濾不掉的時候就是廉價的閃爍。
    /// 兩條路徑都已經不叫它了。
    ///
    /// **第一版（2026-11-13）只補了一半。** 那一版讓反應有了位置：打到的那一格
    /// 掀一束往兩側跑開的光線，高度是力度、顏色是判定。那是對的，而且留著沒有動。
    /// 但它只有**一種**形狀 —— 長押、斷奏、滑奏、普通音符全部長一樣，差別只在
    /// 高度曲線。做成同一種形狀的不同大小，眼睛讀到的就是「同一件事」。
    ///
    /// **所以現在是四種記號，不是五條高度曲線。**（離線預覽
    /// <c>tools/preview_judgment_line.py</c> 的第一版就是五條曲線，畫出來一看
    /// 就知道不行 —— 那是同一束光線的五個大小。）
    ///
    /// | 反應 | 記號 | 它在講的事 |
    /// |---|---|---|
    /// | 擊鍵 | 往兩側跑開的**光線束** | 位置、力度 |
    /// | 長押 | 判定線被**舉起來一小段**，按著就不落 | 這個鍵還按著 |
    /// | 斷奏 | 一根**孤立的針**，撐住再硬收 | 這一顆是切斷的 |
    /// | 滑奏 | 光線束整排往行進方向**倒**、掃過去 | 這是一段橫的範圍 |
    /// | 拍點 | 整條線呼出一圈**會脹會縮的光暈** | 樂曲的脈搏 |
    ///
    /// 四種記號共用一層**連續的薄光**當床，所以它們屬於同一個世界而不是四個外掛；
    /// 而且共用一份網格、一個材質，同時幾個都是一次繪製 —— 加法混合最實際的
    /// 干擾形式就是一堆東西疊成一片白，而那是靠「只有一份網格」擋掉的。
    ///
    /// **為什麼是幾何不是亮度。** 亮度閃一下正是上面那個已經證明會變壁紙的做法。
    /// 畫面上現在所有東西講的都是「光」—— 力度色場、導引線、魔法陣、光柱、踏板的
    /// 光牆 —— **沒有任何一個在講「形狀」**。那個頻道是空的，這是它不和別人打架
    /// 最硬的保證。
    /// </remarks>
    [DefaultExecutionOrder(600)]
    public sealed class JudgmentLineWave : MonoBehaviour
    {
        /// <summary>同時最多幾個反應。超過就丟掉最舊的（長押最後才丟）。</summary>
        private const int Capacity = 32;

        // ───────────────────────────── 共用 ─────────────────────────────

        /// <summary>一格鍵道站幾根光線。</summary>
        private const int RaysPerLane = 3;

        /// <summary>一根光線多寬，以鍵道寬為單位。</summary>
        /// <remarks>
        /// 上限是間距（1/3 格 = 1.25 世界單位）：貼到那個數字相鄰兩根就黏成一片，
        /// 變回土堆了。0.17 格 ≈ 0.64 世界單位，**佔空比約一半** —— 看得出是
        /// 一根一根的，但每一根有足夠的實體。
        ///
        /// 試過 0.07（佔空比 21%），太細了：讀起來是一排針而不是光。
        /// 0.24（72%）則反過來，和弦的時候整排糊成一塊，數不出按了幾顆。
        /// </remarks>
        private const float RayWidthLanes = 0.17f;

        /// <summary>每一根高度的隨機下限（上限是 1）。</summary>
        /// <remarks>
        /// 固定的偽亂數，不是每幀重擲 —— 重擲的話整束光線會在原地發抖。
        /// 沒有這個抖動，一束等高的光線讀起來是一把梳子。
        /// </remarks>
        private const float RayJitter = 0.52f;

        /// <summary>光線之間那層薄光有多高，相對於光線本身。</summary>
        /// <remarks>
        /// **光線不能站在全黑上面。** 一根一根孤立的亮條讀起來是一排物件；
        /// 它們之間墊一層連續的薄光之後，整束才是「一片光，裡面有比較亮的幾道」。
        /// 薄光用的是**同一條包絡**，只是矮、而且不帶每根各自的抖動（抖動是用來
        /// 分出一根一根的，薄光要的正好相反：連續）。
        /// </remarks>
        private const float HazeHeight = 0.38f;

        /// <summary>那層薄光有多淡，相對於光線。</summary>
        private const float HazeAlpha = 0.46f;

        /// <summary>薄光的取樣密度：每個光線間距切幾段。</summary>
        /// <remarks>
        /// 薄光是連續的，所以它的取樣要比光線密 —— 照光線的間距（1/3 格）取樣的話，
        /// 一個波峰只分到 2.7 個點，畫出來的是折線不是霧。
        /// </remarks>
        private const int HazePerPitch = 3;

        /// <summary>光線往外倒多少，相對於它自己的高度。</summary>
        private const float RayLean = 0.26f;

        /// <summary>一道滿強度的反應有多高，佔軌道寬的比例。</summary>
        /// <remarks>
        /// **這裡用軌道寬是對的**，而踏板光暈那裡用軌道寬是錯的 —— 差別在軸。
        /// 那邊量的是沿軌道（世界 z）的距離，被透視壓成約 12 px/世界單位；
        /// 這裡量的是站起來的高度（世界 y），在畫面上約 27 px/世界單位，和橫向的
        /// 30 px 同一個量級。所以橫向的尺在這一軸上可以直接用。
        ///
        /// 0.042 × 105 ≈ 4.4 個世界單位。走到這個數字之前試過兩版，都太矮：
        /// * 0.014（高 1.5、波峰寬 4.7，比例 1:3）—— 低矮的土丘，不是撞擊。
        /// * 0.020 配 0.11 格的線寬 —— 高度只有間距的 1.6 倍，一把小梳子。
        /// **光線要像光線，高度對寬度的比例是關鍵**：現在是 4.4 比 0.26，約 17:1。
        /// </remarks>
        private const float PeakShare = 0.042f;

        /// <summary>和弦疊加後的上限，相對於 <see cref="PeakShare"/>。</summary>
        /// <remarks>
        /// 八顆同時打，疊加會把整條線掀起來。夾的時機是**疊加之後**，不是每一道
        /// 各自夾 —— 各自夾的話和弦和單音長得一模一樣，那就白疊了。
        /// 夾法要在一道以內完全不作用（單音必須剛好是 PeakShare，不能被軟夾縮水），
        /// 超過之後才指數地收斂。
        /// </remarks>
        private const float ChordCeiling = 1.8f;

        // ─────────────────────────── 擊鍵（既有） ───────────────────────────

        /// <summary>波峰每秒跑多遠，佔軌道寬的比例。</summary>
        /// <remarks>
        /// **這個值是算出來的，不是調出來的。** 判定光柱的 riseDuration 是
        /// 0.055 秒，而光柱無條件蓋在波上面（Overlay + ZTest Always）。所以波峰
        /// 必須在 55 毫秒內離開光柱底部所佔的範圍，否則它整個生命裡最亮的那一段
        /// 完全不會被看到。
        ///
        /// 要清掉的距離 = 光柱半寬（半格鍵道，1.88）+ 波峰半寬
        /// （<see cref="CrestShare"/> 的一半，1.68）≈ 3.6 世界單位。
        /// 3.6 / 0.055 ≈ 65 單位/秒 ≈ 軌道寬的 0.62。
        ///
        /// 改 riseDuration 或 CrestShare 的話這個數字要重算。
        /// </remarks>
        private const float SpeedShare = 0.62f;

        /// <summary>波峰本身有多寬，佔軌道寬的比例。</summary>
        /// <remarks>
        /// 0.032 × 105 ≈ 3.4，約 **0.9 格鍵道** —— 要比鍵道間距窄。
        /// 先前的 0.045（1.26 格）比間距還寬，於是和弦的每一顆會互相糊成一條
        /// 長堤；收到 0.9 格之後五顆和弦畫出來是**五個分得開的鼓包**，
        /// 玩家數得出來剛剛按了幾顆。
        /// </remarks>
        private const float CrestShare = 0.032f;

        /// <summary>往外跑多遠就剩一半高，佔軌道寬的比例。</summary>
        private const float SpreadShare = 0.22f;

        /// <summary>一道擊鍵活多久。</summary>
        private const float LifeSeconds = 0.42f;

        // ────────────────────── 長押：被舉起來的一小段線 ──────────────────────

        /// <summary>被舉多高，相對於一道滿的擊鍵。</summary>
        /// <remarks>
        /// 比擊鍵矮是刻意的：它會在畫面上待著（曲庫實測長押中位數 422 ms、
        /// 第 90 百分位 1.3 秒、最長 13.3 秒），而擊鍵 0.42 秒就沒了。
        /// 一個常駐的東西和一個瞬間的東西一樣高，常駐的那個就會變成主角。
        /// </remarks>
        private const float SustainAmp = 0.72f;

        /// <summary>舉起來那一段的平頂有多寬（半寬，鍵道為單位）。</summary>
        private const float SustainInnerLanes = 0.46f;

        /// <summary>平頂兩側再化開多寬（鍵道為單位）。</summary>
        private const float SustainShoulderLanes = 0.40f;

        private const float SustainAttack = 0.045f;

        /// <summary>按下去先衝過頭多少，再坐回去。</summary>
        private const float SustainOvershoot = 0.26f;

        /// <summary>坐定之後很慢地呼吸，週期與深度。</summary>
        /// <remarks>一塊完全不動的光板讀起來是貼圖，不是正在發生的事。</remarks>
        private const float SustainBreathPeriod = 0.90f;
        private const float SustainBreathDepth = 0.08f;

        /// <summary>放開的時候往上彈多少、彈多久。</summary>
        /// <remarks>
        /// **放開不往下凹。** 往下是失誤的語彙（<c>Strike</c> 的 Miss 是 -0.34），
        /// 而放開長押是做對了事情。彈一下再落回去讀起來是「光被放掉了」。
        /// </remarks>
        private const float SustainFlick = 1.38f;
        private const float SustainFlickSeconds = 0.045f;
        private const float SustainRelease = 0.15f;

        /// <summary>舉起來那一段有多厚（世界單位）。</summary>
        /// <remarks>和判定線自己的厚度同一個量級 —— 它就是那條線的一小段。</remarks>
        private const float SegmentThick = 0.46f;
        private const float SegmentAlpha = 0.95f;

        /// <summary>從舉起來那一段往下垂的光有多濃、比光帶窄多少。</summary>
        /// <remarks>
        /// 薄光那一層是從線往上淡掉的，所以**緊貼著光帶底下的那一塊反而是暗的**，
        /// 兩個東西就斷開了，光帶看起來是浮在空中的一顆藥片。這一片把它接回去。
        /// 0.44 試過，太濃 —— 連同光帶一起糊成一個橢圓光團，反而更不像「一段線」。
        /// </remarks>
        private const float SegmentHang = 0.15f;
        private const float SegmentHangWidth = 0.72f;

        /// <summary>長押最多撐多久就自己收掉（保險）。</summary>
        /// <remarks>
        /// 正常是 <see cref="NoteController.HoldFinished"/> 來關。但有幾條路會讓
        /// 那個事件永遠不來（換場景、物件被回收、<c>OnHoldEnd</c> 前面那個
        /// <c>isJudged</c> 提早 return），而一段永遠舉著的光會一直掛在畫面上。
        /// 所以開的時候就先算好一個期限：音符自己的長度 + 這個寬限。
        /// </remarks>
        private const float SustainGrace = 1.0f;
        private const float SustainMaxSeconds = 20f;

        // ─────────────────────── 斷奏：一根孤立的針 ───────────────────────

        /// <summary>針有多高，相對於一道滿的擊鍵。</summary>
        private const float SpikeAmp = 1.90f;

        /// <summary>針有多細（鍵道為單位）。</summary>
        /// <remarks>0.075 格 ≈ 0.28 世界單位，比一根光線還細。細才讀成針。</remarks>
        private const float SpikeWidthLanes = 0.075f;

        /// <summary>撐住多久、花多久硬收掉。</summary>
        /// <remarks>
        /// **斷奏的記號是「被切掉」，不是「淡掉」。** 第一版用 exp(-age/0.045)
        /// 衰減，畫出來就是一顆比較小的普通音符 —— 那正是要避開的。撐住 62 ms
        /// 再用 28 ms 收乾淨，眼睛收到的是「光被關掉」。
        /// </remarks>
        private const float SpikeHold = 0.062f;
        private const float SpikeCut = 0.090f;

        /// <summary>收掉之後補一記多小的回聲（鍵彈回來）。</summary>
        private const float SpikeEcho = 0.26f;
        private const float SpikeLife = 0.17f;

        /// <summary>針腳下那一團薄光佔它的幾成。</summary>
        private const float SpikeBed = 0.34f;

        // ───────────────────────────── 滑奏 ─────────────────────────────

        private const float DragAmp = 0.92f;

        /// <summary>從一端掃到另一端要多久。</summary>
        private const float DragTravel = 0.22f;

        /// <summary>掃過的那一段留下多矮的帶子。</summary>
        private const float DragTrail = 0.50f;
        private const float DragLife = 0.44f;

        /// <summary>光線往行進方向倒的倍率（相對於一般的往外倒）。</summary>
        /// <remarks>
        /// 滑奏的光線**整排往同一邊倒**，不是從源頭往兩側倒：倒的方向就是
        /// 「它往哪裡去」，那是這個反應唯一能比擊鍵多講的事。
        /// </remarks>
        private const float DragLeanBoost = 1.4f;

        // ───────────────────────── 拍點：呼吸的光暈 ─────────────────────────

        /// <summary>呼吸把薄光的床抬多高，相對於一道滿的擊鍵。</summary>
        private const float BreathAmp = 0.22f;
        private const float BreathLife = 0.34f;

        /// <summary>光暈最薄／最厚時的半厚（世界單位），以及它的濃度。</summary>
        /// <remarks>
        /// **變的是厚度，不只是亮度。** 亮度自己變正是原本那個白閃；一圈會脹會縮
        /// 的光暈才讀得出是「呼吸」。而且它是對稱地起、對稱地落（sin 的半個週期），
        /// 閃則是瞬間衝到頂再衰減 —— 那個不對稱就是「廉價」的來源。
        /// </remarks>
        private const float BreathAuraMin = 0.55f;
        private const float BreathAuraMax = 1.65f;
        private const float BreathAuraAlpha = 0.50f;

        /// <summary>這段時間內只收一個呼吸。</summary>
        private const float BreathDedupe = 0.06f;

        // ──────────── 被按到的那一下：判定附近的凹陷和震動 ────────────
        //
        // 上面那四種記號都是「線上面多了一個東西」。這一個不是：它動的是**線本身**
        // ——被打到的那一點往下陷一下，在陷下去的位置抖幾下，然後彈回來。
        //
        // 它和別人都不衝突，因為它佔的是第三個頻道：記號佔形狀、顏色佔判定、
        // 高度佔力度，而**抖的快慢佔音高**——判定線到目前為止一個字都沒提過音高。
        //
        // 2026-12-04 使用者：「我指的是判定附近抖，有種被按到震動的感覺」。
        // 所以這一版有兩件事和「一條被撥過的弦」不同：
        //
        // 1. **範圍是局部的。** 空間衰減從 exp(-d/reach) 改成**高斯**
        //    exp(-(d/reach)²)。指數的尾巴拖得太遠，讀起來是整條線在波動；
        //    高斯在 2 倍 reach 外就只剩 1.8%，所以凹陷收得乾淨。
        // 2. **主要的動作是往下陷，不是來回盪。** 加了一個不對稱的
        //    「按下去」包絡：快速陷下去、停一下、慢慢彈回來，震動疊在它上面。
        //    純正弦在 60 毫秒就已經盪到線上面去了，那是「彈跳」不是「被按到」。

        /// <summary>滿力度時陷多深，佔一道滿擊鍵高度的比例。</summary>
        /// <remarks>
        /// 0.065 × 4.41 ≈ 0.287 世界單位 ≈ **8.1 個畫面像素**（縱向約 27 px/
        /// 世界單位）。線本身在畫面上約 12 px 厚，所以最深的時候陷掉它自己厚度的
        /// **三分之二**。
        ///
        /// **這個數字是使用者挑的，不是算出來的。** 第一版 2.9 px、第二版 4.5 px
        /// 他都說「看不出來」。原因不只是淺：打擊的光柱就在同一個 x，從線往上
        /// 71 px 高、約一格鍵道寬，凹陷最深的地方正好藏在它腳邊。所以要嘛深到
        /// 光柱壓不住、要嘛寬到肩膀露出來，最後兩個都做了（見
        /// <see cref="TremorReachLanesLow"/>）。判斷「看不看得出來」只能看**會動的**
        /// 預覽（`preview_judgment_rail.py --anim`）—— 靜止的影格在 4 px 這個尺度
        /// 上完全沒有參考價值，眼睛對運動的敏感度遠高於對位移的敏感度。
        ///
        /// **判定完全不受影響**：動的是網格的頂點，不是 transform。音符的落點、
        /// 拍子線的收束、所有讀 `JudgmentLine.transform.position` 的東西都照舊。
        /// </remarks>
        private const float TremorShare = 0.065f;

        /// <summary>弱音也要看得見：振幅只壓到這個比例，不照力度一路到 0。</summary>
        private const float TremorSoftFloor = 0.50f;

        /// <summary>「按下去」和「震動」各佔振幅的多少。</summary>
        /// <remarks>
        /// 按下去要壓過震動，否則讀起來是線在彈跳。兩個加起來的峰值用
        /// <see cref="PressPeakNorm"/> 校成 1.0 上下，所以
        /// <see cref="TremorShare"/> 算出來的數字就是**實際最深的位移**，
        /// <see cref="TremorCeiling"/> 的「2.2 倍」也才是「兩下半的深度」。
        /// </remarks>
        private const float PressWeight = 0.70f;
        private const float ShudderWeight = 0.40f;

        /// <summary>陷下去多快、彈回來多慢（秒）。</summary>
        /// <remarks>
        /// 12 毫秒陷到底、105 毫秒的回彈時間常數。這個不對稱就是「被按到」的全部：
        /// 對稱的話就只是振盪。峰值出現在 a·ln(1+r/a) ≈ **27 毫秒**。
        /// </remarks>
        private const float PressAttack = 0.012f;
        private const float PressRelease = 0.105f;

        /// <summary>按下去那條包絡自己的峰值的倒數（1 / 0.6920）。</summary>
        /// <remarks>a 或 r 改了這個要跟著改，不然 TremorShare 就不是實際深度了。</remarks>
        private const float PressPeakNorm = 1.4452f;

        /// <summary>最低和最高音抖多快（赫茲）。</summary>
        /// <remarks>
        /// **上限是幀率訂的，不是好看訂的。** 60 fps 下 11 Hz 是一個週期 5.5 幀，
        /// 再快就開始混疊，抖動會變成沒有規律的跳動。真正的鋼琴弦是 27～4186 Hz，
        /// 本來就不可能照搬；這裡要的是「低音抖得慢、高音抖得快」這個關係讀得出來，
        /// 2.4 倍的差距夠了。
        /// </remarks>
        private const float TremorHzLow = 4.5f;
        private const float TremorHzHigh = 11f;

        /// <summary>凹陷往兩側多寬就剩 1/e（鍵道為單位，高斯的 σ）。</summary>
        /// <remarks>
        /// **這是「判定附近」那四個字的實作，寬度由使用者挑定。** 1.9 格的高斯在
        /// 2 格外剩 33%、3 格外剩 8%、4 格外剩 1.2%，所以看得見的凹陷是 ±3 格
        /// （低音）到 ±2 格（高音）—— 全線 28 格的一成多，還是「附近」。
        ///
        /// **寬度不只是美觀，是可見性。** 打擊的光柱約一格鍵道寬，蓋住凹陷最深的
        /// 地方；只有兩側的肩膀露在光柱外面，所以肩膀必須伸到光柱以外。收到 0.95 格
        /// 那一版整個凹陷都在光柱底下，等於白做。
        ///
        /// 低音是長弦，陷下去的範圍寬一點；高音就在原地。
        /// </remarks>
        private const float TremorReachLanesLow = 1.90f;
        private const float TremorReachLanesHigh = 1.10f;

        /// <summary>高斯在幾個 σ 之外就直接跳過（省掉後面的兩個 exp）。</summary>
        private const float TremorCutoffSigmas = 2.8f;

        /// <summary>震動衰減到 1/e 要多久（秒）。低音的弦拖得比較久。</summary>
        private const float TremorDecayLow = 0.42f;
        private const float TremorDecayHigh = 0.22f;

        /// <summary>
        /// 相位隨距離落後多少，以週期為單位（一個 reach 累積這麼多）。
        /// </summary>
        /// <remarks>
        /// **沒有這個，整塊一起上下，那讀起來是「一塊板子在跳」。** 有了它，
        /// 凹陷是從按到的那一點往外長出來的，邊緣比中心慢一點點回彈。
        /// </remarks>
        private const float TremorLagPeriods = 0.22f;

        /// <summary>和弦疊加後的上限，相對於單音的深度。</summary>
        private const float TremorCeiling = 2.2f;

        /// <summary>同一格在這段時間內只收一次擊鍵。</summary>
        /// <remarks>
        /// 打擊特效有兩條路徑都會叫到這裡（<see cref="HitParticleManager"/> 和
        /// ParticleEffectPlayer 的 PlayClassicalAccent），而它們是同一顆音符 ——
        /// 不擋的話同一下會疊成兩倍高。和弦不受影響：不同鍵道的 x 差得夠遠。
        /// </remarks>
        private const float DedupeSeconds = 0.05f;
        private const float DedupeShare = 0.015f;

        private enum Kind { Strike, Sustain, Spike, Drag, Breath }

        private struct Reaction
        {
            public Kind Kind;
            public float X;          // 撞擊點的世界 x（滑奏：起點）
            public float X2;         // 滑奏的終點
            public float Start;      // unscaled 時刻
            public float Amplitude;  // 世界單位，帶正負號
            public Color Tint;
            public NoteData Owner;   // 長押的身份
            public float Closed;     // 長押放開的時刻；0 = 還按著
            public float Deadline;   // 長押的保險期限
        }

        /// <summary>一次「被按到」。型別不能和 <see cref="Pluck"/> 那個入口同名。</summary>
        private struct StringPluck
        {
            public float X;
            public float Start;
            public float Amplitude;   // 世界單位
            public float Omega;       // 2π f
            public float Reach;       // 世界單位
            public float Decay;       // 秒
            public float LagPerUnit;  // 秒 / 世界單位
            public float Life;
        }

        private static JudgmentLineWave instance;

        private readonly List<Reaction> live = new List<Reaction>(Capacity);
        private readonly List<StringPluck> plucks = new List<StringPluck>(Capacity);
        private MeshRenderer view;
        private Mesh mesh;

        private readonly List<Vector3> vertices = new List<Vector3>(512);
        private readonly List<Color> colours = new List<Color>(512);
        private readonly List<Vector2> uv = new List<Vector2>(512);
        private readonly List<int> triangles = new List<int>(1024);

        public static JudgmentLineWave EnsureCreated()
        {
            if (instance != null) return instance;
            // 自己開一個 host 而不是掛到場上現有的物件：find-or-create 在
            // gameplay root 關著的時候會建出替身，把設定好的那一份擠掉。
            var host = new GameObject("JudgmentLineWave");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<JudgmentLineWave>();
            return instance;
        }

        private void Awake()
        {
            // 長押是**唯一**需要知道「什麼時候結束」的反應，而只有音符自己知道。
            NoteController.HoldFinished -= OnHoldFinished;
            NoteController.HoldFinished += OnHoldFinished;
        }

        private void OnDestroy()
        {
            NoteController.HoldFinished -= OnHoldFinished;
            if (instance == this) instance = null;
        }

        private static void OnHoldFinished(NoteData note, JudgmentResult result)
        {
            if (instance != null) instance.CloseSustain(note);
        }

        // ═══════════════════════════════════════════════════════════════
        // 入口：彈了什麼，就派給哪一種記號
        // ═══════════════════════════════════════════════════════════════

        /// <summary>
        /// 這一下打在 <paramref name="worldX"/>。照音符的種類決定線做什麼。
        /// </summary>
        /// <remarks>
        /// **高度由力度決定，不是由判定決定。** 判定只決定顏色。
        ///
        /// 這件事反過來做過一版（PERFECT 高、GOOD 矮），那是錯的：判定準不準已經
        /// 由判定光柱和判定字在講，再用高度講一次只是同一句話說三遍。而力度
        /// —— 這個遊戲整個在講的東西 —— 在畫面上只有力度色場那一層很淡的底色
        /// 在代表。把它接到一個會動的東西上，玩家才看得到自己的強弱。
        ///
        /// 顏色自己去拿判定色（和光柱同一套）。兩條打擊路徑手上的顏色不一樣
        /// —— 一個是手色、一個是主題色 —— 誰先到就決定顏色的話，同一種判定會
        /// 隨路徑變色。從這裡統一拿，那件事就不可能發生。
        /// </remarks>
        public static void Strike(float worldX, int lane, NoteData note, JudgmentResult result)
        {
            Color tint;
            try { tint = NoteJudgementMeshManager.EnsureCreated().BaseColorFor(result); }
            catch { tint = Color.white; }

            // 失誤往**下**凹，而且不分種類 —— 沒打到的音符是什麼種類不重要。
            // 方向相反是免費的資訊，絕對不會看錯成打中。
            if (result == JudgmentResult.Miss)
            {
                Push(Kind.Strike, worldX, worldX, -0.34f, tint, null, 0f);
                return;
            }

            float strength = ResolveStrength(lane, note);

            // 線自己抖一下。**沒打到的不抖** —— 沒碰到弦就不會響。
            Pluck(worldX, strength, ResolvePitch(lane, note));

            if (HoldJudgment.IsStaccato(note))
            {
                Push(Kind.Spike, worldX, worldX, strength, tint, null, 0f);
                return;
            }

            if (TryResolveDrag(note, out float from, out float to))
            {
                Push(Kind.Drag, from, to, strength, tint, null, 0f);
                return;
            }

            // 長押：先照常掀一束光線（頭就是一次擊鍵），再把線舉起來撐著。
            Push(Kind.Strike, worldX, worldX, strength, tint, null, 0f);
            if (IsLongNote(note)) OpenSustain(note, worldX, strength, tint);
        }

        /// <summary>直接指定強度（正的往上、負的往下），1 = 一道滿的擊鍵。</summary>
        public static void Strike(float worldX, float strength, Color tint)
        {
            Push(Kind.Strike, worldX, worldX, strength, tint, null, 0f);
        }

        /// <summary>
        /// 一條拍子線走到判定線了：整條線呼一口氣。
        /// </summary>
        /// <remarks>
        /// 取代 <c>JudgmentLineGlow.TriggerBeatPulse()</c>。那一個是把整條線的
        /// emission 衝到 1.35（再乘 shader 的 _PulseStrength 3.5）再衰減 ——
        /// 180 BPM 下一秒三次，而且和每一次打擊的閃光搶同一個 coroutine。
        ///
        /// 這裡**不分拍點和小節線**，因為遊戲端的 <c>beat_timings</c> 兩種意義都有
        /// （有的譜面一小節一筆、有的一個四分音符一筆），分不出來。兩種意義下
        /// 「每一筆呼一次」在音樂上都說得通，所以不值得為了分它而多一套推論。
        /// </remarks>
        public static void Breath()
        {
            try
            {
                JudgmentLineWave view = EnsureCreated();
                float now = Time.unscaledTime;
                for (int i = view.live.Count - 1; i >= 0; i--)
                    if (view.live[i].Kind == Kind.Breath && now - view.live[i].Start < BreathDedupe)
                        return;
                view.Add(new Reaction
                {
                    Kind = Kind.Breath,
                    Start = now,
                    Amplitude = PianoVisualLayout.ResolveTrackWidth(null) * PeakShare,
                    Tint = new Color(0.88f, 0.96f, 1f, 1f),
                });
            }
            catch { }
        }

        /// <summary>這一下彈了多用力，換算成高度（1 = 滿）。</summary>
        /// <remarks>
        /// 先問**玩家實際送進來的力度**（<c>PianoKeysound.DescribeLaneInput</c>，
        /// 和 PRECISE 判定問的是同一個來源）。問不到才退回譜面寫的那一顆 ——
        /// 滑鼠和鍵盤沒有力度，那時候至少還有譜面的強弱可以照。
        ///
        /// 映射把 0.15～0.95 攤到 0.26～1.0：真正用到的力度不會貼著 0 和 127，
        /// 直接線性對應的話整首曲子的高度會擠在中間一小段，強弱就看不出來了。
        /// </remarks>
        private static float ResolveStrength(int lane, NoteData note)
        {
            float v = -1f;
            try
            {
                if (lane >= 0)
                {
                    PianoKeysound.DescribeLaneInput(lane, out _, out float played, out _);
                    if (played >= 0f) v = played;
                }
            }
            catch { }
            if (v < 0f && note != null && note.velocity > 0) v = note.velocity / 127f;
            // 什麼都問不到：給一個中間值，不要讓線完全沒反應。
            if (v < 0f) return 0.62f;
            return Mathf.Lerp(0.26f, 1f, Mathf.Clamp01(Mathf.InverseLerp(0.15f, 0.95f, v)));
        }

        /// <summary>這一下的音高（MIDI 21~108；-1 = 問不到）。</summary>
        /// <remarks>
        /// 和力度同一套兩段式：先問**玩家實際按下去的那個鍵**（真琴接著的時候
        /// 鍵道和音高不是一對一），問不到才退回譜面那一顆。
        /// </remarks>
        private static int ResolvePitch(int lane, NoteData note)
        {
            try
            {
                if (lane >= 0)
                {
                    PianoKeysound.DescribeLaneInput(lane, out int played, out _, out _);
                    if (played >= 21 && played <= 108) return played;
                }
            }
            catch { }
            try { return PianoVisualLayout.ResolveMidiPitch(note); }
            catch { return -1; }
        }

        /// <summary>長音符（不含斷奏 —— 斷奏在資料上也是長的，但它要的是反過來的記號）。</summary>
        private static bool IsLongNote(NoteData note)
        {
            if (note == null) return false;
            if (HoldJudgment.IsStaccato(note)) return false;
            if (!string.IsNullOrEmpty(note.type) &&
                string.Equals(note.type, "hold", StringComparison.OrdinalIgnoreCase)) return true;
            return note.note_type == 2;
        }

        /// <summary>
        /// 滑奏要掃過的兩端。窄到只剩一格的就不是橫向的手勢，退回普通擊鍵。
        /// </summary>
        /// <remarks>
        /// 用音符**畫出來的寬度**算，不是自己去解 param1/param2 的鏈 ——
        /// 88 鍵模式下一顆音符就是一個琴鍵，鍵道範圍在畫面上根本不存在，
        /// 那時候掃一段假的距離會比不掃更糟。
        /// </remarks>
        private static bool TryResolveDrag(NoteData note, out float from, out float to)
        {
            from = to = 0f;
            if (note == null) return false;
            if (note.note_type != 4 &&
                !(note.type != null && string.Equals(note.type, "slide", StringComparison.OrdinalIgnoreCase)))
                return false;
            float trackWidth = PianoVisualLayout.ResolveTrackWidth(null);
            if (trackWidth <= 0.001f) return false;
            float width = PianoVisualLayout.ResolveVisualWidth(note, trackWidth);
            float laneWidth = PianoVisualLayout.ResolveLaneWidth(trackWidth, note);
            if (width < laneWidth * 1.4f) return false;
            float centre = PianoVisualLayout.ResolveCenterX(note, trackWidth);
            float half = width * 0.5f;
            bool rightward = note.endLane >= note.startLane;
            from = rightward ? centre - half : centre + half;
            to = rightward ? centre + half : centre - half;
            return true;
        }

        // ═══════════════════════════════════════════════════════════════
        // 被按到的那一下
        // ═══════════════════════════════════════════════════════════════

        /// <summary>在 <paramref name="worldX"/> 按一下：那一點附近陷下去並震動。</summary>
        /// <param name="pitch">MIDI 音高，-1 = 不知道（給中間值）。</param>
        public static void Pluck(float worldX, float strength, int pitch)
        {
            try
            {
                float trackWidth = PianoVisualLayout.ResolveTrackWidth(null);
                if (trackWidth <= 0.001f) return;
                JudgmentLineWave view = EnsureCreated();
                float now = Time.unscaledTime;

                // 兩條打擊路徑會各叫一次同一顆音符。
                float sameLane = trackWidth * DedupeShare;
                for (int i = view.plucks.Count - 1; i >= 0; i--)
                    if (now - view.plucks[i].Start < DedupeSeconds &&
                        Mathf.Abs(view.plucks[i].X - worldX) <= sameLane) return;

                // 音高攤成 0~1。問不到就當中間（0.5），不要當最低音 —— 整首曲子
                // 的震動會慢得像壞掉。
                float pitchT = pitch >= 21 && pitch <= 108
                    ? Mathf.Clamp01((pitch - 21) / 87f)
                    : 0.5f;

                float hz = Mathf.Lerp(TremorHzLow, TremorHzHigh, pitchT);
                float reach = trackWidth / PianoVisualLayout.LegacyLaneCount
                    * Mathf.Lerp(TremorReachLanesLow, TremorReachLanesHigh, pitchT);
                float decay = Mathf.Lerp(TremorDecayLow, TremorDecayHigh, pitchT);
                float amplitude = trackWidth * PeakShare * TremorShare
                    * Mathf.Lerp(TremorSoftFloor, 1f, Mathf.Clamp01(strength));

                if (view.plucks.Count >= Capacity) view.plucks.RemoveAt(0);
                view.plucks.Add(new StringPluck
                {
                    X = worldX,
                    Start = now,
                    Amplitude = amplitude,
                    Omega = 2f * Mathf.PI * hz,
                    Reach = Mathf.Max(0.001f, reach),
                    Decay = decay,
                    LagPerUnit = TremorLagPeriods / (hz * Mathf.Max(0.001f, reach)),
                    // 衰到大約一成就收。再留著只是在幫一條看不見的曲線算數學。
                    Life = decay * 2.3f,
                });
            }
            catch { }
        }

        /// <summary>現在有沒有人在抖 —— 判定線本體靠這個決定要不要重建網格。</summary>
        public static bool HasTremor => instance != null && instance.plucks.Count > 0;

        /// <summary>
        /// 判定線在 <paramref name="worldX"/> 這一點被抖到哪（世界 y 的位移）。
        /// </summary>
        /// <remarks>
        /// 判定線本體（<c>JudgmentLineBar</c>）和線上面所有的反應都問這一個，
        /// 所以它們一起動。各自算一份的話，打擊特效會浮在抖動的線旁邊。
        /// </remarks>
        public static float TremorAt(float worldX)
        {
            if (instance == null || instance.plucks.Count == 0) return 0f;
            return instance.Tremor(worldX, Time.unscaledTime);
        }

        private float Tremor(float x, float now)
        {
            float total = 0f, unit = 0f;
            for (int i = 0; i < plucks.Count; i++)
            {
                StringPluck p = plucks[i];
                float age = now - p.Start;
                if (age < 0f || age >= p.Life) continue;
                float d = Mathf.Abs(x - p.X);
                // 先用距離擋掉，不要為了算出 0.0008 去跑三個 exp：這個函式每一幀
                // 被叫幾百次（薄光每一格、光線每一根、判定線本體每一段），而凹陷
                // 只有一格鍵道寬 —— 絕大多數的查詢在這一行就回去了。
                if (d > p.Reach * TremorCutoffSigmas) continue;
                float arrive = d * p.LagPerUnit;
                // 還沒傳到這裡。凹陷是從按到的那一點往外長出來的，不是整塊一起跳。
                if (age < arrive) continue;
                float local = age - arrive;

                // **高斯，不是指數。** 指數的尾巴拖得太遠，讀起來會變成整條線在
                // 波動；使用者要的是「判定附近」。
                float n = d / p.Reach;
                float spatial = Mathf.Exp(-n * n);
                if (spatial < 0.004f) continue;

                // 按下去：12 毫秒陷到底、105 毫秒慢慢彈回來。**不對稱是重點** ——
                // 對稱的話就只是振盪，讀不出「被按到」。
                float press = (1f - Mathf.Exp(-local / PressAttack))
                    * Mathf.Exp(-local / PressRelease) * PressPeakNorm * PressWeight;

                // 震動疊在凹陷上面。**第一下往下**：音符是從上面落到線上的。
                float shudder = Mathf.Exp(-local / p.Decay)
                    * Mathf.Sin(p.Omega * local) * ShudderWeight;

                total += -p.Amplitude * spatial * (press + shudder);
                unit = Mathf.Max(unit, p.Amplitude);
            }
            if (unit <= 0f) return 0f;
            return SoftCeiling(total, unit, unit * TremorCeiling);
        }

        // ═══════════════════════════════════════════════════════════════
        // 長押的開關
        // ═══════════════════════════════════════════════════════════════

        private static void OpenSustain(NoteData note, float worldX, float strength, Color tint)
        {
            try
            {
                JudgmentLineWave view = EnsureCreated();
                float now = Time.unscaledTime;
                for (int i = 0; i < view.live.Count; i++)
                    if (view.live[i].Kind == Kind.Sustain && ReferenceEquals(view.live[i].Owner, note))
                        return;   // 兩條打擊路徑都會到這裡，第二次是同一顆

                float trackWidth = PianoVisualLayout.ResolveTrackWidth(null);
                if (trackWidth <= 0.001f) return;
                float length = Mathf.Clamp(
                    (note.endTime - note.startTime) / 1000f, 0f, SustainMaxSeconds);

                view.Add(new Reaction
                {
                    Kind = Kind.Sustain,
                    X = worldX,
                    X2 = worldX,
                    Start = now,
                    Amplitude = strength * trackWidth * PeakShare,
                    Tint = tint,
                    Owner = note,
                    Deadline = now + length + SustainGrace,
                });
            }
            catch { }
        }

        private void CloseSustain(NoteData note)
        {
            if (note == null) return;
            float now = Time.unscaledTime;
            for (int i = 0; i < live.Count; i++)
            {
                Reaction r = live[i];
                if (r.Kind != Kind.Sustain || !ReferenceEquals(r.Owner, note)) continue;
                if (r.Closed > 0f) return;
                r.Closed = now;
                r.Owner = null;   // 關掉之後就不該再被找到
                live[i] = r;
                return;
            }
        }

        // ═══════════════════════════════════════════════════════════════
        // 收件
        // ═══════════════════════════════════════════════════════════════

        private static void Push(Kind kind, float from, float to, float strength,
            Color tint, NoteData owner, float deadline)
        {
            try
            {
                if (Mathf.Abs(strength) < 0.01f) return;
                float trackWidth = PianoVisualLayout.ResolveTrackWidth(null);
                if (trackWidth <= 0.001f) return;

                JudgmentLineWave view = EnsureCreated();
                float now = Time.unscaledTime;
                float sameLane = trackWidth * DedupeShare;
                for (int i = view.live.Count - 1; i >= 0; i--)
                {
                    Reaction w = view.live[i];
                    if (w.Kind == Kind.Sustain || w.Kind == Kind.Breath) continue;
                    if (now - w.Start < DedupeSeconds && Mathf.Abs(w.X - from) <= sameLane)
                        return;
                }

                view.Add(new Reaction
                {
                    Kind = kind,
                    X = from,
                    X2 = to,
                    Start = now,
                    Amplitude = strength * trackWidth * PeakShare,
                    Tint = tint,
                    Owner = owner,
                    Deadline = deadline,
                });
            }
            catch { }
        }

        /// <summary>滿了就丟最舊的，但**長押最後才丟** —— 它還按著。</summary>
        private void Add(Reaction r)
        {
            if (live.Count >= Capacity)
            {
                int drop = -1;
                for (int i = 0; i < live.Count; i++)
                    if (live[i].Kind != Kind.Sustain) { drop = i; break; }
                live.RemoveAt(drop >= 0 ? drop : 0);
            }
            live.Add(r);
        }

        // ═══════════════════════════════════════════════════════════════
        // 每一種反應的包絡
        // ═══════════════════════════════════════════════════════════════

        private static float SmoothStep(float t)
        {
            t = Mathf.Clamp01(t);
            return t * t * (3f - 2f * t);
        }

        /// <summary>頂端平、兩側化開的台形。</summary>
        private static float Shoulder(float d, float inner, float width)
        {
            if (d <= inner) return 1f;
            return 1f - SmoothStep((d - inner) / Mathf.Max(1e-4f, width));
        }

        /// <summary>長押現在被舉到幾成（0 = 已經沒了）。</summary>
        private static float SustainEnvelope(in Reaction r, float now)
        {
            float age = now - r.Start;
            if (age < 0f) return 0f;
            if (r.Closed <= 0f)
            {
                float attack = SmoothStep(age / SustainAttack);
                float settle = 1f + SustainOvershoot * Mathf.Exp(-age / (SustainAttack * 1.6f));
                float breath = 1f + SustainBreathDepth
                    * Mathf.Sin(2f * Mathf.PI * age / SustainBreathPeriod);
                return attack * settle * breath;
            }
            float since = now - r.Closed;
            if (since >= SustainRelease) return 0f;
            if (since < SustainFlickSeconds)
                return 1f + (SustainFlick - 1f) * Mathf.Sin(Mathf.PI * since / SustainFlickSeconds);
            float k = (since - SustainFlickSeconds) / (SustainRelease - SustainFlickSeconds);
            return 1f - SmoothStep(k);
        }

        /// <summary>斷奏的針現在是幾成。撐住、硬收、再補一記小回聲。</summary>
        private static float SpikeEnvelope(float age)
        {
            if (age < 0f || age >= SpikeLife) return 0f;
            if (age < SpikeHold) return 1f + 0.09f * Mathf.Exp(-age / 0.012f);
            if (age < SpikeCut) return 1f - (age - SpikeHold) / (SpikeCut - SpikeHold);
            float k = (age - SpikeCut) / (SpikeLife - SpikeCut);
            return SpikeEcho * Mathf.Sin(Mathf.PI * k);
        }

        private static float DragHead(in Reaction r, float now)
        {
            float t = Mathf.Clamp01((now - r.Start) / DragTravel);
            return r.X + (r.X2 - r.X) * SmoothStep(t);
        }

        private static float BreathEnvelope(float age)
        {
            if (age < 0f || age >= BreathLife) return 0f;
            // **呼吸是對稱地起、對稱地落。** 閃是瞬間衝到頂再衰減，那個不對稱
            // 就是「廉價」的來源。
            return Mathf.Pow(Mathf.Sin(Mathf.PI * (age / BreathLife)), 1.4f);
        }

        /// <summary>這個反應在 <paramref name="x"/> 把薄光的床抬多高。</summary>
        private float Bed(in Reaction r, float x, float now, float speed, float crest,
            float spread, float lane, float half, out float leanFrom, out bool leans)
        {
            leanFrom = x;
            leans = false;
            float age = now - r.Start;
            if (age < 0f) return 0f;

            switch (r.Kind)
            {
                case Kind.Strike:
                {
                    if (age >= LifeSeconds) return 0f;
                    float d = Mathf.Abs(x - r.X);
                    // 波峰在 d = speed * age，所以 age = 0 時它正好在撞擊點本身。
                    float u = (d - speed * age) / crest;
                    // 3 個波峰寬之外什麼都沒有：前面還沒走到、後面已經走過去了。
                    if (u > 3f || u < -3f) return 0f;
                    float life = 1f - age / LifeSeconds;
                    leanFrom = r.X;
                    leans = true;
                    return r.Amplitude * Mathf.Exp(-u * u)
                        * (1f / (1f + d / spread))   // 攤得越開越低
                        * life * life;
                }
                case Kind.Spike:
                {
                    float env = SpikeEnvelope(age);
                    if (env == 0f) return 0f;
                    // 床只給針**腳下**一小團，所以針是孤立的。
                    float t = Mathf.Abs(x - r.X) / (crest * 0.5f);
                    leanFrom = r.X;
                    leans = true;
                    return r.Amplitude * SpikeAmp * SpikeBed * Mathf.Exp(-t * t) * env;
                }
                case Kind.Sustain:
                {
                    float env = SustainEnvelope(r, now);
                    if (env == 0f) return 0f;
                    float across = Shoulder(Mathf.Abs(x - r.X),
                        lane * SustainInnerLanes, lane * SustainShoulderLanes);
                    if (across <= 0f) return 0f;
                    return r.Amplitude * SustainAmp * across * env;
                }
                case Kind.Drag:
                {
                    if (age >= DragLife) return 0f;
                    float headX = DragHead(r, now);
                    float life = 1f - age / DragLife;
                    float u = (x - headX) / (crest * 0.8f);
                    float head = Mathf.Exp(-u * u);
                    float lo = Mathf.Min(r.X, headX), hi = Mathf.Max(r.X, headX);
                    float outside = Mathf.Max(Mathf.Max(lo - x, x - hi), 0f);
                    float band = Shoulder(outside, 0f, crest * 0.9f);
                    leanFrom = headX;
                    leans = true;
                    return r.Amplitude * DragAmp * (head + band * DragTrail) * life;
                }
                case Kind.Breath:
                {
                    float env = BreathEnvelope(age);
                    if (env == 0f) return 0f;
                    float across = 0.72f + 0.28f * Mathf.Cos(
                        Mathf.PI * Mathf.Clamp(x / Mathf.Max(0.001f, half), -1f, 1f));
                    return r.Amplitude * BreathAmp * across * env;
                }
            }
            return 0f;
        }

        // ═══════════════════════════════════════════════════════════════
        // 畫
        // ═══════════════════════════════════════════════════════════════

        private void LateUpdate()
        {
            using var _hp = HitchProbe.Measure("lineWave");
            float now = Time.unscaledTime;
            Retire(now);

            if (view == null) Build();
            if (view == null) return;

            if (live.Count == 0 && plucks.Count == 0)
            {
                view.enabled = false;
                return;
            }

            // 判定線不在了（換場景、回到選曲）：連同還舉著的長押、還在抖的弦
            // 一起清掉。留著的話下一首開頭會看到上一首的殘留。
            if (!TryPlaceAtJudgmentLine())
            {
                live.Clear();
                plucks.Clear();
                view.enabled = false;
                return;
            }

            // 只有凹陷活著：線本身在抖，但這一份網格沒有東西要畫。
            if (live.Count == 0)
            {
                view.enabled = false;
                return;
            }

            Fill(PianoVisualLayout.ResolveTrackWidth(null), now);
            Upload();
        }

        private void Retire(float now)
        {
            for (int i = plucks.Count - 1; i >= 0; i--)
                if (now - plucks[i].Start >= plucks[i].Life) plucks.RemoveAt(i);

            for (int i = live.Count - 1; i >= 0; i--)
            {
                Reaction r = live[i];
                switch (r.Kind)
                {
                    case Kind.Strike:
                        if (now - r.Start >= LifeSeconds) live.RemoveAt(i);
                        break;
                    case Kind.Spike:
                        if (now - r.Start >= SpikeLife) live.RemoveAt(i);
                        break;
                    case Kind.Drag:
                        if (now - r.Start >= DragLife) live.RemoveAt(i);
                        break;
                    case Kind.Breath:
                        if (now - r.Start >= BreathLife) live.RemoveAt(i);
                        break;
                    case Kind.Sustain:
                        if (r.Closed <= 0f && now >= r.Deadline)
                        {
                            // 期限到了還沒人來關：照正常的放開收掉，不要突然消失。
                            r.Closed = now;
                            r.Owner = null;
                            live[i] = r;
                        }
                        else if (r.Closed > 0f && now - r.Closed >= SustainRelease)
                        {
                            live.RemoveAt(i);
                        }
                        break;
                }
            }
        }

        /// <summary>
        /// 每幀重新問判定線在哪 —— 它的高度是玩家可以改的設定，記一次然後一直用，
        /// 會在他調整的當下就對不上。
        /// </summary>
        private bool TryPlaceAtJudgmentLine()
        {
            var line = GameObject.Find("JudgmentLine");
            if (line == null) return false;
            Vector3 at = line.transform.position;
            transform.position = new Vector3(0f, at.y + 0.02f, at.z);
            transform.rotation = Quaternion.identity;
            transform.localScale = Vector3.one;
            return true;
        }

        /// <summary>某一個 x 上，所有還活著的反應加起來是什麼。</summary>
        private struct Sample
        {
            /// <summary>未夾的總和，帶正負號。</summary>
            public float Height;
            public Color Tint;
            /// <summary>貢獻最大的那一道在哪、離多遠 —— 決定光線往哪邊倒。</summary>
            public float DomX;
            public float DomDist;
            /// <summary>滑奏指定的倒向（0 = 照一般的往外倒）。</summary>
            public float LeanDir;
            public bool Any;
        }

        /// <param name="raysOnly">
        /// 只收**光線束**那幾種。長押和斷奏有自己的記號，餵進光線層就會變成
        /// 「同一束光線的另一個大小」—— 那正是只做高度曲線那一版失敗的地方。
        /// </param>
        private Sample SampleAt(float x, float now, float speed, float crest, float spread,
            float lane, float half, bool raysOnly)
        {
            Sample o = default;
            o.DomX = x;
            float r = 0f, g = 0f, b = 0f, a = 0f, weight = 0f, domWeight = 0f;

            for (int i = 0; i < live.Count; i++)
            {
                Reaction w = live[i];
                if (raysOnly && w.Kind != Kind.Strike && w.Kind != Kind.Drag) continue;
                float h = Bed(w, x, now, speed, crest, spread, lane, half,
                    out float leanFrom, out bool leans);
                if (h == 0f) continue;
                o.Height += h;
                float ww = Mathf.Abs(h);
                r += w.Tint.r * ww; g += w.Tint.g * ww; b += w.Tint.b * ww;
                a += w.Tint.a * ww; weight += ww;
                // 倒的方向由**貢獻最大的那一道**決定。兩道同時掃到同一根的時候，
                // 用平均會讓它站直，那反而是三者之中最難看的一個。
                if (leans && ww > domWeight)
                {
                    domWeight = ww;
                    o.DomX = leanFrom;
                    o.DomDist = Mathf.Abs(x - leanFrom);
                    o.LeanDir = w.Kind == Kind.Drag && w.X2 != w.X
                        ? Mathf.Sign(w.X2 - w.X) : 0f;
                }
            }

            if (weight <= 1e-5f) return o;
            o.Any = true;
            o.Tint = new Color(r / weight, g / weight, b / weight, a / weight);
            return o;
        }

        private void Fill(float trackWidth, float now)
        {
            vertices.Clear();
            colours.Clear();
            uv.Clear();
            triangles.Clear();
            if (trackWidth <= 0.001f) return;

            float peak = trackWidth * PeakShare;
            float ceiling = peak * ChordCeiling;
            float speed = trackWidth * SpeedShare;
            float crest = Mathf.Max(0.001f, trackWidth * CrestShare);
            float spread = Mathf.Max(0.001f, trackWidth * SpreadShare);
            float half = trackWidth * 0.5f;

            float laneWidth = trackWidth / PianoVisualLayout.LegacyLaneCount;
            float pitch = Mathf.Max(0.01f, laneWidth / RaysPerLane);
            float rayHalf = laneWidth * RayWidthLanes * 0.5f;

            // **只有呼吸活著的時候，床和光線整層都不用畫。** 呼吸把床抬 0.22 道，
            // 薄光再乘 0.38 —— 算出來不到一個像素高，畫它等於整條線掃一遍換一個
            // 看不見的東西。呼吸看得見的那一半是它自己的光暈，那是一片四邊形。
            // 稀疏的段落（整首曲子大部分時間）於是一幀只有一個四邊形。
            bool bedNeeded = false;
            for (int i = 0; i < live.Count && !bedNeeded; i++)
                bedNeeded = live[i].Kind != Kind.Breath;

            if (bedNeeded)
            {
                // ---- 第一層：所有反應共用的那片連續薄光 ----
                //
                // 先畫，因為它是墊在底下的。加法混合其實不在乎順序，但讀程式的人在乎。
                float hazeStep = pitch / Mathf.Max(1, HazePerPitch);
                int hazeCount = Mathf.CeilToInt(trackWidth / hazeStep);
                int hazeAt = vertices.Count;
                int emitted = 0;
                for (int i = 0; i <= hazeCount; i++)
                {
                    float x = -half + i * hazeStep;
                    Sample sm = SampleAt(x, now, speed, crest, spread, laneWidth, half, false);
                    float h = sm.Any
                        ? SoftCeiling(sm.Height, peak, ceiling) * HazeHeight
                        : 0f;
                    Color tint = sm.Tint;
                    tint.a *= HazeAlpha
                            * Mathf.Pow(Mathf.Clamp01(Mathf.Abs(h) / (peak * HazeHeight)), 0.6f);
                    // 不跳過沒有反應的那幾段 —— 薄光必須是**連續**的一條，中間缺
                    // 一塊就會看到接縫。沒有反應的地方高度是 0，那一格自然是退化
                    // 的，不會畫出任何像素。
                    // 線自己在抖的時候，站在線上的東西要跟著抖，不然它們會浮在
                    // 旁邊。所有人問的是同一個 Tremor()。
                    float baseY = Tremor(x, now);
                    vertices.Add(new Vector3(x, baseY, 0f));
                    colours.Add(tint);
                    uv.Add(new Vector2(0f, 0f));
                    vertices.Add(new Vector3(x, baseY + h, 0f));
                    colours.Add(tint);
                    uv.Add(new Vector2(0f, 1f));
                    emitted++;
                }
                for (int i = 0; i < emitted - 1; i++)
                {
                    int p = hazeAt + i * 2;
                    int q = p + 2;
                    triangles.Add(p); triangles.Add(p + 1); triangles.Add(q + 1);
                    triangles.Add(p); triangles.Add(q + 1); triangles.Add(q);
                }

                // ---- 第二層：站在薄光裡的那一根一根（擊鍵、滑奏） ----
                int count = Mathf.CeilToInt(trackWidth / pitch);
                for (int ray = 0; ray <= count; ray++)
                {
                    float x = -half + ray * pitch;
                    Sample sm = SampleAt(x, now, speed, crest, spread, laneWidth, half, true);
                    if (!sm.Any) continue;

                    float height = SoftCeiling(sm.Height, peak, ceiling)
                                 * (RayJitter + (1f - RayJitter) * Hash01(ray));
                    if (Mathf.Abs(height) < peak * 0.02f) continue;

                    Color tint = sm.Tint;
                    // 矮的光線要淡，不是「一樣亮但比較矮」—— 高度和亮度一起走，
                    // 強弱才讀得出來；只動高度的話弱音和強音看起來一樣響。
                    tint.a *= Mathf.Pow(Mathf.Clamp01(Mathf.Abs(height) / peak), 0.6f);

                    float lean;
                    if (sm.LeanDir != 0f)
                        lean = sm.LeanDir * Mathf.Abs(height) * RayLean * DragLeanBoost;
                    else
                        lean = Mathf.Sign(x - sm.DomX) * Mathf.Abs(height) * RayLean
                             * Mathf.Clamp01(sm.DomDist / spread);
                    Ray(x, rayHalf * (0.72f + 0.56f * Hash01(ray * 7 + 3)), height, lean, tint,
                        Tremor(x, now));
                }
            }

            // ---- 第三層：一個一個自己的記號 ----
            for (int i = 0; i < live.Count; i++)
            {
                Reaction r = live[i];
                if (r.Kind == Kind.Sustain)
                {
                    float env = SustainEnvelope(r, now);
                    if (env <= 0f) continue;
                    float lift = r.Amplitude * SustainAmp * env + Tremor(r.X, now);
                    float halfLen = laneWidth * (SustainInnerLanes + SustainShoulderLanes * 0.5f);
                    Color tint = r.Tint;
                    tint.a *= SegmentHang;
                    Hang(r.X, halfLen * SegmentHangWidth, lift, lift, tint);
                    tint = r.Tint;
                    tint.a *= SegmentAlpha;
                    Bar(r.X, halfLen, lift, SegmentThick, tint);
                }
                else if (r.Kind == Kind.Spike)
                {
                    float env = SpikeEnvelope(now - r.Start);
                    if (env <= 0f) continue;
                    Ray(r.X, laneWidth * SpikeWidthLanes * 0.5f,
                        r.Amplitude * SpikeAmp * env, 0f, r.Tint, Tremor(r.X, now));
                }
                else if (r.Kind == Kind.Breath)
                {
                    float env = BreathEnvelope(now - r.Start);
                    if (env <= 0f) continue;
                    Color tint = r.Tint;
                    tint.a *= BreathAuraAlpha * env;
                    Bar(0f, half, 0f, BreathAuraMin + (BreathAuraMax - BreathAuraMin) * env, tint);
                }
            }
        }

        /// <summary>一根站在判定線上的光線。</summary>
        /// <remarks>
        /// 三排 x 兩層，中間那一排 uv.x = 0。**中間那一排是必要的**：shader 的橫向
        /// 衰減是 1 - uv.x²，只有左右兩排的話兩邊都是 1，整根被算成透明。
        /// 這個坑在這個專案裡已經踩過兩次（見 LaneStrikeCue.Strip、
        /// PedalNoteRenderer 的光暈）。
        ///
        /// uv.y 0 -> 1 是往上淡出，交給 shader 逐像素算 —— 頂點色只能線性內插，
        /// 輪廓會是硬邊，而硬邊會被眼睛讀成一個有形狀的物件，不是光。
        /// </remarks>
        private void Ray(float x, float halfWidth, float height, float lean, Color tint,
            float baseY = 0f)
        {
            if (Mathf.Abs(height) < 1e-4f || halfWidth <= 0f) return;
            int at = vertices.Count;
            for (int col = 0; col < 3; col++)
            {
                float dx = (col - 1) * halfWidth;
                float across = col == 1 ? 0f : 1f;
                vertices.Add(new Vector3(x + dx, baseY, 0f));
                colours.Add(tint);
                uv.Add(new Vector2(across, 0f));
                vertices.Add(new Vector3(x + dx + lean, baseY + height, 0f));
                colours.Add(tint);
                uv.Add(new Vector2(across, 1f));
            }
            for (int col = 0; col < 2; col++)
            {
                int p = at + col * 2;
                int q = p + 2;
                triangles.Add(p); triangles.Add(p + 1); triangles.Add(q + 1);
                triangles.Add(p); triangles.Add(q + 1); triangles.Add(q);
            }
        }

        /// <summary>從 <paramref name="top"/> 往下垂的一片，**頂端最亮**。</summary>
        /// <remarks>
        /// 和 <see cref="Ray"/> 同一個四邊形，只是 uv.y 上下對調 —— 不必為了
        /// 「往下淡出」另外寫一個 shader。
        /// </remarks>
        private void Hang(float x, float halfWidth, float top, float drop, Color tint)
        {
            if (drop <= 1e-4f || halfWidth <= 0f) return;
            int at = vertices.Count;
            for (int col = 0; col < 3; col++)
            {
                float dx = (col - 1) * halfWidth;
                float across = col == 1 ? 0f : 1f;
                vertices.Add(new Vector3(x + dx, top - drop, 0f));
                colours.Add(tint);
                uv.Add(new Vector2(across, 1f));
                vertices.Add(new Vector3(x + dx, top, 0f));
                colours.Add(tint);
                uv.Add(new Vector2(across, 0f));
            }
            for (int col = 0; col < 2; col++)
            {
                int p = at + col * 2;
                int q = p + 2;
                triangles.Add(p); triangles.Add(p + 1); triangles.Add(q + 1);
                triangles.Add(p); triangles.Add(q + 1); triangles.Add(q);
            }
        }

        /// <summary>一條橫的光帶：兩端化開、上下也化開。</summary>
        /// <remarks>
        /// 三排 × 三層。中間那一層 uv.y = 0（最亮）、上下兩層 uv.y = 1，
        /// 所以 shader 的 (1 - uv.y)² 在厚度方向上是**對稱**的；橫向照舊用
        /// uv.x 的 1 - u²。長押被舉起來的那一段和拍點的光暈都是這個形狀。
        /// </remarks>
        private void Bar(float cx, float halfLen, float cy, float halfThick, Color tint)
        {
            if (halfLen <= 0f || halfThick <= 0f || tint.a <= 0f) return;
            int at = vertices.Count;
            for (int col = 0; col < 3; col++)
            {
                float x = cx + (col - 1) * halfLen;
                float across = col == 1 ? 0f : 1f;
                for (int rowIndex = 0; rowIndex < 3; rowIndex++)
                {
                    float y = cy + (rowIndex - 1) * halfThick;
                    float along = rowIndex == 1 ? 0f : 1f;
                    vertices.Add(new Vector3(x, y, 0f));
                    colours.Add(tint);
                    uv.Add(new Vector2(across, along));
                }
            }
            for (int col = 0; col < 2; col++)
            {
                for (int rowIndex = 0; rowIndex < 2; rowIndex++)
                {
                    int p = at + col * 3 + rowIndex;
                    int q = p + 3;
                    triangles.Add(p); triangles.Add(p + 1); triangles.Add(q + 1);
                    triangles.Add(p); triangles.Add(q + 1); triangles.Add(q);
                }
            }
        }

        /// <summary>同一根光線每次都要拿到同一個值，所以是雜湊不是亂數。</summary>
        private static float Hash01(int i)
        {
            uint h = (uint)i * 2654435761u;
            h ^= h >> 15;
            h *= 2246822519u;
            h ^= h >> 13;
            return (h & 0xFFFFFFu) / (float)0xFFFFFF;
        }

        /// <summary>
        /// 一道以內原封不動，超過才收斂到 <paramref name="ceiling"/>。
        /// </summary>
        private static float SoftCeiling(float value, float knee, float ceiling)
        {
            float a = Mathf.Abs(value);
            if (a <= knee) return value;
            float room = Mathf.Max(0.001f, ceiling - knee);
            float over = knee + room * (1f - Mathf.Exp(-(a - knee) / room));
            return value < 0f ? -over : over;
        }

        private void Upload()
        {
            mesh.Clear();
            if (triangles.Count == 0)
            {
                view.enabled = false;
                return;
            }
            mesh.SetVertices(vertices);
            mesh.SetColors(colours);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            view.enabled = true;
        }

        private void Build()
        {
            mesh = new Mesh { name = "JudgmentLineWave", hideFlags = HideFlags.DontSave };
            mesh.MarkDynamic();

            var host = new GameObject("Wave");
            host.transform.SetParent(transform, false);
            host.hideFlags = HideFlags.DontSave;
            host.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = host.AddComponent<MeshRenderer>();
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;

            Shader shader = Shader.Find("Nostalgia/FlatUnlitAdditive");
            if (shader == null) shader = Shader.Find("Sprites/Default");
            renderer.sharedMaterial = new Material(shader)
            {
                name = "JudgmentLineWave (Runtime)",
                hideFlags = HideFlags.DontSave,
                // 判定線是 Transparent+30（3030），光柱是 Overlay（4000）。
                // 夾在中間：反應要蓋過它自己掀起來的那條線，但撞擊點那一段要讓
                // 光柱蓋住 —— 波是從光柱後面冒出來往外跑的，順序本身就在說這件事。
                renderQueue = 3040,
            };
            renderer.enabled = false;
            view = renderer;
        }
    }
}
