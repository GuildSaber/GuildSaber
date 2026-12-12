using Discord;
using Discord.Interactions;
using GuildSaber.Api.Features.Guilds.Http;
using GuildSaber.Common.Helpers;
using GuildSaber.DiscordBot.Core.Extensions;
using static GuildSaber.Api.Features.Guilds.Http.GuildResponses;
using static GuildSaber.DiscordBot.Commands.GuildLeader.GuildLeaderModuleSlash;

namespace GuildSaber.DiscordBot.Commands.GuildLeader;

public partial class GuildLeaderModuleSlash
{
    public enum ESyncAction
    {
        Enable = 1,
        Disable = 2,
        ClearRankings = 3
    }

    [ComponentInteraction("guild_sync:*")]
    public Task OpenContextSyncAsync(int page)
        => ShowContextSyncAsync(page);

    [ComponentInteraction("guild_sync_targets:*,*")]
    public Task ShowSyncTargetsAsync(ContextId sourceId, int page)
        => ShowContextSyncAsync(page, sourceId);

    [ComponentInteraction("guild_sync_source")]
    public Task PickSyncSourceAsync(string[] values)
        => values is [var value] && ContextId.TryParse(value, out var sourceId)
            ? ShowSyncTargetsAsync(sourceId, 1)
            : RespondAsync("Choose a valid source context.", ephemeral: true);

    [ComponentInteraction("guild_sync_target:*")]
    public Task PickSyncTargetAsync(ContextId sourceId, string[] values)
        => values is [var value] && ContextId.TryParse(value, out var targetId) && targetId != sourceId
            ? ShowContextSyncAsync(sourceId: sourceId, targetId: targetId)
            : RespondAsync("Choose a different target context.", ephemeral: true);

    [ComponentInteraction("guild_sync_stop")]
    public Task ConfirmDisableSyncAsync()
        => ShowContextSyncAsync(confirm: ESyncAction.Disable);

    [ComponentInteraction("guild_sync_clear:*,*")]
    public Task ConfirmClearRankingsAsync(ContextId sourceId, ContextId targetId)
        => ShowContextSyncAsync(sourceId: sourceId, targetId: targetId, confirm: ESyncAction.ClearRankings);

    private async Task ShowContextSyncAsync(
        int page = 1, ContextId? sourceId = null, ContextId? targetId = null, ESyncAction? confirm = null)
    {
        var guildId = await (Context.Interaction.HasResponded ? Task.CompletedTask : DeferAsync(ephemeral: true),
            GetGuildIdAsync().AsTask()).WhenAll();
        var (guild, sync, limit) = await (
            Client.Value.Guilds.GetExtendedByIdAsync(guildId),
            Client.Value.Guilds.GetContextSyncAsync(guildId),
            Client.Value.Guilds.GetContextLimitAsync(guildId)
        ).WhenAll();

        if (!guild.TryGetValue(out var extended, out var error)
            || !sync.TryGetValue(out var current, out error)
            || !limit.TryGetValue(out var quota, out error))
        {
            await FollowupAsync(error, ephemeral: true, allowedMentions: AllowedMentions.None);
            return;
        }

        var contexts = extended.ValueOrGuildMissingException().Contexts;
        var component = ContextSyncView.BuildComponent(contexts, current, quota, page, sourceId, targetId, confirm)
            .Build();
        await ModifyOriginalResponseAsync(x =>
        {
            x.Flags = MessageFlags.ComponentsV2;
            x.Components = component;
            x.AllowedMentions = AllowedMentions.None;
        });
    }

