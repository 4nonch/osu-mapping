# osu!mapping

An unofficial fork of [osu!lazer](https://github.com/ppy/osu) with extra editor tools that make mapping easier.

## Build info

- Base: official release `2026.1117.0-lazer` and later upstream commits up to `2026.1208.0`,
  with the changes below on `master`.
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
