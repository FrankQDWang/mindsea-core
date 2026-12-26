#!/bin/sh
# Runs the same fights on the command line, in the Unity editor and in a small Mac player, and compares every bit.
#   Tools~/same.sh           compare
#   Tools~/same.sh --write   after a meant change of laws or kits: write Tests~/Fixtures/same.txt anew, then compare
# Needs a Unity editor. UNITY may name its executable, WORK a folder to keep the small project in for the next time.
set -eu
core=$(cd "$(dirname "$0")/.." && pwd)
UNITY=${UNITY:-$(ls -d /Applications/Unity/Hub/Editor/*/Unity.app/Contents/MacOS/Unity | tail -1)}
work=${WORK:-$(mktemp -d)}
mkdir -p "$work"
work=$(cd "$work" && pwd)
dotnet=$(command -v dotnet || echo "$(dirname "$UNITY")/../Resources/Scripting/DotNetSdk/dotnet")
known=$core/Tests~/Fixtures/same.txt

"$dotnet" build -v q -nologo -c Release "$core/Tests~/Mindsea.Core.Tests.csproj" --artifacts-path "$work/net" > "$work/net.log" || { cat "$work/net.log"; exit 1; }
"$dotnet" "$work/net/bin/Mindsea.Core.Tests/release/Mindsea.Core.Tests.dll" same "$core/Tests~" > "$work/dotnet.txt"
[ "${1:-}" != --write ] || cp "$work/dotnet.txt" "$known"

project=$work/unity
mkdir -p "$project/Assets/Editor" "$project/ProjectSettings" "$project/Packages/com.mindsea.core"
rm -rf "$project/Packages/com.mindsea.core/Runtime"
cp -R "$core/Runtime" "$core/Runtime.meta" "$core/package.json" "$core/package.json.meta" "$project/Packages/com.mindsea.core/"
cp "$core/Tests~/Same.cs" "$core/Tools~/same/SameInUnity.cs" "$project/Assets/"
cp "$core/Tools~/same/SameBuild.cs" "$project/Assets/Editor/"
echo '{"dependencies":{}}' > "$project/Packages/manifest.json"
unity() { "$UNITY" -batchmode -nographics -projectPath "$project" -logFile "$work/unity.log" "$@" || { grep -E "error CS|Exception|cense" "$work/unity.log" | sort -u | head -20; echo "Unity stopped, see $work/unity.log"; exit 1; }; }
rm -f "$work/editor.txt" "$work"/player-*.txt
unity -executeMethod SameBuild.Editor -kits "$core/Tests~" -out "$work/editor.txt"
unity -executeMethod SameBuild.Player
player=$project/Build/Same.app/Contents/MacOS/Same
for kind in arm64 x86_64; do
    arch -$kind /usr/bin/true 2> /dev/null || { echo "skipped the $kind player: this Mac cannot run it"; continue; }
    arch -$kind "$player" -batchmode -nographics -logFile "$work/player.log" -kits "$core/Tests~" -out "$work/player-$kind.txt" > /dev/null
done

bad=0
for got in "$work/dotnet.txt" "$work/editor.txt" "$work"/player-*.txt; do
    parted=$(diff "$known" "$got" | grep -c '^>' || true)
    echo "$(basename "$got" .txt): $parted of $(wc -l < "$known" | tr -d ' ') lines differ"
    [ "$parted" = 0 ] || bad=1
done
[ $bad = 0 ] || echo "To find where fight 7 parts: run each with 'same <Tests~> 7 600' or '-fight 7 -last 600' and compare the lines, one a step."
exit $bad
