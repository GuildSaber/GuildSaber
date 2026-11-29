using GuildSaber.CSharpClient.Routes.Guilds.Members.AchievementStats;
using GuildSaber.DiscordBot.Core.Extensions;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using static GuildSaber.Api.Features.Guilds.Members.AchievementStats.Http.AchievementStatResponses;

namespace GuildSaber.DiscordBot.Commands.Users.Me.Components;

public sealed class ProfileItems(ProfileItemProgress[] items, string[] categoryNames, Color accent) : IComponent
{
    public void Compose(IContainer container) => container.Row(row =>
    {
        row.Spacing(32);
        row.RelativeItem().AlignMiddle()
            .Element(column => ComposeColumn(column, items.Where((_, index) => index % 2 == 0)));

        if (items.GetCategorySummary(categoryNames) is { } summary)
            row.AutoItem().AlignMiddle().Element(column => ComposeSummary(column, summary));

        if (items.Length > 1)
            row.RelativeItem().AlignMiddle()
                .Element(column => ComposeColumn(column, items.Where((_, index) => index % 2 != 0)));
    });

    private void ComposeSummary(IContainer container, (double Average, double Equilibrium) summary)
        => container.Column(column =>
        {
            column.Item().AlignCenter().Text($"Avg {summary.Average:0.##}").FontSize(30).Bold().Italic()
                .FontColor(accent);

            var filledDots = Math.Clamp((int)Math.Round(summary.Equilibrium / 20), 0, 5);
            column.Item().AlignCenter().Text(dots =>
            {
                for (var index = 0; index < 5; index++)
                    dots.Span(index == 0 ? "●" : " ●").FontSize(24)
                        .FontColor(index < filledDots ? accent : Colors.Grey.Darken2);
            });

            column.Item().AlignCenter().Text($"({summary.Equilibrium:0.##}%)").FontSize(24).FontColor(accent);
        });

    private static void ComposeColumn(IContainer container, IEnumerable<ProfileItemProgress> items)
        => container.Column(column =>
        {
            column.Spacing(10);
            foreach (var item in items)
                column.Item().Element(cell => ComposeItem(cell, item));
        });

    private static void ComposeItem(IContainer container, ProfileItemProgress item) => container.Text(text =>
    {
        text.AlignCenter();
        text.DefaultTextStyle(style => style.FontSize(26));
        switch (item)
        {
            case ProfileItemProgress.Line(var line):
                text.Span($"{line.Name}: ");
                switch (line.Current)
                {
                    case CheckpointProgress.Visible current:
                        text.Span(current.Achievement.Info.Name).Bold()
                            .FontColor(Color.FromArgb(current.Achievement.Info.Color));
                        break;
                    case CheckpointProgress.Hidden:
                        text.Span("Hidden checkpoint").FontColor(Colors.Grey.Lighten2);
                        break;
                    default:
                        text.Span("Unstarted").FontColor(Colors.Grey.Lighten2);
                        break;
                }

                break;
            case ProfileItemProgress.Achievement(CheckpointProgress.Visible checkpoint):
                text.Span($"{checkpoint.Achievement.Info.Name} · ");
                if (checkpoint.Requirement is RequirementProgress.Pass pass)
                {
                    if (checkpoint.IsEarned)
                        text.Span("✓ ").Bold().FontColor(Colors.Amber.Accent3);

                    text.Span($"{pass.PassCount}/{pass.TotalMapCount}\u00a0maps").FontColor(Colors.Grey.Lighten2);
                }
                else if (checkpoint.IsEarned)
                {
                    text.Span("✓ Earned").Bold().FontColor(Colors.Amber.Accent3);
                }
                else
                {
                    text.Span("In progress").FontColor(Colors.Grey.Lighten2);
                }

                break;
        }
    });
}