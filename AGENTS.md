# Agent notes

- Keep changes to official code as small as possible, so new official releases merge into `master` easily.
- Changed or deleted an official file? Update the table in [CONFLICTS.md](CONFLICTS.md).
- Added a feature? Describe it briefly in [CHANGES.md](CHANGES.md).
- `dotnet format` only on fork-added files (`--include`), never official ones: ppy doesn't use it. Style check: `dotnet build -c Debug -warnaserror osu.Desktop.slnf -p:EnforceCodeStyleInBuild=true`.
- `.cs` files have CRLF line endings in the working copy (`.gitattributes`). Scripted edits must keep CRLF: Python's text mode writes LF.
