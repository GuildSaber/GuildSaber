using Discord;
using Discord.Interactions;
using GuildSaber.Common.Helpers;

namespace GuildSaber.DiscordBot.Commands.GuildLeader;

public partial class GuildLeaderModuleSlash
{
    [SlashCommand("guild", "Open the guild settings menu")]
    [ComponentInteraction("guild_settings")]
    public async Task GuildMenuAsync()
    {
        var guildId = await (Context.Interaction.HasResponded ? Task.CompletedTask : DeferAsync(ephemeral: true),
            GetGuildIdAsync().AsTask()).WhenAll();

        var component = new ComponentBuilderV2()
            .WithContainer(container => container
                .WithSection(header => header
                    .WithTextDisplay("### Guild settings")
                    .WithAccessory(
                        new ThumbnailBuilder().WithMedia(Client.Value.Guilds.GetLogoUrl(guildId).ToString())))
                .WithMediaGallery(gallery => gallery
                    .AddItem(Client.Value.Guilds.GetGuildBannerUrl(guildId).ToString(), description: "Guild banner"))
                .WithSeparator()
                .WithActionRow(row => row
                    .WithButton("Members", "guild_roles:1,all", emote: new Emoji("👥"))
                    .WithButton("Admission", "guild_admission")
                    .WithButton("Context sync", "guild_sync:1"))
                .WithActionRow(row => row
                    .WithButton("Upload logo", $"guild_image:{(int)EGuildImage.Logo}", ButtonStyle.Secondary)
                    .WithButton("Upload banner", $"guild_image:{(int)EGuildImage.Banner}",
                        ButtonStyle.Secondary)))
            .Build();

        await ModifyOriginalResponseAsync(x =>
        {
            x.Flags = MessageFlags.ComponentsV2;
            x.Components = component;
            x.AllowedMentions = AllowedMentions.None;
        });
    }
}