# GuildSaber.Mod

This project contains the in-game PC game mod for GuildSaber. Rather than using BSML (which you might be familiar with
if you've done modding before), this mod uses the ChatPlex_SDK UI framework (also called XUI), which is a code first
approach to building UI.

Why this choice? Because working with BSML also induces overheads. (You might also be aware of BeatLeader's Reactive UI
framework, which is another framework just like XUI, but made later by other devs that wanted to make their own things
for the same reasons.)

Another good reason to use XUI is that we have a good way to translate the UI code into a Quest mod code. As XUI was
originally made to bridge the gap between PC and Quest modding, we can expect a Quest mod to be trivially portable once
someone decides to make one.

## Architecture

I've chosen a Feature-based architecture for this mod, following the most modern approach to modding Beat Saber that I
could find. Which mean using Zenject, an assembly publicizer, and a modular approach to features.

This mod uses the GuildSaber.CSharpClient to interact with the API, which is the same client the DiscordBot uses. Beside
the compile target being a different framework, it makes sure that the behavior and code API will be the exact same
between the mod and the bot. Making it easier to maintain and develop features on both sides without worrying about
discrepancies between the two.

The publishing mechanism in place also uses ILRepack to include all the dependencies this mod uses into a single DLL. As
this project have a strict policy regarding compiler warnings, outdated and vulnerable dependencies will cause build
failures, and shipping it's own dependencies is a way to mitigate the risks of mod conflicts due to dependency
mismatches.

## Supported game versions

Choose the build for your game version. One DLL covers Beat Saber 1.40.2 through 1.40.8.

| Beat Saber | Build against | SiraUtil |
| --- | --- | --- |
| 1.39.1 | 1.39.1 | `>=3.1.14 <3.2.0` |
| 1.40.2–1.40.8 | 1.40.8 | `>=3.2.1 <3.3.0` |
| 1.44.x | 1.44.1 | `>=3.3.1 <3.4.0` |
| 1.47.0 | 1.47.0 (default) | `^3.5.2` |

The 1.39 and 1.40 builds look up the player through `IPlatformUserModel`. They share the older
beatmap and level completion APIs with 1.44.x.

## Building the mod

Set `BeatSaberDir` in a local `GuildSaber.Mod.csproj.user` file beside the project. Point it at a modded
game installation with the dependencies from [Directory.Build.props](Directory.Build.props),
including SixLabors.ImageSharp in the game's `Libs` folder. Choose the ChatPlexSDK_BS build for
your game, since different games can share the same SDK version number.

For side-by-side installations, use `$(GameVersion)` in the path.

```xml
<Project>
    <PropertyGroup>
        <BeatSaberDir>/path/to/Beat Saber $(GameVersion)</BeatSaberDir>
    </PropertyGroup>
</Project>
```

From this directory, build the version that matches your game. Omit `-p:DisableCopyToGame=true` to
let BeatSaberModdingTools install the DLL after building.

```sh
dotnet build -c Release -p:DisableCopyToGame=true
dotnet build -c Release -p:GameVersion=1.44.1 -p:DisableCopyToGame=true
dotnet build -c Release -p:GameVersion=1.40.8 -p:DisableCopyToGame=true
dotnet build -c Release -p:GameVersion=1.39.1 -p:DisableCopyToGame=true
```

Release ZIPs contain only `Plugins/GuildSaberMod.dll`. Look under `bin/Release/netstandard2.1/zip/`
for 1.47.0 or `bin/Release/bs<GameVersion>/netstandard2.1/zip/` for earlier builds.
On Windows, if the version contains characters that cannot appear in a filename, use
`-p:DisableZipRelease=true` and zip the contents of the build’s `Artifact` directory manually.

### Debugger display

After ILRepack merges the dependencies, the build removes `DebuggerBrowsableAttribute` from fields
and properties. In Debug builds this saves BSIPA thousands of assembly lookups during plugin discovery.
Release builds have fewer of these annotations to begin with. To keep the original debugger display
when inspecting objects, build with `-p:KeepDebuggerBrowsableAttributes=true`.