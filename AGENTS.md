# Agent notes

- Keep changes to official code as small as possible, so new official releases merge into `master` easily.
- Changed or deleted an official file? Update the table in [CONFLICTS.md](CONFLICTS.md).
- Added a feature? Describe it briefly in [CHANGES.md](CHANGES.md).
- `.cs` files have CRLF line endings in the working copy (`.gitattributes`). Scripted edits must keep CRLF: Python's text mode writes LF.
