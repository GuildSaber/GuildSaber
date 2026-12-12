using Discord;
using Discord.Interactions;
using GuildSaber.Common.Result;
using GuildSaber.CSharpClient;
using GuildSaber.DiscordBot.Core.Extensions;
using Microsoft.Extensions.Caching.Hybrid;

namespace GuildSaber.DiscordBot.Core.AutocompleteHandlers;

public class ContextAutocompleteHandler : AutocompleteHandler
{
    public override async Task<AutocompletionResult> GenerateSuggestionsAsync(
        IInteractionContext context, IAutocompleteInteraction autocompleteInteraction,
        IParameterInfo parameter, IServiceProvider services)
    {
        if (context.Guild is null)
            return AutocompletionResult.FromSuccess();

        var cache = services.GetRequiredService<HybridCache>();
        using var client = GuildSaberClient.GetNonAuthenticatedClient(services);

        var guildId = await client.Guilds.LookupGuildIdByDiscordGuildIdAsync(context.Guild.DiscordId).Unwrap();
        if (guildId is null) return AutocompletionResult.FromSuccess();

        var guildExtended = await cache.GetGuildExtendedAsync(guildId.Value, client);
        if (guildExtended is null) return AutocompletionResult.FromSuccess();

        return AutocompletionResult.FromSuccess(guildExtended.Contexts
            .Select(c => new AutocompleteResult(c.Info.Name.ToLowerInvariant(), c.Id.Value))
            .Take(AutocompletionResult.MaxSuggestionCount)
        );
    }
}