using Discord;
using Discord.Interactions;
using Discord.WebSocket;
using GuildSaber.Api.Features.Guilds.Members.Http;
using GuildSaber.Common.Result;
using GuildSaber.CSharpClient;
using GuildSaber.DiscordBot.Core.Extensions;

namespace GuildSaber.DiscordBot.Core.Handlers;

/// <summary>
/// Specifies the permission required to execute a command.
/// </summary>
/// <remarks>
/// This is where you add the various handlers you want to be executed to verify a command is allowed execution.
/// </remarks>
public static class PermissionHandler
{
    /// <summary>
    /// Check if the user has the required permission flags.
    /// </summary>
    /// <param name="permissions">Required guild permissions.</param>
    /// <param name="requireManager">Whether the user must be a GuildSaber manager.</param>
    /// <param name="matchAny">If true, accepts any of the requested flags. Otherwise, requires all of them.</param>
    public class RequirePermissionAttributeSlash(
        MemberResponses.EPermission permissions,
        bool requireManager = false,
        bool matchAny = false)
        : PreconditionAttribute
    {
        public override async Task<PreconditionResult> CheckRequirementsAsync(
            IInteractionContext context, ICommandInfo commandInfo, IServiceProvider services)
        {
            if (context is not GuildInteractionContext interaction)
                return await Error("You are not a valid user.", context);

            if (!TryGetOwnershipOptions(context.Interaction, out var hasOptions, out var guildId, out var contextId))
                return await Error("Invalid guild or context.", context);

            var privileged = requireManager || permissions != MemberResponses.EPermission.None;
            if (!privileged && !hasOptions) return Success();

            using var client = GuildSaberClient.GetAuthenticatedClient(context.User.DiscordId, services);
            try
            {
                if (privileged)
                {
                    var access = await GuildAccess.LoadAsync(client, context.Guild?.DiscordId);
                    interaction.Access = access;
                    if (requireManager)
                        return access.IsManager ? Success() : await Error("This command requires a manager.", context);

                    if (access.LinkedGuild is null)
                        return await Error("This Discord server is not linked to a guild.", context);

                    var allowed = matchAny
                        ? (access.Permissions & permissions) != 0
                        : access.Permissions.HasFlag(permissions);
                    if (!access.IsManager && !allowed)
                        return await Error("You don't have the required permissions to execute this command.", context);
                }

                if (!hasOptions) return Success();

                if (!privileged && context.Guild is not null && interaction.Access.LinkedGuild is null)
                {
                    var linkedGuild = await client.Guilds.GetByDiscordIdAsync(context.Guild.DiscordId).Unwrap();
                    if (linkedGuild is null) return Success();
                    interaction.Access = new GuildAccess(linkedGuild, MemberResponses.EPermission.None, false);
                }

                if (interaction.Access.LinkedGuild is { } current && (guildId is null || guildId == current.Id.Value)
                                                                  && (contextId is null
                                                                      || await interaction.Access.OwnsContextAsync(
                                                                          client, new ContextId(contextId.Value))))
                    return Success();

                return await Error("That guild or context isn't linked to this Discord server.", context);
            }
            catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException
                                                  or RustExtensions.ErrorException)
            {
                return await Error("Couldn't verify your access to GuildSaber. Please try again.", context);
            }
        }

        private static bool TryGetOwnershipOptions(
            IDiscordInteraction interaction, out bool hasOwnershipOptions, out int? guildId, out int? contextId)
        {
            guildId = null;
            contextId = null;

            var options = interaction switch
            {
                SocketSlashCommand command => command.Data.Options,
                SocketMessageComponent or SocketModal => null,
                _ => throw new UnauthorizedAccessException($"Unknown Interaction type: {interaction.GetType().Name}")
            };

            var guildIdOption = options?.FirstOrDefault(x => x.Name is "guild-id" or "guildid" or "guild_id");
            var contextIdOption =
                options?.FirstOrDefault(x => x.Name is "context-id" or "contextid" or "context_id" or "context");

            hasOwnershipOptions = guildIdOption is not null || contextIdOption is not null;
            if (!hasOwnershipOptions)
                return true;

            guildId = GetIntOption(guildIdOption);
            contextId = GetIntOption(contextIdOption);

            return (guildIdOption is null || guildId is not null)
                   && (contextIdOption is null || contextId is not null);
        }

        private static int? GetIntOption(IApplicationCommandInteractionDataOption? option) => option?.Value switch
        {
            null => null,
            int intValue => intValue,
            long longValue and >= int.MinValue and <= int.MaxValue => (int)longValue,
            { } rawValue when int.TryParse(rawValue.ToString(), out var parsedValue) => parsedValue,
            _ => null
        };

        /// <summary>
        /// Send an error message to the user and return a failed precondition result.
        /// </summary>
        private static async Task<PreconditionResult> Error(string message, IInteractionContext context)
        {
            await (context.Interaction.HasResponded
                ? context.Interaction.FollowupAsync(message, ephemeral: true)
                : context.Interaction.RespondAsync(message, ephemeral: true));

            return PreconditionResult.FromError(message);
        }

        /// <summary>
        /// Return a successful precondition result.
        /// </summary>
        private static PreconditionResult Success()
            => PreconditionResult.FromSuccess();
    }
}