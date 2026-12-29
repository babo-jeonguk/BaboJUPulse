#!/usr/bin/env bash
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd -P)"
cd "$root"

if ! command -v shellcheck >/dev/null 2>&1; then
    printf 'check-workflow-shell: required command is unavailable: shellcheck\n' >&2
    exit 2
fi

version="$(shellcheck --version | awk '/^version:/ { print $2; exit }')"
minimum="0.9.0"
if [ "$(printf '%s\n%s\n' "$minimum" "$version" | sort -V | head -n 1)" != "$minimum" ]; then
    printf 'check-workflow-shell: ShellCheck %s or newer is required; found %s\n' \
        "$minimum" "$version" >&2
    exit 2
fi

files=(
    scripts/workflow/common.sh
    scripts/workflow/merge.sh
    scripts/workflow/validate.sh
    scripts/test-workflow.sh
)

printf 'check-workflow-shell: shellcheck=%s\n' "$version"
shellcheck --version | sed -n '/^version:/p'
shellcheck --external-sources --enable=check-extra-masked-returns "${files[@]}"
printf 'check-workflow-shell: result=pass\n'
