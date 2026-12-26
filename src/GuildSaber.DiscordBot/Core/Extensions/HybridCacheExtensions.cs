using GuildSaber.Api.Features.Guilds.Contexts.Categories.Http;
using GuildSaber.Api.Features.Guilds.Http;
using GuildSaber.Api.Features.Players.Http;
using GuildSaber.Common.Result;
using GuildSaber.CSharpClient;
using Microsoft.Extensions.Caching.Hybrid;

namespace GuildSaber.DiscordBot.Core.Extensions;

public static class HybridCacheExtensions
{
    // Coalesce autocomplete requests while picking up context edits made outside the bot.
    private static readonly TimeSpan _guildCacheLifetime = TimeSpan.FromSeconds(3);

    extension(HybridCache self)
    {
        public ValueTask<CategoryResponses.Category[]> GetGuildCategoriesAsync(GuildId id, GuildSaberClient client)
            => self.GetOrCreateAsync($"GuildCategories_{id}", (id, client),
                async static (state, token) => await state.client.Categories
                    .GetAllByGuildIdAsync(state.id, token)
                    .Unwrap(),
                new HybridCacheEntryOptions
                {
                    Expiration = TimeSpan.FromHours(5)
                });

        public ValueTask<CategoryResponses.Category?> GetCategoryByIdAsync(CategoryId id, GuildSaberClient client)
            => self.GetOrCreateAsync($"CategoryById_{id}", (id, client),
                async static (state, token) => await state.client.Categories
                    .GetByIdAsync(state.id, token)
                    .Unwrap(),
                new HybridCacheEntryOptions
                {
                    Expiration = TimeSpan.FromHours(5)
                });

        public ValueTask<CategoryResponses.Category[]> GetContextCategoriesAsync(ContextId id, GuildSaberClient client)
            => self.GetOrCreateAsync($"ContextCategories_{id}", (id, client),
                async static (state, token) => await state.client.Categories
                    .GetAllByContextIdAsync(state.id, token)
                    .Unwrap(),
                new HybridCacheEntryOptions { Expiration = TimeSpan.FromHours(5) });

        public async ValueTask InvalidateCategoriesAsync(
            GuildId guildId, GuildSaberClient client, CategoryId? categoryId = null)
        {
            // A source write can change the target's categories under different IDs.
            var guild = await self.GetGuildExtendedAsync(guildId, client);
            await self.RemoveAsync([
                $"GuildCategories_{guildId}", $"GuildExtended_{guildId}",
                .. (guild?.Contexts ?? []).Select(x => $"ContextCategories_{x.Id}"),
                .. (guild?.Categories ?? []).Select(x => $"CategoryById_{x.Id}")
            ]);
            if (categoryId is { } id)
                await self.RemoveAsync($"CategoryById_{id}");
        }

        public ValueTask<PlayerResponses.Player?> GetPlayerByIdAsync(PlayerId? id, GuildSaberClient client)
            => id is not { } playerId
                ? ValueTask.FromResult<PlayerResponses.Player?>(null)
                : self.GetOrCreateAsync($"Player_{playerId}", (playerId, client),
                    async static (state, token) => await state.client.Players
                        .GetByIdAsync(state.playerId, token)
                        .Unwrap(),
                    new HybridCacheEntryOptions
                    {
                        Expiration = TimeSpan.FromMinutes(20)
                    });

        public ValueTask InvalidateGuildExtendedAsync(GuildId id)
            => self.RemoveAsync($"GuildExtended_{id}");

        public ValueTask<GuildResponses.GuildExtended?> GetGuildExtendedAsync(GuildId id, GuildSaberClient client)
            => self.GetOrCreateAsync($"GuildExtended_{id}", (id, client),
                async static (state, token) => await state.client.Guilds
                    .GetExtendedByIdAsync(state.id, token)
                    .Unwrap(),
                new HybridCacheEntryOptions { Expiration = _guildCacheLifetime });
    }
}