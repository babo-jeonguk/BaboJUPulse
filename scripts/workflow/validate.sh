#!/usr/bin/env bash
# Run repository quality gates and collect review ranges.
#
#   validate.sh full
#       Restore, format, build, test, repository-policy tests, documentation,
#       public-content checks, workflow ShellCheck, and workflow-script tests.
#       Requires a clean committed working tree. Optional: CI on the final head
#       is the merge evidence.
#
#   validate.sh changed [--base <ref>] [--dry-run]
#       Run the local gates that the changed paths need, and name the gates left
#       to CI. Compares with the last commit this worktree fully verified, or
#       with the merge base of HEAD and origin/main. A clean pass records HEAD
#       as verified. --base compares with the merge base of HEAD and <ref>
#       instead, and --dry-run prints the plan; neither moves the record.
#
#   validate.sh docs
#       Documentation and public-content checks only.
#
#   validate.sh targeted [--restore] [--format] [--build] [--test]
#                        [--policy] [--docs] [--public-content] [--workflow]
#       Run only the named checks for iteration. At least one check is
#       required. This mode never records a verified commit.
#
#   validate.sh range --base <sha> --head <sha>
#       Refresh origin, verify both commits and their ancestry, and print the
#       review range, commit count, and diffstat.
#
# Checks run in a fixed order and are deduplicated. Tests and policy checks
# require a successful fresh build in the same run; build requires restore.
# A failed prerequisite skips its dependent checks instead of running stale
# binaries. Every result names the repository, commit, and dirty state.
# Validation fails with exit 3 if HEAD, the index, or the working tree changes
# while checks run, because the result may no longer describe the inspected state.
#
# Exit codes: 0 passed or planned, 1 failed check or unreadable state, 2 usage error
# or missing dotnet, 3 concurrent change. A tool missing inside a check fails it.
set -euo pipefail

WORKFLOW_NAME=validate
script_dir="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd -P)"
# shellcheck source=scripts/workflow/common.sh
source "$script_dir/common.sh"
root="$(workflow_repo_root)"

usage() {
    sed -n '2,37p' "${BASH_SOURCE[0]}"
}

failed=0
failed_checks=""
skipped_checks=""

run_check() {
    local name=$1
    shift
    printf 'validate: check=%s result=running\n' "$name"
    local code=0
    set +e
    ( set -e; "$@" )
    code=$?
    set -e
    if [ "$code" -eq 0 ]; then
        printf 'validate: check=%s result=pass\n' "$name"
        return 0
    fi
    printf 'validate: check=%s result=fail exit=%s\n' "$name" "$code"
    failed=1
    failed_checks="$failed_checks $name"
    return 0
}

check_restore() {
    "$DOTNET_BIN" restore BaboJUPulse.slnx
}

check_format() {
    "$DOTNET_BIN" format BaboJUPulse.slnx --verify-no-changes --no-restore
}

check_build() {
    "$DOTNET_BIN" build BaboJUPulse.slnx -c Release --no-restore -warnaserror
}

check_test() {
    "$DOTNET_BIN" test BaboJUPulse.slnx -c Release --no-build --no-restore \
        -- RunConfiguration.TreatNoTestsAsError=true
}

check_policy() {
    "$DOTNET_BIN" test tests/BaboJUPulse.ArchitectureTests/BaboJUPulse.ArchitectureTests.csproj \
        -c Release --no-build --no-restore \
        --filter "Category=RepositoryPolicy" \
        -- RunConfiguration.TreatNoTestsAsError=true
}

test_project() {
    local project=$1
    shift
    "$DOTNET_BIN" test "tests/$project/$project.csproj" \
        -c Release --no-build --no-restore "$@" \
        -- RunConfiguration.TreatNoTestsAsError=true
}

check_core_tests() {
    test_project BaboJUPulse.Core.Tests
}

# Two of the DocumentationValidationTests repeat the slow shell checks behind the
# docs gate, and the third checks .gitignore. The local test gates leave all three
# to CI.
without_documentation_tests='FullyQualifiedName!~.DocumentationValidationTests.'

