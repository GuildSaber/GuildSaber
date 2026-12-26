namespace GuildSaber.Api.Features.Scores;

public sealed class ScoreImportSettings
{
    /// <summary>Allow map ranks to lag behind history imports. Live scores always update ranks immediately.</summary>
    public bool DeferHistoryRanks { get; set; }
}