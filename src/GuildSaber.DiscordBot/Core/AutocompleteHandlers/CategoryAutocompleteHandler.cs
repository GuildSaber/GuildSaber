using Discord;
using Discord.Interactions;
using GuildSaber.CSharpClient;
using GuildSaber.DiscordBot.Core.Extensions;
using Microsoft.Extensions.Caching.Hybrid;

namespace GuildSaber.DiscordBot.Core.AutocompleteHandlers;

public class CategoryAutocompleteHandler : AutocompleteHandler
{
    public override async Task<AutocompletionResult> GenerateSuggestionsAsync(
        IInteractionContext context, IAutocompleteInteraction autocompleteInteraction,
        IParameterInfo parameter, IServiceProvider services)
    {
        if (context.Guild is null)
            return AutocompletionResult.FromSuccess();

        var contextOption = autocompleteInteraction.Data.Options
            .FirstOrDefault(option => option.Name is "context-id" or "contextid" or "context_id" or "context");
        if (!int.TryParse(contextOption?.Value?.ToString(), out var contextId))
            return AutocompletionResult.FromSuccess();

        var cache = services.GetRequiredService<HybridCache>();
        var client = GuildSaberClient.GetAuthenticatedClient(context.User.DiscordId, services);

        var guildId = await cache.FindGuildIdFromDiscordGuildIdAsync(context.Guild.DiscordId, client);
        if (guildId is null) return AutocompletionResult.FromSuccess();

        var categories = await cache.GetContextCategoriesAsync(new ContextId(contextId), client);
        return AutocompletionResult.FromSuccess(categories
            .Where(c => c.GuildId == guildId.Value)
            .Select(c => new AutocompleteResult(c.Info.Name.ToLowerInvariant(), c.Id.Value))
            .Take(AutocompletionResult.MaxSuggestionCount)
        );
    }
}