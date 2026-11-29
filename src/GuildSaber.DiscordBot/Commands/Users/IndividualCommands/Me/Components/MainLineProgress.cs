using System.Globalization;
using GuildSaber.CSharpClient.Routes.Guilds.Members.AchievementStats;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using static GuildSaber.Api.Features.Guilds.Members.AchievementStats.Http.AchievementStatResponses;

namespace GuildSaber.DiscordBot.Commands.Users.Me.Components;

public sealed class MainLineProgress(LineProgress line, Color accent, string? xpBalanceName) : IComponent
{
    private sealed class XpBar(
        string checkpointName,
        CheckpointXpRange xp,
        Color accent,
        string balanceLabel)
        : IComponent
    {
        public void Compose(IContainer container) => container.AlignCenter().MaxWidth(440).PaddingHorizontal(12)
            .Column(column =>
            {
                column.Spacing(4);
                column.Item().Row(row =>
                {
                    row.Spacing(12);
                    row.RelativeItem().AlignBottom().Text($"Next · {checkpointName}").FontSize(14);
                    row.RelativeItem().AlignBottom().Text($"{Number(xp.Current)} {balanceLabel}")
                        .AlignRight().FontSize(14);
                });
                column.Item().Height(12).Row(row =>
                {
                    if (xp.Fraction > 0)
                        row.RelativeItem(xp.Fraction).Background(accent);
                    if (xp.Fraction < 1)
                        row.RelativeItem(1 - xp.Fraction).Background(Colors.Grey.Darken2);
                });
                column.Item().Row(row =>
                {
                    row.RelativeItem().Text(Number(xp.Start)).FontSize(14);
                    row.RelativeItem(2).AlignCenter().Text($"{Number(xp.Progress)} / {Number(xp.Range)} XP")
                        .FontSize(14);
                    row.RelativeItem().AlignRight().Text(Number(xp.Target)).FontSize(14);
                });
            });
    }

    public void Compose(IContainer container) => container.Column(column =>
    {
        column.Spacing(5);
        var title = line.GetCurrentCheckpointName() ?? line.Name;
        var titleSize = line.Next is CheckpointProgress.Visible { Requirement: RequirementProgress.XpThreshold }
            ? 50
            : 56;
        column.Item().MaxHeight(110).ScaleToFit()
            .Text(title).AlignCenter().FontSize(titleSize).Bold().Italic().FontColor(accent);

        if (line.Next is CheckpointProgress.Hidden)
            column.Item().Text("Next · Hidden checkpoint").AlignCenter().FontSize(15).FontColor(Colors.Grey.Lighten2);

        if (line.Next is not CheckpointProgress.Visible next)
            return;

        switch (next.Requirement)
        {
            case RequirementProgress.XpThreshold xp when CheckpointXpRange.Create(xp, line.NextXpStart) is { } range:
                column.Item().Component(new XpBar(next.Achievement.Info.Name, range,
                    accent, xpBalanceName is null ? "total XP" : $"{xpBalanceName} XP"));
                break;
            case RequirementProgress.Pass pass when pass.PassCount < pass.RequiredPassCount:
                var remainingPasses = pass.RequiredPassCount - pass.PassCount;
                column.Item()
                    .Text(
                        $"{remainingPasses:N0} {(remainingPasses == 1 ? "pass" : "passes")} to {next.Achievement.Info.Name}")
                    .AlignCenter().FontSize(15).FontColor(Colors.Grey.Lighten2);
                break;
            default:
                column.Item().Text($"Next · {next.Achievement.Info.Name}").AlignCenter().FontSize(15);
                var completed = next.Requirement switch
                {
                    RequirementProgress.XpThreshold xp =>
                        $"✓ {Number(xp.RequiredXp)} {(xpBalanceName is null ? "XP" : $"{xpBalanceName} XP")} reached",
                    RequirementProgress.Pass => "✓ Pass requirement met",
                    _ => null
                };
                if (completed is not null)
                    column.Item().Text(completed).AlignCenter().FontSize(14).FontColor(Colors.Green.Lighten2);
                break;
        }

        if (next.GetPrerequisiteHint() is { } blocker)
            column.Item().Text(blocker).AlignCenter().FontSize(14).FontColor(Colors.Grey.Lighten2);
    });

    private static string Number(float value) => value.ToString("#,0.##", CultureInfo.InvariantCulture);
}