check_architecture_tests() {
    test_project BaboJUPulse.ArchitectureTests --filter "$without_documentation_tests"
}

check_repository_policy() {
    test_project BaboJUPulse.ArchitectureTests \
        --filter "Category=RepositoryPolicy&$without_documentation_tests"
}

check_docs() {
    bash scripts/test-check-documentation.sh \
        && bash scripts/check-documentation.sh
}

check_public_content() {
    bash scripts/test-public-content.sh \
        && bash scripts/check-public-content.sh --tracked
}

check_workflow() {
    workflow_require_command jq
    bash scripts/check-workflow-shell.sh
    bash scripts/test-workflow.sh
}

STATE_HEAD=""
STATE_DIRTY=""
STATE_SNAPSHOT=""

temporary="$(mktemp -d)"
trap 'rm -rf "$temporary"' EXIT

# Print one identifier for HEAD, the branch, the index, and the content of every
# changed or non-ignored untracked file. A dirty flag alone would miss an edit to
# a file that was already dirty.
snapshot_id() {
    local records="$temporary/snapshot"
    local untracked="$temporary/untracked"
    local path
    "$GIT_BIN" rev-parse HEAD > "$records" || return 1
    "$GIT_BIN" rev-parse --symbolic-full-name HEAD >> "$records" || return 1
    "$GIT_BIN" ls-files --stage -z >> "$records" || return 1
    "$GIT_BIN" diff --no-ext-diff --no-textconv --binary >> "$records" || return 1
    "$GIT_BIN" ls-files --others --exclude-standard -z > "$untracked" || return 1
    while IFS= read -r -d '' path; do
        printf '%s\0' "$path" >> "$records" || return 1
        if [ -L "$path" ]; then
            printf 'link ' >> "$records" || return 1
            readlink -- "$path" >> "$records" || return 1
        else
            if [ -x "$path" ]; then
                printf 'executable ' >> "$records" || return 1
            fi
            "$GIT_BIN" hash-object --no-filters -- "$path" >> "$records" || return 1
        fi
    done < "$untracked"
    "$GIT_BIN" hash-object --no-filters -- "$records"
}

capture_state() {
    cd "$root"
    local status
    # Taken first, so that a change while the rest is read shows up at the end.
    STATE_SNAPSHOT=$(snapshot_id 2>/dev/null) || workflow_die "could not read the working tree content" 1
    STATE_HEAD=$("$GIT_BIN" rev-parse HEAD 2>/dev/null) || workflow_die "could not read HEAD" 1
    status=$("$GIT_BIN" status --porcelain --untracked-files=all 2>/dev/null) \
        || workflow_die "could not read the working tree status" 1
    if [ -n "$status" ]; then
        STATE_DIRTY=yes
    else
        STATE_DIRTY=no
    fi
    if [ "$MODE" = full ] && [ "$STATE_DIRTY" = yes ]; then
        workflow_die "full validation requires a clean committed working tree" 1
    fi
    printf 'validate: repository=%s\n' "$root"
    printf 'validate: commit=%s\n' "$STATE_HEAD"
    printf 'validate: dirty=%s\n' "$STATE_DIRTY"
    printf 'validate: mode=%s\n' "$MODE"
}

report_concurrent_change() {
    printf 'validate: concurrent change detected; repeat validation on the current state\n' >&2
    exit 3
}

require_unchanged_state() {
    local snapshot
    snapshot=$(snapshot_id 2>/dev/null) \
        || workflow_die "could not read the working tree content after the checks" 1
    [ "$snapshot" = "$STATE_SNAPSHOT" ] || report_concurrent_change
}

list_contains() {
    case " $1 " in
        *" $2 "*) return 0 ;;
        *) return 1 ;;
    esac
}

prerequisite_of() {
    case "$1" in
        format|build) printf 'restore' ;;
        test|policy|core-tests|architecture-tests|repository-policy) printf 'build' ;;
        *) printf '' ;;
    esac
}

