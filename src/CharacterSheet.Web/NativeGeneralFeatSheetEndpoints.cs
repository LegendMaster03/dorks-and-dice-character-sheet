using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Application.RulesCore;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Web;

public sealed record NativeGeneralFeatCommitRequest(long ExpectedRevision, string OpportunityId,
    string FeatId, string? AbilityAllocation = null, string? TrainingAllocation = null);

public static class NativeGeneralFeatSheetEndpoints
{
    public static void MapNativeGeneralFeatSheet(this WebApplication app)
    {
        app.MapGet("/api/characters/{characterId:guid}/build/general-feats", (Guid characterId,
            CharacterPresentationService presentation, INativeClassDecisionAuthority authority,
            ICharacterStateStore states, CancellationToken token) =>
            EvaluateAsync(characterId, null, presentation, authority, states, token));
        app.MapPost("/api/characters/{characterId:guid}/build/general-feats", (Guid characterId,
            NativeGeneralFeatCommitRequest request, CharacterPresentationService presentation,
            INativeClassDecisionAuthority authority, ICharacterStateStore states, CancellationToken token) =>
            EvaluateAsync(characterId, request, presentation, authority, states, token));
    }

    private static async Task<IResult> EvaluateAsync(Guid characterId, NativeGeneralFeatCommitRequest? request,
        CharacterPresentationService presentation, INativeClassDecisionAuthority authority,
        ICharacterStateStore states, CancellationToken token)
    {
        try
        {
            if (request is not null && (request.ExpectedRevision < 0 ||
                request.OpportunityId is not { Length: > 0 and <= 160 } ||
                request.FeatId is not { Length: > 0 and <= 160 } || request.AbilityAllocation?.Length > 80 ||
                request.TrainingAllocation?.Length > 482))
                return Error(400, "invalid_general_feat_selection");
            var saved = await presentation.GetAsync(characterId, token);
            if (saved.Status == CharacterPresentationAccessStatus.NotFoundOrNotOwned) return Error(404, "character_not_found");
            if (saved.Status == CharacterPresentationAccessStatus.Unauthenticated) return Error(401, "authentication_required");
            if (saved.DecisionPrimary is not { } primary ||
                primary.CharacterId != characterId || primary.RulesetId != "first-party-001" ||
                primary.TrainingProjection?["classDecisionTracks"] is not JsonArray { Count: > 0 } tracks ||
                tracks[0] is not JsonObject track ||
                track["classId"]?.GetValue<string>() is not { Length: > 0 } classId ||
                !Guid.TryParseExact(track["occurrenceId"]?.GetValue<string>(), "D", out var occurrence) ||
                track["classLevel"]?.GetValue<int>() is not int classLevel || classLevel is < 1 or > 20)
                return Error(409, "general_feat_history_unavailable");
            if (request is not null && request.ExpectedRevision != primary.CharacterRevision)
                return Error(409, "character_revision_changed");
            var selection = request is null ? null : new NativeGeneralFeatSelection(
                "earned-feat:" + Guid.NewGuid().ToString("D"), request.OpportunityId, request.FeatId, request.AbilityAllocation, request.TrainingAllocation);
            var context = new NativeClassDecisionContext(characterId, primary.CharacterRevision,
                primary.OriginRevision, primary.RulesetId, primary.Fingerprint, classId,
                occurrence, occurrence, classLevel, primary.Primary, new Dictionary<string, string>(), "project");
            var plan = await authority.PlanGeneralFeatAsync(context, selection, token);
            if (plan?["opportunities"] is not JsonArray available || plan["feats"] is not JsonArray feats)
                return Error(409, "general_feat_authority_unavailable");
            if (selection is null)
                return Results.Ok(new { revision = primary.CharacterRevision, opportunities = available, feats,
                    trainingOptions = plan["trainingOptions"] as JsonArray ?? new JsonArray() });
            if (plan["result"] is not JsonObject result) return Error(409, "general_feat_plan_unavailable");
            if (result["status"]?.GetValue<string>() != "ready-for-owner-commit")
                return Error(422, result["status"]?.GetValue<string>() ?? "general_feat_not_eligible");
            if (result["committed"]?.GetValue<bool>() != false || result["receipt"] is not JsonObject record ||
                record["eventId"]?.GetValue<string>() != selection.EventId ||
                record["opportunityId"]?.GetValue<string>() != selection.OpportunityId ||
                record["featId"]?.GetValue<string>() != selection.FeatId ||
                record["sourceOccurrenceId"]?.GetValue<string>() != CharacterEarnedFeatReceipt.GeneralSource ||
                record["acceptedRevision"]?.GetValue<long>() != primary.CharacterRevision + 1 ||
                record["abilityAllocation"]?.GetValue<string>() != selection.AbilityAllocation ||
                record["trainingAllocation"]?.GetValue<string>() != selection.TrainingAllocation)
                return Error(409, "general_feat_plan_mismatch");
            var receipt = new CharacterEarnedFeatReceipt(selection.EventId, characterId, Guid.NewGuid(),
                primary.CharacterRevision, primary.Fingerprint, selection.FeatId, selection.OpportunityId,
                CharacterEarnedFeatReceipt.GeneralSource, selection.AbilityAllocation, selection.TrainingAllocation);
            var root = await states.CommitVerifiedIntegerBatchAsync(characterId,
                new(primary.CharacterRevision, [selection.EventId], [], ExpectedOriginRevision: primary.OriginRevision,
                    EarnedFeat: receipt), DateTimeOffset.UtcNow, token);
            return root is null ? Error(404, "character_not_found") :
                Results.Ok(new { revision = root.MutationRevision, occurrenceId = receipt.AdvancementEntryId });
        }
        catch (RulesCoreGatewayException) { return Error(409, "general_feat_authority_unavailable"); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or JsonException or FormatException)
        { return Error(409, "general_feat_state_changed"); }
    }

    private static IResult Error(int status, string error) => Results.Json(new { error }, statusCode: status);
}
