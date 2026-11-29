using Discord;
using Discord.Interactions;

namespace GuildSaber.DiscordBot.Core.TypeConverters;

public class PlayerIdComponentTypeConverter : ComponentTypeConverter<PlayerId>
{
    public override Task<TypeConverterResult> ReadAsync(
        IInteractionContext context, IComponentInteractionData option, IServiceProvider services)
        => Task.FromResult(TypeConverterResult.FromSuccess(new PlayerId(Convert.ToInt32(option.Value))));
}

public class PlayerIdTypeReader : TypeReader<PlayerId>
{
    public override Task<TypeConverterResult> ReadAsync(
        IInteractionContext context, string option, IServiceProvider services)
        => Task.FromResult(PlayerId.TryParse(option, out var playerId)
            ? TypeConverterResult.FromSuccess(playerId)
            : TypeConverterResult.FromError(InteractionCommandError.ConvertFailed, "Invalid PlayerId format."));
}