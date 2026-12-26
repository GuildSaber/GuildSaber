using System.Data;
using System.Runtime.CompilerServices;
using CSharpFunctionalExtensions;
using GuildSaber.Api.Features.Guilds.Achievements.Http;
using GuildSaber.Api.Features.Guilds.Achievements.Lines.Http;
using GuildSaber.Api.Features.Guilds.Achievements.Profiles.Http;
using GuildSaber.Api.Features.Guilds.Achievements.Services;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Lines;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Profiles;
using Microsoft.EntityFrameworkCore;
using static GuildSaber.Api.Features.Guilds.Achievements.Profiles.Http.AchievementProfileRequests;
using static GuildSaber.Api.Features.Guilds.Achievements.Services.AchievementService;

namespace GuildSaber.Api.Features.Guilds.Achievements.Profiles;

public sealed class AchievementProfileService(ServerDbContext dbContext, AchievementService achievements)
{
    public closed record MainLineError
    {
        public sealed record NotFound : MainLineError;
        public sealed record Changed : MainLineError;
    }

    private sealed record ProfileTarget(AchievementId? AchievementId, AchievementLineId? LineId)
    {
        public static ProfileTarget From(Item item) => item switch
        {
            Item.Achievement(var id) => new ProfileTarget(id, null),
            Item.Line(var id) => new ProfileTarget(null, id)
        };

        public Item ToItem() => AchievementId is { } achievementId
            ? new Item.Achievement(achievementId)
            : new Item.Line(LineId!.Value);
    }

    public Task<AchievementProfileResponses.Configuration?> ReadConfigurationAsync(
        ContextId contextId, CancellationToken token)
        => dbContext.Database.CreateExecutionStrategy().ExecuteAsync((service: this, dbContext, contextId),
            static async (state, token) =>
            {
                await using var snapshot =
                    await state.dbContext.Database.BeginTransactionAsync(IsolationLevel.RepeatableRead, token);

                var profile = await state.service.ReadDefaultsAsync(state.contextId, token);
                if (profile is null)
                    return null;

                return new AchievementProfileResponses.Configuration(
                    Achievements: await state.dbContext.Achievements
                        .Where(x => x.ContextId == state.contextId)
                        .OrderBy(x => x.Id)
                        .AsSplitQuery()
                        .Select(x => x.MapEdit())
                        .ToArrayAsync(token),
                    Lines: await state.dbContext.AchievementLines
                        .Where(x => x.ContextId == state.contextId)
                        .OrderBy(x => x.Id)
                        .Select(x => x.Map())
                        .ToArrayAsync(token),
                    Profile: profile);
            }, token);

    public async Task<Defaults?> ReadDefaultsAsync(ContextId contextId, CancellationToken token)
        => await dbContext.Contexts
                .Where(x => x.Id == contextId)
                .Select(x => new
                {
                    MainLineId =
                        x.MainAchievementLine == null ? (AchievementLineId?)null : x.MainAchievementLine.LineId,
                    Items = x.ProfileItems
                        .OrderBy(item => item.Position)
                        .Select(item => new ProfileTarget(item.AchievementId, item.LineId))
                        .ToArray()
                })
                .SingleOrDefaultAsync(token) switch
            {
                null => null,
                var profile => new Defaults(profile.Items.Select(item => item.ToItem()).ToArray(), profile.MainLineId)
            };

    public async Task<AchievementProfileResponses.MemberProfile?> ReadEffectiveAsync(
        ContextId contextId, PlayerId member, PlayerId? viewer, CancellationToken token)
    {
        var customProfile = dbContext.MemberAchievementProfiles
            .Where(x => x.ContextId == contextId && x.PlayerId == member);
        var visible = dbContext.Achievements.Where(AchievementMappers.VisibleTo(dbContext, viewer));

        return await dbContext.ContextMembers
                .AsSingleQuery()
                .Where(x => x.ContextId == contextId && x.PlayerId == member)
                .Select(x => new
                {
                    IsCustom = customProfile.Any(),
                    CustomItems = x.ProfileItems
                        .Where(item => item.AchievementId == null || visible.Any(a => a.Id == item.AchievementId))
                        .OrderBy(item => item.Position)
                        .Select(item => new ProfileTarget(item.AchievementId, item.LineId))
                        .ToArray(),
                    DefaultItems = x.Context.ProfileItems
                        .Where(item => !customProfile.Any()
                                       && (item.AchievementId == null || visible.Any(a => a.Id == item.AchievementId)))
                        .OrderBy(item => item.Position)
                        .Select(item => new ProfileTarget(item.AchievementId, item.LineId))
                        .ToArray()
                })
                .SingleOrDefaultAsync(token) switch
            {
                null => null,
                { IsCustom: true } profile => new AchievementProfileResponses.MemberProfile(false,
                    profile.CustomItems
                        .Select(item => item.ToItem())
                        .ToArray()),
                var profile => new AchievementProfileResponses.MemberProfile(true,
                    profile.DefaultItems
                        .Select(item => item.ToItem())
                        .ToArray())
            };
    }

