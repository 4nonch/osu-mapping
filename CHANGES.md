# Changes from upstream

## Own name and data folder

The client is called **osu!mapping unofficial** and keeps its data in its own `osu-mapping` folder
(`~/.local/share/osu-mapping`, `%APPDATA%\osu-mapping`). Debug builds use `osu-mapping-dev`.
It never uses the official client's `osu` folder.

## Leaves the official client's Windows file and link handling alone

On Windows the client adds itself only to **Open with** for `.osz`, `.olz`, `.osr` and `.osk` files, under its own registry keys.
It doesn't handle `osu://` and `osump://` links, so links from the osu! website keep opening the official client.
Installing or uninstalling it doesn't change the official client's registrations.

## Release packages

Each release has a Windows installer, a Linux AppImage and macOS apps (Apple Silicon and Intel).
They install next to the official client, not over it.

## No crash reports, no release streams

The client sends no crash reports to ppy and has no release stream setting.
After an update, the notification opens this fork's release page instead of the official changelog.

## Synchronize with the official osu!lazer client

**Maintenance → Synchronize with Official osu!lazer client** replaces osu!mapping's library (and optionally its settings) with the official client's.
Maps made or edited in osu!mapping are erased; the official client isn't changed. On the first start, the setup offers the same as an import.

## Updates only when you agree

The client checks this fork's GitHub releases for updates and asks before downloading one.

## Option to turn off the intro and exit animations

**User Interface → Main Menu → Intro sequence → None** opens the game straight to the main menu, and quits right away on exit
(no fade-out, no "see ya" voice).

## Hotkey to clone the timing point to the current time

**Shift+T** in the editor does what the Timing tab's "Clone to current time" button does, from any tab.

## Shift+click on the timeline to clone the timing point there

**Shift+Left click** on the editor timeline clones the timing point to the clicked time, like **Shift+T** does for the current time.
Shift+clicking a hit object still range-selects.

## Clone the timing point and keep the next bar line

**Shift+Alt+T** and **Shift+Alt+Left click** work like **Shift+T** and **Shift+Left click**,
but also clone the timing point to the next bar line, unless another timing point comes first.

## A / D to move the selected timing point by 1 ms

On the Timing tab, **A** / **D** move the selected timing point 1 ms earlier / later.

## Middle click on the timeline to select the nearest timing point

On the Timing tab, **Middle click** on the timeline selects the nearest timing point within 3 seconds and seeks to it.
On the Compose tab it does the same and switches to the Timing tab, unless you click a hit object (that still deletes it).

## Shift+click range selection on the playfield

**Shift+Left click** selects a range of objects on the playfield, like on the timeline.

## Option to allow playback speed on the Timing tab

**Timing → Allow playback speed adjustment in timing mode** removes the Timing tab's lock on playback speed and its "Speed adjustment is unavailable in timing mode" warning. Off by default.

## Alt+1–3 and Alt+` to set the playback speed

In the editor, **Alt+1** / **Alt+2** / **Alt+3** set the playback speed to 25% / 50% / 75%, and **Alt+`** resets it to 100%.

## Timeline hit object size and opacity

**View → Timeline → Hit object size / Hit object opacity** make objects on the timeline smaller or more transparent, so the waveform stays visible.

## Waveform on the osu!mania playfield

**View → Playfield waveform opacity (mania)** draws the track's waveform vertically behind the notes on the Compose tab, scrolling with them.
It's hidden while **Show speed changes** is on, since with speed changes applied it can't line up with the notes. Off (0%) by default.

## Detect timing on the Timing tab

**Detect timing** on the Timing tab finds the track's red lines with the [Beat This!](https://github.com/CPJKU/beat_this) model and replaces the timing points (one undo step).
Doubtful lines and ranges to check by ear are listed in the notification.

The model isn't included. Put [beat_this.onnx](https://huggingface.co/musetric/beat-this-onnx/resolve/main/beat_this.onnx) (190 MB) and [mel-filterbank.bin](https://huggingface.co/musetric/beat-this-onnx/resolve/main/mel-filterbank.bin) into the `beat-this` folder in the data folder:
- Linux: `~/.local/share/osu-mapping/beat-this`
- Windows: `%APPDATA%\osu-mapping\beat-this`
- macOS: `~/Library/Application Support/osu-mapping/beat-this`

Debug builds use `osu-mapping-dev` instead of `osu-mapping`.

**Detect timing** creates the folder and offers to open it if the files are missing.

Not available on Intel Macs: ONNX Runtime, which runs the model, has no build for them.

## Import a difficulty from another beatmap

**File → Import difficulty from another beatmap...** copies a difficulty from another map in your library into the current set, with its own song, background and hitsounds. The source map isn't changed.
Files that clash with the set's are renamed, or moved to a free custom sample index for default-named hitsounds. The source's `.osb` storyboard isn't imported.
To add a difficulty to a published map, see [docs/adding-a-difficulty-to-a-published-map.md](docs/adding-a-difficulty-to-a-published-map.md).

## Deleting a difficulty removes its unused files

**File → Delete difficulty** also removes the files only that difficulty used, such as its song, background and keysounds.

## Set the main difficulty

**File → Set as main difficulty** picks the difficulty whose background becomes the set's cover, also for published sets.
See [docs/adding-a-difficulty-to-a-published-map.md](docs/adding-a-difficulty-to-a-published-map.md#main-difficulty).

## Keep the osu!mania scroll speed on BPM changes

**Timing → Keep scroll speed on BPM changes (this difficulty)** writes the green lines that keep every red line at 1.0x, and updates them when BPMs change.
A green line with any other value is yours and is kept; remove it to go back to 1.0x. osu!mania only, off by default, and the map stays an ordinary map.
