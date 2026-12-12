using System.Globalization;
using Discord;
using Discord.Interactions;
using GuildSaber.Api.Features.Guilds.Http;
using GuildSaber.DiscordBot.Core.Extensions;
using Microsoft.Extensions.Caching.Hybrid;
using static GuildSaber.Api.Features.Guilds.Http.GuildResponses;

namespace GuildSaber.DiscordBot.Commands.GuildLeader;

public partial class GuildLeaderModuleSlash
{
    private sealed record AdmissionEditor(GuildId GuildId, GuildRequirements Original, GuildRequirements Draft);

    private string AdmissionKey(string session) => $"GuildAdmission_{Context.Guild.Id}_{Context.User.Id}_{session}";

    [ComponentInteraction("guild_admission")]
    public async Task OpenAdmissionAsync()
    {
        if (!Context.Interaction.HasResponded) await DeferAsync(ephemeral: true);
        var result = await Client.Value.Guilds.GetByDiscordIdAsync(Context.Guild.DiscordId);
        if (!result.TryGetValue(out var current, out var error))
        {
            await FollowupAsync(error, ephemeral: true, allowedMentions: AllowedMentions.None);
            return;
        }

        var guild = current.ValueOrGuildMissingException();
        await ShowAdmissionAsync(new AdmissionEditor(guild.Id, guild.Requirements, guild.Requirements));
    }

    [ComponentInteraction("guild_admission_toggle:*")]
    public async Task ToggleAdmissionAsync(string session)
    {
        if (await GetAdmissionEditorAsync(session) is not { } editor) return;
        var draft = editor.Draft with { RequireSubmission = !editor.Draft.RequireSubmission };
        await ShowAdmissionAsync(editor with { Draft = draft });
    }

    [ComponentInteraction("guild_admission_rank:*")]
    public async Task OpenAdmissionRankAsync(string session)
    {
        if (await GetAdmissionEditorAsync(session, openModal: true) is not { } editor) return;
        var rules = editor.Draft;
        await RespondWithModalAsync($"guild_admission_rank_edit:{session}", new AdmissionRankModal
        {
            BestRank = rules.MaxRank.ToString(), WorstRank = rules.MinRank.ToString(),
            MinPP = rules.MinPP.ToString(), MaxPP = rules.MaxPP.ToString()
        });
    }

    [ModalInteraction("guild_admission_rank_edit:*")]
    public async Task EditAdmissionRankAsync(string session, AdmissionRankModal modal)
    {
        if (await GetAdmissionEditorAsync(session) is not { } editor) return;
        if (!TryReadLimit(modal.BestRank, out var best) || !TryReadLimit(modal.WorstRank, out var worst) ||
            !TryReadLimit(modal.MinPP, out var minPP) || !TryReadLimit(modal.MaxPP, out var maxPP))
        {
            await FollowupAsync("Use whole numbers without # or commas. Leave a field blank to clear its limit.",
                ephemeral: true);
            return;
        }

        var draft = editor.Draft with { MaxRank = best, MinRank = worst, MinPP = minPP, MaxPP = maxPP };
        await UpdateAdmissionDraftAsync(editor, draft);
    }

    [ComponentInteraction("guild_admission_activity:*")]
    public async Task OpenAdmissionActivityAsync(string session)
    {
        if (await GetAdmissionEditorAsync(session, openModal: true) is not { } editor) return;
        var rules = editor.Draft;
        await RespondWithModalAsync($"guild_admission_activity_edit:{session}", new AdmissionActivityModal
        {
            MinPlayCount = rules.MinPlayCount.ToString(),
            MinDays = rules.MinimumDays ?? ""
        });
    }

    [ModalInteraction("guild_admission_activity_edit:*")]
    public async Task EditAdmissionActivityAsync(string session, AdmissionActivityModal modal)
    {
        if (await GetAdmissionEditorAsync(session) is not { } editor) return;
        if (!TryReadLimit(modal.MinPlayCount, out var plays))
        {
            await FollowupAsync("Enter a whole number of plays or leave the field blank.", ephemeral: true);
            return;
        }

        int? seconds = null;
        if (!string.IsNullOrWhiteSpace(modal.MinDays))
        {
            if (!decimal.TryParse(modal.MinDays.Trim(), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture,
                    out var days) || days > int.MaxValue / (decimal)TimeSpan.SecondsPerDay)
            {
                await FollowupAsync("Enter up to 24,855 days or leave the field blank.", ephemeral: true);
                return;
            }

            seconds = (int)decimal.Round(days * TimeSpan.SecondsPerDay);
        }

        var draft = editor.Draft with { MinPlayCount = plays, AccountAgeUnix = seconds };
        await UpdateAdmissionDraftAsync(editor, draft);
    }

