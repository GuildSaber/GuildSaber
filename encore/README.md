# GuildSaber for Encore

The [source listing](index.json) offers GuildSaber for Beat Saber 1.40.2, 1.40.6, 1.40.8, 1.42.3, 1.44.0, and 1.44.1 on Steam and Oculus PC. [Add GuildSaber to Encore](https://dev.guildsaber.com/encore), review the source, then select GuildSaber in **Mods**.

You can also paste the listing URL into **Settings → Mods**.

```text
https://raw.githubusercontent.com/GuildSaber/GuildSaber/dev/encore/index.json
```

Encore installs BeatLeader from [BeatMods](https://beatmods.com/mods/268) for 1.40.2, 1.40.6, and 1.40.8. For 1.42.3, 1.44.0, and 1.44.1 it uses [BeatLeader's GitHub release](https://github.com/BeatLeader/beatleader-mod/releases/tag/v0.10.666). ChatPlex SDK comes from the BeatSaberPlus release ZIPs.

Every GuildSaber entry installs the [PlaylistManager 1.8.1 fork](https://github.com/Kuurama/PlaylistManager/releases/tag/1.8.1)
for playlist folders and covers. PlaylistManager is also available on its own for Beat Saber 1.39.1,
1.40.2 through 1.40.8, 1.42.3, 1.44.0, 1.44.1 and 1.47.0. On 1.47.0 its ZIP includes
BeatSaberPlaylistsLib 1.7.3. Earlier game versions use the library from BeatMods.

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
