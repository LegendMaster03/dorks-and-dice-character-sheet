using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Web;

/// <summary>Real delegated planner adapter, registered for operation
/// coordination. No gameplay evidence source is registered by default.
/// Capability requires the actual source and a configured matching Core.
/// </summary>
public sealed class SiteNativeMagicAuthority(SiteNativeMagicPlanClient client,
    INativeMagicVerifiedEvidenceSource? source = null) : INativeMagicOwnerAuthority, INativeMagicAdvancementAuthority
{
    public bool IsConfigured => source?.AdvancementConfigured == true;
    public bool AcquisitionUsesCurrentLevel => source?.AcquisitionUsesCurrentLevel == true;
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    private static JsonNode? Node(JsonElement? element) =>
        element is { ValueKind: JsonValueKind.Object } obj ? JsonNode.Parse(obj.GetRawText()) : null;

    public async Task<NativeMagicOwnerCapabilities?> GetCapabilitiesAsync(Guid characterId, CancellationToken token)
    {
        if (source is null) return null;
        var actual = await client.IdentifyAsync(characterId, token);
        if (actual is not { } identity) return null;
        var caps = await source.GetCapabilitiesAsync(characterId, identity.OwnerId, identity.Fingerprint, token);
        return caps is not null && caps.OwnerId == identity.OwnerId && caps.Fingerprint == identity.Fingerprint ? caps : null;
    }

    public Task<NativeMagicAccessView?> ReadAccessAsync(NativeMagicOwnerCapabilities authority, CharacterStateView saved,
        IReadOnlyList<CharacterSpellAcquisitionReceipt> history, IReadOnlyList<string> acceptedEventIds,
        CancellationToken token) => source is not null && authority.Acquisition
            ? source.ReadAccessAsync(authority, saved, history, acceptedEventIds, token)
            : Task.FromResult<NativeMagicAccessView?>(null);

    public async Task<NativeAcquisitionAuthorityResult?> PlanAcquisitionAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, NativeSpellAcquisitionIntent intent,
        IReadOnlyList<CharacterSpellAcquisitionReceipt> history, IReadOnlyList<string> acceptedEventIds,
        CancellationToken token)
    {
        if (source is null || !authority.Acquisition) return null;
        var evidence = await source.PrepareAcquisitionAsync(authority, saved, intent, history, acceptedEventIds, token);
        if (evidence is not { Operation: "acquisition" } || evidence.EventId != intent.EventId ||
            Node(evidence.Fields.AcquisitionCommand) is not JsonObject command ||
            command["eventId"]?.GetValue<string>() != intent.EventId ||
            command["expectedRevision"]?.GetValue<long>() != saved.MutationRevision ||
            command["opportunityId"]?.GetValue<string>() != intent.OpportunityId ||
            command["occurrenceId"]?.GetValue<string>() != intent.OccurrenceId.ToString("D") ||
            command["operation"]?.GetValue<int>() != (intent.PriorAcquisitionEventId is null ? 0 : intent.SpellId is null ? 2 : 1) ||
            command["spellId"]?.GetValue<string>() != intent.SpellId ||
            command["priorAcquisitionEventId"]?.GetValue<string>() != intent.PriorAcquisitionEventId) return null;
        var plan = await client.PlanAsync(authority, saved, evidence, token);
        if (plan?["opportunity"] is not JsonObject opportunity ||
            opportunity["classId"]?.GetValue<string>() is not { } classId ||
            opportunity["classLevel"]?.GetValue<int>() is not int level ||
            saved.MutationRevision is not long revision) return null;
        var expected = new CharacterSpellAcquisitionReceipt(intent.EventId, revision, authority.Fingerprint,
            classId, intent.OccurrenceId, intent.OpportunityId, level, intent.SpellId, intent.PriorAcquisitionEventId,
            opportunity["grantSourceId"]?.GetValue<string>(), opportunity["grantOccurrenceId"]?.GetValue<string>());
        return new(expected, plan);
    }

    public async Task<NativeStagedCastingAuthorityResult?> PlanStagedCastingAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, VerifiedCastingTransitionInput input, CancellationToken token)
    {
        if (source is null || !authority.Casting) return null;
        var evidence = await source.PrepareCastingAsync(authority, saved, input, token);
        if (evidence is not { Operation: "casting" } || evidence.EventId != input.Identity.EventId ||
            Node(evidence.Fields.Casting) is not JsonObject casting ||
            casting["request"] is not JsonObject request ||
            request["identity"]?.Deserialize<CharacterMagicCastIdentity>(Wire) != input.Identity ||
            request["expectedRevision"]?.GetValue<long>() != input.ExpectedRevision ||
            request["phase"]?.GetValue<int>() != input.Phase ||
            casting["priorEvent"]?.Deserialize<CharacterMagicCastEvent>(Wire) != input.PriorEvent) return null;
        var result = await client.PlanAsync(authority, saved, evidence, token);
        if (result?["committed"]?.GetValue<bool>() != false || result["casting"] is not JsonObject transition)
            return null;
        CharacterMagicRollRequirement? roll = result["rollPreview"]?.Deserialize<CharacterMagicRollRequirement>(Wire);
        if (input.Phase == 3) roll = evidence.PriorRollRequirement;
        CharacterMagicTableCastEvidence? table = null;
        if (input.TableFacts is { } facts)
        {
            if (roll is null || !roll.Valid() || roll.DefinitionId != evidence.ApprovedEffectDefinitionId ||
                roll.SourceRelease != evidence.ApprovedEffectSourceRelease || roll.SourcePage != evidence.ApprovedEffectSourcePage ||
                evidence.PriorRollRequirement is { } priorRoll && priorRoll != roll ||
                evidence.ExpectedOriginRevision is not > 0 || !Guid.TryParseExact(authority.OwnerId, "D", out var actor))
                return null;
            table = new(actor, evidence.ExpectedOriginRevision.Value, CharacterMagicTableCastEvidence.LocalPolicy, roll, facts);
        }
        if (input.Phase != 2) return result["effect"] is null ? new(transition.DeepClone(), RollRequirement: roll, TableEvidence: table) : null;
        if (result["effect"] is not JsonObject effect ||
            evidence.ApprovedEffectDefinitionId is not { } definition ||
            evidence.ApprovedEffectSourceRelease is not { } release ||
            evidence.ApprovedEffectSourcePage is not int page ||
            Node(evidence.Fields.Effect) is not JsonObject inputs ||
            inputs["definitionId"]?.GetValue<string>() != definition ||
            effect["definitionId"]?.GetValue<string>() != definition ||
            effect["sourceRelease"]?.GetValue<string>() != release ||
            effect["sourcePage"]?.GetValue<int>() != page)
            return null;
        return new(transition.DeepClone(), new(definition, release, page,
            effect.DeepClone(), inputs["target"]?["health"]?.DeepClone()), roll, table);
    }

    public Task<CharacterVerifiedIntegerBatch?> PlanTablePaymentAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, NativeTableSpellPaymentIntent intent, CancellationToken token) =>
        source?.PlanTablePaymentAsync(authority, saved, intent, token)
            ?? Task.FromResult<CharacterVerifiedIntegerBatch?>(null);

    public Task<NativeTableOrdinaryRestPlan?> PlanTableOrdinaryRestAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, NativeTableOrdinaryRestIntent intent, CancellationToken token) =>
        source?.PlanTableOrdinaryRestAsync(authority, saved, intent, token)
            ?? Task.FromResult<NativeTableOrdinaryRestPlan?>(null);

    // The integrated casting route still requires the combined effect and payment plan.
    public Task<JsonNode?> PlanCastingAsync(NativeMagicOwnerCapabilities authority, CharacterStateView saved,
        VerifiedCastingTransitionInput input, CancellationToken token) => Task.FromResult<JsonNode?>(null);
    public Task<NativeLocalEffectAuthorityResult?> PlanLocalEffectAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, CharacterMagicCastContext context, VerifiedCastingTransitionInput input,
        JsonNode stagedCastingResult, CancellationToken token) => Task.FromResult<NativeLocalEffectAuthorityResult?>(null);

    private async Task<NativeLifecycleAuthorityResult?> TranslateLifecycleAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, CharacterMagicLifecycleState? persisted,
        NativeVerifiedMagicEvidence? evidence, CancellationToken token)
    {
        if (evidence is not { Operation: "lifecycle" } ||
            Node(evidence.Fields.Lifecycle)?.Deserialize<CharacterMagicLifecycleState>(Wire) is not { } prior ||
            Node(evidence.Fields.LifecycleCommand)?.Deserialize<VerifiedMagicLifecycleCommand>(Wire) is not { } command ||
            command.EventId != evidence.EventId || prior.ScopeId != saved.CharacterId.ToString("D") ||
            prior.Fingerprint != authority.Fingerprint || prior.Revision != command.ExpectedRevision ||
            persisted is not null && prior.Encode() != persisted.Encode()) return null;
        if (persisted is not null) prior = prior with { PersistentPayloads = persisted.PersistentPayloads };
        var response = await client.PlanAsync(authority, saved, evidence, token);
        return response is null ? null : new(prior, new(command, response));
    }

    public Task<IReadOnlyList<string>> ReadVoluntaryEndsAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, CharacterMagicLifecycleState scope, CancellationToken token) =>
        source is not null && authority.Lifecycle ? source.ReadVoluntaryEndsAsync(authority, saved, scope, token)
            : Task.FromResult<IReadOnlyList<string>>([]);

    public async Task<NativeLifecycleAuthorityResult?> PlanVoluntaryEndAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, CharacterMagicLifecycleState scope, NativeMagicVoluntaryEndIntent intent,
        CancellationToken token)
    {
        if (source is null || !authority.Lifecycle) return null;
        var evidence = await source.PrepareVoluntaryEndAsync(authority, saved, scope, intent, token);
        return evidence is not null && evidence.EventId == NativeMagicVoluntaryEnd.EventId(intent.RequestId)
            ? await TranslateLifecycleAsync(authority, saved, scope, evidence, token) : null;
    }

    public async Task<NativeLifecycleAuthorityResult?> PlanLifecycleAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, CharacterMagicLifecycleState? persisted, string verifiedEventReference,
        CancellationToken token)
    {
        if (source is null || !authority.Lifecycle) return null;
        var evidence = await source.PrepareLifecycleAsync(authority, saved, persisted, verifiedEventReference, token);
        return evidence is not null && evidence.EventId == verifiedEventReference
            ? await TranslateLifecycleAsync(authority, saved, persisted, evidence, token) : null;
    }

    public async Task<NativePersistentEffectAuthorityResult?> PlanPersistentEffectAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, CharacterMagicCastContext context, NativeLocalEffectAuthorityResult effect,
        CharacterMagicLifecycleState? persisted, CancellationToken token)
    {
        if (source is null || !authority.Lifecycle) return null;
        var evidence = await source.PreparePersistentEffectAsync(authority, saved, context, effect, persisted, token);
        var translated = await TranslateLifecycleAsync(authority, saved, persisted, evidence, token);
        return translated is null ? null : new(translated.EvaluatedPrior, [translated.Step]);
    }

    public async Task<NativeMagicAdvancementDecision?> PlanAsync(CharacterBuildView build, CharacterStateView state,
        CharacterAdvancementPlanView reviewed, CharacterClassAdvancementRequest request,
        Guid occurrenceId, string eventId, CancellationToken token)
    {
        if (source is null) return null;
        var authority = await GetCapabilitiesAsync(state.CharacterId, token);
        if (authority is null) return null;
        var prepared = await source.PrepareAdvancementAsync(authority, build, state, reviewed, request, occurrenceId, eventId, token);
        if (prepared is null) return null;
        if (prepared.Operation == -1 && prepared.Evidence is null)
            return new(authority.OwnerId, authority.Fingerprint, -1, null);
        if (prepared.Operation is not (0 or 2) || prepared.Evidence is not { Operation: "ordinary" } evidence ||
            evidence.EventId != eventId || Node(evidence.Fields.OrdinaryCommand) is not JsonObject command ||
            command["eventId"]?.GetValue<string>() != eventId ||
            command["expectedRevision"]?.GetValue<long>() != state.MutationRevision ||
            command["operation"]?.GetValue<int>() != prepared.Operation ||
            command["occurrenceId"]?.GetValue<string>() != occurrenceId.ToString("D")) return null;
        var result = await client.PlanAsync(authority, state, evidence, token);
        return result is null ? null : new(authority.OwnerId, authority.Fingerprint, prepared.Operation, result);
    }
}
