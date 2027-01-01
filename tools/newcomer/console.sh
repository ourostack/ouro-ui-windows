#!/usr/bin/env bash
# Does what the README's "Declare your actions" says, as somebody who installed Ouro.Actions and has no clone: the package from a local
# feed, the README's own files, the generate command, a build and a run. Then the mistakes it must explain.
# Usage, from the repository's root: tools/newcomer/console.sh   (needs dotnet 10 and Node 22.18 or later)
set -euo pipefail
repo="$PWD"
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT
export NUGET_PACKAGES="$work/cache"
dotnet pack "$repo/src/Ouro.Actions" -c Release -o "$work/feed" -p:Version=0.0.0-newcomer
mkdir "$work/app"
cp "$repo"/tools/newcomer/console/* "$work/app"
cd "$work/app"
dotnet new nugetconfig
dotnet nuget add source "$work/feed" --name local
dotnet add package Ouro.Actions --version 0.0.0-newcomer

# fails <what> <words it must say> <command...>
fails() {
  local what="$1" words="$2"
  shift 2
  if "$@" >"$work/said" 2>&1; then
    echo "::error::$what: it passed, and should have failed"
    exit 1
  fi
  if ! grep -qF "$words" "$work/said"; then
    cat "$work/said"
    echo "::error::$what: it didn't say \"$words\""
    exit 1
  fi
  echo "ok: $what"
}

fails "no actions file" "OuroActions found no actions file in" dotnet build -t:OuroActions
node "$repo/tools/newcomer/from-readme.mts" . my.actions.mts ShoppingHandler.cs
mkdir "$work/old"
printf '#!/bin/sh\nexit 1\n' >"$work/old/node"
chmod +x "$work/old/node"
fails "a Node too old to run the generator" "OuroActions needs Node.js 22.18 or later" env PATH="$work/old:$PATH" dotnet build -t:OuroActions

dotnet build -t:OuroActions
for f in OuroActions.g.cs app-actions.json mcpb.manifest.json doors.json; do test -s "Generated/$f"; done
dotnet build
dotnet run --no-build | tee "$work/ran"
printf 'Done: oat milk\nFailed: Give the item a name, such as oat milk.\nadd-item: Failed\n' | diff - "$work/ran"
printf 'Ouro.Actions.OuroReports.ReportAction(args[0], () => { });\n' >>Program.cs
fails "a report named by what somebody typed" "error CA1857" dotnet build
cp "$repo/tools/newcomer/console/Program.cs" .
node ouro/ouro-actions-windows.mts check my.actions.mts Generated
node ouro/ouro-a2ui-catalog.mts catalog my.actions.mts catalog.json
test -s catalog.json

# Git on Windows turns LF into CRLF in a checkout; the README's .gitattributes line keeps the check passing.
git init -q "$work"
grep -m1 '^Generated/\* ' "$repo/README.md" >.gitattributes
git add .gitattributes my.actions.mts ouro Generated
git -c user.name=newcomer -c user.email=newcomer@example.invalid commit -qm "Start"
git -c core.autocrlf=true clone -q "$work" "$work/windows"
grep -q $'\r' "$work/windows/app/my.actions.mts" || { echo "::error::the clone has no Windows line endings, so this checks nothing"; exit 1; }
(cd "$work/windows/app" && node ouro/ouro-actions-windows.mts check my.actions.mts Generated)

sed -i 's/TargetFramework>/TargetFrameworks>/g' HelloOuro.csproj
dotnet build -t:OuroActions -f net10.0
sed -i 's/TargetFrameworks>/TargetFramework>/g' HelloOuro.csproj

cp my.actions.mts other.actions.mts
fails "two actions files" "OuroActions found 2 actions files" dotnet build -t:OuroActions
dotnet build -t:OuroActions -p:OuroActionsFile=my.actions.mts
rm other.actions.mts
sed -i 's/Add to list/Put on the list/' my.actions.mts
sed -i 's/label: "Put on the list"/label: ""/' my.actions.mts
fails "an empty label, in a log" "label is empty" dotnet build -t:OuroActions --tl:off
fails "an empty label, in a terminal" "label is empty" dotnet build -t:OuroActions --tl:on
sed -i 's/label: ""/label: "Put on the list"/' my.actions.mts
fails "generated files out of date" "drifted from its declaration" node ouro/ouro-actions-windows.mts check my.actions.mts Generated
echo "newcomer: the README's actions generate, build and run from the package alone"
