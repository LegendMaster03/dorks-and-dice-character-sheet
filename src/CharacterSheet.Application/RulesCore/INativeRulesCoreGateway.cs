using System.Text.Json;
using System.Text.Json.Nodes;

namespace CharacterSheet.Application.RulesCore;

/// <summary>
/// Named, server-to-server native Rules Core operations. Implementations must use
/// Site-issued delegation and must not expose target credentials to the browser.
/// </summary>
public interface INativeRulesCoreGateway
{
    Task<JsonNode> GetNativeRulesetAsync(CancellationToken cancellationToken);
    Task<JsonNode> SearchNativeOptionsAsync(
        string fingerprint, string category, string? query, int limit, int offset,
        CancellationToken cancellationToken);
    Task<JsonNode> EvaluateNativeAdvancementAsync(
        JsonElement request, CancellationToken cancellationToken);
    /// <summary>
    /// Evaluate a bounded set of candidates against the same character state.
    /// In-process gateways may reuse their single native evaluator; the HTTP
    /// gateway overrides this to avoid one downstream request per option.
    /// </summary>
    async Task<JsonArray> EvaluateNativeAdvancementBatchAsync(
        JsonElement request, CancellationToken cancellationToken)
    {
        var results = new JsonArray();
        foreach (var candidate in request.GetProperty("candidateIds").EnumerateArray())
        {
            cancellationToken.ThrowIfCancellationRequested();
            var single = JsonSerializer.SerializeToElement(new
            {
                rulesetId = request.GetProperty("rulesetId"),
                fingerprint = request.GetProperty("fingerprint"),
                character = request.GetProperty("character"),
                candidateId = candidate.GetString()
            });
            var result = await EvaluateNativeAdvancementAsync(single, cancellationToken);
            results.Add(result.DeepClone());
        }
        return results;
    }

    Task<JsonNode> ProjectNativeCharacterAsync(
        JsonElement request, CancellationToken cancellationToken);

    // Detached read-only casting preview. No saved-state authorization.
    Task<JsonNode> PreviewNativeSpellcastingAsync(JsonElement request, CancellationToken cancellationToken) =>
        Task.FromException<JsonNode>(new RulesCoreGatewayException("Native spellcasting preview is unsupported."));

    // These operations require trusted server-owned input; the full state and
    // training routes also require independently configured authority providers.
    Task<JsonNode> ProjectNativeEffectiveStateBaselineAsync(JsonElement request, CancellationToken cancellationToken) =>
        Task.FromException<JsonNode>(new RulesCoreGatewayException("Native verified-state operation is unsupported by this gateway."));
    Task<JsonNode> ProjectNativeEffectiveStateAsync(JsonElement request, CancellationToken cancellationToken) =>
        Task.FromException<JsonNode>(new RulesCoreGatewayException("Native verified-state operation is unsupported by this gateway."));

    /// <summary>
    /// Stateless origin construction preview. This does not authorize a DM ruling
    /// or commit character-owned selections to persistent storage.
    /// </summary>
    Task<JsonNode> PreviewNativeOriginAsync(
        JsonElement request, CancellationToken cancellationToken) =>
        Task.FromException<JsonNode>(new RulesCoreGatewayException(
            "Native origin preview is unsupported by this gateway."));
    /// <summary>
    /// Server-held, Site-scoped DM-reviewed mixed Origin evaluation.
    /// It computes a result but does not persist or certify the owner's state.
    /// </summary>
    Task<JsonNode> EvaluateApprovedMixedOriginAsync(
        JsonElement request, CancellationToken cancellationToken) =>
        Task.FromException<JsonNode>(new RulesCoreGatewayException(
            "Approved mixed Origin evaluation is unsupported by this gateway."));

    /// <summary>
    /// Delegated native calculation for direct Origin free-cast bootstrap.
    /// PreviewOnly is mandatory: the Character Sheet app must first verify
    /// committed Origin and owner-held character progression, then commit
    /// via its separate atomic character-owned store.
    /// </summary>
    Task<JsonNode> PreviewDirectInnateSpellLedgerBootstrapAsync(
        JsonElement request, CancellationToken cancellationToken) =>
        Task.FromException<JsonNode>(new RulesCoreGatewayException(
            "Native direct-Origin innate spell ledger bootstrap is unsupported."));

    Task<JsonNode> PreviewDirectInnateSpellLedgerTransitionAsync(
        JsonElement request, CancellationToken cancellationToken) =>
        Task.FromException<JsonNode>(new RulesCoreGatewayException(
            "Native direct-Origin innate spell ledger transition is unsupported."));

    /// <summary>
    /// Uses the native host's independent creation/parent/choice authority.
    /// The response remains a plan; absence of the host provider is an error.
    /// </summary>
    Task<JsonNode> PreviewVerifiedBiologicalOriginAsync(
        JsonElement request, CancellationToken cancellationToken) =>
        Task.FromException<JsonNode>(new RulesCoreGatewayException(
            "Verified biological Origin evaluation is unsupported."));

    /// <summary>
    /// Plans a preference transition against verified installed and operating
    /// state. This does not imply sufficient fuel or authorize installation.
    /// </summary>
    Task<JsonNode> PlanVerifiedConstructOperatingAsync(
        JsonElement request, CancellationToken cancellationToken) =>
        Task.FromException<JsonNode>(new RulesCoreGatewayException(
            "Verified Construct operating evaluation is unsupported."));

    // Bounded discovery and stateless previews; no commit routes.
    Task<JsonNode> DiscoverNativeOriginMethodsAsync(string fingerprint, string? creatureTypeId, CancellationToken cancellationToken) =>
        Task.FromException<JsonNode>(new RulesCoreGatewayException("Native guided discovery or preview is unsupported by this gateway."));

