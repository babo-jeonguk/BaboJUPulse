#!/usr/bin/env bash
# Synthetic cases for the workflow entry points. Uses temporary Git repositories
# and stubbed GitHub commands. It never contacts GitHub and never uses private
# data.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd -P)"
fixture="$(mktemp -d)"
output="$(mktemp)"
trap 'rm -rf "$fixture"; rm -f "$output"' EXIT

if ! real_git="$(command -v git)"; then
    printf 'test-workflow: required command is unavailable: git\n' >&2
    exit 2
fi

passed=0
failed=0
status=0

fail() {
    echo "FAIL: $1" >&2
    failed=$((failed + 1))
}

ok() {
    passed=$((passed + 1))
}

assert_exit() {
    local expected=$1
    local label=$2
    if [ "$status" -eq "$expected" ]; then
        ok
    else
        fail "$label: expected exit $expected, got $status"
    fi
}

assert_equals() {
    local expected=$1
    local actual=$2
    local label=$3
    if [ "$actual" = "$expected" ]; then
        ok
    else
        fail "$label: expected '$expected', got '$actual'"
    fi
}

assert_contains() {
    local expected=$1
    local label=$2
    if grep -Fq -- "$expected" "$output"; then
        ok
    else
        fail "$label: output did not contain '$expected'"
        sed -n '1,40p' "$output" >&2
    fi
}

assert_not_contains() {
    local unexpected=$1
    local label=$2
    if grep -Fq -- "$unexpected" "$output"; then
        fail "$label: output unexpectedly contained '$unexpected'"
    else
        ok
    fi
}

run_at() {
    local directory=$1
    shift
    set +e
    (cd "$directory" && bash "$@") >"$output" 2>&1
    status=$?
    set -e
}

bin="$fixture/bin"
mkdir -p "$bin"
gh_stub="$bin/gh"
git_stub="$bin/git-workflow"
gh_log="$fixture/gh.log"
: > "$gh_log"
export STUB_REPOSITORY="owner/repo"
export REAL_GIT="$real_git"

write_stubs() {
    cat > "$gh_stub" <<'STUB'
#!/usr/bin/env bash
set -euo pipefail
case "$*" in
    "repo view"*)
        if [ "${STUB_GH_FAIL:-0}" = "1" ]; then
            exit 1
        fi
        printf '%s\n' "${STUB_REPOSITORY:-owner/repo}"
        ;;
    "pr view"*"json state"*)
        printf '%s\n' "${STUB_PR_STATE:-MERGED}"
        ;;
    "pr view"*"--json headRefOid --jq"*)
        printf '%s\n' "${STUB_PR_HEAD_AFTER:-$(cut -d $'\x1f' -f 5 <<< "$STUB_PR_RECORD")}"
        ;;
    "pr view"*)
        printf '%s\n' "$STUB_PR_RECORD"
        ;;
    "pr checks"*)
        printf '%b' "${STUB_CHECKS:-build\x1fSUCCESS\x1fpass\n}"
        exit "${STUB_CHECKS_EXIT:-0}"
        ;;
    "pr merge"*)
        printf '%s\n' "$*" >> "${STUB_GH_LOG:-/dev/null}"
        printf 'merged\n'
        ;;
    *)
        printf 'unexpected gh invocation: %s\n' "$*" >&2
        exit 1
        ;;
esac
STUB
    chmod +x "$gh_stub"

    cat > "$git_stub" <<'STUB'
#!/usr/bin/env bash
set -euo pipefail
real_git=${REAL_GIT:?}
if [ "${STUB_GIT_FAIL_RECORD:-0}" = "1" ] && [[ " $* " == *" update-ref refs/worktree/"* ]]; then
    exit 128
fi
exec "$real_git" "$@"
STUB
    chmod +x "$git_stub"
}
write_stubs

export GH_BIN="$gh_stub"
export GIT_BIN="$git_stub"
export STUB_GH_LOG="$gh_log"

configure_repo() {
    local repo=$1
    git -C "$repo" config user.name "Workflow Test"
    git -C "$repo" config user.email "workflow@example.test"
    git -C "$repo" config commit.gpgsign false
    git -C "$repo" config core.hooksPath /dev/null
}

