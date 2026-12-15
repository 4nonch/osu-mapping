#!/usr/bin/env bash
# Prepares the merge of a new official release (a tag ending in -lazer) into master.
# Used by .github/workflows/official-update.yml. Can also be run locally to try it
# (see UPDATING.md); without PUSH=true it never pushes.
#
#   official-update.sh find [<tag>]   newest -lazer tag (or <tag>) and whether master has it
#   official-update.sh merge <tag>    branch upstream/<tag> off master, merge the tag, write the PR or issue text
#                                     (result: clean, conflicts, workflows or push-failed)
#
# master's history can contain upstream commits whose changes a later commit took out again
# ("Official-release:" commit, see UPDATING.md). git would take them for merged, so the merge base
# is always the newest -lazer tag in master. Usually git picks that tag anyway. The merge commit gets
# the trailer "Official-release: <tag>": its tree is that release plus the fork's changes (release-version.sh).
#
# Env:
#   BASE     branch to update (default: origin/master)
#   PUSH     "true": push upstream/<tag> to origin after a clean merge (default: false)
#   OUT_DIR  where the PR or issue text goes (default: a new temp dir)
# Results are key=value lines on stdout, and in $GITHUB_OUTPUT when set.
set -euo pipefail

BASE=${BASE:-origin/master}
PUSH=${PUSH:-false}
REPO_URL=${GITHUB_SERVER_URL:-https://github.com}/${GITHUB_REPOSITORY:-4nonch/osu-mapping}

out() {
    echo "$1=$2"
    if [ -n "${GITHUB_OUTPUT:-}" ]; then echo "$1=$2" >>"$GITHUB_OUTPUT"; fi
}

fetch_upstream() {
    git remote get-url upstream >/dev/null 2>&1 || git remote add upstream https://github.com/ppy/osu.git
    git fetch -q --tags upstream master
}

# Same rule as `make check-update`: newest tag ending in -lazer.
latest_tag() {
    git tag -l '*-lazer' --sort=-creatordate | head -1
}

cmd_find() {
    fetch_upstream
    local tag=${1:-$(latest_tag)}
    case $tag in
        *-lazer) ;;
        *) echo "Not an official release tag (must end in -lazer): $tag" >&2; exit 1 ;;
    esac
    git rev-parse -q --verify "refs/tags/$tag" >/dev/null || { echo "Unknown tag: $tag" >&2; exit 1; }

    out tag "$tag"
    out branch "upstream/$tag"
    if git merge-base --is-ancestor "$tag" "$BASE"; then
        out needed false
    else
        out needed true
    fi
    # Branch already pushed: a PR exists or the user is merging by hand.
    if git ls-remote --exit-code --heads origin "upstream/$tag" >/dev/null; then
        out branch_exists true
    else
        out branch_exists false
    fi
}

# Hotfix releases come from a side branch of ppy's, not from ppy's master.
hotfix_note() {
    if ! git merge-base --is-ancestor "$1" upstream/master; then
        printf '%s\n\n' "> Hotfix release (not on ppy's master). \`master\` stays ahead of the official client until the
> next normal release."
    fi
}

# Things UPDATING.md asks to check before pushing, as far as a script can tell.
checks() {
    local tag=$1 old new high
    old=$(git show "$BASE:osu.Game/Database/RealmAccess.cs" | sed -n 's/.*schema_version = \([0-9]*\);.*/\1/p')
    new=$(git show "HEAD:osu.Game/Database/RealmAccess.cs" | sed -n 's/.*schema_version = \([0-9]*\);.*/\1/p')
    if [ "$old" != "$new" ]; then
        echo "- Realm \`schema_version\` changes from $old to $new: release the fork soon after merging."
    else
        echo "- Realm \`schema_version\` unchanged ($new)."
    fi
    high=$(git show "$tag:osu.Game/Input/Bindings/GlobalActionContainer.cs" | grep -E '= *[0-9]{4,} *,?' || true)
    if [ -n "$high" ]; then
        echo "- **Upstream now uses \`GlobalAction\` numbers from 1000 up, which are the fork's:**"
        echo '```'
        echo "$high"
        echo '```'
    else
        echo "- Upstream uses no \`GlobalAction\` numbers from 1000 up."
    fi
}

