#!/usr/bin/env bash
# Tests everything, then puts a ready-to-copy app in dist/Everytab. Works on Linux, WSL and macOS.
set -euo pipefail
cd "$(dirname "$0")"
node --test tests/extension.test.mjs
dotnet test tests --nologo -v quiet
dotnet build src/App -c Release --nologo -v quiet
rm -rf dist/Everytab
mkdir -p dist/Everytab/extension
cp src/App/bin/Release/net48/Everytab.exe src/App/bin/Release/net48/Everytab.exe.config dist/Everytab/
cp extension/manifest.json extension/*.js extension/popup.html dist/Everytab/extension/
echo "Built dist/Everytab"
