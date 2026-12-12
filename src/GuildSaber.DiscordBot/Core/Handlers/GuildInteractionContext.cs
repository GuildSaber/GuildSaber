using Discord.Interactions;
using Discord.WebSocket;
using GuildSaber.Api.Features.Guilds.Http;
using GuildSaber.Api.Features.Guilds.Members.Http;
using GuildSaber.Common.Helpers;
using GuildSaber.Common.Result;
using GuildSaber.CSharpClient;
using GuildSaber.DiscordBot.Core.Extensions;

namespace GuildSaber.DiscordBot.Core.Handlers;

public sealed class GuildInteractionContext(DiscordSocketClient client, SocketInteraction interaction)
    : SocketInteractionContext(client, interaction)
{
    // One snapshot per interaction. A later button click or modal submission must recheck the link and roles.
    internal GuildAccess Access { get; set; }
}

internal readonly record struct GuildAccess(
    GuildResponses.Guild? LinkedGuild,
    MemberResponses.EPermission Permissions,
    bool IsManager)
{
    public static async Task<GuildAccess> LoadAsync(GuildSaberClient client, DiscordGuildId? discordGuildId)
    {
        var (guild, player) = await (
            discordGuildId is { } id
                ? client.Guilds.GetByDiscordIdAsync(id).Unwrap()
                : Task.FromResult<GuildResponses.Guild?>(null),
            client.Players.GetExtendedAtMeAsync().Unwrap()
        ).WhenAll();

        var permissions = guild is null ? null : player?.ActiveMember(guild.Id)?.Permissions;
        return new GuildAccess(guild, permissions ?? MemberResponses.EPermission.None,
            player?.Player.IsManager is true);
    }

    public async Task<bool> OwnsContextAsync(GuildSaberClient client, ContextId contextId)
        => LinkedGuild is { } guild && await client.Guilds.GetContextAsync(guild.Id, contextId).Unwrap() is not null;
}