using CSharpFunctionalExtensions;
using Discord;
using Discord.Interactions;
using GuildSaber.Api.Features.Guilds.Http;
using GuildSaber.Api.Features.Players.Http;
using GuildSaber.Api.Shared;
using GuildSaber.Common.Helpers;
using GuildSaber.Common.Result;
using GuildSaber.CSharpClient;
using GuildSaber.DiscordBot.Core.Extensions;
using GuildSaber.DiscordBot.Core.Handlers;
using Microsoft.Extensions.Caching.Hybrid;
using static GuildSaber.Api.Features.Guilds.Members.Http.MemberRequests;
using static GuildSaber.Api.Features.Guilds.Members.Http.MemberResponses;

namespace GuildSaber.DiscordBot.Commands.MemberTeam;

[CommandContextType(InteractionContextType.Guild)]
[PermissionHandler.RequirePermissionAttributeSlash(EPermission.MemberTeam | EPermission.GuildLeader, matchAny: true)]
public sealed class MemberTeamModuleSlash(IServiceProvider services, HybridCache cache)
    : InteractionModuleBase<SocketInteractionContext>
{
    private const int PageSize = 2;
    private const string BanRequiresLeader = "Only a guild leader can ban an applicant.";

    [SlashCommand("members", "Review pending applications to join this guild")]
    public Task MembersAsync() => ShowQueueAsync(1);

    [ComponentInteraction("members:*")]
    public Task PageAsync(int page) => ShowQueueAsync(page);

    [ComponentInteraction("members_accept:*,*")]
    public Task ConfirmAcceptanceAsync(GuildApplicationId applicationId, int page)
        => ShowQueueAsync(page, confirmAcceptance: applicationId);

    [ComponentInteraction("members_accept_confirm:*,*")]
    public Task AcceptAsync(GuildApplicationId applicationId, int page)
        => ShowQueueAsync(page, decision: (applicationId, new ReviewGuildApplication(Accept: true)));

    [ComponentInteraction("members_refuse:*,*,*")]
    public Task OpenRefusalAsync(GuildApplicationId applicationId, int page, PlayerId playerId)
        => RespondWithModalAsync<RefuseApplicationModal>($"members_refuse_submit:{applicationId},{page}",
            modifyModal: modal => modal.WithTitle($"Refuse application from #{playerId}?"));

    [ModalInteraction("members_refuse_submit:*,*")]
    public Task RefuseAsync(GuildApplicationId applicationId, int page, RefuseApplicationModal modal)
        => ShowQueueAsync(page, decision: (applicationId, new ReviewGuildApplication(Accept: false,
            Reason: string.IsNullOrWhiteSpace(modal.Reason) ? null : modal.Reason.Trim())));

    [ComponentInteraction("members_ban:*,*,*")]
    public async Task OpenBanAsync(GuildApplicationId applicationId, int page, PlayerId playerId)
    {
        if (!await CanBanApplicantsAsync())
        {
            await RespondAsync(BanRequiresLeader, ephemeral: true);
            return;
        }

        await RespondWithModalAsync<BanApplicantModal>($"members_ban_submit:{applicationId},{page},{playerId}",
            modifyModal: modal => modal.WithTitle($"Ban applicant #{playerId}?")
                .AddTextDisplay("Submit to refuse this application and block the player from joining or applying " +
                                "again until a guild leader lifts the ban."));
    }

    [ModalInteraction("members_ban_submit:*,*,*")]
    public Task BanApplicantAsync(
        GuildApplicationId applicationId, int page, PlayerId playerId, BanApplicantModal modal)
        => ShowQueueAsync(page, ban: (playerId, new ModerateMember.BanApplicant(applicationId,
            string.IsNullOrWhiteSpace(modal.Reason) ? null : modal.Reason.Trim())));

    private async ValueTask<bool> CanBanApplicantsAsync()
        => (await cache.GetUserPermissionsOnDiscordGuildsAsync(Context.User.DiscordId, services))
            .DiscordGuildPermissions.GetValueOrDefault(Context.Guild.DiscordId).HasFlag(EPermission.GuildLeader);

    private async Task ShowQueueAsync(
        int page, GuildApplicationId? confirmAcceptance = null,
        (GuildApplicationId Id, ReviewGuildApplication Request)? decision = null,
        (PlayerId Id, ModerateMember.BanApplicant Request)? ban = null)
    {
        await DeferAsync(ephemeral: true);
        ComponentBuilderV2 builder;
        try
        {
            using var client = GuildSaberClient.GetAuthenticatedClient(Context.User.DiscordId, services);
            var guild = await client.Guilds.GetByDiscordIdAsync(Context.Guild.DiscordId).Unwrap();
            builder = guild is not null
                ? await LoadQueueAsync(client, guild, Math.Max(1, page), confirmAcceptance, decision, ban)
                : new ComponentBuilderV2().WithTextDisplay("This Discord server is not linked to a guild.");
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException
                                                                            or RustExtensions.ErrorException)
        {
            builder = ApplicationQueueView.Unavailable(
                "Couldn't reach GuildSaber. Refresh to check which applications are still pending.");
        }

        var component = builder.Build();
        await ModifyOriginalResponseAsync(x =>
        {
            x.Flags = MessageFlags.ComponentsV2;
            x.Components = component;
            x.AllowedMentions = AllowedMentions.None;
        });
    }

    private async Task<ComponentBuilderV2> LoadQueueAsync(
        GuildSaberClient client, GuildResponses.Guild guild, int page, GuildApplicationId? confirmAcceptance,
        (GuildApplicationId Id, ReviewGuildApplication Request)? decision,
        (PlayerId Id, ModerateMember.BanApplicant Request)? ban)
    {
        var canBan = await CanBanApplicantsAsync();
        if (ban is { } target)
        {
            var result = canBan
                ? await client.Guilds.ModerateMemberAsync(guild.Id, target.Id, target.Request)
                : Failure(BanRequiresLeader);
            await ReportDecisionAsync(result, $"Banned applicant #{target.Id} from this guild.");
        }
        else if (decision is { } review)
        {
            var result = await client.Guilds.ReviewApplicationAsync(guild.Id, review.Id, review.Request);
            await ReportDecisionAsync(result, review.Request.Accept ? "Application accepted." : "Application refused.");
        }

        // A decision by another reviewer can remove the last page while this menu is open.
        var resultPage = await client.Guilds.GetApplicationsAsync(guild.Id, page, PageSize);
        if (resultPage.TryGetValue(out var current, out _) && current.Page > Math.Max(1, current.TotalPages))
            resultPage = await client.Guilds.GetApplicationsAsync(guild.Id, Math.Max(1, current.TotalPages), PageSize);

        if (!resultPage.TryGetValue(out var applications, out var error))
            return ApplicationQueueView.Unavailable(Format.Sanitize(error).Truncate(1800));

        var profiles = await Task.WhenAll(applications.Data.Select(x => GetProfileAsync(client, x.PlayerId)));
        return ApplicationQueueView.BuildComponent(applications, profiles, confirmAcceptance,
            guild.Requirements.RequireSubmission, canBan);
    }

    private Task ReportDecisionAsync(Result result, string success)
        => FollowupAsync(result.IsFailure ? Format.Sanitize(result.Error).Truncate(1800) : success,
            ephemeral: true, allowedMentions: AllowedMentions.None);

    private static async Task<PlayerResponses.Player?> GetProfileAsync(GuildSaberClient client, PlayerId playerId)
    {
        try
        {
            return (await client.Players.GetByIdAsync(playerId)).GetValueOrDefault();
        }
        catch (Exception exception) when (exception is HttpRequestException or OperationCanceledException)
        {
            // A missing profile link must not prevent staff from reviewing the application.
            return null;
        }
    }
}

