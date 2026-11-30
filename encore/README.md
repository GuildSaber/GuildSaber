# GuildSaber for Encore

The [source listing](index.json) offers GuildSaber for Beat Saber 1.40.2, 1.40.6, 1.40.8, 1.42.3, 1.44.0, and 1.44.1 on Steam and Oculus PC. Once the listing is on `main`, [add GuildSaber to Encore](encore://add-source?url=https://raw.githubusercontent.com/GuildSaber/GuildSaber/main/encore/index.json), review the source, then select GuildSaber in **Mods**.

You can also paste the listing URL into **Settings → Mods**.

```text
https://raw.githubusercontent.com/GuildSaber/GuildSaber/main/encore/index.json
```

Encore installs BeatLeader from [BeatMods](https://beatmods.com/mods/268) for 1.40.2, 1.40.6, and 1.40.8. For 1.42.3, 1.44.0, and 1.44.1 it uses [BeatLeader's GitHub release](https://github.com/BeatLeader/beatleader-mod/releases/tag/v0.10.666). Shared libraries, including BeatSaberPlaylistsLib, come from BeatMods. ChatPlex SDK and the [PlaylistManager 1.8.0 fork](https://github.com/Kuurama/PlaylistManager/releases/tag/1.8.0) come from their upstream release ZIPs.

## Adding a GuildSaber release

Upload a ZIP containing only `Plugins/GuildSaberMod.dll` to the GuildSaber GitHub release. Use a separate ZIP for each distinct binary and list every game version that binary supports.

Copy the existing GuildSaber version entry in `index.json`. Set the version from the DLL's manifest, the exact supported game versions, and the versioned release asset URL. Use the uploaded ZIP's byte count and hash, plus the hash of the DLL inside it.

```sh
zip_path=GuildSaberMod-0.9.0-bs1.44.0.zip
wc -c < "$zip_path"
sha256sum "$zip_path"
unzip -p "$zip_path" Plugins/GuildSaberMod.dll | sha256sum
```

Keep the package ID and older compatible entries so Encore can recognize installed versions. When extending support to another game version, list compatible ChatPlex SDK and PlaylistManager entries. Use BeatLeader from BeatMods when available, and select a compatible GitHub release otherwise. See the [Encore repository format](https://encore.scoresaber.com/docs/modding/mod-repositories/).