make_repository() {
    local base=$1
    mkdir -p "$base"
    git init --bare -q "$base/origin.git"
    git init -q "$base/seed"
    git -C "$base/seed" checkout -q -b main
    configure_repo "$base/seed"
    printf 'base\n' > "$base/seed/file.txt"
    git -C "$base/seed" add file.txt
    git -C "$base/seed" commit -q -m "chore: base"
    git -C "$base/seed" remote add origin "https://github.com/${STUB_REPOSITORY}.git"
    git -C "$base/seed" config "url.$base/origin.git.insteadOf" "https://github.com/${STUB_REPOSITORY}.git"
    git -C "$base/seed" push -q -u origin main
}

# --- Review range ------------------------------------------------------------

range_fixture="$fixture/range"
make_repository "$range_fixture"
range_seed="$range_fixture/seed"
range_base=$(git -C "$range_seed" rev-parse HEAD)
printf 'second\n' >> "$range_seed/file.txt"
git -C "$range_seed" commit -q -am "feat: second"
printf 'third\n' >> "$range_seed/file.txt"
git -C "$range_seed" commit -q -am "feat: third"
git -C "$range_seed" push -q origin main
range_head=$(git -C "$range_seed" rev-parse HEAD)

run_at "$range_seed" "$root/scripts/workflow/validate.sh" range \
    --base "$range_base" --head "$range_head"
assert_exit 0 "validate range"
assert_contains "validate: commits=2" "validate range"
assert_contains "validate: diffstat_begin" "validate range"

run_at "$range_seed" "$root/scripts/workflow/validate.sh" range \
    --base "$range_head" --head "$range_base"
assert_exit 1 "validate range reversed"

run_at "$range_seed" "$root/scripts/workflow/validate.sh" targeted
assert_exit 2 "validate targeted without checks"

validate_fixture="$fixture/validate"
mkdir -p "$validate_fixture/scripts"
git init -q "$validate_fixture"
configure_repo "$validate_fixture"
printf '#!/usr/bin/env bash\nexit 1\n' > "$validate_fixture/scripts/test-check-documentation.sh"
printf '#!/usr/bin/env bash\nexit 0\n' > "$validate_fixture/scripts/check-documentation.sh"
chmod +x "$validate_fixture/scripts/test-check-documentation.sh" "$validate_fixture/scripts/check-documentation.sh"
printf 'fixture\n' > "$validate_fixture/file.txt"
git -C "$validate_fixture" add .
git -C "$validate_fixture" commit -q -m "chore: validation fixture"

run_at "$validate_fixture" "$root/scripts/workflow/validate.sh" targeted --docs
assert_exit 1 "validate compound failure"
assert_contains "validate: check=docs result=fail" "validate compound failure"
assert_contains "validate: repository=" "validate compound failure"
assert_contains "validate: commit=" "validate compound failure"
assert_contains "validate: dirty=" "validate compound failure"
assert_contains "validate: result=fail" "validate compound failure"

mkdir -p "$validate_fixture/subdirectory"
run_at "$validate_fixture/subdirectory" "$root/scripts/workflow/validate.sh" targeted --docs
assert_exit 1 "validate from subdirectory"
assert_contains "validate: repository=" "validate from subdirectory"
assert_contains "validate: check=docs result=fail" "validate from subdirectory"

# --- Validation selection, ordering, and prerequisites ----------------------

dotnet_stub="$bin/dotnet"
dotnet_log="$fixture/dotnet.log"
cat > "$dotnet_stub" <<'STUB'
#!/usr/bin/env bash
set -euo pipefail
# Quoted, so that the log keeps the argument boundaries.
{ printf '%q ' "$@"; printf '\n'; } >> "${STUB_DOTNET_LOG:-/dev/null}"
command=${1:-}
if [ "${STUB_DOTNET_FAIL:-}" = "$command" ]; then
    exit 1
fi
if [ -n "${STUB_DOTNET_DIRTY_ON:-}" ] && [ "$command" = "$STUB_DOTNET_DIRTY_ON" ]; then
    printf 'concurrent\n' > "${STUB_DOTNET_DIRTY_PATH:?}"
fi
if [ -n "${STUB_DOTNET_APPEND_ON:-}" ] && [ "$command" = "$STUB_DOTNET_APPEND_ON" ]; then
    printf 'concurrent append\n' >> "${STUB_DOTNET_APPEND_PATH:?}"
