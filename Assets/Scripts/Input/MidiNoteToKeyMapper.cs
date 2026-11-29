using System.Collections.Generic;
using UnityEngine;

public class MidiNoteToKeyMapper
{
    // 你的 28 鍵 note 對應表
    private static readonly int[] midiNotes = new int[]
    {
        36, 38, 40, 41, 43, 45, 47, 48, 50, 52, 53, 55, 57, 59, 60, 62, 64, 65, 67, 69, 71, 72, 74, 76, 77, 79, 81, 83
    };
    // The middle 28 white keys of a standard 88-key piano (A0-C8).
    // Black keys and notes outside this range are intentionally ignored.
    private static readonly int[] centralPianoWhiteNotes = new int[]
    {
        41, 43, 45, 47, 48, 50, 52, 53, 55, 57, 59, 60, 62, 64,
        65, 67, 69, 71, 72, 74, 76, 77, 79, 81, 83, 84, 86, 88
    };

    // 建立 note->key 映射表
    private static readonly Dictionary<int, int> noteToKey = new Dictionary<int, int>();
    private static readonly Dictionary<int, int> centralPianoNoteToKey =
        new Dictionary<int, int>();
    static MidiNoteToKeyMapper()
    {
        for (int i = 0; i < midiNotes.Length; i++)
        {
            noteToKey[midiNotes[i]] = i;
        }
        for (int i = 0; i < centralPianoWhiteNotes.Length; i++)
        {
            centralPianoNoteToKey[centralPianoWhiteNotes[i]] = i;
        }
    }

    // 取得對應的遊戲鍵位（找不到回傳 -1）
    public static int GetKeyIndex(int midiNote)
    {
        SettingsManager settings = SettingsManager.Instance;
        InputModeType mode = settings != null ? settings.InputMode : InputModeType.Keyboard;
        if (mode == InputModeType.MidiAdaptive)
        {
            int[] laneNotes = settings.MidiAdaptiveLaneNotes;
            if (laneNotes != null) return GetAdaptiveKeyIndex(midiNote, laneNotes);
            // 還沒刷過鍵：先照 MIDI 鍵盤那一套，至少按下去有東西。
            mode = InputModeType.MidiKeyboard;
        }
        Dictionary<int, int> mapping = mode == InputModeType.MidiKeyboard
            ? centralPianoNoteToKey
            : noteToKey;
        if (mapping.TryGetValue(midiNote, out int key))
            return key;
        return -1;
    }

    // ── 自適應：刷一遍鍵，從刷到的鍵裡挑 28 顆，一鍵一道 ───────────────────

    public const int LaneCount = 28;

    /// <summary>一次刷鍵至少要刷到這麼多顆不同的鍵才算數。</summary>
    /// <remarks>擋住「只是隨手按了幾下」把校正蓋掉。</remarks>
    public const int MinSweepKeys = 12;

    private static int[] adaptiveSource;
    private static readonly int[] adaptiveTable = new int[128];

    /// <summary>這個音是不是白鍵。</summary>
    public static bool IsWhiteKey(int midiNote)
    {
        switch (((midiNote % 12) + 12) % 12)
        {
            case 1: case 3: case 6: case 8: case 10: return false;
            default: return true;
        }
    }

    /// <summary>
    /// 從一次刷鍵刷到的鍵裡挑出 28 道（長度 28，-1 是沒有鍵的道）。
    /// </summary>
    /// <remarks>
    /// 一鍵一道，不攤、不跳：
    /// <list type="number">
    /// <item>刷到的白鍵有 28 顆以上：只用白鍵（和「MIDI 鍵盤」同一個手感），取正中間
    /// 連續的 28 顆。88 鍵刷到底就是中間那 28 個白鍵。</item>
    /// <item>白鍵不夠、全部的鍵夠：黑鍵也算，一樣取正中間 28 顆。</item>
    /// <item>全部加起來都不到 28 顆：每顆一道，放在中間，兩邊彈不到的道空著。</item>
    /// </list>
    /// 刷鍵常常會漏掉一兩顆。漏掉的那顆就是沒被選上；再刷一次就好。
    /// </remarks>
    public static int[] ChooseLaneNotes(IEnumerable<int> sweptNotes)
    {
        var distinct = new SortedSet<int>();
        foreach (int n in sweptNotes) if (n >= 0 && n <= 127) distinct.Add(n);

        var whites = new List<int>();
        foreach (int n in distinct) if (IsWhiteKey(n)) whites.Add(n);
        List<int> pool = whites.Count >= LaneCount ? whites : new List<int>(distinct);

        var lanes = new int[LaneCount];
        for (int i = 0; i < LaneCount; i++) lanes[i] = -1;

        if (pool.Count >= LaneCount)
        {
            int start = (pool.Count - LaneCount) / 2;
            for (int i = 0; i < LaneCount; i++) lanes[i] = pool[start + i];
        }
        else
        {
            int offset = (LaneCount - pool.Count) / 2;
            for (int i = 0; i < pool.Count; i++) lanes[offset + i] = pool[i];
        }
        return lanes;
    }

    /// <summary>照校正好的 28 道查這個音落在第幾道（沒選上的鍵回傳 -1）。</summary>
    public static int GetAdaptiveKeyIndex(int midiNote, int[] laneNotes)
    {
        if (midiNote < 0 || midiNote > 127 || laneNotes == null) return -1;
        if (!ReferenceEquals(laneNotes, adaptiveSource))
        {
            adaptiveSource = laneNotes;
            for (int i = 0; i < adaptiveTable.Length; i++) adaptiveTable[i] = -1;
            for (int lane = 0; lane < laneNotes.Length && lane < LaneCount; lane++)
            {
                int n = laneNotes[lane];
                if (n >= 0 && n <= 127) adaptiveTable[n] = lane;
            }
        }
        return adaptiveTable[midiNote];
    }

    private static readonly string[] PitchNames =
        { "C", "C#", "D", "D#", "E", "F", "F#", "G", "G#", "A", "A#", "B" };

    /// <summary>音名，例如 60 → C4。</summary>
    public static string NoteName(int midiNote) =>
        midiNote < 0 ? "-" : PitchNames[midiNote % 12] + (midiNote / 12 - 1);
}

// 範例：在 GameManager 或 MIDIInputManager 使用
// HandleMidiNoteOn(int note, float velocity)
// int keyIndex = MidiNoteToKeyMapper.GetKeyIndex(note);
// if (keyIndex >= 0) { /* 處理 keyIndex 與 velocity */ }
