# GuildSaber for Encore

The [source listing](index.json) offers GuildSaber for Beat Saber 1.40.2, 1.40.6, 1.40.8, 1.42.3, 1.44.0, and 1.44.1 on Steam and Oculus PC. [Add GuildSaber to Encore](https://dev.guildsaber.com/encore), review the source, then select GuildSaber in **Mods**.

You can also paste the listing URL into **Settings → Mods**.

```text
https://raw.githubusercontent.com/GuildSaber/GuildSaber/dev/encore/index.json
```

**GuildSaber 0.8.0 only** — Install BeatLeader separately before launching the game. The published 0.8.0 DLLs still require it. GuildSaber 0.9.0 drops this requirement.

Shared libraries, including BeatSaberPlaylistsLib, come from BeatMods. ChatPlex SDK and the [PlaylistManager 1.8.0 fork](https://github.com/Kuurama/PlaylistManager/releases/tag/1.8.0) come from their upstream release ZIPs.

## Adding a GuildSaber release

Upload a ZIP containing only `Plugins/GuildSaberMod.dll` to the GuildSaber GitHub release. Use a separate ZIP for each distinct binary and list every game version that binary supports.

Copy the existing GuildSaber version entry in `index.json`. Set the version from the DLL's manifest, the exact supported game versions, and the versioned release asset URL. Use the uploaded ZIP's byte count and hash, plus the hash of the DLL inside it.

```sh
zip_path=GuildSaberMod-0.9.0-bs1.44.0.zip
wc -c < "$zip_path"
sha256sum "$zip_path"
unzip -p "$zip_path" Plugins/GuildSaberMod.dll | sha256sum
```

Check the new entry's dependencies against the DLL's manifest. Keep the package ID and older compatible entries so Encore can recognize installed versions. When extending support to another game version, list compatible ChatPlex SDK and PlaylistManager entries. See the [Encore repository format](https://encore.scoresaber.com/docs/modding/mod-repositories/).