    [ComponentInteraction("guild_sync_apply:*,*,*")]
    public async Task ApplyContextSyncAsync(ESyncAction action, ContextId sourceId, ContextId targetId)
    {
        var guildId = await (DeferAsync(ephemeral: true), GetGuildIdAsync().AsTask()).WhenAll();
        var guilds = Client.Value.Guilds;
        if (!(await guilds.GetContextSyncAsync(guildId)).TryGetValue(out var current, out var error))
        {
            await FollowupAsync(error, ephemeral: true, allowedMentions: AllowedMentions.None);
            return;
        }

        var expected = action == ESyncAction.Disable ? new ContextSync(sourceId, targetId) : null;
        if (current != expected || sourceId == targetId)
        {
            await ShowContextSyncAsync();
            await FollowupAsync("The sync settings have changed. Review them before continuing.", ephemeral: true);
            return;
        }

        var result = action switch
        {
            ESyncAction.Enable => await guilds.SetContextSyncAsync(guildId,
                new GuildRequests.SetContextSync(sourceId, targetId)),
            ESyncAction.Disable => await guilds.DisableContextSyncAsync(guildId, sourceId, targetId),
            ESyncAction.ClearRankings => await guilds.ClearContextRankingsAsync(guildId, targetId),
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };

        if (result.IsFailure)
        {
            await FollowupAsync(result.Error, ephemeral: true, allowedMentions: AllowedMentions.None);
            return;
        }

        await Cache.InvalidateCategoriesAsync(guildId, Client.Value);
        if (action == ESyncAction.ClearRankings)
        {
            await ShowContextSyncAsync(sourceId: sourceId, targetId: targetId);
            await FollowupAsync($"Cleared rankings in context #{targetId}. Sync is still off.", ephemeral: true);
            return;
        }

        await ShowContextSyncAsync();
    }
}

