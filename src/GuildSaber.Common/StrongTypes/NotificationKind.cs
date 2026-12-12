namespace GuildSaber.Common.StrongTypes;

public enum NotificationKind : byte
{
    GuildApplicationAccepted = 1,
    GuildApplicationRefused = 2,
    GuildMemberKicked = 3,
    GuildMemberBanned = 4,
    GuildMemberUnbanned = 5
}