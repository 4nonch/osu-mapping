# Adding a difficulty to a published map

## Before you start

The osu! server only accepts the upload if:

- you are the set's owner;
- the map isn't ranked, approved, qualified or loved;
- every difficulty has the same **artist, title, source, tags and creator** (you).

## Steps

1. **Open the map in the fork.** If it isn't there, export it as `.osz` from the official client and import it.
2. **Add the difficulty:**
   - **File → Import difficulty from another beatmap...** (any song), or
   - **File → Create new difficulty**.
3. **Make the metadata match:**
   - on an existing difficulty: **Setup → Metadata → Sync metadata with all difficulties**;
   - on the new difficulty: set **Creator** to your username.
4. **Move it to the official client:** **File → Export** the set as `.osz` and import it in the official client.
5. **Upload from the official client:** open the map in the editor and use **File → Submit beatmap...** from a difficulty with objects.

## Different songs in one set

- The set needs one artist and title for all songs, e.g. artist `Various Artists` and title `My Collection`.
- Put every song's artist and title in tags, so searching for any of them finds the set.
- Name each difficulty after its song (ASCII only, at most 80 characters).
- Pick the set's background with **File → Set as main difficulty** (see below).

## Main difficulty

The set's cover comes from the main difficulty. Pick it with **File → Set as main difficulty**.

### New set

1. Set the main difficulty and finish all edits in the fork.
2. **File → Export** and import the `.osz` in the official client.
3. Submit right away. Don't save anything in the official client first, or the cover may come from another difficulty.

### Published set

1. Export the set from the official client and import it in the fork.
   If the fork has an older copy of the set, delete it and restart the fork first, or the import drops the beatmap IDs.
   (**Maintenance → Synchronize with Official osu!lazer client** also works.)
2. Open the difficulty you want as the cover and use **File → Set as main difficulty**. It exports an `.osz`.
3. Import the `.osz` in the official client while logged in, and submit.
4. In the official editor, the difficulty with the old main difficulty's name now holds the cover. Rename it to the cover difficulty's name, and submit.
5. Rename `<old name> (new)` to the old name, and submit.
6. Bring the set back to the fork as in step 1.

Do the renames in the editor, not by editing files: a renamed file loses its beatmap ID on import.
The old main difficulty gets a new beatmap ID and link.
