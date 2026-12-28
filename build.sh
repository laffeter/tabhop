#!/usr/bin/env bash
# Tests everything, then puts a ready-to-copy app in dist/Tabhop. Works on Linux, WSL and macOS.
set -euo pipefail
cd "$(dirname "$0")"

# These do not depend on each other, so run them side by side.
dotnet test tests --nologo -v quiet & core=$!
dotnet build src/App -c Release --nologo -v quiet & app=$!
failed=0
wait $core || failed=1
wait $app || failed=1
[ $failed = 0 ] || { echo "Build failed"; exit 1; }

rm -rf dist/Tabhop
mkdir -p dist/Tabhop
cp src/App/bin/Release/net48/Tabhop.exe dist/Tabhop/
chmod +x dist/Tabhop/Tabhop.exe # so it can be started from WSL
echo "Built dist/Tabhop"
