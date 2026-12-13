# Adding a difficulty to a published map

How to add a difficulty made in this fork to a map that's published on osu! and installed in the official client.

## Steps

1. **Official client:** export the published map as `.osz`.
2. **Fork:** import that `.osz` and open the map in the editor.
3. **Fork:** add your difficulty:
   - already charted in another map: **File → Import difficulty from another beatmap...** (a different song works too);
   - not charted yet: **File → Create new difficulty**, which copies the map's timing.
4. **Fork:** export the set as `.osz`.
5. **Official client:** import it. The old copy of the set is replaced (sets with the same online ID are swapped on import).

## Don't save the published difficulties

Saving rewrites a difficulty's `.osu`, which changes its MD5. The official client finds ranked status and leaderboards by MD5, so a saved published difficulty shows as locally modified.

Opening and test-playing them is fine. Saving your new difficulty rewrites only its own `.osu`. Importing and **Set as main difficulty** don't rewrite other difficulties, and export copies files unchanged.

Don't use actions that apply changes to all difficulties: they rewrite the published ones too.

## Shortcut for a single difficulty on the same song

In the official client, open the map, use **File → Edit externally**, copy your `.osu` into the folder (its `AudioFilename:` must match the map's audio) and finish the edit. This doesn't copy or rename hitsound files, so use the steps above if your difficulty has its own.
