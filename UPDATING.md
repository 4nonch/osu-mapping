# Updating to a new official release, and releasing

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
make check-update                      # latest: <tag>, current: <current>
git fetch --tags upstream
git switch master && git pull
git switch -c upstream/<tag>
git merge --no-ff --no-commit -s ours -m "Merge official release <tag>" -m "Official-release: <tag>" <tag>
git merge-recursive <current> -- HEAD <tag>
git commit --no-edit                   # after resolving any conflicts
```
`<current>` (newest `-lazer` tag in `master`) is the merge base, not git's choice: see "Leaving out unreleased
upstream code". The release button needs the `Official-release:` trailer.

Only official releases: tags ending in `-lazer`. They are what players
get: each has a GitHub release with downloads and a changelog page. Plain tags (no suffix)
are never released, and `-tachyon` tags are a test stream. Don't merge either.

Hotfix releases (tag not on ppy's `master`): merge them too; expect small conflicts.

Conflicts: keep both sides, then `git add <file>` and `git commit --no-edit`.
[CONFLICTS.md](CONFLICTS.md) says what the fork changed in each file.

Before pushing:
- `make run`, try the features in [CHANGES.md](CHANGES.md).
- No upstream `GlobalAction` numbers from 1000 up (those are ours).
- `schema_version` in `RealmAccess.cs` changed? Release soon.
- New ppy workflows in `.github/workflows/`? Disable them in GitHub settings.

Then push, open a PR into `master`, and merge it with **"Create a merge commit"** (never squash or rebase).
Afterwards: `git switch dev && git merge master`.

## Leaving out unreleased upstream code
If `master` has upstream code no official release has (e.g. a merged plain tag), take it out with one commit:
```
git switch -c upstream/<tag> master
git merge-tree --write-tree --merge-base <wrong base> <tag> master    # must be clean; prints <tree>
git commit-tree <tree> -p HEAD -p <tag> -m "Move to official release <tag>" -m "Official-release: <tag>"
git merge --ff-only <printed commit>
```
`git diff --name-status <tag> HEAD --diff-filter=MD` must list only files in [CONFLICTS.md](CONFLICTS.md).
The removed commits stay in the history, so git would take them for merged: that's why updates use `<current>` as the base.

## Making a release
1. Merge `dev` into `master` by a PR.
2. Actions → **Release** → **Run workflow** on `master` (**Only show the next version** for a dry run). It tags
   `master` as `<official tag>-mapping.<n>` and attaches every package to a **draft** release; macOS may come later.
   On a build error, fix it and **Re-run failed jobs**; don't press the button again.
3. Edit the draft: paste the release notes (changes since `<previous-tag>`, downloads, official release, compare link),
   leave **Set as a pre-release** unticked (the updater ignores pre-releases), **Publish release**.

To take a release back: Edit → **Save as draft**.
