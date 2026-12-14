# Updating to a new official release

Merge every new official release into `master`. Never rebase or force-push `master`.

## Setup (once per clone)
```
git remote add upstream https://github.com/ppy/osu.git
git config rerere.enabled true
git config merge.ours.driver true    # keeps our README.md (see .gitattributes)
```

## Steps
```
make check-update
git fetch --tags upstream
git switch master && git pull
git switch -c upstream/<tag>
git merge <tag> -m "Merge official release <tag>"
```
Only stable tags (no `-` in the name).

Conflicts: keep both sides, then `git add <file>` and `git merge --continue`.
[CONFLICTS.md](CONFLICTS.md) says what the fork changed in each file.

Before pushing:
- `make run`, try the features in [CHANGES.md](CHANGES.md).
- No upstream `GlobalAction` numbers from 1000 up (those are ours).
- `schema_version` in `RealmAccess.cs` changed? Release soon.
- New ppy workflows in `.github/workflows/`? Disable them in GitHub settings.

Then push, open a PR into `master`, and merge it with **"Create a merge commit"** (never squash or rebase).
Afterwards: `git switch dev && git merge master`.