    Task<JsonNode> DiscoverNativeOriginPresetsAsync(string fingerprint, CancellationToken cancellationToken) =>
        Task.FromException<JsonNode>(new RulesCoreGatewayException("Native guided discovery or preview is unsupported by this gateway."));

    Task<JsonNode> DiscoverNativeOriginChoiceCatalogAsync(string fingerprint, string catalogId, CancellationToken cancellationToken) =>
        Task.FromException<JsonNode>(new RulesCoreGatewayException("Native guided discovery or preview is unsupported by this gateway."));

    Task<JsonNode> DiscoverNativeConstructConfigurationAsync(string definitionId, string fingerprint, CancellationToken cancellationToken) =>
        Task.FromException<JsonNode>(new RulesCoreGatewayException("Native guided discovery or preview is unsupported by this gateway."));

    Task<JsonNode> PreviewNativeConstructAsync(JsonElement request, CancellationToken cancellationToken) =>
        Task.FromException<JsonNode>(new RulesCoreGatewayException("Native guided discovery or preview is unsupported by this gateway."));

    Task<JsonNode> PreviewNativeLifeExperiencesAsync(JsonElement request, CancellationToken cancellationToken) =>
        Task.FromException<JsonNode>(new RulesCoreGatewayException("Native guided discovery or preview is unsupported by this gateway."));

    // Internal server-side consumers only. The native host still independently
    // verifies the source, event and character authority; no browser proxy.
    Task<JsonNode> VerifyNativeLifeExperiencePlanAsync(JsonElement request, CancellationToken cancellationToken) =>
        Task.FromException<JsonNode>(new RulesCoreGatewayException("Native verified authority is unavailable."));

    Task<JsonNode> ResolveNativeScopedLifeExperienceCheckAsync(JsonElement request, CancellationToken cancellationToken) =>
        Task.FromException<JsonNode>(new RulesCoreGatewayException("Native verified authority is unavailable."));

    Task<JsonNode> ResolveNativeCharacterTrainingAsync(JsonElement request, CancellationToken cancellationToken) =>
        Task.FromException<JsonNode>(new RulesCoreGatewayException("Native verified authority is unavailable."));

    Task<JsonNode> GetNativeHarvestingCatalogAsync(
        string fingerprint, CancellationToken cancellationToken) =>
        Task.FromException<JsonNode>(new RulesCoreGatewayException(
            "Native harvesting is not supported by this Rules Core gateway."));
    Task<JsonNode> ResolveNativeHarvestingTableAsync(
        JsonElement request, CancellationToken cancellationToken) =>
        Task.FromException<JsonNode>(new RulesCoreGatewayException(
            "Native harvesting table resolution is unsupported."));
    Task<JsonNode> EvaluateNativeHarvestingOutcomeAsync(
        JsonElement request, CancellationToken cancellationToken) =>
        Task.FromException<JsonNode>(new RulesCoreGatewayException(
            "Native harvesting outcome evaluation is unsupported."));
    Task<JsonNode> ResolveNativeManufacturingAsync(
        JsonElement request, CancellationToken cancellationToken) =>
        Task.FromException<JsonNode>(new RulesCoreGatewayException(
            "Native manufacturing is not supported by this Rules Core gateway."));
    Task<JsonNode> ResolveNativeStartingEquipmentAsync(
        JsonElement request, CancellationToken cancellationToken) =>
        Task.FromException<JsonNode>(new RulesCoreGatewayException(
            "Native starting equipment is unsupported by this gateway."));
    Task<JsonNode> ResolveNativeConditionRollModeAsync(
        JsonElement request, CancellationToken cancellationToken) =>
        Task.FromException<JsonNode>(new RulesCoreGatewayException(
            "Native condition roll resolution is not supported by this gateway."));
    // Independently authorized rest plan, not a generic health mutation.
    Task<JsonNode> PlanNativeManualHealthAsync(JsonElement request, CancellationToken cancellationToken) =>
        throw new NotSupportedException("Native manual health is unavailable.");

    Task<JsonNode> PlanVerifiedNativeRestAsync(JsonElement request, CancellationToken cancellationToken) =>
        Task.FromException<JsonNode>(new RulesCoreGatewayException("Native verified rest authority is unavailable."));
    Task<JsonNode> GetReviewedLocalMagicDefinitionsAsync(string fingerprint, CancellationToken cancellationToken) =>
        Task.FromException<JsonNode>(new RulesCoreGatewayException("Reviewed local magic effects are unavailable."));
    Task<JsonNode> PlanVerifiedNativeClassDecisionAsync(JsonElement request, CancellationToken cancellationToken) =>
        Task.FromException<JsonNode>(new RulesCoreGatewayException("Native verified class decision authority is unavailable."));
    Task<JsonNode> PlanVerifiedGeneralFeatAsync(JsonElement request, CancellationToken cancellationToken) =>
        Task.FromException<JsonNode>(new RulesCoreGatewayException("Native verified general feat authority is unavailable."));
    Task<JsonNode> PlanVerifiedNativeMagicAsync(JsonElement request, CancellationToken cancellationToken) =>
        Task.FromException<JsonNode>(new RulesCoreGatewayException("Native verified magic authority is unavailable."));
    Task<JsonNode> ResolveNativeResourceAsync(
        JsonElement request, CancellationToken cancellationToken) =>
        Task.FromException<JsonNode>(new RulesCoreGatewayException(
            "Native resource resolution is not supported by this Rules Core gateway."));
}