fi
if [ -n "${STUB_DOTNET_STAGE_ON:-}" ] && [ "$command" = "$STUB_DOTNET_STAGE_ON" ]; then
    printf 'concurrent staged append\n' >> "${STUB_DOTNET_APPEND_PATH:?}"
    "${REAL_GIT:?}" -C "${STUB_DOTNET_REPO:?}" add "${STUB_DOTNET_STAGE_PATH:?}"
fi
if [ -n "${STUB_DOTNET_COMMIT_ON:-}" ] && [ "$command" = "$STUB_DOTNET_COMMIT_ON" ]; then
    "${REAL_GIT:?}" -C "${STUB_DOTNET_REPO:?}" commit -q --allow-empty -m "chore: concurrent"
fi
if [ -n "${STUB_DOTNET_CHMOD_ON:-}" ] && [ "$command" = "$STUB_DOTNET_CHMOD_ON" ]; then
    chmod +x "${STUB_DOTNET_CHMOD_PATH:?}"
fi
exit 0
STUB
chmod +x "$dotnet_stub"
export DOTNET_BIN="$dotnet_stub"
export STUB_DOTNET_LOG="$dotnet_log"

write_passing_script() {
    local path=$1
    printf '#!/usr/bin/env bash\nexit 0\n' > "$path"
    chmod +x "$path"
}

validate="$root/scripts/workflow/validate.sh"
changed_fixture="$fixture/changed"
verified_ref=refs/worktree/babojupulse/verified
mkdir -p "$changed_fixture/scripts/workflow" "$changed_fixture/docs"
git init -q "$changed_fixture"
configure_repo "$changed_fixture"
shell_log="$fixture/shell.log"
export STUB_SHELL_LOG="$shell_log"
for script in test-check-documentation.sh check-documentation.sh \
    test-public-content.sh check-public-content.sh \
    check-workflow-shell.sh test-workflow.sh; do
    cat > "$changed_fixture/scripts/$script" <<'STUB'
#!/usr/bin/env bash
printf '%s\n' "${0##*/}" >> "$STUB_SHELL_LOG"
STUB
done
printf 'rules\n' > "$changed_fixture/scripts/workflow/validate.sh"
printf 'class App { }\n' > "$changed_fixture/App.cs"
printf '# Guide\n' > "$changed_fixture/docs/guide.md"
git -C "$changed_fixture" add .
git -C "$changed_fixture" commit -q -m "chore: validation fixture"
git -C "$changed_fixture" update-ref refs/remotes/origin/main HEAD
main_sha=$(git -C "$changed_fixture" rev-parse HEAD)

changed() {
    : > "$dotnet_log"
    : > "$shell_log"
    run_at "$changed_fixture" "$validate" changed "$@"
}

output_value() {
    sed -n "s/^validate: $1=//p" "$output" | tail -n 1
}

verified_commit() {
    git -C "$1" for-each-ref --format='%(objectname)' "$verified_ref"
}

assert_output_value() {
    local actual
    actual=$(output_value "$1")
    assert_equals "$2" "$actual" "$3"
}

# assert_verified <repository> <expected commit> <label>
assert_verified() {
    local actual
    actual=$(verified_commit "$1")
    assert_equals "$2" "$actual" "$3"
}

assert_nothing_started() {
    if [ -s "$dotnet_log" ] || [ -s "$shell_log" ]; then
        fail "$1: a gate started"
    else
        ok
    fi
}

# assert_test_command <label> <project> [<filter argument>...]
assert_test_command() {
    local label=$1
    local project=$2
    local command
    shift 2
    printf -v command '%q ' test "tests/$project/$project.csproj" -c Release \
        --no-build --no-restore "$@" -- RunConfiguration.TreatNoTestsAsError=true
    if grep -Fxq -- "$command" "$dotnet_log"; then
        ok
    else
        fail "$label: missing '$command'"
    fi
}

assert_dotnet_commands() {
    local actual
    actual=$(dotnet_commands)
    assert_equals "$1" "$actual" "$2"
}

commit_file() {
    printf '%s\n' "$2" >> "$changed_fixture/$1"
    git -C "$changed_fixture" add -- "$1"
    git -C "$changed_fixture" commit -q -m "chore: change $1"
}

restore_fixture() {
    git -C "$changed_fixture" reset -q --hard "$1"
}

forget_verified_commit() {
    git -C "$changed_fixture" update-ref -d "$verified_ref"
}

