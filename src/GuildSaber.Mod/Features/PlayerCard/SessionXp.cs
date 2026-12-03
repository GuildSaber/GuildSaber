using System;
using System.Collections.Generic;
using System.Linq;
using GuildSaber.CSharpClient.Routes.Guilds.Members.AchievementStats;
using GuildSaber.Mod.Features.GuildSaber;
using GuildSaber.Mod.Features.GuildSaber.Runtime;
using static GuildSaber.Api.Features.Guilds.Members.AchievementStats.Http.AchievementStatResponses;

namespace GuildSaber.Mod.Features.PlayerCard;

public readonly record struct PlayerCardXpChange
{
    internal PlayerCardXpChange(double session, float latest) => (Session, Latest) = (session, latest);

    public double Session { get; }
    public float Latest { get; }

    internal (float Filled, float Latest, float? SessionStart) GetFill(CheckpointXpRange range)
    {
        var latest = Math.Min(Latest, range.Progress) / range.Range;
        var sessionStart = (range.Current - Session - range.Start) / range.Range;
        return (range.Fraction - latest, latest, sessionStart is >= 0 and <= 1 ? (float)sessionStart : null);
    }
}

internal sealed class PlayerCardSessionXp
{
    private readonly Dictionary<PlayerCardXpBalanceKey, (Xp? Current, PlayerCardXpChange Change)> _balances = [];

    public PlayerCardXpChange Displayed { get; private set; }

    public void Observe(GuildSaberServer server, GuildSaberSnapshot snapshot)
    {
        var key = new PlayerCardXpBalanceKey(server.Environment, snapshot.PlayerId, snapshot.CurrentContextId, null)
            { CustomApiUrl = server.CustomApiUrl };
        var threshold = (snapshot.AchievementProgress.MainLine?.Next as CheckpointProgress.Visible)?.Requirement
            as RequirementProgress.XpThreshold;
        var stats = snapshot.ContextStats;
        var categories = stats.CategoryXp?.ToDictionary(x => x.CategoryId, x => x.Xp);

        if (threshold is not { RequiredXpCategoryId: null })
            Observe(key, stats.ContextXp.GetValueOrDefault());

        foreach (var category in snapshot.CurrentGuildExtended.Categories)
            if (category.ContextId == key.ContextId && category.Id != threshold?.RequiredXpCategoryId)
                Observe(key with { CategoryId = category.Id }, categories?.GetValueOrDefault(category.Id) ?? default);

        // The progress and stats endpoints can straddle a recalculation. Use the displayed balance for its bar.
        Displayed = threshold is null
            ? default
            : Observe(key with { CategoryId = threshold.RequiredXpCategoryId }, threshold.CurrentXp);
    }

    private PlayerCardXpChange Observe(PlayerCardXpBalanceKey key, Xp current)
    {
        _balances.TryGetValue(key, out var previous);
        if (previous.Current == current) return previous.Change;

        var delta = previous.Current is { } balance ? (double)current - balance : 0;
        var change = new PlayerCardXpChange(previous.Change.Session + delta, (float)Math.Max(0, delta));
        _balances[key] = (current, change);
        return change;
    }

    public void Reset()
    {
        foreach (var key in _balances.Keys.ToArray())
            _balances[key] = (_balances[key].Current, default);

        Displayed = default;
    }

    public List<PlayerCardSavedXp> Save() =>
    [
        .. _balances
            .Where(entry => entry.Value.Change.Session != 0)
            .Select(entry => new PlayerCardSavedXp(entry.Key, entry.Value.Change.Session))
    ];

    public void Restore(List<PlayerCardSavedXp> saved)
    {
        _balances.Clear();
        Displayed = default;
        foreach (var (key, change) in saved)
        {
            if (!double.IsFinite(change)) continue;

            var server = key.Environment == ApiEnv.Custom
                ? GuildSaberServer.ParseCustom(key.CustomApiUrl)
                : GuildSaberServer.Preset(key.Environment);
            if (server is null) continue;

            var balance = key with { CustomApiUrl = server.CustomApiUrl };
            _balances[balance] = (null,
                new PlayerCardXpChange(_balances.GetValueOrDefault(balance).Change.Session + change, 0));
        }
    }
}

public record struct PlayerCardXpBalanceKey(
    ApiEnv Environment,
    PlayerId PlayerId,
    ContextId ContextId,
    CategoryId? CategoryId)
{
    public string? CustomApiUrl { get; set; }
}

public record struct PlayerCardSavedXp(PlayerCardXpBalanceKey Balance, double Change);