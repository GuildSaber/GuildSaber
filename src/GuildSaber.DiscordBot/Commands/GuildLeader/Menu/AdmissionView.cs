using Discord;
using GuildSaber.DiscordBot.Core.Extensions;
using static GuildSaber.Api.Features.Guilds.Http.GuildResponses;

namespace GuildSaber.DiscordBot.Commands.GuildLeader;

internal static class AdmissionView
{
    public static ComponentBuilderV2 Build(string session, GuildRequirements rules, bool dirty)
    {
        var (hint, action) = rules.RequireSubmission
            ? ("Review eligible applicants with `/members`.", "Open joining")
            : ("Eligible players join immediately.", "Require review");
        var performance = $"{rules.RankLimit ?? "Any rank"} · {rules.PerformanceLimit ?? "Any PP"}";
        var activity = $"{rules.PlayLimit ?? "Any play count"} · {rules.AgeLimit ?? "Any account age"}";
        return new ComponentBuilderV2().WithContainer(panel => panel
                .WithTextDisplay(dirty ? "### Guild admission · Unsaved changes" : "### Guild admission")
                .WithSection(section => section
                    .WithTextDisplay($"**{rules.AdmissionMode}**\n-# {hint}")
                    .WithAccessory(
                        new ButtonBuilder(action, $"guild_admission_toggle:{session}", ButtonStyle.Secondary)))
                .WithSeparator()
                .WithSection(section => section
                    .WithTextDisplay($"**BeatLeader rank and PP**\n{performance}")
                    .WithAccessory(new ButtonBuilder("Edit", $"guild_admission_rank:{session}", ButtonStyle.Secondary)))
                .WithSection(section => section
                    .WithTextDisplay($"**Activity**\n{activity}")
                    .WithAccessory(new ButtonBuilder("Edit", $"guild_admission_activity:{session}",
                        ButtonStyle.Secondary)))
                .WithTextDisplay("-# Changes apply to new requests. Pending applications still need review."))
            .WithActionRow(row => row.WithButton(dirty ? "Discard" : "Back", "guild_settings", ButtonStyle.Secondary)
                .WithButton("Save", $"guild_admission_save:{session}", ButtonStyle.Success, disabled: !dirty));
    }
}