run_checks() {
    local check
    local prerequisite
    local reason
    for check in "$@"; do
        prerequisite="$(prerequisite_of "$check")"
        if [ -n "$prerequisite" ]; then
            if list_contains "$failed_checks" "$prerequisite"; then
                reason=failed
            elif list_contains "$skipped_checks" "$prerequisite"; then
                reason=skipped
            else
                reason=""
            fi
            if [ -n "$reason" ]; then
                printf 'validate: check=%s result=skipped reason=prerequisite-%s-%s\n' \
                    "$check" "$prerequisite" "$reason"
                skipped_checks="$skipped_checks $check"
                failed=1
                continue
            fi
        fi
        case "$check" in
            restore) run_check restore check_restore ;;
            format) run_check format check_format ;;
            build) run_check build check_build ;;
            test) run_check test check_test ;;
            policy) run_check policy check_policy ;;
            core-tests) run_check core-tests check_core_tests ;;
            architecture-tests) run_check architecture-tests check_architecture_tests ;;
            repository-policy) run_check repository-policy check_repository_policy ;;
            docs) run_check docs check_docs ;;
            public-content) run_check public-content check_public_content ;;
            workflow) run_check workflow check_workflow ;;
            *) workflow_usage_error "unknown check: $check" ;;
        esac
    done

    require_unchanged_state
    if [ "$failed" -eq 1 ]; then
        printf 'validate: result=fail\n' >&2
        exit 1
    fi
}

canonical_checks=(restore format build test policy docs public-content workflow)
selected_checks=""
ordered_checks=()

add_selected() {
    local check=$1
    if ! list_contains "$selected_checks" "$check"; then
        selected_checks="$selected_checks $check"
    fi
}

expand_prerequisites() {
    local changed=1
    while [ "$changed" -eq 1 ]; do
        changed=0
        if list_contains "$selected_checks" format \
            || list_contains "$selected_checks" build \
            || list_contains "$selected_checks" test \
            || list_contains "$selected_checks" policy; then
            if ! list_contains "$selected_checks" restore; then
                add_selected restore
                changed=1
            fi
        fi
        if list_contains "$selected_checks" test \
            || list_contains "$selected_checks" policy \
            || list_contains "$selected_checks" core-tests \
            || list_contains "$selected_checks" architecture-tests \
            || list_contains "$selected_checks" repository-policy; then
            if ! list_contains "$selected_checks" build; then
                add_selected build
                changed=1
            fi
        fi
    done
}

order_selected() {
    ordered_checks=()
    local check
    for check in "${canonical_checks[@]}"; do
        if list_contains "$selected_checks" "$check"; then
            ordered_checks+=("$check")
        fi
    done
}

parse_targeted() {
    while [ "$#" -gt 0 ]; do
        case "$1" in
            --restore) add_selected restore; shift ;;
            --format) add_selected format; shift ;;
            --build) add_selected build; shift ;;
            --test) add_selected test; shift ;;
            --policy) add_selected policy; shift ;;
            --docs) add_selected docs; shift ;;
            --public-content) add_selected public-content; shift ;;
            --workflow) add_selected workflow; shift ;;
            -h|--help) usage; exit 0 ;;
            *) workflow_usage_error "unknown argument: $1" ;;
        esac
    done
    if [ -z "$selected_checks" ]; then
        workflow_usage_error "targeted requires at least one check flag"
    fi
    expand_prerequisites
    order_selected
}

# --- Change-scoped validation -------------------------------------------------

VERIFIED_REF=refs/worktree/babojupulse/verified

# Every gate CI runs, in run order. The last three have no local counterpart. A
# gate that a run does not select is reported as left to CI, so a new CI gate or
# test project belongs in this list.
changed_gates=(restore format build core-tests architecture-tests repository-policy
    docs public-content workflow
    documentation-tests native-tests helper-publish)

base_option=""
dry_run=no
base_sha=""
base_source=""
verified_sha=""
deferred_checks=""

