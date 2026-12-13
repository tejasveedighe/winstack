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
password="Aa1!$(cat /proc/sys/kernel/random/uuid)"

(
    cd "$work/app"
    export Storage__Directory="$work/data" ConnectionStrings__Postgres=''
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
request() {
    local route=$1 expected=$2
    shift 2
    local status
    status=$(curl -sS --max-time 15 -b "$work/cookies" -c "$work/cookies" \
        -o "$work/body" -w '%{http_code}' "$@" "$url$route")
    echo "$route HTTP $status"
    [[ "$status" == "$expected" ]]
}
token() {
    grep -oE 'name="__RequestVerificationToken" value="[^"]+"' "$work/body" | head -1 | cut -d'"' -f4
}
request / 302
request /_framework/blazor.web.js 200
test -s "$work/body"
request /js/accounts.js 200
request /register 200
request /register 200 --data-urlencode "__RequestVerificationToken=$(token)" \
    -d "username=smoke&password=short"
grep -Eq 'role="alert">[^<]+' "$work/body"
request /register 302 --data-urlencode "__RequestVerificationToken=$(token)" \
    -d "username=smoke&password=$password"
request / 200
grep -q 'Add your first win!' "$work/body"
grep -q '>Logout</button>' "$work/body"
request /logout 302 --data-urlencode "__RequestVerificationToken=$(token)"
request / 302
request /login 200
request /login 200 --data-urlencode "__RequestVerificationToken=$(token)" \
    -d "username=smoke&password=incorrect"
grep -q 'username or password is incorrect' "$work/body"
request /login 302 --data-urlencode "__RequestVerificationToken=$(token)" \
    -d "username=smoke&password=$password"
request / 200
tar -czf "$work/WinStack.tar.gz" -C "$work/app" .
mv "$work/WinStack.tar.gz" TestResults/
sha256sum TestResults/WinStack.tar.gz
