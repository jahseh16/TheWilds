#!/usr/bin/env bash
# Run the C# rules without the Editor, UnityEngine, external packages or a player build.
set -euo pipefail
cd "$(dirname "$0")/.."
version=$(awk '/^m_EditorVersion:/ {print $2}' ../../../ProjectSettings/ProjectVersion.txt)
bin="${UNITY_DATA:-$HOME/Unity/Hub/Editor/$version/Editor/Data}/MonoBleedingEdge/bin"
tmp=$(mktemp -d)
trap 'rm -f "$tmp/GameplayTests.exe"; rmdir "$tmp"' EXIT
"$bin/mcs" -langversion:7.2 -warnaserror -out:"$tmp/GameplayTests.exe" Core/*.cs Building/*.cs Tests~/GameplayTests.cs
"$bin/mono" "$tmp/GameplayTests.exe"
