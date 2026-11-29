using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;

/// <summary>
/// 刷鍵挑 28 道：<see cref="MidiNoteToKeyMapper.ChooseLaneNotes"/>。
/// </summary>
public class MidiSweepLaneTests
{
    private static IEnumerable<int> Range(int low, int high) => Enumerable.Range(low, high - low + 1);

    [Test]
    public void FullPiano_UsesCentral28WhiteKeys_OneKeyPerLane()
    {
        int[] lanes = MidiNoteToKeyMapper.ChooseLaneNotes(Range(21, 108));
        Assert.AreEqual(28, lanes.Length);
        Assert.IsTrue(lanes.All(MidiNoteToKeyMapper.IsWhiteKey));
        Assert.AreEqual(28, lanes.Distinct().Count());
        // 52 個白鍵取中間 28 個：F2（41）到 F6（88），和「MIDI 鍵盤」模式那 28 顆一樣。
        Assert.AreEqual(41, lanes[0]);
        Assert.AreEqual(88, lanes[27]);
        for (int i = 1; i < 28; i++) Assert.Greater(lanes[i], lanes[i - 1]);
    }

    [Test]
    public void SweepOrderAndRepeats_DoNotMatter()
    {
        var down = Range(36, 96).Reverse().ToList();
        down.AddRange(Range(40, 60));
        CollectionAssert.AreEqual(MidiNoteToKeyMapper.ChooseLaneNotes(Range(36, 96)),
            MidiNoteToKeyMapper.ChooseLaneNotes(down));
    }

    [Test]
    public void FortyNineKeys_NotEnoughWhites_UsesBlackKeysToo()
    {
        // 49 鍵 C2–C6：29 個白鍵，剛好夠，只用白鍵。
        Assert.IsTrue(MidiNoteToKeyMapper.ChooseLaneNotes(Range(36, 84)).All(MidiNoteToKeyMapper.IsWhiteKey));
        // 37 鍵 C3–C6：22 個白鍵，不夠 —— 黑鍵也算，取中間 28 顆連續的鍵。
        int[] lanes = MidiNoteToKeyMapper.ChooseLaneNotes(Range(48, 84));
        Assert.IsTrue(lanes.All(n => n >= 0));
        Assert.IsTrue(lanes.Any(n => !MidiNoteToKeyMapper.IsWhiteKey(n)));
        for (int i = 1; i < 28; i++) Assert.AreEqual(lanes[i - 1] + 1, lanes[i]);
    }

    [Test]
    public void TwentyFiveKeys_CenteredWithEmptyEdges()
    {
        int[] lanes = MidiNoteToKeyMapper.ChooseLaneNotes(Range(48, 72));
        Assert.AreEqual(-1, lanes[0]);
        Assert.AreEqual(48, lanes[1]);
        Assert.AreEqual(72, lanes[25]);
        Assert.AreEqual(-1, lanes[26]);
        Assert.AreEqual(-1, lanes[27]);
    }

    [Test]
    public void KeyIndex_MapsChosenKeysOnly()
    {
        int[] lanes = MidiNoteToKeyMapper.ChooseLaneNotes(Range(21, 108));
        for (int lane = 0; lane < 28; lane++)
            Assert.AreEqual(lane, MidiNoteToKeyMapper.GetAdaptiveKeyIndex(lanes[lane], lanes));
        Assert.AreEqual(-1, MidiNoteToKeyMapper.GetAdaptiveKeyIndex(21, lanes));
        Assert.AreEqual(-1, MidiNoteToKeyMapper.GetAdaptiveKeyIndex(lanes[0] + 1, lanes)); // 黑鍵
    }
}
