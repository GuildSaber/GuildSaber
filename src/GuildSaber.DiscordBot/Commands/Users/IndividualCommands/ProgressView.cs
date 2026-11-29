using System.Globalization;
using Discord;
using GuildSaber.Api.Features.Guilds.Achievements.Http;
using GuildSaber.Api.Features.Guilds.Achievements.Playlists.Http;
using GuildSaber.Api.Features.Guilds.Contexts.Categories.Http;
using GuildSaber.Common.Helpers;
using static GuildSaber.Api.Features.Guilds.Achievements.Http.AchievementResponses;
using static GuildSaber.Api.Features.Guilds.Achievements.Lines.Http.AchievementLineResponses;
using static GuildSaber.Api.Features.Guilds.Members.AchievementStats.Http.AchievementStatResponses;
using static GuildSaber.DiscordBot.Commands.Users.UserModuleSlash;

namespace GuildSaber.DiscordBot.Commands.Users;

internal readonly record struct ProgressView(
    ulong OwnerId,
    ContextId ContextId,
    PlayerId PlayerId,
    EProgressView Kind,
    AchievementLineId LineId = default,
    AchievementId AchievementId = default,
    int Page = 1,
    EProgressFilter Filter = EProgressFilter.All,
    string SearchKey = ProgressView.NoSearch)
{
    private const int PageSize = 6;
    internal const string NoSearch = "-";

    private static readonly StringComparer _byName = StringComparer.Create(CultureInfo.InvariantCulture,
        CompareOptions.IgnoreCase | CompareOptions.NumericOrdering);

    private readonly record struct Option(int Id, string Name, string? Description = null, string? Scope = null);

    public static bool TryParse(string state, out ProgressView view)
    {
        view = default;
        if (state.Split(',') is not
            [
                var owner, var context, var player, var kind, var line, var achievement,
                var page, var filter, var search
            ]
            || !ulong.TryParse(owner, out var ownerId)
            || !ContextId.TryParse(context, out var contextId)
            || !PlayerId.TryParse(player, out var playerId)
            || !Enum.TryParse<EProgressView>(kind, out var viewKind) || !Enum.IsDefined(viewKind)
            || !AchievementLineId.TryParse(line, out var lineId)
            || !AchievementId.TryParse(achievement, out var achievementId)
            || !int.TryParse(page, out var pageNumber) || pageNumber < 0
            || !Enum.TryParse<EProgressFilter>(filter, out var viewFilter) || !Enum.IsDefined(viewFilter)
            || (search != NoSearch && (search.Length != 12 || !search.All(Uri.IsHexDigit))))
            return false;

        view = new ProgressView(ownerId, contextId, playerId, viewKind, lineId, achievementId,
            pageNumber, viewFilter, search);
        return true;
    }

    public string CustomId(string prefix = "pg")
        => $"{prefix}:{OwnerId},{ContextId},{PlayerId},{(int)Kind},{LineId},{AchievementId},{Page},{(int)Filter},{SearchKey}";

    public ProgressView OpenLine(AchievementLineId id)
        => (this with { Kind = EProgressView.Line, LineId = id }).ResetBrowser(page: 0);

    public ProgressView OpenAchievement(AchievementId id)
        => this with { Kind = EProgressView.Achievement, AchievementId = id };

    public ProgressView BrowseAll()
        => (this with { Kind = EProgressView.Achievements, LineId = default }).ResetBrowser();

    private ProgressView BrowseLines() => (this with { Kind = EProgressView.Lines, LineId = default }).ResetBrowser();

    private ProgressView ResetBrowser(int page = 1)
        => this with { AchievementId = default, Page = page, Filter = EProgressFilter.All, SearchKey = NoSearch };

    private ProgressView BackToResults()
        => this with
        {
            Kind = LineId == default ? EProgressView.Achievements : EProgressView.Line,
            AchievementId = default
        };

    public static int CurrentCheckpointIndex(LineProgressDetail line)
        => Array.FindLastIndex(line.Checkpoints, checkpoint => checkpoint is CheckpointProgress.Visible
        {
            IsEarned: true
        });

    public MessageComponent Line(
        string playerName, string contextName, LineProgressDetail line, CategoryResponses.Category[] categories,
        int currentIndex, Uri? cover)
    {
        var current = currentIndex >= 0 ? (CheckpointProgress.Visible)line.Checkpoints[currentIndex] : null;
        var next = line.Checkpoints.ElementAtOrDefault(currentIndex + 1);
        var earned = line.Checkpoints.Count(checkpoint => checkpoint is CheckpointProgress.Visible { IsEarned: true });
        var card = Card(playerName, LineScope(contextName, line.Name),
            current?.Achievement.Info.Name ?? "Getting started",
            cover, current?.Achievement.Info.Color ?? -1);

        if (line.Checkpoints.Length > 0)
            card.WithTextDisplay($"**{earned:N0} / {line.Checkpoints.Length:N0}** checkpoints earned");

        card.WithSeparator();
        switch (next)
        {
            case CheckpointProgress.Visible goal:
                var nextId = OpenAchievement(goal.Achievement.Id).CustomId();
                card.WithSection(section => section
                    .WithTextDisplay($"-# UP NEXT\n**{SanitizeName(goal.Achievement.Info.Name)}**\n"
                                     + Goal(goal, categories, GetPreviousXp(line.Checkpoints, currentIndex, goal))
                                     + (goal.UnsatisfiedPrerequisiteGroups.Length > 0
                                         ? "\n-# Prerequisites remaining"
                                         : ""))
                    .WithAccessory(new ButtonBuilder("View goal", nextId)));
                break;
            case CheckpointProgress.Hidden:
                card.WithTextDisplay("-# UP NEXT\n**Hidden checkpoint**");
                break;
            default:
                card.WithTextDisplay(line.Checkpoints.Length == 0 ? "This line has no checkpoints yet."
                    : earned == line.Checkpoints.Length           ? "**Line complete**"
                                                                    : "**End of line reached** · Earlier checkpoints are still available.");
                break;
        }

        var visible = line.Checkpoints.OfType<CheckpointProgress.Visible>().ToArray();
        var focusId = (next as CheckpointProgress.Visible)?.Achievement.Id ?? current?.Achievement.Id;
        var focus = Array.FindIndex(visible, checkpoint => checkpoint.Achievement.Id == focusId);
        var checkpoints = (this with { Page = Math.Max(focus, 0) / PageSize + 1 }).CustomId();
        var all = BrowseAll().CustomId();
        var lines = BrowseLines().CustomId();
        return Build(card.WithActionRow(row => row
            .WithButton("Checkpoints", checkpoints, ButtonStyle.Secondary, disabled: visible.Length == 0)
            .WithButton("Find achievement", all, ButtonStyle.Secondary)
            .WithButton("Change line", lines, ButtonStyle.Secondary)));
    }

    public MessageComponent Checkpoints(
        string playerName, string contextName, LineProgressDetail line, CategoryResponses.Category[] categories,
        string? search)
    {
        var card = Card(playerName, LineScope(contextName, line.Name), "Checkpoints");
        var options = AchievementOptions(line.Checkpoints.OfType<CheckpointProgress.Visible>(), search, categories);
        return Results(card, options, search, "Line overview", OpenLine(line.Id).CustomId());
    }

    public MessageComponent Lines(string playerName, string contextName, LineCatalog? catalog)
    {
        var options = (catalog?.Lines ?? []).OrderByDescending(line => line.Id == catalog?.MainLineId)
            .ThenBy(line => line.Name, _byName).ThenBy(line => line.Id.Value)
            .Select(line => new Option(line.Id.Value, line.Name, line.Id == catalog?.MainLineId ? "Main line" : null))
            .ToArray();
        var card = Card(playerName, contextName, "Achievement lines");
        return Results(card, options, null, "Find achievement", BrowseAll().CustomId());
    }

    public MessageComponent Achievements(
        string playerName, string contextName, CheckpointProgress.Visible[] checkpoints,
        CategoryResponses.Category[] categories, string? search, AchievementView[]? definitions = null)
    {
        var lookingForXp = Filter == EProgressFilter.XpRewards;
        var card = Card(playerName, contextName, lookingForXp ? "XP rewards" : "Find an achievement");
        var rewards = lookingForXp
            ? (definitions ?? [])
            .Select(x => (x.Id, Text: XpReward(x, categories)))
            .Where(x => x.Text is not null).ToDictionary(x => x.Id, x => x.Text!)
            : null;
        var scopes = definitions?.Where(x => x.Requirement is AchievementRequests.Requirement.Pass)
            .ToDictionary(x => x.Id,
                x => MapScope(((AchievementRequests.Requirement.Pass)x.Requirement).CategoryFilter, categories));
        var options = AchievementOptions(checkpoints.OrderBy(x => x.Achievement.Info.Name, _byName)
            .ThenBy(x => x.Achievement.Id), search, categories, rewards, scopes);

        return Results(card, options, search, "Achievement lines", BrowseLines().CustomId());
    }

    public MessageComponent Achievement(
        string playerName, string contextName, CheckpointProgress.Visible checkpoint, AchievementView? definition,
        CategoryResponses.Category[] categories, Uri? cover = null)
    {
        var card = Card(playerName, contextName, checkpoint.Achievement.Info.Name, cover,
            checkpoint.Achievement.Info.Color);
        card.WithTextDisplay($"-# {Status(checkpoint)} · {RequirementLabel(checkpoint.Requirement)}\n\n"
                             + Goal(checkpoint, categories));
        if (checkpoint.Requirement is RequirementProgress.Pass pass)
        {
            var hasMaps = pass.TotalMapCount > 0;
            card.WithTextDisplay($"**Map pool** · {PoolProgress(pass)}"
                                 + (definition?.Requirement is AchievementRequests.Requirement.Pass rule
                                     ? $"\n-# {PoolRule(rule, categories)}"
                                     : "")
                                 + (hasMaps ? "\n\n-# Download a Beat Saber playlist (.bplist)" : ""));
            if (hasMaps)
            {
                var playlist = $"pg_playlist:{OwnerId},{ContextId},{PlayerId},{checkpoint.Achievement.Id}";
                card.WithActionRow(row =>
                {
                    if (pass.PassCount < pass.TotalMapCount)
                        row.WithButton("Unpassed",
                                $"{playlist},{(int)PlaylistRequests.PlaylistFilter.NoneWithPassedNorPendingScores}",
                                ButtonStyle.Secondary)
                            .WithButton("Unpassed + pending",
                                $"{playlist},{(int)PlaylistRequests.PlaylistFilter.NoneWithPassedScores}",
                                ButtonStyle.Secondary);

                    row.WithButton("All maps", $"{playlist},{(int)PlaylistRequests.PlaylistFilter.None}",
                        ButtonStyle.Secondary);
                });
            }
        }

        if (definition?.CompletionReward is { } reward)
            card.WithTextDisplay($"**On completion** · {CompletionXpReward(reward, categories)}");

        var groups = checkpoint.UnsatisfiedPrerequisiteGroups;
        if (groups.Length > 0)
        {
            var more = groups.Length > 5 ? $"\n-# {groups.Length - 5:N0} more groups" : "";
            card.WithSeparator().WithTextDisplay(
                $"**Prerequisites**\n{string.Join("\n", groups.Take(5).Select(PrerequisiteGroup))}{more}");
            var prerequisites = groups.SelectMany(group => group.Achievements)
                .OfType<AchievementReference.Visible>().DistinctBy(achievement => achievement.AchievementId)
                .Take(25).ToArray();
            if (prerequisites.Length > 0)
            {
                var menu = new SelectMenuBuilder().WithCustomId(CustomId("pg_pick"))
                    .WithPlaceholder("Inspect a prerequisite");
                foreach (var prerequisite in prerequisites)
                    menu.AddOption(prerequisite.Name.Truncate(100), prerequisite.AchievementId.ToString());

                card.WithActionRow(row => row.WithSelectMenu(menu));
            }
        }

        var back = BackToResults().CustomId();
        var xpRewards = (BrowseAll() with { Filter = EProgressFilter.XpRewards }).CustomId();
        var backLabel = LineId == default ? "Back to achievements" :
            Page == 0                     ? "Line overview" : "Back to checkpoints";
        return Build(card.WithSeparator().WithActionRow(row =>
        {
            if (checkpoint.Requirement is RequirementProgress.XpThreshold && !checkpoint.IsEarned)
                row.WithButton("Find XP rewards", xpRewards);

            row.WithButton(backLabel, back, ButtonStyle.Secondary);
        }));
    }

    public MessageComponent Unavailable(string playerName, string contextName, string message)
    {
        var card = Card(playerName, contextName, "Progress unavailable").WithTextDisplay(message);
        var retry = CustomId();
        var back = (Kind == EProgressView.Achievement ? BackToResults() : BrowseLines()).CustomId();
        return Build(card.WithActionRow(row =>
        {
            row.WithButton("Retry", retry);
            if (back != retry) row.WithButton("Back", back, ButtonStyle.Secondary);
        }));
    }

    private static MessageComponent Build(ContainerBuilder card)
        => new ComponentBuilderV2().WithContainer(card).Build();

    private static string LineScope(string contextName, string lineName)
        => string.Equals(contextName, lineName, StringComparison.OrdinalIgnoreCase)
            ? contextName
            : $"{contextName} / {lineName}";

    private static ContainerBuilder Card(string playerName, string scope, string title, Uri? cover = null,
                                         int color = -1)
    {
        var card = new ContainerBuilder();
        if (color != -1)
            card.WithAccentColor(new Color((uint)(color & 0xFFFFFF)));

        var heading = $"-# {SanitizeName(playerName)} · {SanitizeName(scope)}\n### {SanitizeName(title)}";
        return cover is null
            ? card.WithTextDisplay(heading)
            : card.WithSection(section => section.WithTextDisplay(heading)
                .WithAccessory(new ThumbnailBuilder().WithMedia(cover.AbsoluteUri).WithDescription(title)));
    }

    private Option[] AchievementOptions(
        IEnumerable<CheckpointProgress.Visible> checkpoints, string? search, CategoryResponses.Category[] categories,
        IReadOnlyDictionary<AchievementId, string>? rewards = null,
        IReadOnlyDictionary<AchievementId, string>? scopes = null)
    {
        var filter = Filter;
        return checkpoints.Where(checkpoint => Matches(checkpoint, filter) &&
                                               (rewards is null || rewards.ContainsKey(checkpoint.Achievement.Id)) &&
                                               (search is null || checkpoint.Achievement.Info.Name.Contains(search,
                                                   StringComparison.OrdinalIgnoreCase)))
            .Select(checkpoint => new Option(checkpoint.Achievement.Id.Value, checkpoint.Achievement.Info.Name,
                $"{Status(checkpoint)} · {rewards?.GetValueOrDefault(checkpoint.Achievement.Id)
                                          ?? RequirementSummary(checkpoint.Requirement, categories)}",
                scopes?.GetValueOrDefault(checkpoint.Achievement.Id)))
            .ToArray();
    }

    private MessageComponent Results(
        ContainerBuilder header, Option[] options, string? search, string backLabel, string backId)
    {
        var totalPages = Math.Max(1, (options.Length + PageSize - 1) / PageSize);
        var page = Math.Clamp(Page, 1, totalPages);
        var start = (page - 1) * PageSize;
        var slice = options.Skip(start).Take(PageSize).ToArray();
        var browser = this with { Page = page };
        var lines = Kind == EProgressView.Lines;
        var filtered = SearchKey != NoSearch || Filter != EProgressFilter.All;

        if (!lines)
        {
            var searchId = browser.CustomId("pg_search");
            var reset = ResetBrowser().CustomId();
            header.WithActionRow(row =>
            {
                row.WithButton("Search by name", searchId, ButtonStyle.Secondary);
                if (filtered) row.WithButton("Reset filters", reset, ButtonStyle.Secondary);
            });
            var filterMenu = new SelectMenuBuilder().WithCustomId(browser.CustomId("pg_filter"))
                .WithPlaceholder($"Show · {FilterLabel(Filter)}");
            foreach (var filter in Enum.GetValues<EProgressFilter>())
            {
                if (Kind == EProgressView.Line && filter == EProgressFilter.XpRewards) continue;
                filterMenu.AddOption(FilterLabel(filter), ((int)filter).ToString(CultureInfo.InvariantCulture),
                    isDefault: filter == Filter);
            }

            header.WithActionRow(row => row.WithSelectMenu(filterMenu));
        }

        var results = new ContainerBuilder();
        if (search is not null)
            results.WithTextDisplay($"-# Results for “{SanitizeName(search)}”");
        else if (SearchKey != NoSearch)
            results.WithTextDisplay("-# Search expired. Search again to restore it.");

        if (slice.Length == 0)
            results.WithTextDisplay(lines ? "This context has no achievement lines."
                : filtered ? "No achievements match your filters." : "There are no visible achievements here yet.");

        foreach (var option in slice)
        {
            var target = lines
                ? browser.OpenLine(new AchievementLineId(option.Id))
                : browser.OpenAchievement(new AchievementId(option.Id));
            var title = option.Scope is { } scope
                ? $"{SanitizeName(option.Name)} · {scope}"
                : SanitizeName(option.Name);
            var text = $"**{title}**" + (option.Description is { } description ? $"\n-# {description}" : "");
            results.WithSection(section => section.WithTextDisplay(text)
                .WithAccessory(new ButtonBuilder(lines ? "Open" : "View", target.CustomId(), ButtonStyle.Secondary)));
        }

        if (totalPages > 1)
            results.WithTextDisplay($"-# {start + 1:N0}–{start + slice.Length:N0} of {options.Length:N0}");
        var previous = (browser with { Page = page - 1 }).CustomId();
        var next = (browser with { Page = page + 1 }).CustomId();
        results.WithActionRow(row =>
        {
            if (totalPages > 1)
                row.WithButton("‹ Previous", previous, ButtonStyle.Secondary, disabled: page == 1)
                    .WithButton("Next ›", next, ButtonStyle.Secondary, disabled: page == totalPages);
            row.WithButton(backLabel, backId, ButtonStyle.Secondary);
        });
        return new ComponentBuilderV2().WithContainer(header).WithContainer(results).Build();
    }

    private static bool Matches(CheckpointProgress.Visible checkpoint, EProgressFilter filter) => filter switch
    {
        EProgressFilter.ToDo => !checkpoint.IsEarned,
        EProgressFilter.Earned => checkpoint.IsEarned,
        EProgressFilter.Maps => checkpoint.Requirement is RequirementProgress.Pass,
        EProgressFilter.IncompletePools => checkpoint.Requirement is RequirementProgress.Pass pass
                                           && pass.PassCount < pass.TotalMapCount,
        EProgressFilter.Xp => checkpoint.Requirement is RequirementProgress.XpThreshold,
        EProgressFilter.Milestones => checkpoint.Requirement is RequirementProgress.Milestone,
        _ => true
    };

    private static string FilterLabel(EProgressFilter filter) => filter switch
    {
        EProgressFilter.ToDo => "To earn",
        EProgressFilter.Earned => "Earned",
        EProgressFilter.Maps => "Map achievements",
        EProgressFilter.IncompletePools => "Unfinished map pools",
        EProgressFilter.Xp => "XP levels",
        EProgressFilter.XpRewards => "XP rewards",
        EProgressFilter.Milestones => "Milestones",
        _ => "All"
    };

    public static string PlaylistLabel(PlaylistRequests.PlaylistFilter filter) => filter switch
    {
        PlaylistRequests.PlaylistFilter.NoneWithPassedNorPendingScores => "Unpassed maps · exclude pending",
        PlaylistRequests.PlaylistFilter.NoneWithPassedScores => "Unpassed maps · include pending",
        _ => "All matching maps"
    };

    private static string RequirementLabel(RequirementProgress requirement) => requirement switch
    {
        RequirementProgress.Pass => "Map achievement",
        RequirementProgress.XpThreshold => "XP level",
        _ => "Milestone"
    };

    private static string Status(CheckpointProgress.Visible checkpoint) => checkpoint switch
    {
        { IsEarned: true } => "Earned",
        { UnsatisfiedPrerequisiteGroups.Length: > 0 } => "Prerequisites left",
        _ => "To earn"
    };

    private static string RequirementSummary(RequirementProgress requirement, CategoryResponses.Category[] categories)
        => requirement switch
        {
            RequirementProgress.Pass pass => $"{pass.PassCount:N0}/{pass.TotalMapCount:N0} maps passed",
            RequirementProgress.XpThreshold xp =>
                $"{Number(xp.CurrentXp)}/{Number(xp.RequiredXp)} {XpLabel(xp, categories)}",
            _ => "Milestone"
        };

    private static string Goal(
        CheckpointProgress.Visible checkpoint, CategoryResponses.Category[] categories, float? startingXp = null)
        => checkpoint.Requirement switch
        {
            RequirementProgress.Pass pass when pass.PassCount >= pass.RequiredPassCount =>
                $"**Pass goal met** · {Passes(pass.RequiredPassCount)} required",
            RequirementProgress.Pass { TotalMapCount: 0 } => "No ranked maps currently match the pass requirement.",
            RequirementProgress.Pass pass when pass.TotalMapCount < pass.RequiredPassCount =>
                $"**{Passes(pass.RequiredPassCount)} required** · only {pass.TotalMapCount:N0} matching maps right now",
            RequirementProgress.Pass { RequiredPassCount: 1 } => "**Pass 1 qualifying map**",
            RequirementProgress.Pass pass => $"**{Passes(pass.RequiredPassCount - pass.PassCount)} left**"
                                             + $" · {pass.PassCount:N0} / {pass.RequiredPassCount:N0} required",
            RequirementProgress.XpThreshold xp => XpGoal(xp, categories, startingXp),
            _ when checkpoint.IsEarned => "All prerequisites completed.",
            _ when checkpoint.UnsatisfiedPrerequisiteGroups.Length > 0 =>
                "Finish the prerequisite groups to earn this.",
            _ => "All prerequisites completed."
        };

    private static string XpGoal(
        RequirementProgress.XpThreshold xp, CategoryResponses.Category[] categories, float? startingXp)
    {
        var balance = XpLabel(xp, categories);
        if (xp.CurrentXp >= xp.RequiredXp)
            return $"**XP goal met** · {Number(xp.CurrentXp)} {balance} · {Number(xp.RequiredXp)} required";

        var totals = $"{Number(xp.CurrentXp)} / {Number(xp.RequiredXp)}";
        var missing = $"**{Number(xp.RequiredXp - xp.CurrentXp)} {balance} left**";
        if (startingXp is not { } start)
            return $"{missing}\n-# {totals} total";

        const int cells = 10;
        var fraction = Math.Clamp((xp.CurrentXp - start) / (xp.RequiredXp - start), 0, 1);
        var filled = Math.Min(cells - 1, (int)(fraction * cells));
        var bar = new string('■', filled) + new string('□', cells - filled);
        return $"{missing}\n`{bar}` {totals}" + (start > 0 ? $"\n-# Started at {Number(start)} XP" : "");
    }

    private static float GetPreviousXp(CheckpointProgress[] checkpoints, int current, CheckpointProgress.Visible next)
        => next.Requirement is RequirementProgress.XpThreshold xp
            ? checkpoints.Take(current + 1).Reverse().OfType<CheckpointProgress.Visible>()
                .Where(checkpoint => checkpoint.IsEarned).Select(checkpoint => checkpoint.Requirement)
                .OfType<RequirementProgress.XpThreshold>()
                .Where(previous => previous.RequiredXpCategoryId == xp.RequiredXpCategoryId
                                   && previous.RequiredXp < xp.RequiredXp)
                .Select(previous => (float)previous.RequiredXp).FirstOrDefault()
            : 0;

    private static string PoolProgress(RequirementProgress.Pass pass)
        => pass.TotalMapCount == 0
            ? "No matching ranked maps"
            : $"{pass.PassCount:N0} / {pass.TotalMapCount:N0} maps passed"
              + $" ({Math.Clamp(pass.PassCount * 100.0 / pass.TotalMapCount, 0, 100):N0}%)";

    private static string PoolRule(AchievementRequests.Requirement.Pass rule, CategoryResponses.Category[] categories)
    {
        var pool = rule switch
        {
            AchievementRequests.Requirement.DiffStar stars => stars.MaxStar is { } max
                ? $"{stars.MinStar} to under {max} difficulty stars"
                : $"At least {stars.MinStar} difficulty stars",
            AchievementRequests.Requirement.AccStar stars => stars.MaxStar is { } max
                ? $"{stars.MinStar} to under {max} accuracy stars"
                : $"At least {stars.MinStar} accuracy stars",
            _ => "Curated map list"
        };
        var reward = rule.PerPassXp is { } xp ? $" · +{Number(xp)} XP per pass" : "";
        return $"{pool} · {MapScope(rule.CategoryFilter, categories)}{reward}";
    }

    private static string MapScope(AchievementRequests.CategoryFilter? filter, CategoryResponses.Category[] categories)
        => filter switch
        {
            AchievementRequests.CategoryFilter.Uncategorized => "Uncategorized",
            AchievementRequests.CategoryFilter.AnyTagged => "Any tagged category",
            AchievementRequests.CategoryFilter.AnySelected any => JoinCategories(any.CategoryIds, "Any of", categories),
            AchievementRequests.CategoryFilter.AllSelected all => JoinCategories(all.CategoryIds, "All of", categories),
            _ => "All categories"
        };

    private static string JoinCategories(CategoryId[] ids, string prefix, CategoryResponses.Category[] categories)
        => ids is [var id]
            ? CategoryName(id, categories)
            : $"{prefix} {string.Join(", ", ids.Take(6).Select(categoryId => CategoryName(categoryId, categories)))}"
              + (ids.Length > 6 ? ", …" : "");

    private static string PrerequisiteGroup(PrerequisiteProgress group)
    {
        var names = group.Achievements.OfType<AchievementReference.Visible>().Take(6)
            .Select(achievement => SanitizeName(achievement.Name)).ToList();
        var hidden = group.Achievements.Count(achievement => achievement is AchievementReference.Hidden);
        if (hidden > 0) names.Add(hidden == 1 ? "1 hidden achievement" : $"{hidden:N0} hidden achievements");
        if (group.Achievements.Length - hidden > 6) names.Add("…");
        var choices = names.Count > 0 ? $" · {string.Join(", ", names)}" : "";
        return $"• Earn **{group.RequiredCount - group.EarnedCount:N0} more**"
               + $" ({group.EarnedCount:N0} / {group.RequiredCount:N0} required){choices}";
    }

    private static string XpLabel(RequirementProgress.XpThreshold xp, CategoryResponses.Category[] categories)
        => xp.RequiredXpCategoryId is { } id ? $"{CategoryName(id, categories)} XP" : "context XP";

    private static string? XpReward(AchievementView definition, CategoryResponses.Category[] categories)
    {
        var perPass = definition.Requirement is AchievementRequests.Requirement.Pass { PerPassXp: { } xp }
                      && xp > default(Xp)
            ? $"+{Number(xp)} XP per pass"
            : null;
        return definition.CompletionReward is { } completion && completion.Amount > default(Xp)
            ? (perPass is null ? "" : $"{perPass} · ") + CompletionXpReward(completion, categories)
            : perPass;
    }

    private static string CompletionXpReward(
        AchievementRequests.CompletionXpReward reward, CategoryResponses.Category[] categories)
        => $"+{Number(reward.Amount)} context XP" +
           (reward.CategoryId is { } id ? $" and +{Number(reward.Amount)} {CategoryName(id, categories)} XP" : "");

    private static string CategoryName(CategoryId id, CategoryResponses.Category[] categories)
        => SanitizeName(categories.Where(category => category.Id == id).Select(category => category.Info.Name)
            .FirstOrDefault() ?? "Category");

    private static string SanitizeName(string value)
        => Format.Sanitize(value.Replace('\r', ' ').Replace('\n', ' ').Truncate(100));

    private static string Passes(long count) => count == 1 ? "1 pass" : $"{count:N0} passes";

    private static string Number(float value) => value is > 0 and < 0.01f
        ? "<0.01"
        : value.ToString("#,0.##", CultureInfo.InvariantCulture);
}