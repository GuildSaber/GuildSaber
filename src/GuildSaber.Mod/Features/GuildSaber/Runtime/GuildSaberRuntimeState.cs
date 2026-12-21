namespace GuildSaber.Mod.Features.GuildSaber.Runtime;

public abstract record GuildSaberRuntimeState
{
    public sealed record Loading(GuildSaberSnapshot? Previous = null) : GuildSaberRuntimeState;
    public sealed record AccountRequired(PlatformAccountId PlatformAccountId) : GuildSaberRuntimeState;
    public sealed record NoGuilds : GuildSaberRuntimeState;
    public sealed record Ready(GuildSaberSnapshot Snapshot) : GuildSaberRuntimeState;

    public sealed record Failed(string Message) : GuildSaberRuntimeState;
}