using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Application.RulesCore;

namespace CharacterSheet.Application.Characters;

/// <summary>
/// Detached plan result. Ready means the independently verified native
/// response is usable as transaction input at these exact revisions, not
/// that a grant has been committed. Consumers must recheck under their lock.
/// </summary>
public sealed record LifeExperienceNativePlan(bool Ready, string Status,
    long CharacterRevision, long? OriginRevision, JsonNode? NativeResponse = null,
    VerifiedLifeExperienceGrantPlan? GrantPlan = null);

/// <summary>
/// Internal integration boundary for A (training), B (acquisition) and D
/// (scoped checks). The native host must install independent providers.
/// This class neither manufactures their evidence nor persists their results.
/// </summary>
public sealed class CharacterLifeExperienceNativePlans(
    CharacterLifeExperienceDraftService drafts, ICharacterAuthorizedOriginStore origins,
    INativeRulesCoreGateway rules)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public Task<LifeExperienceNativePlan> VerifyPlanAsync(Guid characterId, long expectedCharacterRevision,
        CancellationToken cancellationToken = default) =>
        ResolveAsync(characterId, expectedCharacterRevision, "plan", null, null, cancellationToken);

    // Establishment passes its explicit expected Origin revision. Zero means
    // there is no committed Origin; it is not a claim that an Origin exists.
    public Task<LifeExperienceNativePlan> VerifyPlanAsync(Guid characterId, long expectedCharacterRevision,
        long expectedOriginRevision, CancellationToken cancellationToken = default) =>
        ResolveAsync(characterId, expectedCharacterRevision, "plan", null, expectedOriginRevision, cancellationToken);

    public Task<LifeExperienceNativePlan> ResolveTrainingAsync(Guid characterId, long expectedCharacterRevision,
        CancellationToken cancellationToken = default) =>
        ResolveAsync(characterId, expectedCharacterRevision, "training", null, null, cancellationToken);

    public Task<LifeExperienceNativePlan> ResolveScopedCheckAsync(Guid characterId, long expectedCharacterRevision,
        string checkEventId, CancellationToken cancellationToken = default) =>
        ResolveAsync(characterId, expectedCharacterRevision, "check", checkEventId, null, cancellationToken);

    private async Task<LifeExperienceNativePlan> ResolveAsync(Guid characterId, long revision,
        string operation, string? checkEventId, long? expectedOriginRevision, CancellationToken cancellationToken)
    {
        LifeExperienceNativePlan Block(string status, long? originRevision = null, JsonNode? evidence = null) =>
            new(false, status, revision, originRevision, evidence);
        var loaded = await drafts.GetAsync(characterId, cancellationToken);
        if (loaded.Status != LifeExperienceDraftStatus.Ready || loaded.Draft is not { } draft)
            return Block("life-experience-draft-unavailable");
        if (draft.Revision != revision) return Block("character-revision-conflict");
        if (draft.ReadOnly && operation == "plan") return Block("character-read-only");
        if (draft.RulesetId is null || draft.Fingerprint is null ||
            draft.Proposal.UpbringingId is null || draft.Proposal.BackgroundId is null)
            return Block("life-experience-draft-incomplete");
        if (operation == "check" && (string.IsNullOrWhiteSpace(checkEventId) || checkEventId.Length > 200))
            return Block("invalid-check-event");
        var origin = await origins.GetAsync(characterId, cancellationToken);
        var originRevision = origin?.Revision ?? 0;
        if (expectedOriginRevision.HasValue && expectedOriginRevision.Value != originRevision)
            return Block("origin-revision-conflict", originRevision);
        if (operation != "plan" && originRevision < 1) return Block("authorized-origin-required");
        if (origin is not null && (origin.CharacterId != characterId || originRevision < 1 ||
            origin.RulesetId != draft.RulesetId || origin.Fingerprint != draft.Fingerprint))
            return Block("origin-rules-conflict", originRevision);
        try
        {
            JsonNode response;
            if (operation == "plan")
            {
                if (draft.UpbringingSelectionId is not Guid upbringing || upbringing == Guid.Empty ||
                    draft.BackgroundSelectionId is not Guid background || background == Guid.Empty ||
                    upbringing == background || !CharacterLifeExperienceDraftService.ValidProposal(draft.Proposal))
                    return Block("life-experience-source-authority-unavailable", originRevision);
                response = await rules.VerifyNativeLifeExperiencePlanAsync(JsonSerializer.SerializeToElement(new
                {
                    characterId, originRevision = originRevision, characterRevision = revision,
                    draft.RulesetId, draft.Fingerprint, proposal = draft.Proposal,
                    acquisition = true,
                    savedSources = new { upbringingSelectionId = upbringing, backgroundSelectionId = background }
                }, JsonOptions), cancellationToken);
            }
            else if (operation == "training")
                response = await rules.ResolveNativeCharacterTrainingAsync(JsonSerializer.SerializeToElement(new
                {
                    characterId, originRevision = originRevision, characterRevision = revision,
                    draft.RulesetId, draft.Fingerprint
                }, JsonOptions), cancellationToken);
            else
                response = await rules.ResolveNativeScopedLifeExperienceCheckAsync(JsonSerializer.SerializeToElement(new
                {
                    characterId, originRevision = originRevision, draft.RulesetId, draft.Fingerprint, checkEventId
                }, JsonOptions), cancellationToken);

            // Recheck even rejected plans: a stale diagnostic must not be
            // attached to a different saved character configuration.
            var reloaded = await drafts.GetAsync(characterId, cancellationToken);
            var currentOrigin = await origins.GetAsync(characterId, cancellationToken);
            if (reloaded.Status != LifeExperienceDraftStatus.Ready || reloaded.Draft?.Revision != revision ||
                (currentOrigin?.Revision ?? 0) != originRevision ||
                (currentOrigin is not null && (currentOrigin.Fingerprint != draft.Fingerprint ||
                    currentOrigin.RulesetId != draft.RulesetId)))
                return Block("character-revision-conflict", originRevision);
            // A rejected response remains useful diagnostic evidence but is
            // never a successful plan, even if it contains candidate grants.
            if (response is not JsonObject result || result["hostRejected"]?.ToJsonString() == "true")
                return Block("native-authority-rejected", originRevision, response);
            bool Matches(string key, object value) => result[key]?.ToJsonString() == JsonSerializer.Serialize(value, JsonOptions);
            if (!Matches("contractVersion", 1) || !Matches("characterId", characterId) ||
                !Matches("originRevision", originRevision) || !Matches("rulesetId", draft.RulesetId) ||
                !Matches("fingerprint", draft.Fingerprint) || !Matches("committed", false) ||
                result["result"] is not JsonObject nativeResult ||
                nativeResult["status"]?.ToJsonString() != "\"resolved\"")
                return Block("native-plan-unresolved", originRevision, response);
            if (operation == "plan" && (!Matches("previewOnly", true) || !Matches("characterRevision", revision) ||
                nativeResult["earnedProjection"] is not JsonObject) ||
                operation == "training" && (!Matches("characterRevision", revision) || result["lifeExperiences"] is not JsonObject ||
                    !Matches("supportedScope", "verified-primary-training")) ||
                operation == "check" && !Matches("checkEventId", checkEventId!))
                return Block("native-plan-identity-mismatch", originRevision, response);

            if (operation == "plan")
            {
                var plan = new VerifiedLifeExperienceGrantPlan(characterId, revision, originRevision,
                    draft.RulesetId, draft.Fingerprint, draft.Proposal,
                    JsonSerializer.SerializeToElement(nativeResult, JsonOptions));
                if (!plan.TryReadGrants(out _))
                    return Block("invalid-native-grant-plan", originRevision);
                return new(true, "verified-detached-plan", revision, originRevision, response, plan);
            }
            return new(true, "verified-detached-plan", revision, originRevision, response);
        }
        catch (RulesCoreGatewayException e)
        {
            return Block(e.StatusCode == 409 ? "native-rules-conflict" : "native-authority-unavailable", originRevision);
        }
    }
}