    private static bool TryReadLimit(string? text, out int? limit)
    {
        limit = null;
        if (string.IsNullOrWhiteSpace(text)) return true;
        if (!int.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var value)) return false;
        limit = value;
        return true;
    }

    private async Task UpdateAdmissionDraftAsync(AdmissionEditor editor, GuildRequirements draft)
    {
        var messages = draft.GetValidationErrors().SelectMany(error => error.Value).ToArray();
        if (messages.Length > 0)
        {
            await FollowupAsync(string.Join("\n", messages), ephemeral: true);
            return;
        }

        await ShowAdmissionAsync(editor with { Draft = draft });
    }

    [ComponentInteraction("guild_admission_save:*")]
    public async Task SaveAdmissionAsync(string session)
    {
        if (await GetAdmissionEditorAsync(session) is not { } editor) return;
        var request = new GuildRequests.SetGuildAdmission(editor.Original, editor.Draft);
        var result = await Client.Value.Guilds.SetAdmissionAsync(editor.GuildId, request);
        await Cache.RemoveAsync(AdmissionKey(session));
        if (result.IsFailure)
        {
            await OpenAdmissionAsync();
            await FollowupAsync(result.Error, ephemeral: true, allowedMentions: AllowedMentions.None);
            return;
        }

        await Cache.InvalidateGuildExtendedAsync(editor.GuildId);
        await GuildMenuAsync();
        await FollowupAsync("Admission settings saved.", ephemeral: true);
    }

    private async ValueTask<AdmissionEditor?> GetAdmissionEditorAsync(string session, bool openModal = false)
    {
        if (!openModal) await DeferAsync(ephemeral: true);
        var editor = await Cache.GetOrCreateAsync<AdmissionEditor?>(AdmissionKey(session),
            static _ => ValueTask.FromResult<AdmissionEditor?>(null));
        if (editor is not null && editor.GuildId == await GetGuildIdAsync()) return editor;

        await OpenAdmissionAsync();
        await FollowupAsync("This editor expired. Review the current rules and try again.", ephemeral: true);
        return null;
    }

    private async Task ShowAdmissionAsync(AdmissionEditor editor)
    {
        // Each Save button refers to exactly the draft displayed beside it.
        var session = Context.Interaction.Id.ToString();
        await Cache.SetAsync(AdmissionKey(session), editor, new HybridCacheEntryOptions
        {
            Expiration = TimeSpan.FromMinutes(20), LocalCacheExpiration = TimeSpan.FromMinutes(20)
        });
        var components = AdmissionView.Build(session, editor.Draft, editor.Original != editor.Draft).Build();
        await ModifyOriginalResponseAsync(x =>
        {
            x.Flags = MessageFlags.ComponentsV2;
            x.Components = components;
            x.AllowedMentions = AllowedMentions.None;
        });
    }
}

public class AdmissionRankModal : IModal
{
    public string Title => "BeatLeader rank and PP";

    [InputLabel("Best rank allowed", "Rank 1 is best. Leave any field blank to remove its limit.")]
    [ModalTextInput("best_rank", maxLength: 10)]
    [RequiredInput(false)]
    public string? BestRank { get; set; }

    [InputLabel("Worst rank allowed", "Enter 1000 to accept only players in the top 1000.")]
    [ModalTextInput("worst_rank", maxLength: 10)]
    [RequiredInput(false)]
    public string? WorstRank { get; set; }

    [InputLabel("Minimum PP")]
    [ModalTextInput("min_pp", maxLength: 10)]
    [RequiredInput(false)]
    public string? MinPP { get; set; }

    [InputLabel("Maximum PP")]
    [ModalTextInput("max_pp", maxLength: 10)]
    [RequiredInput(false)]
    public string? MaxPP { get; set; }
}

public class AdmissionActivityModal : IModal
{
    public string Title => "BeatLeader activity";

    [InputLabel("Minimum plays", "Total plays on BeatLeader. Leave any field blank to remove its limit.")]
    [ModalTextInput("plays", maxLength: 10)]
    [RequiredInput(false)]
    public string? MinPlayCount { get; set; }

    [InputLabel("Minimum account age in days", "Measured from the player's first BeatLeader score.")]
    [ModalTextInput("days", maxLength: 12)]
    [RequiredInput(false)]
    public string? MinDays { get; set; }
}