assert_check_order() {
    local expected=$1
    local label=$2
    local actual
    actual=$(sed -n 's/^validate: check=\([a-z-]*\) result=running$/\1/p' "$output" | tr '\n' ' ')
    assert_equals "$expected" "$actual" "$label"
}

dotnet_command_count() {
    awk -v wanted="$1" '$1 == wanted { count++ } END { print count + 0 }' "$dotnet_log"
}

dotnet_commands() {
    awk 'NF { if (seen++) printf " "; printf "%s", $1 } END { if (seen) printf "\n" }' "$dotnet_log"
}

ci_only="documentation-tests native-tests helper-publish"
dotnet_gates="restore format build core-tests architecture-tests repository-policy"
application="restore format build core-tests architecture-tests public-content"
application_deferred="docs workflow $ci_only"
configuration="restore format build repository-policy public-content"
configuration_deferred="core-tests architecture-tests docs workflow $ci_only"
everything="restore format build core-tests architecture-tests docs public-content workflow"

# assert_plan <label> <selected> <deferred>
assert_plan() {
    assert_exit 0 "$1"
    assert_output_value selected "$2" "$1 selected"
    assert_output_value deferred_to_ci "$3" "$1 deferred"
    assert_output_value result "plan" "$1 result"
    assert_nothing_started "$1"
}

# assert_path_plan <new path> <selected> <deferred>
assert_path_plan() {
    local path=$1
    local directory
    directory=$(dirname -- "$path")
    mkdir -p "$changed_fixture/$directory"
    printf 'new\n' > "$changed_fixture/$path"
    changed --dry-run
    assert_plan "validate changed path $path" "$2" "$3"
    rm -f -- "${changed_fixture:?}/${path:?}"
}

changed --dry-run
assert_plan "validate changed without changes" "public-content" \
    "$dotnet_gates docs workflow $ci_only"

for path in src/New.cs src/View.xaml src/app.manifest tests/Native/NewTests.cs; do
    assert_path_plan "$path" "$application" "$application_deferred"
done
# Staged without a file, because not every file system can store this name.
odd_path=$'src/odd "name"\nline.cs'
odd_blob=$(git -C "$changed_fixture" rev-parse HEAD:App.cs)
git -C "$changed_fixture" -c core.protectNTFS=false update-index --add \
    --cacheinfo "100644,$odd_blob,$odd_path"
changed --dry-run
assert_plan "validate changed unusual path" "$application" "$application_deferred"
restore_fixture "$main_sha"
for path in global.json src/App.csproj src/.editorconfig .github/workflows/new.yml \
    .github/workflows/new.yaml .github/dependabot.yml App.sln src/packages.lock.json; do
    assert_path_plan "$path" "$configuration" "$configuration_deferred"
done
for path in "docs/new guide.md" tests/README.md LICENSE .github/ISSUE_TEMPLATE/new.yml \
    .github/ISSUE_TEMPLATE/new.yaml scripts/new.md docs/new.markdown; do
    assert_path_plan "$path" "docs public-content" "$dotnet_gates workflow $ci_only"
done
assert_path_plan scripts/workflow/new.sh "public-content workflow" "$dotnet_gates docs $ci_only"
assert_path_plan .gitignore "restore format build repository-policy docs public-content" \
    "core-tests architecture-tests workflow $ci_only"
for path in unknown.bin .github/new.yml scripts/setup-dev.sh .githooks/new .gitattributes; do
    assert_path_plan "$path" "$everything" "$ci_only"
done

git -C "$changed_fixture" mv docs/guide.md docs/guide.cs
changed --dry-run
assert_plan "validate changed rename" \
    "restore format build core-tests architecture-tests docs public-content" "workflow $ci_only"
restore_fixture "$main_sha"

git -C "$changed_fixture" rm -q App.cs
changed --dry-run
assert_plan "validate changed deletion" "$application" "$application_deferred"
restore_fixture "$main_sha"

printf 'staged\n' >> "$changed_fixture/App.cs"
git -C "$changed_fixture" add App.cs
git -C "$changed_fixture" show HEAD:App.cs > "$changed_fixture/App.cs"
changed --dry-run
assert_plan "validate changed staged then reverted" "$application" "$application_deferred"
restore_fixture "$main_sha"

for removed_mode in slice checkpoint; do
    run_at "$changed_fixture" "$validate" "$removed_mode"
    assert_exit 2 "validate removed mode $removed_mode"
