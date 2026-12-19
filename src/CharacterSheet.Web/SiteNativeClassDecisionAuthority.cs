using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Application.RulesCore;
using CharacterSheet.Application.Site;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Web;

/// <summary>Loads the owner-held advancement history for the existing delegated
/// Rules Core gateway. No browser endpoint accepts this server-only context.</summary>
public sealed class SiteNativeClassDecisionAuthority(ISiteCharacterAccessGateway access,
    IHttpContextAccessor httpContextAccessor, ICharacterStateStore states,
    ICharacterAuthorizedOriginStore origins, INativeRulesCoreGateway core) : INativeClassDecisionAuthority
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    public Task<JsonNode?> ResolveAsync(NativeClassDecisionContext context, CancellationToken token) =>
        ResolveCoreAsync(context, false, null, token);

    public Task<JsonNode?> PlanGeneralFeatAsync(NativeClassDecisionContext context,
        NativeGeneralFeatSelection? selection, CancellationToken token) =>
        ResolveCoreAsync(context, true, selection, token);

    private async Task<JsonNode?> ResolveCoreAsync(NativeClassDecisionContext context,
        bool planFeat, NativeGeneralFeatSelection? selection, CancellationToken token)
    {
        var http = httpContextAccessor.HttpContext;
        var site = http is null ? null : HostedToolAuthenticationMiddleware.GetAuthenticationContext(http);
        if (site?.ToolSlug != "character-sheet" || site.SiteMode != "dorks-and-dice" ||
            !Guid.TryParse(site.User?.Id, out var actorId) || actorId == Guid.Empty ||
            context.CharacterId == Guid.Empty || context.RulesetId != "first-party-001" ||
            context.Primary.ValueKind != JsonValueKind.Object ||
            context.Primary.GetProperty("rulesetId").GetString() != context.RulesetId ||
            context.Primary.GetProperty("fingerprint").GetString() != context.Fingerprint)
            return null;
        var authorization = await access.GetAuthorizedCharacterAsync(context.CharacterId, token);
        if (authorization.Status != SiteCharacterAccessStatus.Authorized ||
            authorization.Character?.CharacterId != context.CharacterId ||
            !authorization.Character.AllowsOrdinaryEditingByLifecycle) return null;
        var metadata = await core.GetNativeRulesetAsync(token);
        if (metadata["contractVersion"]?.GetValue<int>() != 1 ||
            metadata["rulesetId"]?.GetValue<string>() != context.RulesetId ||
            metadata["capabilities"]?["verifiedClassDecisionPlanning"]?.GetValue<string>() != "owner-revision-v1" ||
            metadata["fingerprint"]?.GetValue<string>() != context.Fingerprint) return null;
        var root = await states.GetAsync(context.CharacterId, token);
        var origin = await origins.GetAsync(context.CharacterId, token);
        if (root is null || root.MutationRevision != context.CharacterRevision ||
            (origin?.Revision ?? 0) != context.OriginRevision) return null;
        var accepted = await states.GetVerifiedEventIdsAsync(context.CharacterId, token);
        var receipts = await states.GetEarnedClassLevelReceiptsAsync(context.CharacterId, token);
        var history = NativeClassDecisionHistoryReader.Read(context, receipts, accepted);
        if (history is null) return null;
        var supportsFeats = metadata["capabilities"]?["verifiedGeneralFeatPlanning"]?.GetValue<string>() == "owner-revision-v1";
        if (planFeat && !supportsFeats) return null;
        object? featHistory = null;
        var otherClassHistories = new List<object>();
        if (supportsFeats)
        {
            var earned = await states.GetEarnedFeatReceiptsAsync(context.CharacterId, token);
            if (earned.Any(r => !accepted.Contains(r.EventId, StringComparer.Ordinal) ||
                    r.ExpectedRevision >= context.CharacterRevision ||
                    !root.AdvancementEntries.Any(e => e.Id == r.AdvancementEntryId &&
                      e.Kind == CharacterAdvancementKind.Feat && e.RuleConceptKey == r.FeatId)))
                return null;
            if (planFeat || earned.Count > 0)
            {
                featHistory = new {
                    receipts = earned.Select(r => new { r.EventId, r.FeatId, r.OpportunityId,
                        r.SourceOccurrenceId, AcceptedRevision = r.ExpectedRevision + 1, r.AbilityAllocation, r.TrainingAllocation }).ToArray(),
                    acceptedEventIds = earned.Select(r => r.EventId).ToArray()
                };
                foreach (var entry in root.AdvancementEntries.Where(e =>
                             e.Kind == CharacterAdvancementKind.Class && e.Id != context.ProposedOccurrenceId))
                {
                    if (entry.Level is not (>= 1 and <= 20)) return null;
                    var other = NativeClassDecisionHistoryReader.Read(context with {
                        ClassId = entry.RuleConceptKey, ExistingOccurrenceId = entry.Id,
                        ProposedOccurrenceId = entry.Id, TargetLevel = entry.Level.Value, Operation = "project" }, receipts, accepted);
                    if (other is null) return null;
                    otherClassHistories.Add(new { ClassId = entry.RuleConceptKey,
                        OccurrenceId = entry.Id, ClassLevel = entry.Level.Value, History = other });
                }
            }
        }
        var request = JsonSerializer.SerializeToElement(new {
            actorId, context.CharacterId, context.CharacterRevision, context.OriginRevision,
            context.RulesetId, context.Fingerprint, context.ClassId, context.ExistingOccurrenceId,
            context.ProposedOccurrenceId, context.TargetLevel, context.Selections, context.Primary,
            history, context.Operation, context.ResourceAction,
            OtherClassHistories = otherClassHistories.Count > 0 ? otherClassHistories : null,
            GeneralFeatHistory = planFeat ? null : featHistory
        }, Wire);
        var response = planFeat
            ? await core.PlanVerifiedGeneralFeatAsync(JsonSerializer.SerializeToElement(
                new { Character = request, History = featHistory, Selection = selection }, Wire), token)
            : await core.PlanVerifiedNativeClassDecisionAsync(request, token);
        if (response["contractVersion"]?.GetValue<int>() != 1 ||
            response["rulesetId"]?.GetValue<string>() != context.RulesetId ||
            response["fingerprint"]?.GetValue<string>() != context.Fingerprint ||
            response["characterId"]?.GetValue<string>() != context.CharacterId.ToString("D") ||
            response["committed"]?.GetValue<bool>() != false ||
            (planFeat
                ? response["opportunities"] is not JsonArray ||
                  response["characterRevision"]?.GetValue<long>() != context.CharacterRevision ||
                  response["originRevision"]?.GetValue<long>() != context.OriginRevision
                : response["result"] is not JsonObject result ||
                  result["status"]?.GetValue<string>() is not { Length: > 0 }))
            return null;
        // Recheck both revisions after all external calls. The eventual
        // commit also checks these revisions under the existing root lock.
        var latest = await states.GetAsync(context.CharacterId, token);
        var latestOrigin = await origins.GetAsync(context.CharacterId, token);
        return latest?.MutationRevision == context.CharacterRevision &&
            (latestOrigin?.Revision ?? 0) == context.OriginRevision ? response : null;
    }
}
