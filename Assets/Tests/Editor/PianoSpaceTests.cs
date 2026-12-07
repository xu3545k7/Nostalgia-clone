using System.IO;
using NUnit.Framework;
using UnityEngine;

/// <summary>
/// 鋼琴的空間感：鍵道的擺位，以及房間那條 bus 和程式對不對得上。
/// </summary>
/// <remarks>
/// 這兩件事壞掉的時候都**不會報錯**，只是聲音不對：擺位反了就是一台低音在右邊的
/// 鋼琴，bus 的參數名字對不上就是完全沒有房間（而程式會安靜地走後備路徑）。
/// </remarks>
[TestFixture]
public class PianoSpaceTests
{
    /// <summary>
    /// 低音在左、高音在右，以玩家坐在琴前為準。
    /// </summary>
    [Test]
    public void TheBassSitsOnTheLeft()
    {
        Assert.AreEqual(-0.45f, PianoVoiceManager.PanCurve(21, 0.45f), 0.001f, "A0 在最左");
        Assert.AreEqual(0.45f, PianoVoiceManager.PanCurve(108, 0.45f), 0.001f, "C8 在最右");
        Assert.Less(PianoVoiceManager.PanCurve(60, 0.45f), 0f, "中央 C 略偏左");
        Assert.Greater(PianoVoiceManager.PanCurve(72, 0.45f),
            PianoVoiceManager.PanCurve(48, 0.45f), "高的那一顆一定比低的那一顆右");
    }

    /// <summary>範圍外的音高夾在兩端，不會跑到喇叭外面去。</summary>
    [Test]
    public void PitchesOutsideTheKeyboardAreClamped()
    {
        Assert.AreEqual(-0.45f, PianoVoiceManager.PanCurve(0, 0.45f), 0.001f);
        Assert.AreEqual(0.45f, PianoVoiceManager.PanCurve(127, 0.45f), 0.001f);
    }

    /// <summary>
    /// 空間感 0 要回到原本那個聲音：所有音都在正中央。
    /// </summary>
    /// <remarks>
    /// 那一格的意思是「關掉」，而關掉必須是**完全**關掉 —— 只關房間不收擺位的話，
    /// 玩家會覺得設定沒生效。
    /// </remarks>
    [Test]
    public void ZeroSpaceIsDeadCentre()
    {
        Assert.AreEqual(0f, PianoVoiceManager.PanCurve(21, 0f), 0.0001f);
        Assert.AreEqual(0f, PianoVoiceManager.PanCurve(108, 0f), 0.0001f);
    }

    /// <summary>
    /// 房間那條 bus 和程式裡的名字必須一致。
    /// </summary>
    /// <remarks>
    /// 程式用 <c>Resources.Load&lt;AudioMixer&gt;("PianoRoom")</c> 找資產、用群組
    /// 名稱 "PianoRoom" 找群組、用 <c>SetFloat("PianoRoomWet")</c> 推音量。三個名字
    /// 分別住在一個 .mixer 的 YAML 和一支 C# 裡，**對不上的時候沒有任何錯誤**：
    /// 載不到就安靜地退到反射區，參數名錯就安靜地不動。
    ///
    /// 這一條讀的是檔案本身而不是載進來的資產：在 Editor 測試裡資產可能還沒匯入，
    /// 而這一條要驗的正是「檔案裡寫的是什麼」。
    /// </remarks>
    [Test]
    public void TheRoomBusMatchesTheNamesTheCodeUses()
    {
        string path = Path.Combine(Application.dataPath, "Resources/PianoRoom.mixer");
        Assert.IsTrue(File.Exists(path), "Assets/Resources/PianoRoom.mixer 不見了");
        string text = File.ReadAllText(path);

        StringAssert.Contains("m_Name: PianoRoom", text, "混音器自己的名字");
        StringAssert.Contains("m_EffectName: SFX Reverb", text, "房間是哪一種效果");
        StringAssert.Contains("name: PianoRoomWet", text, "expose 出來的那個參數");
        StringAssert.Contains("m_ParameterName: Room", text, "被 expose 的是房間本體的音量");
        // 殘響的尾巴本來就會低於休眠門檻。開著休眠會把尾巴切掉，而這條 bus 存在
        // 的理由就是那條尾巴。
        StringAssert.Contains("m_EnableSuspend: 0", text, "這條 bus 不能自己休眠");
    }
}