done
changed --csharp
assert_exit 2 "validate changed unknown argument"
changed --base
assert_exit 2 "validate changed base without value"
changed --base missing-ref
assert_exit 1 "validate changed unknown base"
assert_contains "--base does not name a commit" "validate changed unknown base"

# A new test project must be selected locally or named as left to CI.
for project in "$root"/tests/*/*Tests.csproj; do
    project=$(basename "$project" .csproj)
    case "$project" in
        BaboJUPulse.Core.Tests|BaboJUPulse.ArchitectureTests|BaboJUPulse.Antigravity.NativeTests)
            ok
            ;;
        *) fail "validate changed does not classify $project" ;;
    esac
done

# --- Verified commit record --------------------------------------------------

commit_file App.cs 'class Second { }'
commit_file global.json '{}'
changed
assert_exit 0 "validate changed first pass"
assert_check_order "$application " "validate changed first pass"
assert_contains "validate: base_source=merge-base" "validate changed first pass"
assert_contains "validate: record=advanced" "validate changed first pass"
assert_contains "validate: result=pass" "validate changed first pass"
assert_not_contains "check=native-tests" "validate changed first pass"
shell_gates=$(tr '\n' ' ' < "$shell_log")
assert_equals "test-public-content.sh check-public-content.sh " "$shell_gates" \
    "validate changed first pass shell gates"
assert_dotnet_commands "restore format build test test" \
    "validate changed runs each gate once"
assert_test_command "validate changed Core tests" BaboJUPulse.Core.Tests
assert_test_command "validate changed Architecture tests" BaboJUPulse.ArchitectureTests \
    --filter 'FullyQualifiedName!~.DocumentationValidationTests.'
first_verified=$(git -C "$changed_fixture" rev-parse HEAD)
assert_verified "$changed_fixture" "$first_verified" \
    "validate changed records HEAD"

commit_file docs/guide.md 'more'
second_head=$(git -C "$changed_fixture" rev-parse HEAD)
changed --dry-run
assert_plan "validate changed since the record" "docs public-content" \
    "$dotnet_gates workflow $ci_only"
assert_contains "validate: base_sha=$first_verified" "validate changed since the record"
assert_contains "validate: base_source=verified" "validate changed since the record"
assert_contains "validate: record=held reason=dry-run" "validate changed since the record"

side_sha=$(git -C "$changed_fixture" commit-tree -p "$main_sha" -m "chore: side" "$main_sha^{tree}")
changed --base "$side_sha"
assert_exit 0 "validate changed explicit base"
assert_contains "validate: base_sha=$main_sha" "validate changed explicit base"
assert_contains "validate: record=held reason=explicit-base" "validate changed explicit base"

printf 'dirty\n' >> "$changed_fixture/docs/guide.md"
changed
assert_exit 0 "validate changed dirty"
assert_contains "validate: record=held reason=dirty" "validate changed dirty"
restore_fixture "$second_head"

printf '#!/usr/bin/env bash\nexit 1\n' > "$changed_fixture/scripts/check-documentation.sh"
git -C "$changed_fixture" commit -q -am "chore: fail documentation"
changed
assert_exit 1 "validate changed failed gate"
assert_contains "validate: check=docs result=fail" "validate changed failed gate"
assert_not_contains "validate: result=pass" "validate changed failed gate"
restore_fixture "$second_head"
assert_verified "$changed_fixture" "$first_verified" \
    "validate changed holds the record"

linked_fixture="$fixture/changed-linked"
git -C "$changed_fixture" worktree add -q --detach "$linked_fixture" HEAD
assert_verified "$linked_fixture" "" "validate changed record is per worktree"
run_at "$linked_fixture" "$validate" changed
assert_exit 0 "validate changed linked worktree"
assert_verified "$linked_fixture" "$second_head" "validate changed linked record"
assert_verified "$changed_fixture" "$first_verified" \
    "validate changed other worktree record"

restore_fixture "$main_sha"
commit_file docs/guide.md 'diverged'
changed --dry-run
assert_plan "validate changed diverged record" "docs public-content" \
    "$dotnet_gates workflow $ci_only"
assert_contains "validate: base_sha=$main_sha" "validate changed diverged record"

git -C "$changed_fixture" update-ref -d refs/remotes/origin/main
changed
assert_exit 1 "validate changed missing origin main"
assert_contains "origin/main is not available" "validate changed missing origin main"
unrelated=$(git -C "$changed_fixture" commit-tree "HEAD^{tree}" -m "chore: unrelated")
git -C "$changed_fixture" update-ref refs/remotes/origin/main "$unrelated"
changed
assert_exit 1 "validate changed unrelated history"
assert_contains "no merge base" "validate changed unrelated history"
git -C "$changed_fixture" update-ref refs/remotes/origin/main "$main_sha"
restore_fixture "$main_sha"
forget_verified_commit

# --- Failed prerequisites and concurrent changes ----------------------------

commit_file App.cs 'class Third { }'
app_head=$(git -C "$changed_fixture" rev-parse HEAD)

export STUB_DOTNET_FAIL=build
changed
assert_exit 1 "validate changed failed build"
assert_contains "validate: check=build result=fail" "validate changed failed build"
for gate in core-tests architecture-tests; do
    assert_contains "validate: check=$gate result=skipped reason=prerequisite-build-failed" \
        "validate changed failed build"
done
assert_contains "validate: check=public-content result=pass" "validate changed failed build"
assert_output_value deferred_to_ci "$application_deferred" "validate changed failed build deferred"
for gate in $application_deferred; do
    assert_not_contains "validate: check=$gate " "validate changed failed build deferred"
done
assert_dotnet_commands "restore format build" \
    "validate changed failed build stops the tests"

export STUB_DOTNET_FAIL=restore
changed
unset STUB_DOTNET_FAIL
assert_exit 1 "validate changed failed restore"
assert_contains "validate: check=build result=skipped reason=prerequisite-restore-failed" \
    "validate changed failed restore"
assert_contains "validate: check=core-tests result=skipped reason=prerequisite-build-skipped" \
    "validate changed failed restore"
assert_dotnet_commands "restore" "validate changed failed restore stops the gates"

assert_concurrent_change() {
    assert_exit 3 "$1"
    assert_contains "validate: concurrent change detected" "$1"
    assert_not_contains "validate: result=pass" "$1"
    assert_verified "$changed_fixture" "" "$1 leaves no record"
}

export STUB_DOTNET_REPO="$changed_fixture"
export STUB_DOTNET_COMMIT_ON=build
changed
unset STUB_DOTNET_COMMIT_ON
assert_concurrent_change "validate changed moved HEAD"
restore_fixture "$app_head"

printf 'dirty\n' >> "$changed_fixture/App.cs"
export STUB_DOTNET_APPEND_ON=build
export STUB_DOTNET_APPEND_PATH="$changed_fixture/App.cs"
changed
unset STUB_DOTNET_APPEND_ON
assert_concurrent_change "validate changed edited dirty file"

export STUB_DOTNET_STAGE_ON=build
export STUB_DOTNET_STAGE_PATH=App.cs
changed
unset STUB_DOTNET_STAGE_ON STUB_DOTNET_STAGE_PATH STUB_DOTNET_APPEND_PATH
assert_concurrent_change "validate changed staged file"
restore_fixture "$app_head"

printf 'before\n' > "$changed_fixture/untracked.txt"
printf 'probe\n' > "$fixture/mode-probe"
chmod +x "$fixture/mode-probe"
if [ -x "$fixture/mode-probe" ] && [ ! -x "$changed_fixture/untracked.txt" ]; then
    export STUB_DOTNET_CHMOD_ON=build
    export STUB_DOTNET_CHMOD_PATH="$changed_fixture/untracked.txt"
    changed
    unset STUB_DOTNET_CHMOD_ON STUB_DOTNET_CHMOD_PATH
    assert_concurrent_change "validate changed untracked file mode"
else
    printf 'SKIP: validate changed untracked file mode: the file system has no executable bit\n'
fi

export STUB_DOTNET_DIRTY_ON=build
export STUB_DOTNET_DIRTY_PATH="$changed_fixture/untracked.txt"
changed
assert_concurrent_change "validate changed edited untracked file"

printf 'untracked.txt\n' >> "$changed_fixture/.git/info/exclude"
changed
unset STUB_DOTNET_DIRTY_ON STUB_DOTNET_DIRTY_PATH
assert_exit 0 "validate changed ignored output"
assert_verified "$changed_fixture" "$app_head" \
    "validate changed ignored output record"
forget_verified_commit

unset STUB_DOTNET_REPO

export STUB_GIT_FAIL_RECORD=1
changed
unset STUB_GIT_FAIL_RECORD
assert_exit 1 "validate changed unwritable record"
assert_contains "could not write the verified commit" "validate changed unwritable record"
assert_not_contains "validate: result=pass" "validate changed unwritable record"

DOTNET_BIN="$fixture/missing-dotnet"
changed
DOTNET_BIN="$dotnet_stub"
assert_exit 2 "validate changed missing dotnet"
assert_contains "required executable is unavailable" "validate changed missing dotnet"
assert_nothing_started "validate changed missing dotnet"

restore_fixture "$main_sha"
commit_file global.json '{}'
changed
assert_exit 0 "validate changed configuration"
assert_check_order "$configuration " "validate changed configuration"
assert_test_command "validate changed configuration" BaboJUPulse.ArchitectureTests \
    --filter 'Category=RepositoryPolicy&FullyQualifiedName!~.DocumentationValidationTests.'

# --- Targeted and full validation --------------------------------------------

: > "$dotnet_log"
run_at "$changed_fixture" "$validate" targeted --test --build --build
assert_exit 0 "validate targeted reversed duplicated flags"
assert_check_order "restore build test " "validate targeted reversed duplicated flags"
targeted_build_count=$(dotnet_command_count build)
targeted_test_count=$(dotnet_command_count test)
assert_equals "1" "$targeted_build_count" \
    "validate targeted deduplicates build"
assert_equals "1" "$targeted_test_count" \
    "validate targeted runs one test"

: > "$dotnet_log"
run_at "$changed_fixture" "$validate" targeted --docs --docs
assert_exit 0 "validate targeted duplicate docs"
assert_check_order "docs " "validate targeted duplicate docs"

printf 'dirty\n' >> "$changed_fixture/App.cs"
: > "$dotnet_log"
run_at "$changed_fixture" "$validate" full
assert_exit 1 "validate full dirty tree"
assert_contains "full validation requires a clean committed working tree" "validate full dirty tree"
assert_not_contains "validate: check=restore result=running" "validate full dirty tree"
git -C "$changed_fixture" checkout -q -- App.cs

: > "$dotnet_log"
run_at "$changed_fixture" "$validate" full
assert_exit 0 "validate full clean sequence"
assert_check_order "restore format build test policy docs public-content workflow " \
    "validate full clean sequence"
assert_contains "validate: dirty=no" "validate full clean sequence"

export STUB_DOTNET_DIRTY_ON=test
export STUB_DOTNET_DIRTY_PATH="$changed_fixture/concurrent.txt"
run_at "$changed_fixture" "$validate" full
unset STUB_DOTNET_DIRTY_ON STUB_DOTNET_DIRTY_PATH
assert_exit 3 "validate full concurrent dirty change"
assert_contains "validate: concurrent change detected" "validate full concurrent dirty change"
rm -f "$changed_fixture/concurrent.txt"

full_base=$(git -C "$changed_fixture" rev-parse HEAD)
export STUB_DOTNET_COMMIT_ON=test
export STUB_DOTNET_REPO="$changed_fixture"
run_at "$changed_fixture" "$validate" full
unset STUB_DOTNET_COMMIT_ON STUB_DOTNET_REPO
assert_exit 3 "validate full concurrent HEAD change"
assert_contains "validate: concurrent change detected" "validate full concurrent HEAD change"
git -C "$changed_fixture" reset -q --hard "$full_base"

# --- Merge readiness ---------------------------------------------------------

merge_head="1111111111111111111111111111111111111111"
merge_other="2222222222222222222222222222222222222222"
export STUB_REPOSITORY="owner/repo"
export STUB_PR_STATE="MERGED"
STUB_PR_RECORD=$(printf '7\x1fOPEN\x1ffalse\x1fmain\x1f%s\x1fchore/merge-test\x1fowner\x1frepo\x1fMERGEABLE\x1fCLEAN\x1fhttps://example.test/pull/7' "$merge_head")
export STUB_PR_RECORD
export STUB_CHECKS=$'build\x1fSUCCESS\x1fpass\ndocumentation\x1fSUCCESS\x1fpass\npr-text\x1fSUCCESS\x1fpass\n'
export STUB_CHECKS_EXIT=0
: > "$gh_log"

run_at "$fixture" "$root/scripts/workflow/merge.sh" inspect \
    --pr 7 --verified-sha "$merge_head"
assert_exit 0 "merge inspect ready"
assert_contains "merge: head_matches=yes" "merge inspect ready"
assert_contains "merge: result=ready" "merge inspect ready"
assert_not_contains "merge: result=merged" "merge inspect ready"

export STUB_CHECKS=$'build\x1fSUCCESS\x1fpass\n'
run_at "$fixture" "$root/scripts/workflow/merge.sh" inspect \
    --pr 7 --verified-sha "$merge_head"
assert_exit 1 "merge inspect default documentation"
assert_contains "merge: check=documentation result=missing" "merge inspect default documentation"
assert_contains "merge: check=pr-text result=missing" "merge inspect default pull request text"

run_at "$fixture" "$root/scripts/workflow/merge.sh" inspect \
    --pr 7 --verified-sha "$merge_head" --allow-missing-check documentation
assert_exit 2 "merge inspect cannot waive a check"

export STUB_CHECKS=$'build\x1fSUCCESS\x1fpass\ndocumentation\x1fSUCCESS\x1fpass\npr-text\x1fSUCCESS\x1fpass\n'

run_at "$fixture" "$root/scripts/workflow/merge.sh" inspect \
    --pr 7 --verified-sha "$merge_other"
assert_exit 1 "merge inspect mismatch"
assert_contains "merge: head_matches=no" "merge inspect mismatch"
assert_not_contains "merge: result=ready" "merge inspect mismatch"

run_at "$fixture" "$root/scripts/workflow/merge.sh" inspect \
    --pr 7 --verified-sha
assert_exit 2 "merge inspect missing value"

export STUB_PR_HEAD_AFTER="$merge_other"
run_at "$fixture" "$root/scripts/workflow/merge.sh" inspect \
    --pr 7 --verified-sha "$merge_head"
unset STUB_PR_HEAD_AFTER
assert_exit 1 "merge inspect head moved during checks"
assert_contains "merge: condition=head_stable result=fail" "merge inspect head moved during checks"
assert_not_contains "merge: result=ready" "merge inspect head moved during checks"

export STUB_CHECKS=$'build\x1fPENDING\x1fpending\ndocumentation\x1fSUCCESS\x1fpass\npr-text\x1fSUCCESS\x1fpass\n'
export STUB_CHECKS_EXIT=8
run_at "$fixture" "$root/scripts/workflow/merge.sh" inspect \
    --pr 7 --verified-sha "$merge_head"
assert_exit 1 "merge inspect pending"
assert_contains "merge: check=build state=PENDING bucket=pending result=fail" "merge inspect pending"

export STUB_CHECKS=$'build\x1fSUCCESS\x1fpass\ndocumentation\x1fFAILURE\x1ffail\n'
export STUB_CHECKS_EXIT=1
run_at "$fixture" "$root/scripts/workflow/merge.sh" inspect \
    --pr 7 --verified-sha "$merge_head"
assert_exit 1 "merge inspect unreadable checks"
assert_contains "merge: check=documentation result=unverified" "merge inspect unreadable checks"

export STUB_CHECKS=$'build\x1fSUCCESS\x1fpass\ndocumentation\x1fSUCCESS\x1fpass\npr-text\x1fSUCCESS\x1fpass\n'
export STUB_CHECKS_EXIT=0
: > "$gh_log"
run_at "$fixture" "$root/scripts/workflow/merge.sh" execute \
    --pr 7 --verified-sha "$merge_head"
assert_exit 0 "merge execute"
assert_contains "merge: result=merged" "merge execute"
if grep -Fq -- "pr merge 7 --repo owner/repo --merge --match-head-commit $merge_head" "$gh_log"; then
    ok
else
    fail "merge execute did not pass the original verified SHA"
fi
if grep -Fq -- "--delete-branch" "$gh_log"; then
    fail "merge execute deleted a branch without explicit request"
else
    ok
fi

run_at "$fixture" "$root/scripts/workflow/merge.sh" inspect \
    --pr 7 --verified-sha "$merge_head" --delete-branch
assert_exit 2 "merge inspect rejects delete branch"
assert_contains "unknown argument: --delete-branch" "merge inspect rejects delete branch"
assert_not_contains "merge: result=ready" "merge inspect rejects delete branch"

printf 'workflow-script tests: %s passed, %s failed\n' "$passed" "$failed"
if [ "$failed" -ne 0 ]; then
    exit 1
fi
