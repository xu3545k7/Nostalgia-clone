using NUnit.Framework;

/// <summary>
/// 新玩家第一次開遊戲拿到的那一份設定。
/// </summary>
/// <remarks>
/// 這些值是 2026-11-29 從作者自己的存檔量出來的（見 <see cref="GameSettings"/> 的
/// 註解）。釘住它們不是為了「不准改」，是因為這裡每一個數字都**只對沒有設定檔的人
/// 生效** —— 改錯了自己這台機器上完全看不出來，要裝一台乾淨的電腦才會發現。
///
/// 一律用 <c>new GameSettings()</c>，不碰 <c>SettingsManager</c>：那個單例的 Awake
/// 會讀真正的 PlayerPrefs，而它的 SaveSettings 會**寫回去**。測試不該有辦法動到使用
/// 者自己的設定。
/// </remarks>
[TestFixture]
public class DefaultSettingsTests
{
    /// <summary>
    /// 「反應優先」那一組預設和底下的值必須一致。
    /// </summary>
    /// <remarks>
    /// <c>judgmentPreset</c> 只是一個標籤，真正生效的是底下那幾個欄位
    /// （<c>SettingsManager.SetJudgmentPreset</c> 一次寫好）。初始值裡只改標籤不改值
    /// 的話，設定頁會顯示「反應優先」而手感是別的一組 —— 而且怎麼看都看不出哪裡錯。
    ///
    /// 這一條和 <c>SetJudgmentPreset</c> 的 Responsive 分支是一式兩份：那邊改了，
    /// 這邊要跟著改。
    /// </remarks>
    [Test]
    public void TheDefaultsMatchTheResponsivePreset()
    {
        var settings = new GameSettings();
        Assert.AreEqual((int)JudgmentPreset.Responsive, settings.judgmentPreset, "標籤");
        Assert.AreEqual(InputFrameMode.Off, settings.inputFrameMode);
        Assert.AreEqual(JudgmentTiming.Precise, settings.judgmentTiming);
        Assert.AreEqual(0f, settings.brushLookaheadMs);
        Assert.IsTrue(settings.retimeBetterPress);
        Assert.AreEqual(0, settings.earlyClaimLimitMs);
        Assert.IsTrue(settings.blockKeyChatter);
        Assert.IsTrue(settings.brushRejection);
    }

    /// <summary>
    /// 新玩家還沒挑過難度階。
    /// </summary>
    /// <remarks>
    /// -1 不是「某一階」，是「還沒挑過」—— 樂譜書靠它決定要不要預選
    /// （<c>SongScoreBookOverlay.FocusDefault</c>），卡片牌靠它決定要不要指著這首
    /// 最高的那一階。把作者存檔裡的 3（REAL）照搬過來，會讓每一個新玩家的每一首歌
    /// 都開在最難的那一份上。
    /// </remarks>
    [Test]
    public void ANewPlayerHasNotPickedADifficultyTier()
    {
        Assert.AreEqual(-1, new GameSettings().preferredDifficultyTier);
    }

    /// <summary>
    /// 判定窗維持本家的數字。
    /// </summary>
    /// <remarks>
    /// 41/82/108 是照本家判定文件訂的（§8.1 與 §2.2），而且設定頁沒有這一項可調。
    /// 作者的存檔裡還是 50/100/150，那是 2026-09-22 以前的舊初始值留下來的 ——
    /// 讀檔會保留存檔裡既有的欄位，所以新的初始值從來沒套用到他身上。那不是一個
    /// 選擇，所以不該被當成基準線搬回來。
    /// </remarks>
    [Test]
    public void TheJudgmentWindowsStayTheArcadeNumbers()
    {
        var settings = new GameSettings();
        Assert.AreEqual(41, settings.perfectMs);
        Assert.AreEqual(82, settings.greatMs);
        Assert.AreEqual(108, settings.goodMs);
    }

    /// <summary>手感：流速、落下方式、軌道、音量。</summary>
    /// <remarks>
    /// 舊的初始值不是任何人真的在玩的組合（流速 80、拋物線、實心大理石、
    /// 0.5×0.5 的鋼琴）。這一條釘的是「有人量過」這件事本身。
    /// </remarks>
    [Test]
    public void TheDefaultsAreTheMeasuredBaseline()
    {
        var settings = new GameSettings();
        Assert.AreEqual(InputModeType.MIDI, settings.inputMode, "彈琴的遊戲預設收琴");
        Assert.AreEqual(170f, settings.defaultSpeed);
        Assert.AreEqual(0, settings.noteFallMode, "0 = 傾斜");
        Assert.AreEqual(1f, settings.trackGlass, "軌道是一片玻璃");
        Assert.AreEqual(PianoSoundMode.Hardcore, settings.pianoSoundMode);
        Assert.AreEqual(0.8f, settings.musicVolume);
        Assert.AreEqual(1f, settings.pianoVolume);
        // 這兩個相乘才是實際響度，所以只改一個就是改音量。
        Assert.AreEqual(1f, settings.pianoVoiceVolume);
    }

    /// <summary>語言的初始值仍然是繁體中文。</summary>
    /// <remarks>
    /// 開場的語言選單（<c>LanguageChoiceCard</c>）是用**現在生效的語言**畫出來的那
    /// 一層之上的卡，而它自己只有語言的名字沒有別的字 —— 所以初始值選哪一種都不會
    /// 讓它變得看不懂。真正依賴這個值的是「還沒選就先看到的畫面」（載入頁、選曲
    /// 畫面已經建好的那些字）。
    /// </remarks>
    [Test]
    public void TheDefaultLanguageIsTraditionalChinese()
    {
        Assert.AreEqual(AppLanguage.TraditionalChinese, new GameSettings().language);
    }
}
