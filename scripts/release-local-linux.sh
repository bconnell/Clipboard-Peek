#!/usr/bin/env bash
# Native Linux candidate. Build an isolated snapshot; leave the user's checkout untouched.
set -euo pipefail
export DOTNET_CLI_TELEMETRY_OPTOUT=1 DOTNET_NOLOGO=1 GIT_OPTIONAL_LOCKS=0 GIT_TERMINAL_PROMPT=0

repo="$(realpath "${1:-$(dirname "${BASH_SOURCE[0]}")/..}")"
output="$(realpath "${2:-$HOME/Downloads}")"
[[ -d "$repo" && -d "$output" ]] || { echo 'RELEASE BLOCKED: repository or output directory unavailable.' >&2; exit 1; }
[[ "$(uname -s)" == Linux && "$(uname -m)" == x86_64 ]] || { echo 'RELEASE BLOCKED: Linux x86_64 native host required.' >&2; exit 1; }
for tool in git dotnet timeout tar sha256sum realpath; do command -v "$tool" >/dev/null || { echo "RELEASE BLOCKED: required tool $tool missing." >&2; exit 1; }; done
[[ "$(git -C "$repo" rev-parse --show-toplevel)" == "$repo" ]] || { echo 'Unexpected Git root.' >&2; exit 1; }
sha="$(git -C "$repo" rev-parse HEAD)"
[[ "$sha" =~ ^[a-f0-9]{40}$ ]] || { echo 'Invalid source revision.' >&2; exit 1; }
stage="$(mktemp -d "${TMPDIR:-/tmp}/clipboardpeek-gate.XXXXXX")"
mkdir -p "$stage/source" "$stage/evidence" "$stage/package"
logs="$stage/evidence"
package_ready=0
smoke_passed=0
pending=""
publish_archive() {
    local source="$1" destination="$2" prior now hash verify
    [[ ! -L "$destination" ]] || { echo 'Refusing symbolic-link destination.' >&2; return 1; }
    prior=ABSENT
    if [[ -f "$destination" ]]; then prior="$(sha256sum "$destination" | cut -d ' ' -f 1)"; fi
    pending="$(mktemp "$output/.ClipboardPeek.XXXXXX")" || return 1
    tar -czf "$pending" -C "$source" . || return 1
    verify="$(mktemp -d "$stage/verify.XXXXXX")" || return 1
    tar -xzf "$pending" -C "$verify" || return 1
    diff -qr "$source" "$verify" || return 1
    if [[ -x "$source/ClipboardPeek" ]]; then test -x "$verify/ClipboardPeek" || return 1; fi
    now=ABSENT
    if [[ -f "$destination" ]]; then now="$(sha256sum "$destination" | cut -d ' ' -f 1)"; fi
    [[ "$prior" == "$now" && ! -L "$destination" ]] || { echo 'Destination changed during validation.' >&2; return 1; }
    hash="$(sha256sum "$pending" | cut -d ' ' -f 1)" || return 1
    mv -f -- "$pending" "$destination" || return 1
    pending=""
    [[ "$(sha256sum "$destination" | cut -d ' ' -f 1)" == "$hash" ]] || return 1
    echo "Archive: $destination"
    echo "SHA256: $hash"
}
cleanup() {
    local rc=$?
    trap - EXIT
    set +e
    [[ -z "$pending" ]] || { rm -f -- "$pending"; pending=""; }
    printf 'Source: %s\nPackage structure: %s\nVirtual display startup: %s\nHuman desktop/Wayland/release: OPEN\n' "$sha" "$package_ready" "$smoke_passed" > "$logs/status.txt"
    if publish_archive "$logs" "$output/ClipboardPeek-Validation-Evidence.tar.gz"; then
        rm -rf -- "$stage"
        echo 'Only owned temporary output retired.'
    else
        echo "Evidence publication failed; owned workspace retained: $stage" >&2
        rc=1
    fi
    exit "$rc"
}
trap cleanup EXIT
run() {
    local label="$1"; shift
    echo "[RUN] $label"
    timeout -k 5s 900s "$@" 2>&1 | tee "$logs/$label.txt"
    echo "[PASS] $label"
}
git -C "$repo" archive "$sha" | tar -xf - -C "$stage/source"
cd "$stage/source"
project=src/ClipboardPeek/ClipboardPeek.csproj
tests=tests/ClipboardPeek.Core.Tests/ClipboardPeek.Core.Tests.csproj
rid=linux-x64
feed=https://api.nuget.org/v3/index.json
test -f "$project"
sdk="$(dotnet --version)"
echo "Snapshot $sha; SDK $sdk. Existing checkout and package cache preserved."
free -m || true
df -h "$stage" || true
run restore-tests dotnet restore "$tests" --disable-parallel --disable-build-servers --source "$feed" -p:NuGetAuditMode=all
run core-tests dotnet run -c Release --no-restore --disable-build-servers --project "$tests"
run restore-portable dotnet restore "$project" -r "$rid" --disable-parallel --disable-build-servers --source "$feed" -p:PublishSingleFile=true -p:SelfContained=true -p:NuGetAuditMode=all
run dependencies dotnet run -c Release --no-build --project "$tests" -- --verify-dependencies "$rid" src/ClipboardPeek/obj/project.assets.json licenses/portable-dependencies.json "$sdk"
timeout -k 5s 120s dotnet list "$project" package --vulnerable --include-transitive --format json --no-restore --source "$feed" > "$logs/dependency-audit.json"
run verify-advisories dotnet run -c Release --no-build --project "$tests" -- --verify-nuget-audit "$logs/dependency-audit.json"
run publish dotnet publish "$project" -c Release -r "$rid" --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -p:DebugSymbols=false -m:1 --disable-build-servers --no-restore -o "$stage/publish"
exe="$stage/publish/ClipboardPeek"
test -x "$exe"
run verify-bundle dotnet run -c Release --no-build --project "$tests" -- --verify-bundle "$rid" "$exe" licenses/portable-dependencies.json