cmd_merge() {
    local tag=$1 version=${1%-lazer} branch="upstream/$1"
    local dir=${OUT_DIR:-$(mktemp -d)}
    local changelog="https://osu.ppy.sh/home/changelog/lazer/$version"
    mkdir -p "$dir"

    git config merge.ours.driver true # keeps README.md and CONTRIBUTING.md (.gitattributes)
    git switch -q -C "$branch" "$BASE"

    local base tree
    base=$(git tag --merged HEAD -l '*-lazer' --sort=-v:refname | sed -n 1p)
    # Manual merge with the same base (merge-recursive takes it explicitly; the "ours" merge records the tag as parent).
    local manual="git switch -c $branch origin/master
git merge --no-ff --no-commit -s ours -m \"Merge official release $tag\" -m \"Official-release: $tag\" $tag
git merge-recursive $base -- HEAD $tag"

    if ! tree=$(git merge-tree --write-tree --name-only --no-messages --merge-base "$base" HEAD "$tag"); then
        local files
        files=$(echo "$tree" | tail -n +2 | sed '/^$/d')
        out result conflicts
        out title "Update to $tag needs manual merge"
        {
            echo "Official release [$tag]($changelog) doesn't merge into \`master\` without conflicts."
            echo
            hotfix_note "$tag"
            echo "Conflicting files:"
            echo "$files" | sed 's/^/- `/; s/$/`/'
            echo
            echo "Merge it locally as described in [UPDATING.md]($REPO_URL/blob/master/UPDATING.md), with \`$base\` as the merge base:"
            echo '```'
            echo "$manual"
            echo '```'
            echo "Then resolve the conflicts, \`git add\` them, \`git commit --no-edit\`, push \`$branch\` and open the PR."
            echo "[CONFLICTS.md]($REPO_URL/blob/master/CONFLICTS.md) says what the fork changed in each file."
        } >"$dir/body.md"
        out body "$dir/body.md"
        return
    fi
    git reset -q --hard "$(git commit-tree "$tree" -p HEAD -p "$tag" -m "Merge official release $tag" -m "Official-release: $tag")"

    # GITHUB_TOKEN can't push commits that change workflow files.
    local workflows
    workflows=$(git diff --name-status "$BASE" HEAD -- .github/workflows)
    if [ -n "$workflows" ]; then
        out result workflows
        out title "Update to $tag needs manual merge"
        {
            echo "Official release [$tag]($changelog) merges into \`master\` without conflicts, but it changes"
            echo "GitHub workflows, and the update workflow's token isn't allowed to push those."
            echo
            hotfix_note "$tag"
            echo "Changed workflows (A = added, M = modified, D = deleted):"
            echo "$workflows" | sed 's/^\([A-Z]\)[[:space:]]*/- \1 `/; s/$/`/'
            echo
            echo "Merge it locally as described in [UPDATING.md]($REPO_URL/blob/master/UPDATING.md), with \`$base\` as the merge base:"
            echo '```'
            echo "$manual"
            echo "git commit --no-edit"
            echo '```'
            echo "Then push \`$branch\` and open the PR. Added ppy workflows: disable them in the Actions tab after merging."
            echo
            checks "$tag"
        } >"$dir/body.md"
        out body "$dir/body.md"
        return
    fi

    if [ "$PUSH" = true ] && ! git push -q origin "$branch" 2>"$dir/push.log"; then
        out result push-failed
        out title "Update to $tag needs manual merge"
        {
            echo "Official release [$tag]($changelog) merges into \`master\` without conflicts, but pushing"
            echo "\`$branch\` from the workflow failed:"
            echo '```'
            cat "$dir/push.log"
            echo '```'
            echo
            hotfix_note "$tag"
            echo "Merge it locally as described in [UPDATING.md]($REPO_URL/blob/master/UPDATING.md),"
            echo "then push \`$branch\` and open the PR."
        } >"$dir/body.md"
        out body "$dir/body.md"
        return
    fi
    out result clean
    out title "Update to official release $tag"
    {
        echo "Merges official release \`$tag\` into \`master\`. Changelog: $changelog"
        echo
        hotfix_note "$tag"
        if [ -n "${GITHUB_RUN_ID:-}" ]; then
            echo "Prepared by $REPO_URL/actions/runs/$GITHUB_RUN_ID, which also runs the tests on this"
            echo "branch and comments here when they're done."
            echo
        fi
        checks "$tag"
        echo
        echo "Before merging: \`make run\` and try the features in CHANGES.md."
        echo "Merge with **Create a merge commit** (never squash or rebase), then \`git switch dev && git merge master\`."
    } >"$dir/body.md"
    out body "$dir/body.md"
}

case ${1:-} in
    find) shift; cmd_find "$@" ;;
    merge) shift; cmd_merge "$1" ;;
    *) echo "usage: $0 find [<tag>] | merge <tag>" >&2; exit 2 ;;
esac
