using System.Linq.Expressions;
using CSharpFunctionalExtensions;
using GuildSaber.Api.Features.Guilds.Contexts.Categories.Http;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Guilds.Contexts;

namespace GuildSaber.Api.Features.Guilds.Http;

public static class GuildMappers
{
    private static Func<Context, GuildResponses.GuildContext>? _mapGuildContextImpl;

    public static Expression<Func<ContextSync, GuildResponses.ContextSync>> MapContextSyncExpression
        => self => new GuildResponses.ContextSync(self.SourceContextId, self.TargetContextId);

    public static Expression<Func<Guild, GuildResponses.Guild>> MapGuildExpression
        => self => new GuildResponses.Guild(
            self.Id,
            new GuildResponses.GuildInfo
            (
                Name: self.Info.Name,
                SmallName: self.Info.SmallName,
                Description: self.Info.Description,
                Color: self.Info.Color.ToArgb(),
                CreatedAt: self.Info.CreatedAt
            ),
            new GuildResponses.GuildRequirements
            (
                RequireSubmission: self.Requirements.RequireSubmission,
                MinRank: self.Requirements.MinRank,
                MaxRank: self.Requirements.MaxRank,
                MinPP: self.Requirements.MinPP,
                MaxPP: self.Requirements.MaxPP,
                MinPlayCount: self.Requirements.MinPlayCount,
                AccountAgeUnix: self.Requirements.AccountAgeUnix
            ),
            self.Status.Map(),
            self.DiscordInfo.Map()
        );

    public static Expression<Func<Guild, GuildResponses.GuildExtended>> MapGuildExtendedExpression
        => self => new GuildResponses.GuildExtended(
            new GuildResponses.Guild(
                self.Id,
                new GuildResponses.GuildInfo
                (
                    Name: self.Info.Name,
                    SmallName: self.Info.SmallName,
                    Description: self.Info.Description,
                    Color: self.Info.Color.ToArgb(),
                    CreatedAt: self.Info.CreatedAt
                ),
                new GuildResponses.GuildRequirements
                (
                    RequireSubmission: self.Requirements.RequireSubmission,
                    MinRank: self.Requirements.MinRank,
                    MaxRank: self.Requirements.MaxRank,
                    MinPP: self.Requirements.MinPP,
                    MaxPP: self.Requirements.MaxPP,
                    MinPlayCount: self.Requirements.MinPlayCount,
                    AccountAgeUnix: self.Requirements.AccountAgeUnix
                ),
                self.Status.Map(),
                self.DiscordInfo.Map()
            ),
            self.Contexts.OrderBy(c => c.Type).ThenBy(c => c.Id)
                .Select(c => c.Map()).ToArray(),
            self.Points.Select(p => new GuildResponses.PointLite
            {
                Id = p.Id,
                Name = p.Info.Name
            }).ToArray(),
            self.Contexts.SelectMany(context => context.Categories)
                .Select(c => c.Map()).ToArray()
        );

    [Expandable(nameof(MapGuildContextExpression))]
    public static GuildResponses.GuildContext Map(this Context self)
        => (_mapGuildContextImpl ??= MapGuildContextExpression().Compile())(self);

    public static Expression<Func<Context, GuildResponses.GuildContext>> MapGuildContextExpression()
        => self => new GuildResponses.GuildContext(
            self.Id, self.Type.Map(), new GuildResponses.GuildContextInfo(self.Info.Name, self.Info.Description),
            self.Points.Select(x => (int)x.Id).ToArray());

    public static GuildResponses.Guild Map(this Guild self) => new(
        self.Id,
        new GuildResponses.GuildInfo
        (
            Name: self.Info.Name,
            SmallName: self.Info.SmallName,
            Description: self.Info.Description,
            Color: self.Info.Color.ToArgb(),
            CreatedAt: self.Info.CreatedAt
        ),
        new GuildResponses.GuildRequirements
        (
            RequireSubmission: self.Requirements.RequireSubmission,
            MinRank: self.Requirements.MinRank,
            MaxRank: self.Requirements.MaxRank,
            MinPP: self.Requirements.MinPP,
            MaxPP: self.Requirements.MaxPP,
            MinPlayCount: self.Requirements.MinPlayCount,
            AccountAgeUnix: self.Requirements.AccountAgeUnix
        ),
        self.Status.Map(),
        self.DiscordInfo.Map()
    );

    public static GuildResponses.GuildRequirements Map(this GuildRequirements self) => new(
        RequireSubmission: self.RequireSubmission,
        MinRank: self.MinRank,
        MaxRank: self.MaxRank,
        MinPP: self.MinPP,
        MaxPP: self.MaxPP,
        MinPlayCount: self.MinPlayCount,
        AccountAgeUnix: self.AccountAgeUnix
    );

    public static GuildRequirements Map(this GuildResponses.GuildRequirements self) => new()
    {
        RequireSubmission = self.RequireSubmission,
        MinRank = self.MinRank,
        MaxRank = self.MaxRank,
        MinPP = self.MinPP,
        MaxPP = self.MaxPP,
        MinPlayCount = self.MinPlayCount,
        AccountAgeUnix = self.AccountAgeUnix
    };

    public static Result<GuildDiscordInfo> Map(this GuildResponses.GuildDiscordInfo self)
        => new GuildDiscordInfo(self.MainDiscordGuildId, self.InviteCode, self.ConfirmedScoreFeedChannelId,
            self.RefusedScoreFeedChannelId);

    public static GuildResponses.GuildDiscordInfo Map(this GuildDiscordInfo self)
        => new(self.MainDiscordGuildId, self.DiscordInviteCode, self.ConfirmedScoreFeedChannelId,
            self.RefusedScoreFeedChannelId);

    public static GuildResponses.EGuildStatus Map(this Guild.EGuildStatus self) => self switch
    {
        Guild.EGuildStatus.Unverified => GuildResponses.EGuildStatus.Unverified,
        Guild.EGuildStatus.Verified => GuildResponses.EGuildStatus.Verified,
        Guild.EGuildStatus.Featured => GuildResponses.EGuildStatus.Featured,
        Guild.EGuildStatus.Private => GuildResponses.EGuildStatus.Private,
        _ => throw new ArgumentOutOfRangeException(nameof(self), self, null)
    };

    public static Guild.EGuildStatus Map(this GuildResponses.EGuildStatus self) => self switch
    {
        GuildResponses.EGuildStatus.Unverified => Guild.EGuildStatus.Unverified,
        GuildResponses.EGuildStatus.Verified => Guild.EGuildStatus.Verified,
        GuildResponses.EGuildStatus.Featured => Guild.EGuildStatus.Featured,
        GuildResponses.EGuildStatus.Private => Guild.EGuildStatus.Private,
        _ => throw new ArgumentOutOfRangeException(nameof(self), self, null)
    };

    public static GuildResponses.EContextType Map(this Context.EContextType self) => self switch
    {
        Context.EContextType.Default => GuildResponses.EContextType.Default,
        Context.EContextType.Tournament => GuildResponses.EContextType.Tournament,
        Context.EContextType.Custom => GuildResponses.EContextType.Custom,
        Context.EContextType.Temporary => GuildResponses.EContextType.Temporary,
        _ => throw new ArgumentOutOfRangeException(nameof(self), self, null)
    };
}