# Package and native visualization are independent. Preserve the verified
# candidate even when the display is unavailable, but never call that a release.
if command -v xvfb-run >/dev/null; then
    mkdir -p "$stage/smoke/home" "$stage/smoke/bundle"
    if timeout -k 2s 25s xvfb-run -a -s '-screen 0 1280x720x24 -nolisten tcp' bash -c '
        set +e
        HOME="$1/home" XDG_DATA_HOME="$1/home/data" XDG_CACHE_HOME="$1/home/cache" DOTNET_BUNDLE_EXTRACT_BASE_DIR="$1/bundle" timeout -k 2s 8s "$2"
        status=$?
        set -e
        test "$status" -eq 124
        echo "Executable remained live for the complete startup window."
    ' _ "$stage/smoke" "$exe" > "$logs/gui-smoke.log" 2>&1; then smoke_passed=1; else echo '[OPEN] Virtual-display startup failed; inspect GUI log.'; fi
else
    echo '[OPEN] Xvfb unavailable; no GUI execution claim.'
fi

cp -p "$exe" "$stage/package/"
cp LICENSE THIRD_PARTY_NOTICES.md "$stage/package/"
cp -R licenses "$stage/package/"
(
    cd "$stage/package"
    sha256sum ClipboardPeek > SHA256SUMS.txt
    printf 'Commit: %s\nSDK: %s\nCore, package provenance, advisory and bundle structure: PASS\nVirtual display startup: %s\nHuman X11/Wayland and final release: OPEN\n' "$sha" "$sdk" "$smoke_passed" > BUILD-INFO.txt
)
publish_archive "$stage/package" "$output/ClipboardPeek-linux-x64.tar.gz"
package_ready=1
if [[ "$smoke_passed" != 1 ]]; then
    echo 'INCOMPLETE: package verified, native startup gate open.'
    exit 2
fi
echo 'Scoped Linux candidate passed. Real desktop acceptance and release remain open.'
