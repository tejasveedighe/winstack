#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")/.."
work=$(mktemp -d)
cleanup() {
    if [[ -n ${pid:-} ]]; then
        kill "$pid" 2>/dev/null || true
        wait "$pid" || true
    fi
    rm -rf "$work"
}
trap cleanup EXIT

dotnet restore -m:1
dotnet build -c Release --no-restore -m:1
dotnet test -c Release --no-build --logger 'trx;LogFileName=release.trx' --results-directory TestResults
dotnet publish WinStack -c Release --no-build -o "$work/app"
test -s "$work/app/wwwroot/_framework/blazor.web.js"

(
    cd "$work/app"
    export Storage__Directory="$work/data" ConnectionStrings__Postgres='' Accounts__Enabled=false
    exec dotnet WinStack.dll --urls http://127.0.0.1:0
) >"$work/server.log" 2>&1 &
pid=$!
for attempt in {1..60}; do
    url=$(grep -oE 'Now listening on: http://127\.0\.0\.1:[0-9]+' "$work/server.log" | cut -d' ' -f4 || true)
    [[ -n "$url" ]] && break
    kill -0 "$pid" 2>/dev/null || break
    sleep 0.5
done
if [[ -z "$url" ]]; then
    cat "$work/server.log" >&2
    exit 1
fi
for route in / /_framework/blazor.web.js; do
    status=$(curl -sS --max-time 15 -o "$work/body" -w '%{http_code}' "$url$route")
    echo "$route HTTP $status"
    [[ "$status" == 200 && -s "$work/body" ]]
    if [[ "$route" == / ]]; then
        grep -q 'Add your first win!' "$work/body"
    fi
done
tar -czf "$work/WinStack.tar.gz" -C "$work/app" .
mv "$work/WinStack.tar.gz" TestResults/
sha256sum TestResults/WinStack.tar.gz
