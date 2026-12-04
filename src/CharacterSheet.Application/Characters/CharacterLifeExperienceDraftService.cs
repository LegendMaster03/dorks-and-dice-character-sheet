using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Application.RulesCore;
using CharacterSheet.Application.Site;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Characters;

public sealed record LifeExperienceChoiceEvidence(
    string RulesetId, string Fingerprint, IReadOnlyDictionary<string, string[]> Selections);

public sealed record LifeExperienceDraftProposal(string? UpbringingId, string? BackgroundId,
    IReadOnlyDictionary<string, string[]> Selections, IReadOnlyDictionary<string, string> StartingItemIds);

public sealed record LifeExperienceDraftView(Guid CharacterId, long Revision, string? RulesetId,
    string? Fingerprint, LifeExperienceDraftProposal Proposal, bool ReadOnly,
    bool PreviewOnly = true, bool Committed = false,
    [property: System.Text.Json.Serialization.JsonIgnore] Guid? UpbringingSelectionId = null,
    [property: System.Text.Json.Serialization.JsonIgnore] Guid? BackgroundSelectionId = null);

public enum LifeExperienceDraftStatus
{
    Ready, Unauthorized, NotFound, AccessUnavailable, Uninitialized, ReadOnly,
    Invalid, Conflict, RulesUnavailable, InventoryVerificationUnavailable, AlreadyEarned
}

public sealed record LifeExperienceDraftResult(LifeExperienceDraftStatus Status, LifeExperienceDraftView? Draft = null);

