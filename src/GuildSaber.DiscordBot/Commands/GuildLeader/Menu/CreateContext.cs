using Discord;
using Discord.Interactions;
using GuildSaber.Api.Features.Guilds.Http;
using GuildSaber.Common.Helpers;
using GuildSaber.DiscordBot.Core.Extensions;

namespace GuildSaber.DiscordBot.Commands.GuildLeader;

public partial class GuildLeaderModuleSlash
{
    [ComponentInteraction("guild_context_new")]
    public Task OpenCreateContextAsync()
        => RespondWithModalAsync<CreateContextModal>("guild_context_create");

    [ModalInteraction("guild_context_create")]
    public async Task CreateContextAsync(CreateContextModal modal)
    {
        if (string.IsNullOrWhiteSpace(modal.Name))
        {
            await RespondAsync("Enter a context name.", ephemeral: true);
            return;
        }

        var guildId = await (DeferAsync(ephemeral: true), GetGuildIdAsync().AsTask()).WhenAll();
        var request = new GuildRequests.CreateContext(modal.Name.Trim(),
            string.IsNullOrWhiteSpace(modal.Description) ? null : modal.Description.Trim());
        if (!(await Client.Value.Guilds.CreateContextAsync(guildId, request)).TryGetValue(out var context,
                out var error))
        {
            await FollowupAsync(error, ephemeral: true, allowedMentions: AllowedMentions.None);
            return;
        }

        await Cache.InvalidateGuildExtendedAsync(guildId);
        await ShowContextSyncAsync();
        await FollowupAsync($"Created **{Format.Sanitize(context.Info.Name)}** (#{context.Id}).",
            ephemeral: true, allowedMentions: AllowedMentions.None);
    }
}

public class CreateContextModal : IModal
{
    public string Title => "Create context";

    [InputLabel("Name", "The context starts with the default context's members and points.")]
    [ModalTextInput("name", minLength: 1, maxLength: 64)]
    public string Name { get; set; } = "";

    [InputLabel("Description", "Categories, ranked maps and achievements start empty.")]
    [ModalTextInput("description", TextInputStyle.Paragraph, maxLength: 128)]
    [RequiredInput(false)]
    public string? Description { get; set; }
}