#!/usr/bin/env bash
# ExternalSongLibrary.LoadAll 的離線計時。不開 Unity。
#
# 用法：bash tools/run_song_lib_timing.sh <曲庫根目錄的上一層> [-v]
#       根目錄＝<上一層>/UserSongs。**請指向鏡像，不要指向真的曲庫** ——
#       EnsureCreated 會建資料夾、沒有 library.json 時還會寫一份。
#
# 做法見 tools/SongLibTimingTest.cs 的開頭；同 unity-offline-compile-check 最後一節。
set -eu
ROOT="d:/Nostalgia/Nostalgia-clone"
UNITY="/c/Program Files/Unity/Hub/Editor/6000.4.0f1/Editor/Data"
FW="8.0.16"
R="$UNITY/NetCoreRuntime/shared/Microsoft.NETCore.App/$FW"
NEWTONSOFT="$ROOT/Library/PackageCache/jillejr.newtonsoft.json-for-unity@f2c6cb098178/Plugins/Newtonsoft.Json AOT/Newtonsoft.Json.dll"
OUT="$ROOT/Library/asmcheck/songlib"
mkdir -p "$OUT"
cd "$ROOT"

refs="-r:\"$NEWTONSOFT\""
for f in "$R"/System.*.dll "$R"/netstandard.dll "$R"/mscorlib.dll; do
    case "$(basename "$f")" in *.Native.dll) continue;; esac
    refs="$refs -r:\"$f\""
done

SRC="tools/SongLibTimingTest.cs Assets/Scripts/GameManage/ExternalSongLibrary.cs"

eval "\"$UNITY/NetCoreRuntime/dotnet.exe\" \"$UNITY/DotNetSdkRoslyn/csc.dll\" -nologo \
  -nostdlib+ -target:exe -langversion:latest -nullable:disable \
  -out:\"$OUT/SongLibTimingTest.dll\" $refs $SRC" || exit 1

cat > "$OUT/SongLibTimingTest.runtimeconfig.json" <<JSON
{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"$FW"}}}
JSON
cp "$NEWTONSOFT" "$OUT/" 2>/dev/null || true

"$UNITY/NetCoreRuntime/dotnet.exe" "$OUT/SongLibTimingTest.dll" "$@"