file static class ContextSyncView
{
    public static ComponentBuilderV2 BuildComponent(
        GuildContext[] contexts, ContextSync? current, ContextLimit limit, int page, ContextId? sourceId,
        ContextId? targetId, ESyncAction? confirm)
    {
        var builder = new ComponentBuilderV2();
        if (current is { } active)
        {
            var pair = Pair(contexts, active.SourceContextId, active.TargetContextId);
            if (confirm == ESyncAction.Disable)
                return builder.WithContainer(container => container
                    .WithTextDisplay($"### Disable context sync?\n{pair}\n\n" +
                                     "The target keeps its categories and ranked maps. You can edit them independently.")
                    .WithActionRow(row => row.WithButton("Cancel", "guild_sync:1", ButtonStyle.Secondary)
                        .WithButton("Disable sync",
                            $"guild_sync_apply:{(int)ESyncAction.Disable},{active.SourceContextId},{active.TargetContextId}",
                            ButtonStyle.Danger)));

            return builder.WithContainer(container => container
                .WithTextDisplay($"### Context sync · On\n{pair}\n\n" +
                                 "Edit categories and ranked maps in the source. Each context keeps its own achievements.")
                .WithSection(Creation(limit))
                .WithActionRow(row => row.WithButton("Guild settings", "guild_settings", ButtonStyle.Secondary)
                    .WithButton("Disable sync", "guild_sync_stop", ButtonStyle.Danger)));
        }

        if (contexts.Length < 2)
            return builder.WithContainer(container => container
                .WithTextDisplay("### Context sync · Off\nThis guild needs at least two contexts to enable sync.")
                .WithSection(Creation(limit))
                .WithActionRow(row => row.WithButton("Guild settings", "guild_settings", ButtonStyle.Secondary)));

        if (sourceId is { } source && contexts.Any(x => x.Id == source))
        {
            if (contexts.Length == 2 && targetId is null)
                targetId = contexts.Single(x => x.Id != source).Id;

            if (targetId is { } target && source != target && contexts.Any(x => x.Id == target))
                return Review(contexts, source, target, confirm == ESyncAction.ClearRankings);

            return ChooseContext(contexts, limit, source, page);
        }

        return ChooseContext(contexts, limit, null, page);
    }

    private static SectionBuilder Creation(ContextLimit limit)
    {
        var full = limit.Current >= limit.Maximum;
        var progress = full && limit.Maximum == 1
            ? $"\n-# Guild boosts · {limit.BoostPoints}/{limit.RequiredBoostPoints} points for a second context. " +
              "Each boost gives its tier number in points."
            : "";
        return new SectionBuilder()
            .WithTextDisplay($"**Contexts** · {limit.Current}/{limit.Maximum}{progress}")
            .WithAccessory(new ButtonBuilder("Create context", "guild_context_new", ButtonStyle.Success)
                .WithDisabled(full));
    }

    private static ComponentBuilderV2 ChooseContext(
        GuildContext[] contexts, ContextLimit limit, ContextId? source, int page)
    {
        var options = contexts.Where(x => x.Id != source).ToArray();
        var pageCount = (options.Length + 24) / 25;
        page = Math.Clamp(page, 1, pageCount);
        var builder = new ComponentBuilderV2().WithContainer(container => container
            .WithTextDisplay("### Context sync · Off\n" + (source is { } id
                ? $"**Source** · {Name(contexts, id)}\nChoose the context that will receive the rankings."
                : "Choose where to edit categories and ranked maps. The target will mirror those changes. " +
                  "Each context keeps its own achievements."))
            .WithActionRow(row => row.WithSelectMenu(new SelectMenuBuilder()
                .WithCustomId(source is null ? "guild_sync_source" : $"guild_sync_target:{source}")
                .WithPlaceholder(source is null ? "Choose a source context" : "Choose a target context")
                .WithOptions(options.Skip((page - 1) * 25).Take(25)
                    .Select(x => new SelectMenuOptionBuilder(Label(x), x.Id.ToString(),
                        contexts.Length == 2 ? $"Target · {Label(contexts.Single(c => c.Id != x.Id))}" : null))
                    .ToList())))
            .WithSection(Creation(limit)));

        if (pageCount > 1)
            builder.WithTextDisplay($"-# Page {page}/{pageCount}");

        var prefix = source is null ? "guild_sync:" : $"guild_sync_targets:{source},";
        return builder.WithActionRow(row =>
        {
            if (source is null)
                row.WithButton("Guild settings", "guild_settings", ButtonStyle.Secondary);
            else
                row.WithButton("Change source", "guild_sync:1", ButtonStyle.Secondary);

            if (pageCount > 1)
                row.WithButton("Previous", $"{prefix}{page - 1}", disabled: page <= 1)
                    .WithButton("Next", $"{prefix}{page + 1}", disabled: page >= pageCount);
        });
    }

    private static ComponentBuilderV2 Review(GuildContext[] contexts, ContextId source, ContextId target, bool clear)
        => clear
            ? new ComponentBuilderV2().WithContainer(container => container.WithAccentColor(Color.Red)
                .WithTextDisplay($"### Clear rankings in {Name(contexts, target)}?\n" +
                                 "This permanently removes the target's ranked maps, categories and derived scores. " +
                                 "Request history and achievements stay. Remove any achievement references to those " +
                                 "maps and categories first. Sync stays off.")
                .WithActionRow(row => row.WithButton("Cancel", $"guild_sync_targets:{source},1", ButtonStyle.Secondary)
                    .WithButton("Permanently clear rankings",
                        $"guild_sync_apply:{(int)ESyncAction.ClearRankings},{source},{target}", ButtonStyle.Danger)))
            : new ComponentBuilderV2().WithContainer(container => container
                .WithTextDisplay($"### Enable context sync?\n{Pair(contexts, source, target)}\n\n" +
                                 "Choose an empty target or an unchanged copy of the source. The target's categories " +
                                 "and ranked maps will become read-only. Source logos will replace target logos. " +
                                 "Achievements stay separate.")
                .WithActionRow(row => row.WithButton("Back",
                        contexts.Length == 2 ? "guild_sync:1" : $"guild_sync_targets:{source},1", ButtonStyle.Secondary)
                    .WithButton("Enable sync", $"guild_sync_apply:{(int)ESyncAction.Enable},{source},{target}",
                        ButtonStyle.Success)
                    .WithButton("Clear target rankings", $"guild_sync_clear:{source},{target}", ButtonStyle.Danger)));

    private static string Pair(GuildContext[] contexts, ContextId source, ContextId target)
        => $"**Source** · {Name(contexts, source)}\n**Target** · {Name(contexts, target)}";

    private static string Label(GuildContext context) => $"#{context.Id} · {context.Info.Name}".Truncate(90);

    private static string Name(GuildContext[] contexts, ContextId id)
        => contexts.FirstOrDefault(x => x.Id == id).Info.Name is { } name
            ? $"{Format.Sanitize(name)} (#{id})"
            : $"Context #{id}";
}