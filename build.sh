#!/usr/bin/env bash
# Tests everything, then puts a ready-to-copy app in dist/Everytab. Works on Linux, WSL and macOS.
set -euo pipefail
cd "$(dirname "$0")"

# These three do not depend on each other, so run them side by side.
node --test tests/extension.test.mjs & extension=$!
dotnet test tests --nologo -v quiet & core=$!
dotnet build src/App -c Release --nologo -v quiet & app=$!
failed=0
wait $extension || failed=1
wait $core || failed=1
wait $app || failed=1
[ $failed = 0 ] || { echo "Build failed"; exit 1; }

rm -rf dist/Everytab
mkdir -p dist/Everytab
cp src/App/bin/Release/net48/Everytab.exe src/App/bin/Release/net48/Everytab.exe.config dist/Everytab/
echo "Built dist/Everytab"
