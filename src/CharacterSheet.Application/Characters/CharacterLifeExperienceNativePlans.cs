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
    long CharacterRevision, long? OriginRevision, JsonNode? NativeResponse = null);

/// <summary>
/// Internal integration boundary for A (training), B (acquisition) and D
/// (scoped checks). The native host must install independent providers.
/// This class neither manufactures their evidence nor persists their results.
/// </summary>
public sealed class CharacterLifeExperienceNativePlans(
    CharacterLifeExperienceDraftService drafts, ICharacterAuthorizedOriginStore origins,
    INativeRulesCoreGateway rules, ILifeExperiencePlanEvidenceIssuer evidenceIssuer)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public Task<LifeExperienceNativePlan> VerifyPlanAsync(Guid characterId, long expectedCharacterRevision,
        CancellationToken cancellationToken = default) =>
        ResolveAsync(characterId, expectedCharacterRevision, "plan", null, cancellationToken);

    public Task<LifeExperienceNativePlan> ResolveTrainingAsync(Guid characterId, long expectedCharacterRevision,
        CancellationToken cancellationToken = default) =>
        ResolveAsync(characterId, expectedCharacterRevision, "training", null, cancellationToken);

    public Task<LifeExperienceNativePlan> ResolveScopedCheckAsync(Guid characterId, long expectedCharacterRevision,
        string checkEventId, CancellationToken cancellationToken = default) =>
        ResolveAsync(characterId, expectedCharacterRevision, "check", checkEventId, cancellationToken);

    private async Task<LifeExperienceNativePlan> ResolveAsync(Guid characterId, long revision,
        string operation, string? checkEventId, CancellationToken cancellationToken)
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
        if (origin is null || origin.Revision < 1) return Block("authorized-origin-required");
        if (origin.RulesetId != draft.RulesetId || origin.Fingerprint != draft.Fingerprint)
            return Block("origin-rules-conflict", origin.Revision);
        try
        {
            JsonNode response;
            if (operation == "plan")
            {
                var evidence = await evidenceIssuer.IssueAsync(characterId, revision, origin.Revision,
                    draft.RulesetId, draft.Fingerprint, draft.Proposal, cancellationToken);
                if (evidence is null)
                    return Block("life-experience-source-authority-unavailable", origin.Revision);
                response = await rules.VerifyNativeLifeExperiencePlanAsync(JsonSerializer.SerializeToElement(new
                {
                    characterId, originRevision = origin.Revision, characterRevision = revision,
                    draft.RulesetId, draft.Fingerprint, proposal = draft.Proposal,
                    authorityEvidence = evidence
                }, JsonOptions), cancellationToken);
            }
            else if (operation == "training")
                response = await rules.ResolveNativeCharacterTrainingAsync(JsonSerializer.SerializeToElement(new
                {
                    characterId, originRevision = origin.Revision, characterRevision = revision,
                    draft.RulesetId, draft.Fingerprint
                }, JsonOptions), cancellationToken);
            else
                response = await rules.ResolveNativeScopedLifeExperienceCheckAsync(JsonSerializer.SerializeToElement(new
                {
                    characterId, originRevision = origin.Revision, draft.RulesetId, draft.Fingerprint, checkEventId
                }, JsonOptions), cancellationToken);

            // A rejected response remains useful diagnostic evidence but is never
            // a successful plan, even if its payload contains candidate grants.
            if (response is not JsonObject result || result["hostRejected"]?.ToJsonString() == "true")
                return Block("native-authority-rejected", origin.Revision, response);
            bool Matches(string key, object value) => result[key]?.ToJsonString() == JsonSerializer.Serialize(value, JsonOptions);
            if (!Matches("contractVersion", 1) || !Matches("characterId", characterId) ||
                !Matches("originRevision", origin.Revision) || !Matches("rulesetId", draft.RulesetId) ||
                !Matches("fingerprint", draft.Fingerprint) || !Matches("committed", false) ||
                result["result"] is not JsonObject nativeResult ||
                nativeResult["status"]?.ToJsonString() != "\"resolved\"")
                return Block("native-plan-unresolved", origin.Revision, response);
            if (operation == "plan" && (!Matches("previewOnly", true) || !Matches("characterRevision", revision) ||
                nativeResult["earnedProjection"] is not JsonObject) ||
                operation == "training" && (!Matches("characterRevision", revision) || result["lifeExperiences"] is not JsonObject ||
                    !Matches("supportedScope", "verified-primary-training")) ||
                operation == "check" && !Matches("checkEventId", checkEventId!))
                return Block("native-plan-identity-mismatch", origin.Revision, response);

            // Changes during the external evaluation invalidate the detached plan.
            var reloaded = await drafts.GetAsync(characterId, cancellationToken);
            var currentOrigin = await origins.GetAsync(characterId, cancellationToken);
            if (reloaded.Status != LifeExperienceDraftStatus.Ready || reloaded.Draft?.Revision != revision ||
                currentOrigin?.Revision != origin.Revision || currentOrigin.Fingerprint != origin.Fingerprint)
                return Block("character-revision-conflict", origin.Revision);
            return new(true, "verified-detached-plan", revision, origin.Revision, response);
        }
        catch (RulesCoreGatewayException e)
        {
            return Block(e.StatusCode == 409 ? "native-rules-conflict" : "native-authority-unavailable", origin.Revision);
        }
    }
}
