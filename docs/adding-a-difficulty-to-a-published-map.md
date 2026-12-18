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
- **File → Set as main difficulty** picks the set's background.
