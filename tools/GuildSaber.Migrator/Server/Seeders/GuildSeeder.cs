using System.Drawing;
using GuildSaber.Common.Result;
using GuildSaber.Common.StrongTypes;
using GuildSaber.Database.Contexts.Server;
using GuildSaber.Database.Models.Server.Guilds;
using Microsoft.EntityFrameworkCore;

namespace GuildSaber.Migrator.Server.Seeders;

public static class GuildSeeder
{
    private const int MinimumAccountAgeSeconds = (int)(30 * TimeSpan.SecondsPerDay);

    public static readonly Guild[] DefaultGuilds =
    [
        new()
        {
            Id = new GuildId(1),
            Info = GuildInfo.TryCreate(
                name: "Challenge Saber",
                smallName: "CS",
                description: "A Level based ranking with category support."
                             + "Come and fight for who’s the best in Vibro, Tech, Shitpost or Jumps!",
                color: Color.FromArgb(255, 166, 19, 111),
                createdAt: DateTimeOffset.UtcNow
            ).Unwrap(),
            Requirements = new GuildRequirements
            {
                RequireSubmission = false,
                AccountAgeUnix = MinimumAccountAgeSeconds
            },
            Status = Guild.EGuildStatus.Featured,
            DiscordInfo = new GuildDiscordInfo(null, null, null, null)
        },
        new()
        {
            Id = new GuildId(2),
            Info = GuildInfo.TryCreate(
                name: "Beat Saber Challenge Community",
                smallName: "BSCC",
                description: "The legacy of the challenge ranking, a higher mapping standard, a loving community."
                             + "Why waiting? Join-us!",
                color: Color.FromArgb(255, 255, 124, 0),
                createdAt: DateTimeOffset.UtcNow
            ).Unwrap(),
            Status = Guild.EGuildStatus.Featured,
            Requirements = new GuildRequirements
            {
                RequireSubmission = false,
                AccountAgeUnix = MinimumAccountAgeSeconds
            },
            DiscordInfo = new GuildDiscordInfo(null, null, null, null)
        }
    ];

    public static async Task SeedAsync(ServerDbContext dbContext, CancellationToken cancellationToken)
    {
        if (await dbContext.Guilds.AnyAsync(cancellationToken))
            return;

        dbContext.Guilds.AddRange(DefaultGuilds);
        await dbContext.SaveChangesAsync(cancellationToken);
    }
}