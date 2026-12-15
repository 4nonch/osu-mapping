# osu!mapping

An unofficial fork of [osu!lazer](https://github.com/ppy/osu) with extra editor tools that make mapping easier.

> Logging in works, but scores aren't submitted and some online features may be unavailable.
> Use the official client for ranked play.

## What it adds

Timing hotkeys, **Detect timing** with the [Beat This!](https://github.com/CPJKU/beat_this) model, playback speed
hotkeys, timeline and playfield view options, importing difficulties from other maps, and more: see [CHANGES.md](CHANGES.md).

## Download

From the [releases page](https://github.com/4nonch/osu-mapping/releases/latest):

| Platform | File | First start (the builds aren't signed) |
|---|---|---|
| Windows | `install.exe` | SmartScreen: **More info → Run anyway** |
| macOS, Apple Silicon | `osu-mapping.app.Apple.Silicon.zip` | Right-click the app → **Open**; on macOS 15+: **System Settings → Privacy & Security → Open Anyway** |
| macOS, Intel (no Detect timing) | `osu-mapping.app.Intel.zip` | same |
| Linux | `osu-mapping.AppImage` | `chmod +x osu-mapping.AppImage` |

The macOS builds are **untested**. If you try one, please [open an issue](https://github.com/4nonch/osu-mapping/issues)
and say whether it works.

## Versions and updates

Every release is an official osu!lazer release plus this fork's changes. The version says which one:
`<official version>-lazer-mapping.<n>`, where `<n>` counts the fork's releases on that official release.
New official releases are merged in after they come out, then released here.

The client tells you on start when a new version exists, and updates only when you click **Update**.

## Your library

osu!mapping keeps its own data (`osu-mapping` folder) and never changes the official client.

- **Import:** the first start offers to import the official client's library and settings.
  Later, **Settings → Maintenance → Synchronize with Official osu!lazer client** does it again and **erases** maps
  made or edited in osu!mapping.
- **Moving maps back:** in the editor, **File → Export → For compatibility (.osz)**, then open the file (in the
  `exports` folder) with the official client.

## Licences

osu! code: [MIT](LICENCE), copyright ppy Pty Ltd; the "osu!" name and brand belong to ppy.
Beat This! and ONNX Runtime: MIT. Licence texts are in the installed program's `licences` folder.

## Building

Requires the .NET SDK version set in [global.json](global.json) or newer.

```shell
make build          # build only
make run            # build and run (Debug: osu-mapping-dev data folder, dev.ppy.sh servers)
make check-update   # latest official release vs. this build's base
```

Taking in new official releases (merged, never rebased) and making releases: [UPDATING.md](UPDATING.md).
