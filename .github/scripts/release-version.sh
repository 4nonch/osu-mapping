#!/usr/bin/env bash
# Computes the version (= tag) of the next osu!mapping unofficial release. Used by
# .github/workflows/release.yml. Can also be run locally; it never tags or pushes.
#
#   release-version.sh [<commit>]   (default: origin/master)
#
# Scheme: <official tag>-mapping.<n>, e.g. 2026.1117.0-lazer-mapping.1. <n> starts at 1 for each
# official release. The official tag is the newest -lazer tag in <commit>, but only if <commit> has
# no official commits past it that are still in its code.
#
# Official commits past it can stay in the history after their changes were taken out again: a commit
# with the trailer "Official-release: <-lazer tag>" (see UPDATING.md) says its tree is that release
# plus the fork's changes, so the official tags it contains don't count, unless that release has them.
#
# Env:
#   NO_FETCH  "true": use the local tags as they are (default: fetch tags from upstream and origin)
# Results are key=value lines on stdout, and in $GITHUB_OUTPUT when set.
set -euo pipefail

COMMIT=${1:-origin/master}

out() {
    echo "$1=$2"
    if [ -n "${GITHUB_OUTPUT:-}" ]; then echo "$1=$2" >>"$GITHUB_OUTPUT"; fi
}

fail() {
    echo "$1" >&2
    exit 1
}

if [ "${NO_FETCH:-false}" != true ]; then
    # Official tags come from ppy/osu; the fork's own release tags are on origin.
    git remote get-url upstream >/dev/null 2>&1 || git remote add upstream https://github.com/ppy/osu.git
    git fetch -q --tags upstream master
    git fetch -q --tags origin
fi

commit=$(git rev-parse --verify "$COMMIT^{commit}")

released=$(git tag --points-at "$commit" -l '*-mapping.*')
if [ -n "$released" ]; then
    fail "$COMMIT is already released as $released: nothing new to release.
To build that release's packages again, run \"Release packaging\" by hand with that tag."
fi

# Newest by version, not the nearest (git describe): after a hotfix tag the next release needn't contain it.
lazer=$(git tag --merged "$commit" -l '*-lazer' --sort=-v:refname | sed -n 1p)
[ -n "$lazer" ] || fail "$COMMIT contains no official release (-lazer tag)."

# Official tags in the commit that the -lazer release doesn't have: master is past that release.
past=$(git tag --merged "$commit" --no-merged "$lazer" | grep -v -- '-mapping\.' || true)

# The newest "Official-release:" commit took the changes of the tags it contains out again.
moved=$(git log -1 -E --grep='^Official-release: [^ ]+-lazer$' \
    --format='%H %(trailers:key=Official-release,valueonly,separator=%x20)' "$commit")
if [ -n "$past" ] && [ -n "$moved" ]; then
    set -- $moved
    git merge-base --is-ancestor "refs/tags/$2" "$commit" ||
        fail "Commit $1 names $2 in its Official-release trailer, but $COMMIT doesn't contain that tag."
    past=$(echo "$past" | while read -r tag; do
        git merge-base --is-ancestor "refs/tags/$tag" "$1" || echo "$tag"
    done)
fi

if [ -n "$past" ]; then
    fail "$COMMIT has official commits past $lazer that no official release has (tags: $(echo $past)).
Merge the next -lazer release first (UPDATING.md)."
fi
base=$lazer

base_re=$(printf '%s' "$base" | sed 's/[.]/\\./g')
last=$(git tag -l "$base-mapping.*" | sed -n "s/^$base_re-mapping\.\([0-9][0-9]*\)$/\1/p" | sort -n | tail -1)
n=$((${last:-0} + 1))

out version "$base-mapping.$n"
