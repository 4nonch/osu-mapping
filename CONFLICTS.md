# Official files the fork changes
Only these can conflict. Update this table in the same commit when you change or delete an
official file. Check: `git diff --name-status <tag> master --diff-filter=MD`.
Disable official code rather than deleting files.
Never add to the end of an official list, enum or class: upstream adds there too, and both additions conflict.
Put the fork's part in its own file instead (e.g. `GlobalActionContainer.Mapping.cs`, `MappingStrings.cs`).

| File | What the fork changes |
|---|---|
| `README.md` | Replaced; kept automatically during merges |
| `CONTRIBUTING.md` | Replaced; kept automatically during merges |
| `.gitattributes` | `merge=ours` for `README.md` and `CONTRIBUTING.md`, so merges keep the fork's versions |
| `osu.Desktop/Program.cs` | Data folder: `osu-mapping` in Release, `osu-mapping-dev` in Debug |
| `osu.Desktop/Updater/VelopackUpdateManager.cs` | Fixed release stream: always Lazer, never Tachyon; fork's releases, no downgrades; offers updates through `MappingUpdateManager` instead of downloading them |
| `osu.Desktop/Windows/WindowsAssociationManager.cs` | Own program IDs and registry key; no `osu://` / `osump://` links |
| `osu.Desktop/osu.Desktop.csproj` | Title, product and assembly title: osu!mapping unofficial |
| `osu.Game/OsuGame.cs` | Update notification opens the fork's release page; errors don't claim to be reported |
| `osu.Game/OsuGameBase.cs` | `GAME_NAME`: osu!mapping unofficial; two lines around the database opening apply a prepared sync with the official client (`OfficialSyncApplier`); one line adds `LocalBeatmapFiles`, which removes a deleted set's entries from the fork's per-beatmap files |
| `osu.Game/osu.Game.csproj` | ONNX Runtime package for Beat This! |
| `osu.Game/Configuration/IntroSequence.cs` | `None` intro option |
| `osu.Game/Configuration/OsuConfigManager.cs` | Settings: mania waveform, timeline hit object size and opacity, playback speed in timing mode |
| `osu.Game/Input/Bindings/GlobalActionContainer.cs` | New editor actions (1000+) at the top of `GlobalAction`, so `ToggleChat = 0` is explicit; two hooks add their default keys (`GlobalActionContainer.Mapping.cs`) |
| `osu.Game/Utils/SentryLogger.cs` | Never starts Sentry (no crash reports to ppy) |
| `osu.Game/Overlays/FirstRunSetupOverlay.cs` | One inserted call adds the first-run import from the official client (`AddOfficialImportStep`, in `FirstRunSetupOverlay_OfficialImport.cs`) |
| `osu.Game/Overlays/Settings/Sections/MaintenanceSection.cs` | Adds the "Official osu!lazer client" subsection (sync button) |
| `osu.Game/Overlays/Settings/Sections/General/UpdateSettings.cs` | Release stream dropdown hidden; "Check for updates" opens the update dialog |
| `osu.Game/Screens/Edit/Editor.cs` | New menu entries and handling of the new actions; creates `BeatmapEditorChangeHandlerWithCommitHook` instead of `BeatmapEditorChangeHandler`, and one line adds the scroll speed keeper (`Editor.ScrollSpeed.cs`) |
| `osu.Game/Screens/Edit/EditorBeatmap.cs` | Helpers: add a control point group, find the active group, clone timing points |
| `osu.Game/Screens/Edit/Components/PlaybackControl.cs` | Playback speed hotkeys; speed change in timing mode |
| `osu.Game/Screens/Edit/Compose/Components/Timeline/Timeline.cs` | Adds the clone and focus handlers |
| `osu.Game/Screens/Edit/Compose/Components/Timeline/TimelineHitObjectBlueprint.cs` | Hit object size and opacity |
| `osu.Game/Screens/Edit/Timing/ControlPointList.cs` | "Detect timing" button; add uses `EditorBeatmap.AddControlPointGroupAt` |
| `osu.Game/Screens/Edit/Timing/TapTimingControl.cs` | A / D moves the selected timing point by 1 ms |
| `osu.Game/Screens/Edit/Timing/TimingScreen.cs` | Uses `EditorBeatmap.GetActiveControlPointGroupAt` |
| `osu.Game/Screens/Loader.cs` | `IntroInstant` when the intro is `None` |
| `osu.Game/Screens/Menu/IntroScreen.cs` | `SkipExitSequence`: quit without fade-out and voice |
| `osu.Game.Rulesets.Mania/Edit/EditorStage.cs` | Puts the waveform in the new overlay layer |
| `osu.Game.Rulesets.Mania/UI/Stage.cs` | New `CreateColumnBackgroundOverlay()` layer |
