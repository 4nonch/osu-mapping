# Changes from upstream

## No intro or exit animation in Debug builds

In Debug builds the game opens straight to the main menu, and quits right away on exit
(no fade-out, no "see ya" voice). Release builds are unchanged.

## Hotkey to clone the timing point to the current time

**Shift+T** in the editor does what the Timing tab's "Clone to current time" button does, from any tab.

## Alt+click on the timeline to clone the timing point there

**Alt+Left click** on the editor timeline clones the timing point to the clicked time, like **Shift+T** does for the current time.

## Clone the timing point and keep the next bar line

**Shift+Alt+T** (current time) and **Shift+Alt+Left click** (on the timeline) work like **Shift+T** and **Alt+Left click**,
but first clone the timing point to the next bar line (the white line at the start of a bar), so the grid from there on stays put.
If another timing point comes at or before that bar line, only the clone at the current or clicked time is added.