    public Task<Result<Defaults, SaveError>> SaveDefaultsAsync(ContextId contextId, Defaults request,
                                                               CancellationToken token)
        => achievements.WithContextLockAsync(contextId, (service: this, contextId, request),
            static (state, token) => state.service.SaveDefaultsUnderLockAsync(state.contextId, state.request, token),
            token);

    private async Task<Result<Defaults, SaveError>> SaveDefaultsUnderLockAsync(
        ContextId contextId, Defaults request, CancellationToken token)
    {
        dbContext.ChangeTracker.Clear();
        if (await ValidateDefaultItemsAsync(contextId, request.Items, token) is { } error)
            return error;

        if (request.MainLineId is { } lineId &&
            !await dbContext.AchievementLines.AnyAsync(x => x.ContextId == contextId && x.Id == lineId, token))
            return new SaveError.ValidationFailure("mainLineId", "Select an achievement line from this context.");

        SetMainLine(contextId, await dbContext.ContextMainAchievementLines.AsTracking()
            .SingleOrDefaultAsync(x => x.ContextId == contextId, token), request.MainLineId);
        await ReplaceDefaultItemsAsync(contextId, request.Items, token);
        await dbContext.SaveChangesAsync(token);
        return request;
    }

    public Task<Result<Selection, SaveError>> SaveDefaultItemsAsync(ContextId contextId, Selection request,
                                                                    CancellationToken token)
        => achievements.WithContextLockAsync(contextId, (service: this, contextId, request),
            static (state, token)
                => state.service.SaveDefaultItemsUnderLockAsync(state.contextId, state.request, token),
            token);

    private async Task<Result<Selection, SaveError>> SaveDefaultItemsUnderLockAsync(
        ContextId contextId, Selection request, CancellationToken token)
    {
        dbContext.ChangeTracker.Clear();
        if (await ValidateDefaultItemsAsync(contextId, request.Items, token) is { } error)
            return error;

        await ReplaceDefaultItemsAsync(contextId, request.Items, token);
        await dbContext.SaveChangesAsync(token);
        return request;
    }

    private async Task<SaveError?> ValidateDefaultItemsAsync(ContextId contextId, Item[] items, CancellationToken token)
        => await dbContext.Contexts.AnyAsync(x => x.Id == contextId, token)
            ? await ValidateItemsAsync(contextId, items, viewer: null, authoring: true, token: token)
            : new SaveError.NotFound();

    private async Task ReplaceDefaultItemsAsync(ContextId contextId, Item[] items, CancellationToken token)
    {
        await dbContext.ContextProfileItems.Where(x => x.ContextId == contextId).ExecuteDeleteAsync(token);
        dbContext.ContextProfileItems.AddRange(items.Select((item, position) =>
        {
            var target = ProfileTarget.From(item);
            return new ContextProfileItem
            {
                ContextId = contextId, Position = position, AchievementId = target.AchievementId, LineId = target.LineId
            };
        }));
    }

    public Task<Result<AchievementProfileResponses.MainLine, MainLineError>> ChangeMainLineAsync(
        ContextId contextId, ChangeMainLine request, CancellationToken token)
        => achievements.WithContextLockAsync(contextId, (service: this, contextId, request),
            static (state, token) => state.service.ChangeMainLineUnderLockAsync(state.contextId, state.request, token),
            token);

    private async Task<Result<AchievementProfileResponses.MainLine, MainLineError>> ChangeMainLineUnderLockAsync(
        ContextId contextId, ChangeMainLine request, CancellationToken token)
    {
        dbContext.ChangeTracker.Clear();
        var context = await dbContext.Contexts.AsTracking().Where(x => x.Id == contextId)
            .Select(x => new { x.MainAchievementLine }).SingleOrDefaultAsync(token);
        if (context is null)
            return new MainLineError.NotFound();

        var current = context.MainAchievementLine?.LineId;
        if (current == request.MainLineId)
            return new AchievementProfileResponses.MainLine(current);
        if (current != request.ExpectedMainLineId)
            return new MainLineError.Changed();
        if (request.MainLineId is { } lineId &&
            !await dbContext.AchievementLines.AnyAsync(x => x.ContextId == contextId && x.Id == lineId, token))
            return new MainLineError.NotFound();

        SetMainLine(contextId, context.MainAchievementLine, request.MainLineId);
        await dbContext.SaveChangesAsync(token);
        return new AchievementProfileResponses.MainLine(request.MainLineId);
    }

