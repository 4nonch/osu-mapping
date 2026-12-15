#!/usr/bin/env bash
# Computes the version (= tag) of the next osu!mapping unofficial release. Used by
# .github/workflows/release.yml. Can also be run locally; it never tags or pushes.
#
#   release-version.sh [<commit>]   (default: origin/master)
#
# Scheme: <official tag>-mapping.<n>, e.g. 2026.1117.0-lazer-mapping.1. <n> starts at 1 for each
# official release. The official tag is the newest -lazer tag in <commit>, but only if <commit> has
# no official commits past it. Otherwise (master based on a plain tag such as 2026.1208.0) only the
# very first release may be built, as <plain tag>-base-mapping.1.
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

lazer=$(git describe --tags --abbrev=0 --match '*-lazer' "$commit" 2>/dev/null || true)

# Official tags in the commit that the -lazer release doesn't have: master is past that release.
if [ -n "$lazer" ]; then
    past=$(git tag --merged "$commit" --no-merged "$lazer" | grep -v -- '-mapping\.' || true)
else
    past=$(git tag --merged "$commit" | grep -v -- '-mapping\.' || true)
fi

if [ -z "$past" ]; then
    base=$lazer
else
    official=$(git describe --tags --abbrev=0 --exclude '*-mapping.*' --exclude '*-tachyon' "$commit")
    case $official in
        *-lazer) fail "$COMMIT has official commits past $lazer that no official release has (tags: $(echo $past)). Merge the next -lazer release first." ;;
    esac
    if [ -n "$(git tag -l '*-mapping.*')" ]; then
        fail "$COMMIT is based on $official, not on an official release (newest: ${lazer:-none}).
Only the first release may be built from it. Merge the next -lazer release first (UPDATING.md)."
    fi
    base=$official-base
fi

base_re=$(printf '%s' "$base" | sed 's/[.]/\\./g')
last=$(git tag -l "$base-mapping.*" | sed -n "s/^$base_re-mapping\.\([0-9][0-9]*\)$/\1/p" | sort -n | tail -1)
n=$((${last:-0} + 1))

out version "$base-mapping.$n"
