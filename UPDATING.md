# Updating to a new official release

Merge every new official release into `master`. Never rebase or force-push `master`.

## Setup (once per clone)
```
git remote add upstream https://github.com/ppy/osu.git
git config rerere.enabled true
git config merge.ours.driver true    # keeps our README.md (see .gitattributes)
```

## Automation
`.github/workflows/official-update.yml` checks daily for a new `-lazer` tag and opens either a PR
"Update to official release <tag>" (tested, never merged) or, on conflicts or changed workflow files,
an issue "Update to <tag> needs manual merge": then do the steps below. One per release.

## Steps
```
make check-update
git fetch --tags upstream
git switch master && git pull
git switch -c upstream/<tag>
git merge <tag> -m "Merge official release <tag>"
```
Only official releases: tags ending in `-lazer`. They are what players
get: each has a GitHub release with downloads and a changelog page. Plain tags (no suffix)
are never released, and `-tachyon` tags are a test stream. Don't merge either.

Hotfix releases (tag not on ppy's `master`): merge them too; expect small conflicts.

Conflicts: keep both sides, then `git add <file>` and `git merge --continue`.
[CONFLICTS.md](CONFLICTS.md) says what the fork changed in each file.

Before pushing:
- `make run`, try the features in [CHANGES.md](CHANGES.md).
- No upstream `GlobalAction` numbers from 1000 up (those are ours).
- `schema_version` in `RealmAccess.cs` changed? Release soon.
- New ppy workflows in `.github/workflows/`? Disable them in GitHub settings.

Then push, open a PR into `master`, and merge it with **"Create a merge commit"** (never squash or rebase).
Afterwards: `git switch dev && git merge master`.
