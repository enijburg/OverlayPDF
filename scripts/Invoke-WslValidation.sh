#!/usr/bin/env bash
set -euo pipefail

if [[ $# -ne 6 && $# -ne 7 && $# -ne 8 && $# -ne 9 && $# -ne 10 ]]; then
    echo "Usage: Invoke-WslValidation.sh BUNDLE REPORT REVISION CONFIGURATION LINE_FLOOR BRANCH_FLOOR [VISUAL=true|false] [NO_PROGRESS=true|false] [PACKAGES=true|false] [RELEASE=true|false]" >&2
    exit 2
fi
bundle=$1
report=$2
revision=$3
configuration=$4
line_floor=$5
branch_floor=$6
visual=${7:-false}
no_progress=${8:-false}
packages=${9:-false}
release=${10:-false}
if [[ "$release" != true && "$release" != false ]]; then
    echo 'Invalid release validation flag; expected true or false.' >&2
    exit 2
fi
if [[ "$packages" != true && "$packages" != false ]]; then
    echo 'Invalid package validation flag; expected true or false.' >&2
    exit 2
fi
if [[ "$no_progress" != true && "$no_progress" != false ]]; then
    echo 'Invalid progress flag; expected true or false.' >&2
    exit 2
fi
if [[ "$visual" != true && "$visual" != false ]]; then
    echo 'Invalid visual regression flag; expected true or false.' >&2
    exit 2
fi

for executable in git dotnet pwsh; do
    if ! command -v "$executable" >/dev/null 2>&1; then
        printf 'Missing Linux prerequisite: %s\n' "$executable" >&2
        exit 1
    fi
done

# Native Linux filesystem: Windows and Linux never share MSBuild/NuGet intermediates.
work=$(mktemp -d /tmp/overlaypdf-wsl.XXXXXXXX)
checkout="$work/repo"
cleanup() {
    local result=$?
    trap - EXIT
    if [[ -d "$checkout/artifacts/validation" ]]; then
        if ! mkdir -p "$report/validation" ||
           ! cp -R "$checkout/artifacts/validation/." "$report/validation/"; then
            printf 'Could not copy Linux reports; retained checkout at %s\n' "$checkout" >&2
            exit 1
        fi
    fi
    rm -rf -- "$work"
    exit "$result"
}
trap cleanup EXIT

git -c core.hooksPath=/dev/null clone --no-checkout -- "$bundle" "$checkout"
git -C "$checkout" -c core.autocrlf=false checkout --detach "$revision"
actual=$(git -C "$checkout" rev-parse HEAD)
if [[ "$actual" != "$revision" ]]; then
    printf 'Revision mismatch: expected %s, got %s\n' "$revision" "$actual" >&2
    exit 1
fi

cd "$checkout"
printf 'Linux revision: %s\n' "$actual"
printf 'Linux SDK: '
dotnet --version
validation_args=(-SkipPull -IncludePublish -Configuration "$configuration"
    -MinimumLineCoverage "$line_floor" -MinimumBranchCoverage "$branch_floor")
if [[ "$visual" == true ]]; then
    validation_args+=(-IncludeVisualRegression)
fi
if [[ "$no_progress" == true ]]; then
    validation_args+=(-NoProgress)
fi
if [[ "$packages" == true ]]; then
    validation_args+=(-IncludePackages)
fi
if [[ "$release" == true ]]; then
    validation_args+=(-IncludeRelease)
fi
pwsh -NoLogo -NoProfile -File ./scripts/Invoke-Validation.ps1 "${validation_args[@]}"