    private void SetMainLine(ContextId contextId, ContextMainAchievementLine? main, AchievementLineId? lineId)
    {
        if (lineId is { } id)
        {
            if (main is null)
                dbContext.ContextMainAchievementLines.Add(new ContextMainAchievementLine
                    { ContextId = contextId, LineId = id });
            else
                main.LineId = id;
        }
        else if (main is not null)
        {
            dbContext.ContextMainAchievementLines.Remove(main);
        }
    }

    public Task<Result<bool, SaveError>> SetMemberAsync(
        ContextId contextId, PlayerId playerId, Selection? selection, CancellationToken token)
        => achievements.WithContextLockAsync(contextId, (service: this, contextId, playerId, selection),
            static (state, token) => state.service.SetMemberUnderLockAsync(
                state.contextId, state.playerId, state.selection, token), token);

    private async Task<Result<bool, SaveError>> SetMemberUnderLockAsync(
        ContextId contextId, PlayerId playerId, Selection? selection, CancellationToken token)
    {
        // A departure can remove the membership independently of the context lock.
        const string sql = $$"""
                             SELECT "{{nameof(ContextMember.GuildId)}}"
                             FROM "{{nameof(ServerDbContext.ContextMembers)}}"
                             WHERE "{{nameof(ContextMember.ContextId)}}" = {0}
                               AND "{{nameof(ContextMember.PlayerId)}}" = {1}
                             FOR KEY SHARE
                             """;

        dbContext.ChangeTracker.Clear();
        var guildId = await dbContext.ContextMembers
            .FromSql(FormattableStringFactory.Create(sql, contextId.Value, playerId.Value))
            .Select(x => (GuildId?)x.GuildId)
            .SingleOrDefaultAsync(token);

        if (guildId is null) return new SaveError.NotFound();

        if (selection is not null
            && await ValidateItemsAsync(contextId, selection.Items, playerId, authoring: false, token) is { } error)
            return error;

        await dbContext.MemberProfileItems
            .Where(x => x.ContextId == contextId && x.PlayerId == playerId)
            .ExecuteDeleteAsync(token);
        var profile = dbContext.MemberAchievementProfiles
            .Where(x => x.ContextId == contextId && x.PlayerId == playerId);

        if (selection is null)
        {
            await profile.ExecuteDeleteAsync(token);
        }
        else
        {
            if (!await profile.AnyAsync(token))
                dbContext.MemberAchievementProfiles.Add(new MemberAchievementProfile
                {
                    GuildId = guildId.Value, ContextId = contextId, PlayerId = playerId
                });
            dbContext.MemberProfileItems.AddRange(selection.Items.Select((item, position) =>
            {
                var target = ProfileTarget.From(item);
                return new MemberProfileItem
                {
                    ContextId = contextId, GuildId = guildId.Value, PlayerId = playerId, Position = position,
                    AchievementId = target.AchievementId, LineId = target.LineId
                };
            }));
            await dbContext.SaveChangesAsync(token);
        }

        return true;
    }

    private async Task<SaveError.ValidationFailure?> ValidateItemsAsync(ContextId contextId, Item?[]? items,
                                                                        PlayerId? viewer, bool authoring,
                                                                        CancellationToken token)
    {
        if (items is null || items.Any(x => x is null) || items.Distinct().Count() != items.Length)
            return new SaveError.ValidationFailure("items", "Select distinct achievements or lines.");

        var achievementIds = items.OfType<Item.Achievement>().Select(x => x.AchievementId).ToArray();
        var lineIds = items.OfType<Item.Line>().Select(x => x.LineId).ToArray();
        var allowed = dbContext.Achievements.Where(x => x.ContextId == contextId);
        if (!authoring) allowed = allowed.Where(AchievementMappers.VisibleTo(dbContext, viewer));
        if (achievementIds.Length != 0 && achievementIds.Length != await allowed.CountAsync(
                x => ((IEnumerable<AchievementId>)achievementIds).Contains(x.Id), token)
            || lineIds.Length != 0 && lineIds.Length != await dbContext.AchievementLines.CountAsync(
                x => x.ContextId == contextId && ((IEnumerable<AchievementLineId>)lineIds).Contains(x.Id), token))
            return new SaveError.ValidationFailure("items", "Select achievements and lines available in this context.");
        return null;
    }
}