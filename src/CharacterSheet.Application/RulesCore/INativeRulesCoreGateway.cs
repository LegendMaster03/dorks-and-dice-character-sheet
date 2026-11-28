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
    Task<JsonNode> ProjectNativeCharacterAsync(
        JsonElement request, CancellationToken cancellationToken);

    // These operations require trusted server-owned input; the full state and
    // training routes also require independently configured authority providers.
    Task<JsonNode> ProjectNativeEffectiveStateBaselineAsync(JsonElement request, CancellationToken cancellationToken) =>
        Task.FromException<JsonNode>(new RulesCoreGatewayException("Native verified-state operation is unsupported by this gateway."));
    Task<JsonNode> ProjectNativeEffectiveStateAsync(JsonElement request, CancellationToken cancellationToken) =>
        Task.FromException<JsonNode>(new RulesCoreGatewayException("Native verified-state operation is unsupported by this gateway."));
    Task<JsonNode> ResolveNativeCharacterTrainingAsync(JsonElement request, CancellationToken cancellationToken) =>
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

    // Bounded discovery and stateless previews only. No authority or commit routes.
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
    Task<JsonNode> ResolveNativeResourceAsync(
        JsonElement request, CancellationToken cancellationToken) =>
        Task.FromException<JsonNode>(new RulesCoreGatewayException(
            "Native resource resolution is not supported by this Rules Core gateway."));
}