public class RefuseApplicationModal : IModal
{
    public string Title => "Refuse application";

    [InputLabel("Reason for refusal (optional)", "The applicant will see this in their GuildSaber inbox.")]
    [ModalTextInput("reason", TextInputStyle.Paragraph, maxLength: 1000)]
    [RequiredInput(false)]
    public string? Reason { get; set; }
}

public class BanApplicantModal : IModal
{
    public string Title => "Ban applicant";

    [InputLabel("Reason for ban (optional)", "The applicant will see this in their GuildSaber inbox.")]
    [ModalTextInput("reason", TextInputStyle.Paragraph, maxLength: 1000)]
    [RequiredInput(false)]
    public string? Reason { get; set; }
}

file static class ApplicationQueueView
{
    public static ComponentBuilderV2 Unavailable(string message)
        => new ComponentBuilderV2().WithTextDisplay(message)
            .WithActionRow(row => row.WithButton("Refresh", "members:1", ButtonStyle.Secondary));

    public static ComponentBuilderV2 BuildComponent(
        PagedList<GuildApplication> applications, PlayerResponses.Player?[] profiles,
        GuildApplicationId? confirmAcceptance, bool requireSubmission, bool canBan)
    {
        if (!requireSubmission && applications.TotalCount == 0)
            return new ComponentBuilderV2().WithTextDisplay("This guild doesn't require applications to join.");

        var page = applications.Page;
        var builder = new ComponentBuilderV2().WithTextDisplay("### Membership applications");
        if (!requireSubmission)
            builder.WithTextDisplay("New members can join without applying. These earlier requests still need review.");

        if (confirmAcceptance is { } id)
        {
            if (applications.Data.FirstOrDefault(x => x.Id == id) is { } applicant)
                return builder.WithContainer(container => container
                    .WithTextDisplay($"Accept {Applicant(applicant)} into this guild?\n" +
                                     "They will receive the decision in their GuildSaber inbox.")
                    .WithActionRow(row => row.WithButton("Cancel", $"members:{page}", ButtonStyle.Secondary)
                        .WithButton("Accept application", $"members_accept_confirm:{id},{page}", ButtonStyle.Success)));

            builder.WithTextDisplay("The queue changed. Check the current applications before continuing.");
        }

        if (applications.Data.Length == 0)
            builder.WithTextDisplay("No pending applications.");
        else
            builder.WithTextDisplay($"**{applications.TotalCount} pending** · Oldest first\n" +
                                    "-# Applicants receive decisions in their GuildSaber inbox.");

        foreach (var (application, profile) in applications.Data.Zip(profiles))
            builder.WithContainer(BuildApplication(application, profile, page, canBan));

        if (applications.TotalPages > 1)
            builder.WithTextDisplay($"-# Page {page}/{applications.TotalPages}");

        return builder.WithActionRow(row =>
        {
            if (applications.TotalPages > 1)
                row.WithButton("Previous", $"members:{page - 1}", disabled: !applications.HasPreviousPage)
                    .WithButton("Next", $"members:{page + 1}", disabled: !applications.HasNextPage);

            row.WithButton("Refresh", $"members:{page}", ButtonStyle.Secondary);
        });
    }

    private static ContainerBuilder BuildApplication(GuildApplication application, PlayerResponses.Player? profile,
                                                     int page, bool canBan)
    {
        var card = new ContainerBuilder().WithTextDisplay(
            $"### {Applicant(application)}\n-# Applied <t:{application.SubmittedAt.ToUnixTimeSeconds()}:R>");
        if (!string.IsNullOrWhiteSpace(application.Introduction))
        {
            // Keep applicant-supplied links and mentions literal, even if the introduction contains a code fence.
            var introduction = application.Introduction.Replace("``", "`\u200B`");
            card.WithTextDisplay($"```\n{introduction}\n```");
        }

        return card.WithActionRow(row =>
        {
            row.WithButton("Accept", $"members_accept:{application.Id},{page}", ButtonStyle.Success)
                .WithButton("Refuse", $"members_refuse:{application.Id},{page},{application.PlayerId}",
                    ButtonStyle.Danger);
            if (canBan)
                row.WithButton("Ban applicant", $"members_ban:{application.Id},{page},{application.PlayerId}",
                    ButtonStyle.Danger);
            if (profile?.PlayerLinkedAccounts is { } accounts
                && accounts is { SteamId: not null } or { MetaPCId: not null } or { BLNativeId: not null })
                row.WithButton("BeatLeader profile", style: ButtonStyle.Link,
                    url: $"https://beatleader.com/u/{accounts.BeatLeaderId}");
        });
    }

    private static string Applicant(GuildApplication application)
        => $"{Format.Code(application.PlayerName.ReplaceLineEndings(" ").Replace('`', '\'').Truncate(96))} " +
           $"(#{application.PlayerId})";
}