using Discord;
using Discord.Interactions;
using GuildSaber.Api.Features.Guilds.Http;
using GuildSaber.Api.Features.Guilds.Members.Http;
using GuildSaber.Common.Result;
using GuildSaber.CSharpClient;
using GuildSaber.Database.Contexts.DiscordBot;
using GuildSaber.DiscordBot.Core.Extensions;
using GuildSaber.DiscordBot.Core.Handlers;
using GuildSaber.DiscordBot.Settings;
using Microsoft.Extensions.Caching.Hybrid;
using Microsoft.Extensions.Options;

namespace GuildSaber.DiscordBot.Commands.ScoringTeam;

/// <summary>
/// Classes that holds as a module the definition of all interaction events.
/// Note: This class is partial because the command can only be registered in a module.
/// </summary>
/// <remarks>
/// Change <see cref="CommandContextTypeAttribute" /> and <see cref="PermissionHandler.RequirePermissionAttributeSlash" />
/// to reflect the context and permissions required for the commands to be executed in this module.
/// </remarks>
[CommandContextType(InteractionContextType.Guild)]
[PermissionHandler.RequirePermissionAttributeSlash(MemberResponses.EPermission.ScoringTeam)]
public partial class ScoringTeamModuleSlash : InteractionModuleBase<GuildInteractionContext>
{
    public ScoringTeamModuleSlash(
        IHttpClientFactory httpClientFactory,
        DiscordBotDbContext dbContext,
        IOptions<AuthSettings> authSettings,
        IServiceProvider services,
        IOptions<EmojiSettings> emojiSettings,
        HybridCache cache)
    {
        Client = new Lazy<GuildSaberClient>(() => GuildSaberClient
            .GetAuthenticatedClient(Context?.User?.DiscordId, services));
        EmojiSettings = emojiSettings;
        DbContext = dbContext;
        Cache = cache;
    }

    private Lazy<GuildSaberClient> Client { get; }
    public DiscordBotDbContext DbContext { get; }
    private IOptions<EmojiSettings> EmojiSettings { get; }
    public HybridCache Cache { get; }

    private async Task<GuildResponses.Guild?> GetReviewGuildAsync(ContextId contextId)
    {
        try
        {
            if (await Context.Access.OwnsContextAsync(Client.Value, contextId))
                return Context.Access.LinkedGuild;

            await FollowupAsync("This context is no longer linked to this server. Open /scoring again.",
                ephemeral: true);
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException
                                                                            or RustExtensions.ErrorException)
        {
            await FollowupAsync("Couldn't verify the scoring context. Please try again.", ephemeral: true);
        }

        return null;
    }
}