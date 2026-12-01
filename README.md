# GuildSaber

A multi tenant ranking system for Beat Saber, designed to manage and provide player rankings across multiple guilds.
This project is built using .NET 11 and uses .NET Aspire for its orchestration.

[![Add to Encore](https://img.shields.io/badge/Add_to-Encore-6746c3?style=for-the-badge)](https://dev.guildsaber.com/encore) · [Encore setup](encore/README.md)

## Nix development environment

Run `nix develop` to use the project's .NET SDK, Node.js, pnpm and Docker client.
The versions are pinned by `flake.lock`, independently of the packages installed on your system.
With direnv installed and enabled in your shell, `direnv allow` loads the environment when entering the repository.
New flake files must be added to Git before Nix can see them in a Git checkout.

Inside the shell, restore dependencies with `dotnet restore`, `dotnet tool restore`, and
`pnpm --dir src/GuildSaber.Website install --frozen-lockfile`.
Run Aspire with `dotnet tool run aspire`. Docker still needs a running daemon.
The local AppHost starts with the Aspire dashboard disabled. To enable it and its telemetry for a run, use
`GUILDSABER_ASPIRE_DASHBOARD=true dotnet tool run aspire run` or set the same variable in your Rider run configuration.
The mod also needs your local Beat Saber installation and mod assemblies configured in its `.csproj.user` file.

For Rider, create the `.direnv` directory with `mkdir -p .direnv`, then run
`nix build .#dotnet --out-link .direnv/dotnet` and select
`<repository>/.direnv/dotnet/bin/dotnet` as the .NET CLI executable in its toolset settings.
Launching Rider from `nix develop` also makes the shell's environment available to its build processes.

The flake follows `nixos-unstable`. Run `nix flake update nixpkgs` to update its locked revision.
Keep the SDK version in `global.json` compatible with the selected nixpkgs revision.
After updating, reload the shell and rebuild Rider's SDK link with the command above.

## License Information

This project is primarily licensed under GNU AGPL-3.0.

Common sense utility code that isn't business logic (such as helper methods, extensions, and convenience utilities) is
excluded from AGPL-3.0 restrictions and can be freely used without limitations.

This project has been a part of my life for over 4 years. While it's a passion project, it has also required significant
investment of time and resources. The licensing structure ensures the core code remains open source even if forked,
benefiting the entire community.

By contributing to this project, you agree to assign copyright to Kuurama to maintain unified project governance. This
allows for consistent decision-making while ensuring your work remains accessible through open source licensing. All
contributions are valued and recognized. See [LICENSE-NOTICE.md](LICENSE-NOTICE.md) for details.

## Public Access

- **Website (Dev)**: https://dev.guildsaber.com
- **Guild View (Dev)**: https://dev.guildsaber.com/guilds/1
- **API docs (Dev)**: https://api-dev.guildsaber.com/docs

# PC Mod

The GuildSaber Mod can be found in the [Releases](https://github.com/GuildSaber/GuildSaber/releases) section. It
currently features the following:

- An in-game player card that shows your levels, ranks, and have a session play time timer.
- A way to if maps are ranked on your favorite guild, displaying it's level, categories and show if you got a pass on it
  or not already.
- A playlist downloader (accessible from the player card menu by clicking on your avatar), allowing you to download your
  favorite guild playlists without having to leave the game.

Much more is planned, but this list is going to be updated as new features are added and released. Let's dive into
images showcasing these features one by one ^^

## Player Card

The player card is visible from two different places (with each having its own position preset you can change).

First, the menu player card:
![Player card](src/GuildSaber.Mod/docs/images/player-card.png)

And second, the in-game player card:
![In-game player card](src/GuildSaber.Mod/docs/images/player-card-in-game.png)

As you can see, there is a little timer at the bottom left of the player card. This represents how much time you've
spent playing today. It carries across restarts and resets at local midnight.

On an XP level, a gold marker shows where you started the session when that balance is within the displayed range.
The latest gain appears in white. The labels show the full XP change even when a gain spans several levels.
**Reset session** clears both the timer and those gains.

There is a special feature you guys should be aware of. As you can see, the player card have a nice looking gradient
background. Custom colors unlock for GuildSaber managers, players with a **Tier 1 or higher** subscription, and players who earn **level 30 in Challenge Saber’s General context on the global line**.

Here is a screenshot of one of our fellow tester that reached level 30 and unlocked it ^^
![Player card gradient](src/GuildSaber.Mod/docs/images/player-card-lvl30.png)

Note that this might also be a feature available for future patreon supporters, however, I still believe players
deserves to have those cosmetic rewards accessible through time and effort too, and not just through support money.

Regarding the player card settings, accessing them is pretty easy, just **click on your avatar**:
![Player card settings](src/GuildSaber.Mod/docs/images/player-card-settings.png)

And as you can see, there is a playlist button hiding in there :eyes:

## The Playlist Downloader

Clicking that playlist button on the player card settings brings this menu up:
![Playlist downloader](src/GuildSaber.Mod/docs/images/playlist-downloader.png)

With it, you can manage your selected guild's playlists. I will let you use it and discover it by yourself. However, a
feature you must use is the **Folder view** of Playlist manager.

If you look above the player-card, at your feet, there is a menu from playlist manager, clicking the last button on the
right will open the folder view. In you head into "GuildSaber" and then the Guild of your choice, you will find all the
downloaded categories.

![Playlist manager folder view](src/GuildSaber.Mod/docs/images/playlist-manager-folder-view.png)

Using it (and selecting a category there) will reduce the amount of playlists visible in your game UI, basically
filtering them to whatever folder you selected. Which is a must, given the 180+ playlists Challenge Saber have lol.

## RankedMap Stats

Even dreamed of knowing if a map was ranked on your favorite guild without having to open discord or the website? We've
got you covered.

![RankedMap Stats](src/GuildSaber.Mod/docs/images/ranked-map-stats.png)

When you select a map, if it's ranked, you will see a little guild icon followed by the difficutly level and categories
it belongs to.

It now also shows wether you got a pass on it or not with a little green checkmark ^^

## Play Button Requirements

In case the map you are about to play is ranked, the play button will change color based on the modifier requirements of
the ranked map. (It doesn't prevent you from playing the map, and only act as a visual indicator)

Put more simply, if a pass can't be considered valid when you play the map on slower song or with no obstacles, and one
of those is selected, the play button will turn red.

Similarly, if you are required to play the map with one or more specific modifiers, and they aren't all selected, the
play button will also turn red. (Even though this feature isn't used on Challenge Saber, it exists and can be used by
other guilds)

![Play button requirements](src/GuildSaber.Mod/docs/images/play-button-requirements.png)

Reciprocally, if the requirements are met, the play button will be of its normal blue color.

# Website

The website is currently in early stage development. (It got remade from scratch at the same time as the API)
Currently, it offers the following features:

- The ability to sign in using BeatLeader, creating a new account, which is necessary to use the mod and the bot.
  ![Sign in page](src/GuildSaber.Website/docs/images/sign-in.png)

- A small stepper that makes you join Challenge Saber and then link discord:
  ![Sign in stepper](src/GuildSaber.Website/docs/images/signin-stepper.png)

- A small dashboard where you can link your Discord account to use the bot, but also join the Challenge Saber guild.
  ![Signed in page](src/GuildSaber.Website/docs/images/signed-in.png)

- A page to view the guilds in detail with map searching and filtering capabilities. (Still a WIP, but things are
  getting there)
  ![Guild view](src/GuildSaber.Website/docs/images/guild-view.png)

# Discord Bot

The discord bot is currently the most feature complete part of the project. It offers a wide variety of features such
as:

- A command to display your player card.
  ![Me Command](src/GuildSaber.DiscordBot/docs/images/me-command.png)

- The search guilds command, allowing you to search for guilds you might have not joined yet.
  ![Search Guilds Command](src/GuildSaber.DiscordBot/docs/images/search-guilds-command.png)

- A command that shows your progress through the map pool:
  ![Progress Command](src/GuildSaber.DiscordBot/docs/images/progress-command.png)

- A command to search for maps:
  ![Search Maps Command](src/GuildSaber.DiscordBot/docs/images/search-maps-command.png)

- A command to show the grind pool including your passes and fails:
  ![GGP Command](src/GuildSaber.DiscordBot/docs/images/ggp-command.png)

- A command to get the playlists (parametrized):
  ![Playlists Command](src/GuildSaber.DiscordBot/docs/images/playlist-command.png)

And finally, a command to flex what you've done since last time you flexed (It also displays level change and attribute
roles for them):
![Flex Command](src/GuildSaber.DiscordBot/docs/images/flex-command.png)

## Developer Docs

- [API](src/GuildSaber.Api/README.md)
- [Website](src/GuildSaber.Website/README.md)
- [Mod](src/GuildSaber.Mod/README.md)
- [Discord Bot](src/GuildSaber.DiscordBot/README.md)
- [Database](src/GuildSaber.Database/README.md)
- [Common](src/GuildSaber.Common/README.md)
- [Tests](tests/GuildSaber.Common.UnitTests/README.md)

## Contributing

Before contributing, please ensure you understand the license implications. All contributions will be subject to the
project's licensing terms.

1. Set up your development environment as described above
2. Fork the repository and create a feature branch
3. Make your changes
4. Ensure all tests pass by running:
   ```bash
   dotnet test
   ```
5. Submit a pull request

When committing, sign your commits to acknowledge the contribution terms:

```bash
git commit -s -m "Your commit message"
```
