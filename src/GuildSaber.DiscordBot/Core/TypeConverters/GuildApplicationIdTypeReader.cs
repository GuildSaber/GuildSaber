using Discord;
using Discord.Interactions;

namespace GuildSaber.DiscordBot.Core.TypeConverters;

public class GuildApplicationIdTypeReader : TypeReader<GuildApplicationId>
{
    public override Task<TypeConverterResult> ReadAsync(
        IInteractionContext context, string option, IServiceProvider services)
        => Task.FromResult(GuildApplicationId.TryParse(option, out var id)
            ? TypeConverterResult.FromSuccess(id)
            : TypeConverterResult.FromError(InteractionCommandError.ConvertFailed, "Invalid guild application ID."));
}