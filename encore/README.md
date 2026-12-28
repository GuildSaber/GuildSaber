# GuildSaber for Encore

The [source listing](index.json) covers Steam and Oculus PC. GuildSaber 0.9.0 targets Beat Saber
1.39.1, 1.40.2 through 1.40.8, 1.44.0, 1.44.1, and 1.47.0. Beat Saber 1.42.3 stays on GuildSaber 0.8.0.

[Add GuildSaber to Encore](https://dev.guildsaber.com/encore), review the source, then select GuildSaber in **Mods**.

You can also paste the listing URL into **Settings → Mods**.

```text
https://raw.githubusercontent.com/GuildSaber/GuildSaber/dev/encore/index.json
```

**GuildSaber 0.8.0 only** — Install BeatLeader separately before launching the game. The published 0.8.0 DLLs still require it. GuildSaber 0.9.0 drops this requirement.

Encore gets [ImageSharp 2.0.0](https://beatmods.com/mods/257) and the other shared libraries from BeatMods.
GuildSaber uses ImageSharp for guild icons, category icons and player avatars. Encore selects the
ChatPlex SDK build that matches the game.

Every GuildSaber entry installs the [PlaylistManager 1.8.1 fork](https://github.com/Kuurama/PlaylistManager/releases/tag/1.8.1)
so downloaded playlists appear in folders with covers. On Beat Saber 1.47.0, Encore installs
BeatSaberPlaylistsLib 1.7.3 from the same ZIP. Earlier game versions use the library from BeatMods.

## Adding a GuildSaber release

Upload a ZIP containing only `Plugins/GuildSaberMod.dll` to the GuildSaber GitHub release. Use a separate ZIP for each distinct binary and list every game version that binary supports.

Copy the existing GuildSaber version entry in `index.json`. Set the version from the DLL's manifest, the exact supported game versions, and the versioned release asset URL. Use the uploaded ZIP's byte count and hash, plus the hash of the DLL inside it.

```sh
zip_path=GuildSaberMod-0.9.0-bs1.44.0.zip
wc -c < "$zip_path"
sha256sum "$zip_path"
unzip -p "$zip_path" Plugins/GuildSaberMod.dll | sha256sum
```

Check the new entry's dependencies against the DLL's manifest. Keep the package ID and older compatible entries so Encore can recognize installed versions.

For 1.40 and 1.44, the listing selects the SDK and license files from the upstream BeatSaberPlus ZIPs.
For 1.39.1 and 1.47.0, include the matching standalone ChatPlex SDK ZIPs in the GuildSaber release.
Verify the release URLs and hashes before publishing the listing. See the [Encore repository format](https://encore.scoresaber.com/docs/modding/mod-repositories/).
