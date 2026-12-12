using System.Data;
using CSharpFunctionalExtensions;
using GuildSaber.Api.Features.Guilds.Achievements.Http;
using GuildSaber.Api.Features.MapRequests.Settings;
using GuildSaber.Api.Features.RankedMaps.Http;
using GuildSaber.Api.Features.Songs;
using GuildSaber.Common.Services.BeatSaver;
using GuildSaber.Common.Services.BeatSaver.Models;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds.Achievements.Types;
using GuildSaber.Database.Models.Server.MapRequests;
using GuildSaber.Database.Models.Server.MapRequests.Proposals;
using GuildSaber.Database.Models.Server.MapRequests.Proposals.Snapshots;
using GuildSaber.Database.Models.Server.MapRequests.Proposals.Types;
using GuildSaber.Database.Models.Server.RankedMaps;
using GuildSaber.Database.Models.Server.Songs;
using GuildSaber.Database.Models.Server.Songs.SongDifficulties;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Options;
using Npgsql;
using static GuildSaber.Api.Features.MapRequests.Http.MapProposalRequests;

namespace GuildSaber.Api.Features.MapRequests.Services;

public sealed class MapProposalDraftService(
    ServerDbContext dbContext,
    BeatSaverApi beatSaverApi,
    SongService songService,
    TimeProvider timeProvider,
    IOptions<MapRequestSettings> settings)
{
    private closed record PreparedVersion
    {
        public sealed record Stored(SongDifficultyId Id, BeatSaverKey? Key) : PreparedVersion;

        public sealed record Fetched(SongService.ResolvedDifficulty Difficulty) : PreparedVersion;
    }

    private closed record PreparedDraft
    {
        public sealed record Rank(
            CreateDraft.Rank Request,
            RankedMapRequirements Requirements,
            MapProposalRating Rating,
            PreparedVersion[] Versions,
            bool CanEditAchievements) : PreparedDraft;

        public sealed record Unrank(string Reason) : PreparedDraft;
    }

    public closed record CreateResponse
    {
        public sealed record Success(DraftProposal Proposal) : CreateResponse;

        public sealed record ContextNotFound : CreateResponse;

        public sealed record ThreadNotFound : CreateResponse;

        public sealed record DraftNotFound : CreateResponse;

        public sealed record PlayerNotFound : CreateResponse;

        public sealed record ValidationFailure(IEnumerable<KeyValuePair<string, string[]>> Errors) : CreateResponse;

        public sealed record NotOnBeatSaver(SongReference Song) : CreateResponse;

        public sealed record BeatSaverFailure(string Message) : CreateResponse;

        public sealed record RateLimited(TimeSpan RetryAfter) : CreateResponse;

        public sealed record ResolutionFailure(int VersionIndex, string Message) : CreateResponse;

        public sealed record Conflict : CreateResponse;

        public sealed record SyncTarget : CreateResponse;

        public sealed record TargetChanged : CreateResponse;

        public sealed record LimitReached(int Limit) : CreateResponse;
    }

    /// <summary>Creates a complete draft, optionally in an existing thread in the same context.</summary>
    /// <remarks>Resolves song identities now, but leaves missing ratings for submission. Does not publish to the queue.</remarks>
    public Task<CreateResponse> CreateAsync(
        ContextId contextId, MapRequestThreadId? threadId, PlayerId playerId, CreateDraft request,
        bool canEditAchievements = false, CancellationToken token = default)
        => CreatePreparedAsync(contextId, threadId, playerId, request, canEditAchievements: canEditAchievements,
            token: token);

    /// <summary>Saves a new private draft and deletes the author's original draft in the same transaction.</summary>
    public Task<CreateResponse> ReplaceAsync(
        ContextId contextId, MapRequestThreadId threadId, MapProposalId proposalId, PlayerId playerId,
        CreateDraft request, bool canEditAchievements = false, CancellationToken token = default)
        => CreatePreparedAsync(contextId, threadId, playerId, request, proposalId, canEditAchievements, token: token);

    /// <summary>Trusted legacy import only. No player is impersonated for automated history.</summary>
    internal Task<CreateResponse> CreateImportedAsync(
        ContextId contextId, MapRequestThreadId? threadId, CreateDraft.Rank request, CancellationToken token)
        => CreatePreparedAsync(contextId, threadId, null, request, token: token);

    private async Task<CreateResponse> CreatePreparedAsync(
        ContextId contextId, MapRequestThreadId? threadId, PlayerId? playerId, CreateDraft request,
        MapProposalId? replacedDraftId = null, bool canEditAchievements = false, CancellationToken token = default)
    {
        if (dbContext.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Save or discard pending changes before creating a draft.");

        if (replacedDraftId is { } original && !await dbContext.MapProposals.OfType<DraftProposal>()
                .AnyAsync(x => x.Id == original && x.AuthorId == playerId && x.ThreadId == threadId
                               && x.Thread.ContextId == contextId, token))
            return new CreateResponse.DraftNotFound();

        return request switch
        {
            CreateDraft.Rank rank => await CreateRankPreparedAsync(
                contextId, threadId, playerId, rank, replacedDraftId, canEditAchievements, token),
            CreateDraft.Unrank unrank when threadId is null || string.IsNullOrWhiteSpace(unrank.Reason)
                                                            || unrank.Reason.Length > 2000 => new
                CreateResponse.ValidationFailure([
                    new KeyValuePair<string, string[]>(nameof(unrank.Reason),
                        ["Unranking requires an existing ranked thread and a reason between 1 and 2000 characters."])
                ]),
            CreateDraft.Unrank unrank => await ExecuteCreationAsync(
                contextId, threadId, playerId, new PreparedDraft.Unrank(unrank.Reason.Trim()), replacedDraftId, token)
        };
    }

    private async Task<CreateResponse> CreateRankPreparedAsync(
        ContextId contextId, MapRequestThreadId? threadId, PlayerId? playerId, CreateDraft.Rank request,
        MapProposalId? replacedDraftId, bool canEditAchievements, CancellationToken token)
    {
        var errors = GetInputErrors(request);
        if (errors.Count > 0)
            return new CreateResponse.ValidationFailure(errors);

        if (!request.Requirements.Map().TryGetValue(out var requirements, out var requirementErrors))
            return new CreateResponse.ValidationFailure(requirementErrors);

        if (!MapProposalService.ParseRequirementsAndRating(requirements,
                    (request.Rating.AccuracyStar, request.Rating.DifficultyStar))
                .TryGetValue(out var rating, out var ratingErrors))
            return new CreateResponse.ValidationFailure(ratingErrors);

        // Resolve once, outside the transaction and its retry delegate. No imported entities are staged here.
        if (await GetContextErrorAsync(contextId, token) is { } contextError)
            return contextError;

        var resolved = new PreparedVersion[request.MapVersions.Length];

        for (var index = 0; index < resolved.Length; index++)
        {
            var input = request.MapVersions[index];
            var gameMode = await dbContext.GameModes
                .SingleOrDefaultAsync(x => x.Name == input.Characteristic, token);

            if (gameMode is null || !await dbContext.PlayModes.AnyAsync(x => x.Name == input.PlayMode, token))
                return new CreateResponse.ValidationFailure([
                    new KeyValuePair<string, string[]>($"MapVersions[{index}]",
                        ["The characteristic and play mode must both be supported."])
                ]);

            var byHash = input.Song as SongReference.ByHash;
            if (byHash is not null
                && await FindStoredVersionAsync(contextId, threadId, input, byHash, token) is { } stored)
            {
                if (byHash.ExpectedKey is { } expected
                    && !string.Equals(stored.Key, expected, StringComparison.OrdinalIgnoreCase))
                    return WrongMap(index, expected);

                resolved[index] = stored;
                continue;
            }

            if (!(await ResolveBeatMapAsync(input.Song, token)).TryGetValue(out var beatMap, out var beatMapError))
                return beatMapError;

            if (byHash?.ExpectedKey is { } key && !string.Equals(beatMap.Id, key, StringComparison.OrdinalIgnoreCase))
                return WrongMap(index, key);

            var selector = input.Song switch
            {
                SongReference.ByKey => BeatSaverApi.SelectLatestBeatMapVersion,
                SongReference.ByHash(var hash) => BeatSaverApi.SelectBeatMapVersionByHash(hash)
            };

            if (!(await songService.ResolveDifficultyAsync(beatMap, selector, gameMode, input.Difficulty, token))
                .TryGetValue(out var difficulty, out var resolutionError))
                return new CreateResponse.ResolutionFailure(index, resolutionError);

            resolved[index] = new PreparedVersion.Fetched(difficulty);
        }

        return await ExecuteCreationAsync(contextId, threadId, playerId,
            new PreparedDraft.Rank(request, requirements, rating, resolved, canEditAchievements),
            replacedDraftId, token);
    }

    private static CreateResponse.ResolutionFailure WrongMap(int index, BeatSaverKey key)
        => new(index, $"The requested hash does not belong to map '{key}'.");

    private Task<PreparedVersion.Stored?> FindStoredVersionAsync(
        ContextId contextId, MapRequestThreadId? threadId, MapVersionInput input, SongReference.ByHash song,
        CancellationToken token)
        => ReusableDifficulties(contextId, threadId, input)
            .Where(x => EF.Functions.ILike(x.Song.Hash, song.Hash))
            .Where(x => song.ExpectedKey == null || x.Song.BeatSaverKey != null)
            .OrderByDescending(x => x.Song.Hash == song.Hash).ThenBy(x => x.Id)
            .Select(x => new PreparedVersion.Stored(x.Id, x.Song.BeatSaverKey))
            .FirstOrDefaultAsync(token);

    private IQueryable<SongDifficulty> ReusableDifficulties(
        ContextId contextId, MapRequestThreadId? threadId, MapVersionInput input)
    {
        // A ranking may predate leaderboard resolution. Only that thread can reuse its incomplete version.
        var currentVersions = dbContext.RankedMaps
            .Where(map => map.ContextId == contextId && map.ThreadId == threadId)
            .SelectMany(map => map.MapVersions)
            .Where(v => dbContext.PlayModes.Any(mode => mode.Id == v.PlayModeId && mode.Name == input.PlayMode));

        return dbContext.SongDifficulties
            .Where(x => x.Difficulty == input.Difficulty && x.GameMode.Name == input.Characteristic)
            .Where(x => x.BLLeaderboardId != null || currentVersions.Any(v => v.SongDifficultyId == x.Id));
    }

    private async Task<CreateResponse?> GetContextErrorAsync(ContextId contextId, CancellationToken token)
        => await dbContext.Contexts.Where(x => x.Id == contextId)
                .Select(x => (bool?)dbContext.ContextSyncs.Any(sync => sync.TargetContextId == x.Id))
                .SingleOrDefaultAsync(token) switch
            {
                null => new CreateResponse.ContextNotFound(),
                true => new CreateResponse.SyncTarget(),
                false => null
            };

    private Task<CreateResponse> ExecuteCreationAsync(
        ContextId contextId, MapRequestThreadId? threadId, PlayerId? playerId, PreparedDraft prepared,
        MapProposalId? replacedDraftId, CancellationToken token)
        => dbContext.Database.CreateExecutionStrategy().ExecuteAsync(
            (service: this, contextId, threadId, playerId, prepared, replacedDraftId),
            static (state, cancellationToken) => state.service.CreateCoreAsync(
                state.contextId, state.threadId, state.playerId, state.prepared, state.replacedDraftId,
                cancellationToken), token);

    private async Task<CreateResponse> CreateCoreAsync(
        ContextId contextId, MapRequestThreadId? threadId, PlayerId? playerId, PreparedDraft prepared,
        MapProposalId? replacedDraftId, CancellationToken token)
    {
        var committed = false;
        try
        {
            await using var transaction = await dbContext.Database
                .BeginTransactionAsync(IsolationLevel.Serializable, token);

            if (await GetContextErrorAsync(contextId, token) is { } contextError)
                return contextError;

            if (playerId is not null && !await dbContext.Players.AnyAsync(x => x.Id == playerId, token))
                return new CreateResponse.PlayerNotFound();

            var replacedDraft = dbContext.MapProposals.OfType<DraftProposal>()
                .Where(x => x.Id == replacedDraftId && x.AuthorId == playerId && x.ThreadId == threadId
                            && x.Thread.ContextId == contextId);

            if (replacedDraftId is not null && !await replacedDraft.AnyAsync(token))
                return new CreateResponse.DraftNotFound();

            if (threadId is { } existing && !await dbContext.MapRequestThreads
                    .AnyAsync(x => x.Id == existing
                                   && x.ContextId == contextId
                                   && (playerId == null
                                       ? x.IsLegacyImport
                                       : x.AuthorId == playerId
                                         || x.Proposals.Any(proposal =>
                                             proposal is SubmittedProposal
                                             || proposal is AcceptedProposal
                                             || proposal is ClosedProposal
                                             && ((ClosedProposal)proposal).SubmittedAt != null)), token))
                return new CreateResponse.ThreadNotFound();


            if (playerId is not null && await dbContext.MapProposals.OfType<DraftProposal>()
                    .CountAsync(x => x.AuthorId == playerId && x.Thread.ContextId == contextId
                                                            && (replacedDraftId == null || x.Id != replacedDraftId),
                        token)
                >= settings.Value.MaxDraftsPerPlayer)
                return new CreateResponse.LimitReached(settings.Value.MaxDraftsPerPlayer);

            var changeResult = prepared switch
            {
                PreparedDraft.Rank rank => await CreateRankChangeAsync(contextId, threadId, playerId, rank, token),
                PreparedDraft.Unrank unrank => await CreateUnrankChangeAsync(threadId!.Value, unrank.Reason, token)
            };
            if (!changeResult.TryGetValue(out var change, out var changeError)) return changeError;

            var now = timeProvider.GetUtcNow();
            var proposal = new DraftProposal
            {
                ThreadId = threadId.GetValueOrDefault(),
                Thread = threadId is null
                    ? new MapRequestThread
                    {
                        ContextId = contextId, AuthorId = playerId, CreatedAt = now, IsLegacyImport = playerId is null
                    }
                    : null!,
                AuthorId = playerId, CreatedAt = now, Change = change, Votes = [],
                Comment = prepared switch
                {
                    PreparedDraft.Rank rank => rank.Request.Comment,
                    PreparedDraft.Unrank => null
                }
            };
            dbContext.MapProposals.Add(proposal);

            // New difficulties have distinct temporary IDs in EF, while their CLR key properties are still zero.
            var errors = MapProposalService.GetConfigurationErrors(proposal, version => dbContext.Entry(version)
                .Property(x => x.SongDifficultyId).CurrentValue);

            if (errors.Count > 0)
                return new CreateResponse.ValidationFailure(errors);

            await dbContext.SaveChangesAsync(acceptAllChangesOnSuccess: false, token);

            if (replacedDraftId is not null && await replacedDraft.ExecuteDeleteAsync(token) != 1)
                return new CreateResponse.Conflict();

            await transaction.CommitAsync(token);

            dbContext.ChangeTracker.AcceptAllChanges();
            committed = true;

            if (replacedDraftId is { } removed)
                foreach (var entry in dbContext.ChangeTracker.Entries().Where(entry => entry.Entity switch
                         {
                             MapProposal tracked => tracked.Id == removed,
                             MapProposalChange change => change.ProposalId == removed,
                             MapProposalVersion version => version.ProposalId == removed,
                             MapProposalCategory category => category.ProposalId == removed,
                             MapProposalAchievement achievement => achievement.ProposalId == removed,
                             _ => false
                         }).ToArray())
                    entry.State = EntityState.Detached;

            return new CreateResponse.Success(proposal);
        }
        catch (Exception exception)
            when ((exception as PostgresException ??
                   exception.InnerException as PostgresException) is { SqlState: var sqlState }
                  && (sqlState is PostgresErrorCodes.UniqueViolation or PostgresErrorCodes.ForeignKeyViolation
                      || ExecutionStrategy.Current?.RetriesOnFailure is not true
                      && sqlState is PostgresErrorCodes.SerializationFailure or PostgresErrorCodes.DeadlockDetected))
        {
            return new CreateResponse.Conflict();
        }
        finally
        {
            if (!committed) DiscardDraftChanges();
        }
    }

    private async Task<Result<MapProposalChange, CreateResponse>> CreateRankChangeAsync(
        ContextId contextId, MapRequestThreadId? threadId, PlayerId? playerId, PreparedDraft.Rank prepared,
        CancellationToken token)
    {
        var request = prepared.Request;
        var resolvedVersions = prepared.Versions;
        List<KeyValuePair<string, string[]>> errors = [];
        var categoryIds = request.CategoryIds;
        var categories = await dbContext.Categories
            .Where(x => ((IEnumerable<CategoryId>)categoryIds).Contains(x.Id) && x.ContextId == contextId)
            .Select(x => new MapProposalCategory { CategoryId = x.Id, Name = x.Info.Name }).ToListAsync(token);
        var achievementIds = request.AchievementIds;
        var achievementQuery = dbContext.Achievements.Where(x => x.ContextId == contextId);
        if (!prepared.CanEditAchievements && playerId is not null)
            achievementQuery = achievementQuery.Where(AchievementMappers.VisibleTo(dbContext, playerId));
        var achievements = await achievementQuery.OfType<RankedMapListAchievement>()
            .Where(x => ((IEnumerable<AchievementId>)achievementIds).Contains(x.Id))
            .Select(x => new MapProposalAchievement { AchievementId = x.Id, Name = x.Info.Name })
            .ToListAsync(token);

        if (categories.Count != categoryIds.Length)
            errors.Add(new KeyValuePair<string, string[]>(nameof(request.CategoryIds),
                ["Each category must exist in the thread's context."]));

        if (achievements.Count != achievementIds.Length)
            errors.Add(new KeyValuePair<string, string[]>(nameof(request.AchievementIds),
                ["Each achievement must be a ranked-map-list achievement in the thread's context."]));

        if (errors.Count > 0)
            return Failure<MapProposalChange, CreateResponse>(new CreateResponse.ValidationFailure(errors));

        List<MapProposalVersion> versions = [];
        for (var index = 0; index < resolvedVersions.Length; index++)
        {
            var input = request.MapVersions[index];
            var gameMode = await dbContext.GameModes
                .SingleOrDefaultAsync(x => x.Name == input.Characteristic, token);

            var playMode = await dbContext.PlayModes.SingleOrDefaultAsync(x => x.Name == input.PlayMode, token);
            if (gameMode is null || playMode is null)
                return Failure<MapProposalChange, CreateResponse>(new CreateResponse.ValidationFailure([
                    new KeyValuePair<string, string[]>($"MapVersions[{index}]",
                        ["The characteristic and play mode must both be supported."])
                ]));

            var difficulty = resolvedVersions[index] switch
            {
                PreparedVersion.Stored(var id, var key) => await ReusableDifficulties(contextId, threadId, input)
                    .AsTracking().SingleOrDefaultAsync(x => x.Id == id && x.Song.BeatSaverKey == key, token),
                PreparedVersion.Fetched(var fetched) when fetched.GameMode.Id == gameMode.Id =>
                    (await songService.StageDifficultyAsync(fetched, token)).difficulty,
                PreparedVersion.Fetched => null
            };

            if (difficulty is null)
                return Failure<MapProposalChange, CreateResponse>(new CreateResponse.Conflict());

            if (versions.Any(x => ReferenceEquals(x.SongDifficulty, difficulty) && x.PlayModeId == playMode.Id))
                return Failure<MapProposalChange, CreateResponse>(new CreateResponse.ValidationFailure([
                    new KeyValuePair<string, string[]>($"MapVersions[{index}]",
                        ["The same song difficulty and play mode cannot appear twice."])
                ]));

            versions.Add(new MapProposalVersion
            {
                SongDifficulty = difficulty, PlayModeId = playMode.Id,
                PlayModeName = playMode.Name, Order = input.Order
            });
        }

        return Success<MapProposalChange, CreateResponse>(new MapProposalChange.Rank
        {
            Requirements = prepared.Requirements, Rating = prepared.Rating,
            MapVersions = versions, Categories = categories, Achievements = achievements
        });
    }

    private async Task<Result<MapProposalChange, CreateResponse>> CreateUnrankChangeAsync(
        MapRequestThreadId threadId, string reason, CancellationToken token)
    {
        var target = await dbContext.MapProposals.OfType<AcceptedProposal>()
            .Where(x => x.ThreadId == threadId && x.Thread.RankedMap != null)
            .OrderByDescending(x => x.AcceptedAt).ThenByDescending(x => x.Id)
            .Select(x => new { x.Id, IsRank = x.Change is MapProposalChange.Rank })
            .FirstOrDefaultAsync(token);

        return target is { IsRank: true }
            ? Success<MapProposalChange, CreateResponse>(new MapProposalChange.Unrank
                { TargetAcceptedProposalId = target.Id, Reason = reason })
            : Failure<MapProposalChange, CreateResponse>(new CreateResponse.TargetChanged());
    }

    private Task<Result<BeatMap, CreateResponse>> ResolveBeatMapAsync(SongReference song, CancellationToken token)
        => (song switch
            {
                SongReference.ByKey(var key) => beatSaverApi.GetBeatMapAsync(key, token),
                SongReference.ByHash(var hash) => beatSaverApi.GetBeatMapAsync(hash, token)
            })
            .MapError(CreateResponse (error) => error switch
            {
                BeatSaverApi.Error.RateLimitExceeded(var retryAfter) => new CreateResponse.RateLimited(retryAfter),
                BeatSaverApi.Error.Other(var message) => new CreateResponse.BeatSaverFailure(message),
                _ => throw new NotSupportedException($"Unhandled BeatSaver API error: {error}")
            })
            .Bind(beatMap => beatMap is null
                ? Failure<BeatMap, CreateResponse>(new CreateResponse.NotOnBeatSaver(song))
                : Success<BeatMap, CreateResponse>(beatMap));

    private static List<KeyValuePair<string, string[]>> GetInputErrors(CreateDraft.Rank request)
    {
        List<KeyValuePair<string, string[]>> errors = [];
        if (request.MapVersions.Length == 0)
            errors.Add(new KeyValuePair<string, string[]>(nameof(request.MapVersions),
                ["A draft must contain at least one map version."]));

        for (var index = 0; index < request.MapVersions.Length; index++)
        {
            var version = request.MapVersions[index];
            if (string.IsNullOrWhiteSpace(version.Characteristic)
                || string.IsNullOrWhiteSpace(version.PlayMode)
                || !Enum.IsDefined(version.Difficulty))
                errors.Add(new KeyValuePair<string, string[]>($"MapVersions[{index}]",
                    ["A characteristic, difficulty and play mode are required."]));
        }

        if (request.CategoryIds.Distinct().Count() != request.CategoryIds.Length)
            errors.Add(new KeyValuePair<string, string[]>(nameof(request.CategoryIds),
                ["Category IDs must be distinct."]));

        if (request.AchievementIds.Distinct().Count() != request.AchievementIds.Length)
            errors.Add(new KeyValuePair<string, string[]>(nameof(request.AchievementIds),
                ["Achievement IDs must be distinct."]));

        return errors;
    }

    private void DiscardDraftChanges()
    {
        // Creation starts with no pending changes, so only this operation's additions/backfills need undoing.
        var entries = dbContext.ChangeTracker.Entries().ToArray();
        var added = entries.Where(x => x.State == EntityState.Added).Select(x => x.Entity)
            .ToHashSet(ReferenceEqualityComparer.Instance);

        foreach (var song in entries.Select(x => x.Entity).OfType<Song>())
            if (song.SongDifficulties is { } difficulties)
                foreach (var difficulty in difficulties.Where(added.Contains).ToArray())
                    difficulties.Remove(difficulty);

        foreach (var thread in entries.Select(x => x.Entity).OfType<MapRequestThread>())
            if (thread.Proposals is { } proposals)
                foreach (var proposal in proposals.Where(added.Contains).ToArray())
                    proposals.Remove(proposal);

        foreach (var entry in entries)
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.State = EntityState.Detached;
                    break;
                case EntityState.Modified:
                    entry.CurrentValues.SetValues(entry.OriginalValues);
                    entry.State = EntityState.Unchanged;
                    break;
                case EntityState.Detached or EntityState.Unchanged or EntityState.Deleted:
                    break;
            }
    }
}