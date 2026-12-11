#!/usr/bin/env bash
# 幀率上限與 vsync 後備的離線測試。不開 Unity、不插琴。
#
# 做法照 unity-offline-compile-check 最後那一節：把**真正的** runtime .cs 和一層
# 最小的假 Unity API 一起編成 console 程式，用 Unity 自己附的 .NET 8 跑起來。
# 所以這裡驗的是出貨的那一份原始碼，MidiInputManager.cs 一個字都沒有改。
#
# 跑法：bash tools/run_frame_cap_test.sh [-v]
set -eu
ROOT="d:/Nostalgia/Nostalgia-clone"
UNITY="/c/Program Files/Unity/Hub/Editor/6000.4.0f1/Editor/Data"
FW="8.0.16"
R="$UNITY/NetCoreRuntime/shared/Microsoft.NETCore.App/$FW"
OUT="$ROOT/Library/asmcheck/framecap"
mkdir -p "$OUT"
cd "$ROOT"

# 只挑 managed 的參考。整個資料夾全收會噴 CS0009（coreclr/clrjit 是原生 DLL）。
refs=""
for f in "$R"/System.*.dll "$R"/netstandard.dll "$R"/mscorlib.dll; do
    case "$(basename "$f")" in *.Native.dll) continue;; esac
    refs="$refs -r:\"$f\""
done

SRC="tools/FrameCapTest.cs Assets/Scripts/DisplaySync.cs Assets/Scripts/Utils/PerformanceSettings.cs"

eval "\"$UNITY/NetCoreRuntime/dotnet.exe\" \"$UNITY/DotNetSdkRoslyn/csc.dll\" -nologo \
  -nostdlib+ -target:exe -langversion:latest -nullable:disable \
  -define:UNITY_2020_2_OR_NEWER \
  -out:\"$OUT/FrameCapTest.dll\" $refs $SRC" || exit 1

cat > "$OUT/FrameCapTest.runtimeconfig.json" <<JSON
{"runtimeOptions":{"tfm":"net8.0","framework":{"name":"Microsoft.NETCore.App","version":"$FW"}}}
JSON

"$UNITY/NetCoreRuntime/dotnet.exe" "$OUT/FrameCapTest.dll" "$@"