/// <summary>
/// Owns the durable proposal, not source authorization or earned grants. Counts,
/// nested branches and duplicate replacement policies are evaluated in Core;
/// incomplete or stale choice evidence may be retained for explicit review.
/// </summary>
public sealed class CharacterLifeExperienceDraftService(
    ISiteCharacterAccessGateway access, ICharacterLifeExperienceDraftStore store,
    INativeRulesCoreGateway rules, TimeProvider timeProvider)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public async Task<LifeExperienceDraftResult> GetAsync(Guid characterId, CancellationToken cancellationToken)
    {
        var authorized = await access.GetAuthorizedCharacterAsync(characterId, cancellationToken);
        if (Denied(authorized, characterId) is { } denied) return new(denied);
        var root = await store.GetAsync(characterId, cancellationToken);
        return root is null ? new(LifeExperienceDraftStatus.Uninitialized) :
            new(LifeExperienceDraftStatus.Ready, View(root, !authorized.Character!.AllowsOrdinaryEditingByLifecycle));
    }

    /// <summary>Calculate source-local training from authorized saved selections.
    /// This read does not create a receipt, acquire possessions, or certify the
    /// whole character. The calling projection checks its snapshot revision.</summary>
    public async Task<JsonObject?> ReadSavedTrainingAsync(Guid characterId, long revision,
        long originRevision, CancellationToken cancellationToken)
    {
        var loaded = await GetAsync(characterId, cancellationToken);
        if (loaded.Draft is not { } draft || draft.Revision != revision ||
            (draft.Proposal.UpbringingId is null && draft.Proposal.BackgroundId is null) ||
            (draft.Proposal.UpbringingId is not null) != draft.UpbringingSelectionId.HasValue ||
            (draft.Proposal.BackgroundId is not null) != draft.BackgroundSelectionId.HasValue)
            return null;
        // A saved foundational selection is itself sufficient for fixed
        // native source training. Choice records are needed only for selected
        // choices; the ordinary source read does not require a certificate.
        var active = await rules.GetNativeRulesetAsync(cancellationToken);
        if (active is not JsonObject ||
            active["rulesetId"]?.GetValue<string>() is not { Length: > 0 } rulesetId ||
            (draft.RulesetId is not null && draft.RulesetId != rulesetId) ||
            active["fingerprint"]?.GetValue<string>() is not { Length: > 0 } fingerprint)
            return null;
        var response = await rules.VerifyNativeLifeExperiencePlanAsync(JsonSerializer.SerializeToElement(new
        {
            characterId, characterRevision = revision, originRevision,
            rulesetId, fingerprint,
            proposal = draft.Proposal with
            {
                UpbringingId = draft.Proposal.UpbringingId ?? "",
                BackgroundId = draft.Proposal.BackgroundId ?? ""
            },
            savedSources = new
            {
                upbringingSelectionId = draft.UpbringingSelectionId,
                backgroundSelectionId = draft.BackgroundSelectionId
            }
        }, JsonOptions), cancellationToken);
        bool Matches(string key, object value) =>
            response[key]?.ToJsonString() == JsonSerializer.Serialize(value, JsonOptions);
        if (!Matches("contractVersion", 1) || !Matches("characterId", characterId) ||
            !Matches("characterRevision", revision) || !Matches("originRevision", originRevision) ||
            !Matches("rulesetId", rulesetId) || !Matches("fingerprint", fingerprint) ||
            !Matches("committed", false) || !Matches("previewOnly", true) ||
            !Matches("supportedScope", "saved-source-training") ||
            response["result"] is not JsonObject result ||
            result["resolvedTrainingGrants"] is not JsonArray)
            return null;
        // Preserve the exact owner-held input, not a detached grant list, for
        // the common native equipment projection. This object is internal to
        // the owning presentation service and remains revision/fingerprint bound.
        var verified = (JsonObject)response.DeepClone();
        verified["ownerSavedLifeExperiences"] = JsonSerializer.SerializeToNode(new
        {
            proposal = draft.Proposal with { UpbringingId = draft.Proposal.UpbringingId ?? "",
                BackgroundId = draft.Proposal.BackgroundId ?? "" },
            draft.UpbringingSelectionId, draft.BackgroundSelectionId
        }, JsonOptions);
        return verified;
    }

    public async Task<LifeExperienceDraftResult> SaveAsync(Guid characterId, long expectedRevision,
        string rulesetId, string fingerprint, LifeExperienceDraftProposal proposal, CancellationToken cancellationToken)
    {
        var authorized = await access.GetAuthorizedCharacterAsync(characterId, cancellationToken);
        if (Denied(authorized, characterId) is { } denied) return new(denied);
        if (!authorized.Character!.AllowsOrdinaryEditingByLifecycle) return new(LifeExperienceDraftStatus.ReadOnly);
        if (expectedRevision < 0 || expectedRevision == long.MaxValue || !ValidProposal(proposal) ||
            string.IsNullOrWhiteSpace(rulesetId) || rulesetId.Length > 160 ||
            string.IsNullOrWhiteSpace(fingerprint) || fingerprint.Length > 200)
            return new(LifeExperienceDraftStatus.Invalid);

        // There is no ordinary-item authority in the pinned first-party package.
        // A browser must never introduce a fabricated inventory identity.
        if (proposal.StartingItemIds.Count != 0)
            return new(LifeExperienceDraftStatus.InventoryVerificationUnavailable);

        var root = await store.GetAsync(characterId, cancellationToken);
        if (root is null) return new(LifeExperienceDraftStatus.Uninitialized);
        if (root.MutationRevision != expectedRevision) return new(LifeExperienceDraftStatus.Conflict);
        if (root.LifeExperienceGrantReceiptJson is not null) return new(LifeExperienceDraftStatus.AlreadyEarned);

        try
        {
            var metadata = await rules.GetNativeRulesetAsync(cancellationToken);
            if (metadata is not JsonObject || metadata["rulesetId"]?.ToJsonString() != JsonSerializer.Serialize(rulesetId) ||
                metadata["fingerprint"]?.ToJsonString() != JsonSerializer.Serialize(fingerprint))
                return new(LifeExperienceDraftStatus.Conflict);
            foreach (var (category, id) in new[] { ("upbringing", proposal.UpbringingId), ("background", proposal.BackgroundId) })
            {
                if (id is null) continue;
                var page = await rules.SearchNativeOptionsAsync(fingerprint, category, id, 100, 0, cancellationToken);
                if (page is not JsonObject || page["rulesetId"]?.ToJsonString() != JsonSerializer.Serialize(rulesetId) ||
                    page["fingerprint"]?.ToJsonString() != JsonSerializer.Serialize(fingerprint) ||
                    page["category"]?.ToJsonString() != JsonSerializer.Serialize(category) ||
                    page["includesLifeExperienceHierarchy"]?.ToJsonString() != "true" ||
                    page["options"] is not JsonArray options)
                    return new(LifeExperienceDraftStatus.RulesUnavailable);
                if (!options.OfType<JsonObject>().Any(option =>
                    option["id"]?.ToJsonString() == JsonSerializer.Serialize(id) &&
                    option["kind"]?.ToJsonString() == JsonSerializer.Serialize(category) &&
                    option["lifeExperience"] is JsonObject detail && detail["selectable"]?.ToJsonString() == "true"))
                    return new(LifeExperienceDraftStatus.Invalid);
            }
        }
        catch (RulesCoreGatewayException error)
        {
            return new(error.StatusCode == 409 ? LifeExperienceDraftStatus.Conflict : LifeExperienceDraftStatus.RulesUnavailable);
        }

        var json = JsonSerializer.Serialize(new LifeExperienceChoiceEvidence(rulesetId, fingerprint, proposal.Selections), JsonOptions);
        if (System.Text.Encoding.UTF8.GetByteCount(json) > CharacterOriginDraftState.MaxProposalBytes)
            return new(LifeExperienceDraftStatus.Invalid);
        // Access can change independently of Core evaluation. Recheck it before
        // the local CAS; Workstream B owns stronger cross-service commit semantics.
        authorized = await access.GetAuthorizedCharacterAsync(characterId, cancellationToken);
        if (Denied(authorized, characterId) is { } deniedAgain) return new(deniedAgain);
        if (!authorized.Character!.AllowsOrdinaryEditingByLifecycle) return new(LifeExperienceDraftStatus.ReadOnly);

        var saved = await store.SaveAsync(characterId, expectedRevision, proposal.UpbringingId,
            proposal.BackgroundId, json, timeProvider.GetUtcNow(), cancellationToken);
        return saved is null ? new(LifeExperienceDraftStatus.Conflict) :
            new(LifeExperienceDraftStatus.Ready, View(saved, false));
    }

    public static bool ValidProposal(LifeExperienceDraftProposal? proposal) =>
        proposal is not null && ValidSource(proposal.UpbringingId, "upbringing.") &&
        ValidSource(proposal.BackgroundId, "background.") &&
        proposal.Selections is { Count: <= 100 } && proposal.StartingItemIds is { Count: <= 100 } &&
        proposal.Selections.All(pair => ValidPath(pair.Key) && pair.Value is { Length: <= 32 } &&
            pair.Value.All(value => ValidIdentifier(value, 160)) &&
            pair.Value.Distinct(StringComparer.Ordinal).Count() == pair.Value.Length) &&
        proposal.StartingItemIds.All(pair => ValidPath(pair.Key) && ValidIdentifier(pair.Value, 160));

    private static bool ValidSource(string? id, string prefix) =>
        id is null || (id.StartsWith(prefix, StringComparison.Ordinal) && id.Length > prefix.Length &&
            id.Length <= 160 && id.All(ch => ch is >= 'a' and <= 'z' or >= '0' and <= '9' or '.' or '-'));

    private static bool ValidIdentifier(string? id, int length) =>
        !string.IsNullOrWhiteSpace(id) && id.Length <= length && !id.Any(char.IsControl) && id.Trim() == id;

    private static bool ValidPath(string key) => ValidIdentifier(key, 500) &&
        (key.StartsWith("upbringing.", StringComparison.Ordinal) || key.StartsWith("background.", StringComparison.Ordinal));

    public static LifeExperienceDraftView View(CharacterSheetRoot root, bool readOnly)
    {
        var saved = root.LifeExperienceDraftJson is null ? null :
            JsonSerializer.Deserialize<LifeExperienceChoiceEvidence>(root.LifeExperienceDraftJson, JsonOptions);
        string? Source(CharacterFoundationalSelectionCategory category) =>
            root.FoundationalSelections.SingleOrDefault(value => value.Category == category)?.RuleConceptKey;
        return new(root.CharacterId, root.MutationRevision, saved?.RulesetId, saved?.Fingerprint,
            new(Source(CharacterFoundationalSelectionCategory.Upbringing), Source(CharacterFoundationalSelectionCategory.Background),
                saved?.Selections ?? new Dictionary<string, string[]>(), new Dictionary<string, string>()),
            readOnly || root.LifeExperienceGrantReceiptJson is not null,
            UpbringingSelectionId: root.FoundationalSelections.SingleOrDefault(value =>
                value.Category == CharacterFoundationalSelectionCategory.Upbringing)?.Id,
            BackgroundSelectionId: root.FoundationalSelections.SingleOrDefault(value =>
                value.Category == CharacterFoundationalSelectionCategory.Background)?.Id);
    }

    private static LifeExperienceDraftStatus? Denied(SiteCharacterAccessResult result, Guid characterId) =>
        result.Status switch
        {
            SiteCharacterAccessStatus.Unauthenticated => LifeExperienceDraftStatus.Unauthorized,
            SiteCharacterAccessStatus.NotFoundOrNotOwned => LifeExperienceDraftStatus.NotFound,
            SiteCharacterAccessStatus.Authorized when result.Character?.CharacterId == characterId => null,
            _ => LifeExperienceDraftStatus.AccessUnavailable
        };
}