parse_changed() {
    while [ "$#" -gt 0 ]; do
        case "$1" in
            --base) workflow_option_value "$@"; base_option=$2; shift 2 ;;
            --dry-run) dry_run=yes; shift ;;
            -h|--help) usage; exit 0 ;;
            *) workflow_usage_error "unknown argument: $1" ;;
        esac
    done
}

select_application() {
    add_selected format
    add_selected build
    add_selected core-tests
    add_selected architecture-tests
}

select_configuration() {
    add_selected format
    add_selected build
    add_selected repository-policy
}

# The first matching pattern wins. A path that no pattern recognizes selects
# every local gate instead of being ignored.
select_for_path() {
    case "$1" in
        *.md|*.markdown|LICENSE|.github/ISSUE_TEMPLATE/*.yml|.github/ISSUE_TEMPLATE/*.yaml)
            add_selected docs
            ;;
        .gitignore)
            add_selected docs
            select_configuration
            ;;
        .github/workflows/*.yml|.github/workflows/*.yaml|.github/dependabot.yml|\
        *.csproj|*.props|*.targets|*.slnx|*.sln|packages.lock.json|*/packages.lock.json|\
        .editorconfig|*/.editorconfig|.globalconfig|*/.globalconfig|\
        global.json|NuGet.config|.config/dotnet-tools.json|\
        BannedSymbols.txt|CodeMetricsConfig.txt)
            select_configuration
            ;;
        *.cs|*.xaml|*.resx|*.ico|*.manifest)
            select_application
            ;;
        scripts/workflow/*.sh|scripts/test-workflow.sh|scripts/check-workflow-shell.sh)
            add_selected workflow
            ;;
        scripts/check-documentation.sh|scripts/test-check-documentation.sh|\
        scripts/check-public-content.sh|scripts/test-public-content.sh)
            add_selected docs
            ;;
        *)
            select_application
            add_selected docs
            add_selected workflow
            ;;
    esac
}

merge_base_with_head() {
    base_sha=$("$GIT_BIN" merge-base "$STATE_HEAD" "$1" 2>/dev/null) \
        || workflow_die "no merge base between HEAD and $2; fetch the missing history" 1
}

# Print the recorded commit, or nothing when there is no record. A symbolic record
# could point at a shared branch, so it is refused, also when it is dangling. So is
# a record of anything but a commit.
read_verified_commit() {
    local code=0
    local listing
    local record
    local type
    "$GIT_BIN" symbolic-ref --quiet "$VERIFIED_REF" >/dev/null 2>&1 || code=$?
    # 1 means a direct or missing ref; 0 is symbolic, and the rest are unreadable.
    [ "$code" -eq 1 ] || return 1
    if record=$("$GIT_BIN" show-ref --verify --hash "$VERIFIED_REF" 2>/dev/null); then
        type=$("$GIT_BIN" cat-file -t "$record" 2>/dev/null) || return 1
        [ "$type" = commit ] || return 1
        printf '%s' "$record"
        return 0
    fi
    # A ref below this name is not the record, but it blocks writing one. Git does not
    # list a dangling one: then the plan starts at the merge base, and the write fails.
    listing=$("$GIT_BIN" for-each-ref "$VERIFIED_REF" 2>/dev/null) || return 1
    [ -z "$listing" ]
}

choose_base() {
    local origin_main
    local code
    origin_main=$("$GIT_BIN" rev-parse --verify --quiet "refs/remotes/origin/main^{commit}") \
        || workflow_die "origin/main is not available; run git fetch origin" 1

    if [ -n "$base_option" ]; then
        local commit
        commit=$("$GIT_BIN" rev-parse --verify --quiet --end-of-options "$base_option^{commit}") \
            || workflow_die "--base does not name a commit" 1
        merge_base_with_head "$commit" "--base"
        base_source=explicit
        return 0
    fi

    verified_sha=$(read_verified_commit) || workflow_die "could not read the verified commit" 1
    base_source=merge-base
    if [ -n "$verified_sha" ]; then
        code=0
        "$GIT_BIN" merge-base --is-ancestor "$verified_sha" "$STATE_HEAD" 2>/dev/null || code=$?
        case "$code" in
            0) base_source=verified ;;
            1) ;;
            *) workflow_die "could not compare HEAD with the verified commit" 1 ;;
        esac
    fi
    if [ "$base_source" = verified ]; then
        # Other selection rules may have let an earlier change through.
        code=0
        "$GIT_BIN" diff --quiet "$verified_sha" -- scripts/workflow/validate.sh 2>/dev/null || code=$?
        case "$code" in
            0) base_sha=$verified_sha; return 0 ;;
            1) base_source=merge-base ;;
            *) workflow_die "could not compare the selection rules with the verified commit" 1 ;;
        esac
    fi
    merge_base_with_head "$origin_main" "origin/main"
}

# Committed, staged, unstaged, and untracked paths, separated by NUL. Without
# rename detection a rename lists both its old and new path.
list_changed_paths() {
    local options=(--no-renames --no-relative --name-only -z)
    "$GIT_BIN" diff "${options[@]}" "$base_sha" "$STATE_HEAD" -- || return 1
    "$GIT_BIN" diff "${options[@]}" --cached "$STATE_HEAD" -- || return 1
    "$GIT_BIN" diff "${options[@]}" -- || return 1
    "$GIT_BIN" ls-files --others --exclude-standard -z
}

plan_changed() {
    local paths="$temporary/paths"
    local path
    local gate
    choose_base
    list_changed_paths > "$paths" 2>/dev/null || workflow_die "could not list the changed paths" 1
    while IFS= read -r -d '' path; do
        select_for_path "$path"
    done < "$paths"
    add_selected public-content
    expand_prerequisites

    ordered_checks=()
    for gate in "${changed_gates[@]}"; do
        # The architecture tests include the repository-policy tests.
        if [ "$gate" = repository-policy ] \
            && list_contains "$selected_checks" architecture-tests; then
            continue
        fi
        if list_contains "$selected_checks" "$gate"; then
            ordered_checks+=("$gate")
        else
            deferred_checks="${deferred_checks:+$deferred_checks }$gate"
        fi
    done
    printf 'validate: base_sha=%s\n' "$base_sha"
    printf 'validate: base_source=%s\n' "$base_source"
    printf 'validate: selected=%s\n' "${ordered_checks[*]}"
    printf 'validate: deferred_to_ci=%s\n' "$deferred_checks"
}

record_verified() {
    local reason=""
    if [ "$dry_run" = yes ]; then
        reason=dry-run
    elif [ "$base_source" = explicit ]; then
        reason=explicit-base
    elif [ "$STATE_DIRTY" = yes ]; then
        reason=dirty
    fi
    if [ -n "$reason" ]; then
        printf 'validate: record=held reason=%s\n' "$reason"
        return 0
    fi
    # One transaction: it fails when HEAD or the record moved since the plan.
    local change="create $VERIFIED_REF $STATE_HEAD"
    if [ -n "$verified_sha" ]; then
        change="update $VERIFIED_REF $STATE_HEAD $verified_sha"
    fi
    if ! printf '%s\n' "verify HEAD $STATE_HEAD" "option no-deref" "$change" \
        | "$GIT_BIN" update-ref --stdin 2>/dev/null; then
        local head
        local record
        head=$("$GIT_BIN" rev-parse HEAD 2>/dev/null) || workflow_die "could not read HEAD" 1
        record=$(read_verified_commit) || workflow_die "could not read the verified commit" 1
        if [ "$head" != "$STATE_HEAD" ] || [ "$record" != "$verified_sha" ]; then
            report_concurrent_change
        fi
        workflow_die "could not write the verified commit" 1
    fi
    printf 'validate: record=advanced\n'
}

require_dotnet_for_checks() {
    local check
    for check in "$@"; do
        case "$check" in
            restore)
                workflow_require_bin DOTNET_BIN "$DOTNET_BIN"
                return 0
                ;;
        esac
    done
}

run_range() {
    local base=""
    local head=""
    while [ "$#" -gt 0 ]; do
        case "$1" in
            --base) workflow_option_value "$@"; base=$2; shift 2 ;;
            --head) workflow_option_value "$@"; head=$2; shift 2 ;;
            -h|--help) usage; exit 0 ;;
            *) workflow_usage_error "unknown argument: $1" ;;
        esac
    done
    workflow_require_sha "--base" "$base"
    workflow_require_sha "--head" "$head"

    cd "$root"
    if "$GIT_BIN" remote get-url origin >/dev/null 2>&1; then
        "$GIT_BIN" fetch origin --prune >/dev/null 2>&1 \
            || workflow_die "could not refresh origin" 1
    fi

    "$GIT_BIN" cat-file -e "$base^{commit}" 2>/dev/null \
        || workflow_die "base commit is not available locally" 1
    "$GIT_BIN" cat-file -e "$head^{commit}" 2>/dev/null \
        || workflow_die "head commit is not available locally" 1
    "$GIT_BIN" merge-base --is-ancestor "$base" "$head" \
        || workflow_die "base is not an ancestor of head" 1

    local commits
    local base_sha
    local head_sha
    local current_commit
    commits=$("$GIT_BIN" rev-list --count "$base..$head")
    base_sha=$("$GIT_BIN" rev-parse "$base^{commit}")
    head_sha=$("$GIT_BIN" rev-parse "$head^{commit}")
    current_commit=$("$GIT_BIN" rev-parse HEAD)
    printf 'validate: repository=%s\n' "$root"
    printf 'validate: base_sha=%s\n' "$base_sha"
    printf 'validate: head_sha=%s\n' "$head_sha"
    printf 'validate: commits=%s\n' "$commits"
    printf 'validate: current_commit=%s\n' "$current_commit"
    printf 'validate: diffstat_begin\n'
    "$GIT_BIN" diff --stat "$base...$head"
    printf 'validate: diffstat_end\n'
    printf 'validate: result=pass\n'
}

main() {
    [ "$#" -gt 0 ] || { usage; exit 2; }
    local command=$1
    shift
    case "$command" in
        full)
            [ "$#" -eq 0 ] || workflow_usage_error "full takes no arguments"
            MODE=full
            selected_checks=""
            local check
            for check in "${canonical_checks[@]}"; do
                add_selected "$check"
            done
            expand_prerequisites
            order_selected
            DOTNET_BIN="${DOTNET_BIN:-dotnet}"
            require_dotnet_for_checks "${ordered_checks[@]}"
            capture_state
            run_checks "${ordered_checks[@]}"
            printf 'validate: result=pass\n'
            ;;
        changed)
            MODE=changed
            DOTNET_BIN="${DOTNET_BIN:-dotnet}"
            parse_changed "$@"
            capture_state
            plan_changed
            if [ "$dry_run" = no ]; then
                require_dotnet_for_checks "${ordered_checks[@]}"
                run_checks "${ordered_checks[@]}"
            fi
            record_verified
            if [ "$dry_run" = yes ]; then
                printf 'validate: result=plan\n'
            else
                printf 'validate: result=pass\n'
            fi
            ;;
        docs)
            [ "$#" -eq 0 ] || workflow_usage_error "docs takes no arguments"
            MODE=docs
            DOTNET_BIN="${DOTNET_BIN:-dotnet}"
            capture_state
            run_checks docs public-content
            printf 'validate: result=pass\n'
            ;;
        targeted)
            MODE=targeted
            DOTNET_BIN="${DOTNET_BIN:-dotnet}"
            parse_targeted "$@"
            require_dotnet_for_checks "${ordered_checks[@]}"
            capture_state
            run_checks "${ordered_checks[@]}"
            printf 'validate: result=pass\n'
            ;;
        range)
            MODE=range
            run_range "$@"
            ;;
        -h|--help|help) usage ;;
        *) workflow_usage_error "unknown command: $command" ;;
    esac
}

main "$@"
