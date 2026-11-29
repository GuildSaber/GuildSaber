using GuildSaber.Api.Features.Guilds.Members.ContextStats.Http;
using GuildSaber.Api.Features.Players.Http;
using GuildSaber.CSharpClient.Routes.Guilds.Members.AchievementStats;
using GuildSaber.DiscordBot.Commands.Users.Me.Components;
using GuildSaber.DiscordBot.Core.Extensions;
using QuestPDF.Drawing;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using static GuildSaber.Api.Features.Guilds.Members.AchievementStats.Http.AchievementStatResponses;

namespace GuildSaber.DiscordBot.Commands.Users.Me;

public class PlayerCardView(
    PlayerResponses.Player player,
    MemberAchievementProgress progress,
    ContextStatResponses.MemberContextStat contextStat,
    byte[] avatarBytes,
    byte[] guildLogoBytes,
    string? xpBalanceName = null,
    string[]? categoryNames = null) : IDocument
{
    static PlayerCardView()
    {
        QuestPDF.Settings.License = LicenseType.Community;

        // Embedded the fonts directly in the Resources directory as their license allowed it.
        FontManager.RegisterFontFromStream(File
            .OpenRead("Resources/Fonts/JetBrainsMonoNF/JetBrainsMonoNLNerdFont-Regular.ttf"));
        FontManager.RegisterFontFromStream(File
            .OpenRead("Resources/Fonts/JetBrainsMonoNF/JetBrainsMonoNLNerdFont-Bold.ttf"));
    }

    public DocumentMetadata GetMetadata() => DocumentMetadata.Default;

    public void Compose(IDocumentContainer document)
    {
        var accent = progress.MainLine?.Current is CheckpointProgress.Visible checkpoint
            ? Color.FromArgb(checkpoint.Achievement.Info.Color)
            : Color.FromRGB(156, 78, 237);
        var items = progress.GetCardItems();
        var hasTrophies = progress.Trophies != default;

        document.Page(page =>
        {
            page.ContinuousSize(960);
            page.MarginHorizontal(10);
            page.MarginVertical(15);
            page.PageColor(Color.FromRGB(26, 28, 30));
            page.DefaultTextStyle(x => x.FontFamily("JetBrainsMonoNL NF").FontColor(Colors.White));

            page.Content().Column(column =>
            {
                column.Spacing(15);
                column.Item().Element(container => Header(container, accent));

                if (hasTrophies || items.Length > 0)
                    column.Item().LineHorizontal(3).LineColor(accent);

                if (hasTrophies)
                    column.Item().PaddingVertical(5).Component(new TrophyRow(progress.Trophies));

                if (items.Length > 0)
                    column.Item().PaddingHorizontal(24).PaddingBottom(8)
                        .Component(new ProfileItems(items, categoryNames ?? [], accent));
            });
        });
    }

    private void Header(IContainer container, Color accent) => container.Row(row =>
    {
        var pointCount = contextStat.SimplePointsWithRank.Count(x => x.CategoryId is null);
        var statsFontSize = pointCount > 1 ? 26 : 30;

        var avatar = row.ConstantItem(200).AlignMiddle().Height(200).CornerRadius(16);
        if (avatarBytes.Length > 0)
            avatar.Image(avatarBytes).FitArea();
        else
            avatar.Background(Colors.Grey.Darken3);

        row.RelativeItem().PaddingLeft(30).AlignMiddle().Column(info =>
        {
            info.Spacing(12);
            info.Item().Row(name =>
            {
                name.Spacing(12);
                name.RelativeItem().AlignMiddle().MaxHeight(110).ScaleToFit()
                    .Text(player.PlayerInfo.Username).FontSize(52).Bold();

                if (guildLogoBytes.Length > 0)
                    name.ConstantItem(80).AlignMiddle().Height(80).CornerRadius(8).Image(guildLogoBytes).FitArea();
            });

            info.Item().Row(stats =>
            {
                var line = progress.MainLine is { Current: not null } or { Next: not null }
                    ? progress.MainLine
                    : null;
                stats.Spacing(16);
                var pointStats = line is null ? stats.RelativeItem() : stats.AutoItem().MaxWidth(365);
                pointStats.AlignMiddle().Column(points =>
                {
                    points.Spacing(3);
                    foreach (var point in contextStat.SimplePointsWithRank.Where(x => x.CategoryId is null))
                        points.Item().Text($" {point.Points:0.##} {point.Name} (#{point.Rank})")
                            .FontSize(statsFontSize).FontColor(Color.FromRGB(255, 215, 0));

                    var passes = contextStat.PassCountsWithRank.FirstOrDefault(x => x.CategoryId is null);
                    var passCount = $" {passes.PassCount:N0} passes";
                    points.Item().Text(passes.Rank > 0 ? $"{passCount} (#{passes.Rank:N0})" : passCount)
                        .FontSize(statsFontSize).FontColor(Color.FromRGB(255, 215, 0));
                });

                if (line is not null)
                    stats.RelativeItem().AlignMiddle()
                        .Component(new MainLineProgress(line, accent, xpBalanceName));
            });
        });
    });
}