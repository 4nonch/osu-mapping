# osu!lazer mapping build

A personal fork of [ppy/osu](https://github.com/ppy/osu), built in Debug and used **for mapping purposes**.

## Build info

- Base: upstream stable tag `2026.1208.0`, with the changes below on the `mapping` branch.
- Requires the .NET SDK 10.0.100 or newer (`dotnet --list-sdks`).

## Building

```shell
make build                       # build only
make run                         # build and run
make check-update                # latest release vs. the one this build is based on
```

If the build fails on packages, run `dotnet restore` first.

## Updating to a new official release

New official releases are **merged** into `master`, never rebased. Steps: [UPDATING.md](UPDATING.md).

## Changes from upstream

See [CHANGES.md](CHANGES.md).
