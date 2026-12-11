using System;
using System.Collections.Generic;
using System.IO;

// ───────────────────────────────────────────────────────────────────────────
// ExternalSongLibrary.LoadAll 的離線計時。
//
// 同一招（見 tools/ExternalSongLibrarySmokeTest.cs）：補一層最小的假 Unity API，
// 把**真正的** Assets/Scripts/GameManage/ExternalSongLibrary.cs 編成 console 程式
// 跑。那個檔一個字都沒改。
//
// 為什麼要這樣量：建置版的 [SelectBoot] 報 songs=2101ms，佔「第一次進選曲」整段
// Start 的 89.5%。要確認原因、以及確認修法真的有效，不能每次都出一版遊戲。
//
// 跑法：bash tools/run_song_lib_timing.sh <曲庫根目錄的上一層>
//       （根目錄＝<上一層>/UserSongs；請指向鏡像，不要指向真的曲庫）
// ───────────────────────────────────────────────────────────────────────────

namespace UnityEngine
{
    public static class Application
    {
        public static string persistentDataPath = ".";
        public static string dataPath = ".";
        // Editor 專屬的「從 Songs_backup 補曲子」那一段要關掉：它會動磁碟。
        public static bool isEditor = false;
        public static bool isMobilePlatform = false;
    }

    public static class Debug
    {
        public static bool Verbose;
        public static readonly List<string> Lines = new List<string>();
        public static void Log(object m) => Keep("log", m);
        public static void LogWarning(object m) => Keep("warn", m);
        public static void LogError(object m) => Keep("error", m);
        private static void Keep(string kind, object m)
        {
            string s = m == null ? "" : m.ToString();
            Lines.Add(s);
            if (Verbose || s.StartsWith("[SongLib]")) Console.WriteLine("    " + s);
        }
    }

    public static class Mathf
    {
        public static int Clamp(int v, int lo, int hi) => v < lo ? lo : (v > hi ? hi : v);
        public static float Clamp(float v, float lo, float hi) => v < lo ? lo : (v > hi ? hi : v);
    }
}

/// <summary>在地化的替身：只要把參數填回去就夠了。</summary>
public static class Localize
{
    public static string S(string zhTraditional) => zhTraditional;

    public static string SF(string format, params object[] args)
    {
        try { return string.Format(format, args); }
        catch { return format; }
    }
}

internal static class SongLibTimingTest
{
    private static int Main(string[] args)
    {
        try { Console.OutputEncoding = System.Text.Encoding.UTF8; } catch { }
        if (args.Length < 1)
        {
            Console.Error.WriteLine("用法: SongLibTimingTest <曲庫根目錄的上一層> [-v]");
            return 2;
        }
        UnityEngine.Debug.Verbose = Array.IndexOf(args, "-v") >= 0;
        // RootPath 用的是 dataPath/../UserSongs（exe 旁邊那一份），不是
        // persistentDataPath。所以 dataPath 要指到根目錄底下一層。
        string root = Path.GetFullPath(args[0]);
        UnityEngine.Application.persistentDataPath = root;
        UnityEngine.Application.dataPath = Path.Combine(root, "Game_Data");

        Console.WriteLine("ExternalSongLibrary.LoadAll 離線計時（真的 ExternalSongLibrary.cs）");
        Console.WriteLine("  曲庫根目錄 = " + ExternalSongLibrary.RootPath);
        if (!Directory.Exists(ExternalSongLibrary.RootPath))
        {
            Console.Error.WriteLine("  找不到那個資料夾。");
            return 2;
        }

        // 三輪：第一輪含作業系統的目錄快取冷啟動，後兩輪才是穩定值。
        for (int round = 1; round <= 3; round++)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            List<ExternalSongLibrary.LoadedSong> songs =
                ExternalSongLibrary.LoadAll(out List<string> warnings);
            watch.Stop();
            Console.WriteLine($"  第 {round} 輪：{watch.ElapsedMilliseconds}ms  曲目={songs.Count}  警告={warnings.Count}");
        }

        Console.WriteLine();
        Console.WriteLine("  （上面每一輪印出來的 [SongLib] 那一行帶 resolves 和 folderScans：");
        Console.WriteLine("    resolves 遠大於 folderScans 就表示資料夾列舉的快取有命中。）");
        return 0;
    }
}
