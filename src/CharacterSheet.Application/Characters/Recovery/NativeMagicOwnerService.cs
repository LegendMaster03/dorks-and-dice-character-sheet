using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Application.RulesCore;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Characters;

public sealed record NativeMagicOwnerCapabilities(string OwnerId, string Fingerprint,
    bool Acquisition, bool Casting, bool Lifecycle);

// Intent only. No balances, calculated outcomes, authority claims, Core
// results, owner identity, or arbitrary state mutations are accepted here.
public sealed record NativeSpellAcquisitionIntent(string EventId, string OpportunityId,
    Guid OccurrenceId, string? SpellId, string? PriorAcquisitionEventId = null, long? ExpectedRevision = null);
public sealed record NativeTableSpellPaymentIntent(string EventId, string GrantId, Guid OccurrenceId,
    string SpellId, int Method, int ActualTier, long ExpectedRevision, bool CompletedAtTable);
public sealed record NativeTableOrdinaryRestIntent(string EventId, long ExpectedRevision, bool CompletedLongRest);
public sealed record NativeCastingIntent(string CastId, string GrantId, string OccurrenceId,
    string SpellId, string FormId, int Method, int ActualTier, int TimingIndex,
    string TargetRef, string? EncounterId, int PaymentRoute, int Phase,
    long? ExpectedRevision = null, CharacterMagicTableFacts? TableFacts = null);
public sealed record NativeAcquisitionAuthorityResult(CharacterSpellAcquisitionReceipt Expected, JsonNode Response);
public sealed record NativeStagedCastingAuthorityResult(JsonNode Casting, NativeLocalEffectAuthorityResult? Effect = null,
    CharacterMagicRollRequirement? RollRequirement = null, CharacterMagicTableCastEvidence? TableEvidence = null);
public sealed record NativeLocalEffectAuthorityResult(string DefinitionId, string SourceRelease,
    int SourcePage, JsonNode Response, JsonNode? PriorHealth);
public sealed record NativePersistentEffectAuthorityResult(CharacterMagicLifecycleState EvaluatedPrior,
    IReadOnlyList<VerifiedMagicLifecycleStep> Steps);
public sealed record NativeLifecycleAuthorityResult(CharacterMagicLifecycleState EvaluatedPrior,
    VerifiedMagicLifecycleStep Step);

/// <summary>Required trusted host adapter, never client-bound. Must authenticate
/// the actual Site actor independently of the character ID, load the current
/// native catalog, verify entitlement, source and all action/target/roll/event
/// evidence, and invoke the approved Core planners against exact saved state.
/// Capabilities describe actual executable authority, not catalog candidates.
/// No default implementation, no HTTP transport assumed, no writes here.
/// </summary>
public interface INativeMagicOwnerAuthority
{
    Task<NativeMagicOwnerCapabilities?> GetCapabilitiesAsync(Guid characterId, CancellationToken token);
    Task<NativeMagicAccessView?> ReadAccessAsync(NativeMagicOwnerCapabilities authority, CharacterStateView saved,
        IReadOnlyList<CharacterSpellAcquisitionReceipt> history, IReadOnlyList<string> acceptedEventIds,
        CancellationToken token) => Task.FromResult<NativeMagicAccessView?>(null);
    Task<NativeAcquisitionAuthorityResult?> PlanAcquisitionAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, NativeSpellAcquisitionIntent intent,
        IReadOnlyList<CharacterSpellAcquisitionReceipt> history, IReadOnlyList<string> acceptedEventIds,
        CancellationToken token);
    Task<CharacterVerifiedIntegerBatch?> PlanTablePaymentAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, NativeTableSpellPaymentIntent intent,
        CancellationToken token) => Task.FromResult<CharacterVerifiedIntegerBatch?>(null);
    Task<NativeTableOrdinaryRestPlan?> PlanTableOrdinaryRestAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, NativeTableOrdinaryRestIntent intent,
        CancellationToken token) => Task.FromResult<NativeTableOrdinaryRestPlan?>(null);
    Task<JsonNode?> PlanCastingAsync(NativeMagicOwnerCapabilities authority, CharacterStateView saved,
        VerifiedCastingTransitionInput input, CancellationToken token);
    Task<NativeLocalEffectAuthorityResult?> PlanLocalEffectAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, CharacterMagicCastContext context,
        VerifiedCastingTransitionInput input, JsonNode stagedCastingResult, CancellationToken token);
    // A composition-capable provider obtains B and C in one call.
    async Task<NativeStagedCastingAuthorityResult?> PlanStagedCastingAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, VerifiedCastingTransitionInput input, CancellationToken token)
    {
        var casting = await PlanCastingAsync(authority, saved, input, token);
        if (casting is null) return null;
        if (input.Phase != 2) return new(casting);
        var context = casting["context"]?.Deserialize<CharacterMagicCastContext>(new JsonSerializerOptions(JsonSerializerDefaults.Web));
        if (context is null || context.Identity != input.Identity || context != input.PriorEvent?.Context)
            return null;
        var effect = await PlanLocalEffectAsync(authority, saved, context, input, casting, token);
        return effect is null ? null : new(casting, effect);
    }
    // Optional supported scope: independently verified C/D establishment
    // before completion. No default duration or concentration policy.
    Task<NativePersistentEffectAuthorityResult?> PlanPersistentEffectAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, CharacterMagicCastContext context, NativeLocalEffectAuthorityResult effect,
        CharacterMagicLifecycleState? persisted, CancellationToken token) =>
        Task.FromResult<NativePersistentEffectAuthorityResult?>(null);
    Task<IReadOnlyList<string>> ReadVoluntaryEndsAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, CharacterMagicLifecycleState scope, CancellationToken token) =>
        Task.FromResult<IReadOnlyList<string>>([]);
    Task<NativeLifecycleAuthorityResult?> PlanVoluntaryEndAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, CharacterMagicLifecycleState scope, NativeMagicVoluntaryEndIntent intent,
        CancellationToken token) => Task.FromResult<NativeLifecycleAuthorityResult?>(null);
    Task<NativeLifecycleAuthorityResult?> PlanLifecycleAsync(NativeMagicOwnerCapabilities authority,
        CharacterStateView saved, CharacterMagicLifecycleState? persisted,
        string verifiedEventReference, CancellationToken token);
}

public sealed record NativeTableOrdinaryRestPlan(CharacterOrdinaryCastingChange? Change);

public sealed record NativeMagicOwnerResult(string Status, CharacterStateView? State = null,
    CharacterMagicCastContext? Preview = null, string? Reason = null,
    CharacterMagicRollRequirement? RollRequirement = null, long? Revision = null);

/// <summary>Connects trusted planners to the existing owner access and atomic
/// write boundary. No production adapter is registered yet. No endpoint
/// binds authority responses or exposes these operations to players.
/// </summary>
public sealed class NativeMagicOwnerService(CharacterStateService states, ICharacterStateStore store,
    INativeRulesCoreGateway core, INativeMagicOwnerAuthority? authority = null)
{
    private sealed record OwnerContext(CharacterStateView Saved, NativeMagicOwnerCapabilities Capabilities);
    private static bool Id(string? s, int limit = 256) => s is { Length: > 0 } &&
        s.Length <= limit && s == s.Trim() && !s.Any(char.IsControl);
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    private async Task<OwnerContext?> LoadAsync(Guid characterId, CancellationToken token)
    {
        if (authority is null || characterId == Guid.Empty) return null;
        var access = await states.GetAsync(characterId, token);
        if (access.Status != CharacterStateAccessStatus.Ready ||
            access.View is not { ReadOnly: false } saved ||
            saved.MutationRevision is not (>= 0 and < long.MaxValue))
            return null;
        var capability = await authority.GetCapabilitiesAsync(characterId, token);
        if (capability is null || !Id(capability.OwnerId) ||
            capability.Fingerprint is not { Length: 64 } fingerprint ||
            !fingerprint.All(char.IsAsciiHexDigitLower)) return null;
        // A provider for an old catalog must not execute on a newly served
        // catalog even if the local state happens to have the same revision.
        var metadata = await core.GetNativeRulesetAsync(token);
        if (metadata["contractVersion"]?.GetValue<int>() != 1 ||
            metadata["rulesetId"]?.GetValue<string>() != "first-party-001" ||
            metadata["fingerprint"]?.GetValue<string>() != fingerprint) return null;
        return new(saved, capability);
    }

    private async Task<NativeMagicOwnerResult> CommitAsync(Guid characterId,
        CharacterVerifiedIntegerBatch? batch, CancellationToken token)
    {
        if (batch is null) return new("unresolved");
        // CharacterStateService rechecks actual owner/editable lifecycle
        // before writing, and the store locks and compares the root.
        var result = await states.CommitVerifiedIntegerBatchAsync(characterId, batch, token);
        return result.Status == CharacterStateAccessStatus.Ready && result.View is not null
            ? new("committed", result.View) : new("character-unavailable", Reason: result.Status.ToString());
    }

    public async Task<NativeMagicAccessView> ReadAccessAsync(Guid characterId, CancellationToken token = default)
    {
        try
        {
            var context = await LoadAsync(characterId, token);
            if (context is null || !context.Capabilities.Acquisition) return new("unavailable");
            var history = await store.GetSpellAcquisitionReceiptsAsync(characterId, token);
            var events = await store.GetVerifiedEventIdsAsync(characterId, token);
            var result = await authority!.ReadAccessAsync(context.Capabilities, context.Saved, history, events, token);
            return result is not null && result.Revision == context.Saved.MutationRevision
                ? result : new("unresolved");
        }
        catch (Exception e) when (e is RulesCoreGatewayException or NotSupportedException or InvalidOperationException
            or ArgumentException or JsonException or FormatException or OverflowException)
        { return new("unavailable"); }
    }

    public async Task<NativeMagicOwnerResult> AcquireAsync(Guid characterId, NativeSpellAcquisitionIntent intent,
        CancellationToken token = default)
    {
        if (intent is null || !Id(intent.EventId, 160) || !Id(intent.OpportunityId) ||
            intent.OccurrenceId == Guid.Empty ||
            intent.SpellId is null && intent.PriorAcquisitionEventId is null ||
            intent.SpellId is not null && !Id(intent.SpellId) ||
            intent.PriorAcquisitionEventId is not null && !Id(intent.PriorAcquisitionEventId, 160))
            return new("invalid-request");
        try
        {
            var context = await LoadAsync(characterId, token);
            if (context is null || !context.Capabilities.Acquisition) return new("acquisition-unavailable");
            if (intent.ExpectedRevision is long expected && expected != context.Saved.MutationRevision)
                return new("conflict", Reason: "character-revision-changed");
            var history = await store.GetSpellAcquisitionReceiptsAsync(characterId, token);
            var accepted = await store.GetVerifiedEventIdsAsync(characterId, token);
            if (accepted.Contains(intent.EventId, StringComparer.Ordinal)) return new("conflict", Reason: "event-replayed");
            var plan = await authority!.PlanAcquisitionAsync(context.Capabilities, context.Saved,
                intent, history, accepted, token);
            if (plan is null || plan.Expected.EventId != intent.EventId ||
                plan.Expected.OpportunityId != intent.OpportunityId || plan.Expected.OccurrenceId != intent.OccurrenceId ||
                plan.Expected.SpellId != intent.SpellId || plan.Expected.PriorAcquisitionEventId != intent.PriorAcquisitionEventId ||
                plan.Expected.Fingerprint != context.Capabilities.Fingerprint)
                return new("unresolved");
            return await CommitAsync(characterId, NativeSpellAcquisitionPlanTranslator.Translate(context.Saved,
                context.Capabilities.OwnerId, plan.Expected, history, accepted, plan.Response), token);
        }
        catch (RulesCoreGatewayException) { return new("acquisition-unavailable"); }
        catch (NotSupportedException) { return new("acquisition-unavailable"); }
        catch (InvalidOperationException) { return new("conflict"); }
        catch (Exception e) when (e is ArgumentException or JsonException or FormatException or OverflowException)
        { return new("invalid-native-response"); }
    }

    public async Task<NativeMagicOwnerResult> RecordTablePaymentAsync(Guid characterId,
        NativeTableSpellPaymentIntent intent, CancellationToken token = default)
    {
        if (intent is null || !intent.CompletedAtTable || !Id(intent.EventId, 160) ||
            !Id(intent.GrantId) || !Id(intent.SpellId) || intent.OccurrenceId == Guid.Empty ||
            intent.ExpectedRevision < 0 || intent.Method is < 0 or > 3 || intent.ActualTier is < 1 or > 9)
            return new("invalid-request");
        try
        {
            var context = await LoadAsync(characterId, token);
            if (context is null || !context.Capabilities.Acquisition) return new("unavailable");
            if (context.Saved.MutationRevision != intent.ExpectedRevision ||
                (await store.GetVerifiedEventIdsAsync(characterId, token)).Contains(intent.EventId, StringComparer.Ordinal))
                return new("conflict");
            var batch = await authority!.PlanTablePaymentAsync(context.Capabilities, context.Saved, intent, token);
            if (batch is null || batch.ExpectedRevision != intent.ExpectedRevision ||
                batch.EventIds is not [var eventId] || eventId != intent.EventId) return new("unresolved");
            return await CommitAsync(characterId, batch, token);
        }
        catch (InvalidOperationException) { return new("conflict"); }
        catch (Exception e) when (e is RulesCoreGatewayException or NotSupportedException or
            ArgumentException or JsonException or FormatException or OverflowException)
        { return new("unavailable"); }
    }

    public async Task<NativeMagicOwnerResult> RecordTableOrdinaryRestAsync(Guid characterId,
        NativeTableOrdinaryRestIntent intent, CancellationToken token = default)
    {
        if (intent is null || !intent.CompletedLongRest || !Id(intent.EventId, 160) || intent.ExpectedRevision < 0)
            return new("invalid-request");
        try
        {
            var context = await LoadAsync(characterId, token);
            if (context is null || !context.Capabilities.Acquisition) return new("unavailable");
            if (context.Saved.MutationRevision != intent.ExpectedRevision ||
                (await store.GetVerifiedEventIdsAsync(characterId, token)).Contains(intent.EventId, StringComparer.Ordinal))
                return new("conflict");
            var plan = await authority!.PlanTableOrdinaryRestAsync(context.Capabilities, context.Saved, intent, token);
            if (plan is null) return new("unresolved");
            return plan.Change is null ? new("committed", context.Saved) :
                await CommitAsync(characterId, new(intent.ExpectedRevision, [intent.EventId], [],
                    OrdinaryCasting: plan.Change), token);
        }
        catch (InvalidOperationException) { return new("conflict"); }
        catch (Exception e) when (e is RulesCoreGatewayException or NotSupportedException or
            ArgumentException or JsonException or FormatException or OverflowException)
        { return new("unavailable"); }
    }

    public async Task<NativeMagicOwnerResult> CastAsync(Guid characterId, NativeCastingIntent intent,
        CancellationToken token = default)
    {
        if (intent is null || !Id(intent.CastId) || !Id(intent.GrantId) || !Id(intent.OccurrenceId) ||
            !Id(intent.SpellId) || !Id(intent.FormId) || !Id(intent.TargetRef) ||
            intent.EncounterId is not null || intent.TargetRef != characterId.ToString("D") ||
            intent.Method is < 0 or > 4 || intent.ActualTier is < 0 or > 9 || intent.TimingIndex < 0 ||
            intent.PaymentRoute is not (0 or 1) || intent.Phase is < 0 or > 3)
            return new("invalid-or-unsupported-request");
        try
        {
            var context = await LoadAsync(characterId, token);
            if (context is null || !context.Capabilities.Casting) return new("casting-unavailable");
            if (intent.ExpectedRevision is long expected && expected != context.Saved.MutationRevision)
                return new("conflict", Reason: "character-revision-changed");
            if (intent.TableFacts is { } facts && !facts.Valid(intent.Phase)) return new("invalid-or-unsupported-request");
            var identity = new CharacterMagicCastIdentity(characterId.ToString("D"), intent.CastId,
                "first-party-001", context.Capabilities.Fingerprint, intent.GrantId, intent.OccurrenceId,
                intent.SpellId, intent.FormId, intent.Method, intent.ActualTier, intent.TimingIndex,
                intent.TargetRef, intent.EncounterId, intent.PaymentRoute);
            var prior = await store.GetMagicCastAsync(characterId, intent.CastId, token);
            if (intent.Phase <= 1 ? prior is not null :
                prior is not { State: CharacterMagicCastState.Initiated } || prior.Context.Identity != identity)
                return new("conflict", Reason: "casting-event-conflict");
            var input = new VerifiedCastingTransitionInput(identity, context.Saved.MutationRevision!.Value,
                intent.Phase, prior, intent.TableFacts);
            var staged = await authority!.PlanStagedCastingAsync(context.Capabilities, context.Saved, input, token);
            if (staged is null) return new("unresolved");
            var plan = staged.Casting;
            VerifiedLocalCastingOutcome? outcome = null;
            NativePersistentEffectAuthorityResult? establishment = null;
            CharacterMagicPersistentPayload? payload = null;
            CharacterMagicLifecycleState? persisted = null;
            if (intent.Phase == 2)
            {
                if (plan["status"]?.GetValue<string>() != "resolved" ||
                    plan["committed"]?.GetValue<bool>() != false ||
                    plan["context"]?.Deserialize<CharacterMagicCastContext>(Wire) is not { } cast ||
                    cast.Identity != identity || cast != prior!.Context)
                    return new("unresolved");
                // Provider must support staged B/C planning, not a post-write
                // effect call. Nothing has been committed at this point.
                var effect = staged.Effect;
                if (effect is null) return new("effect-unavailable");
                outcome = NativeLocalMagicEffectTranslator.Translate(context.Saved, cast, effect.DefinitionId,
                    effect.SourceRelease, effect.SourcePage, effect.Response, effect.PriorHealth);
                if (outcome is null && effect.Response["persistent"] is JsonArray { Count: 1 })
                {
                    if (!context.Capabilities.Lifecycle) return new("persistent-effect-unavailable");
                    persisted = await store.GetMagicLifecycleAsync(characterId, token);
                    establishment = await authority.PlanPersistentEffectAsync(context.Capabilities, context.Saved,
                        cast, effect, persisted, token);
                    if (establishment?.Steps is not { Count: 1 } ||
                        establishment.Steps[0].Command.Kind != VerifiedMagicLifecycleKind.Establish ||
                        establishment.Steps[0].Command.Establishment is not { } occurrence)
                        return new("persistent-effect-unavailable");
                    payload = NativePersistentMagicEffectTranslator.Translate(context.Saved, cast, effect.DefinitionId,
                        effect.SourceRelease, effect.SourcePage, effect.Response, occurrence);
                    if (payload is null) return new("persistent-effect-unresolved");
                    // Only stage the terminal cast here. The service refuses
                    // to commit this batch without the D payload composition.
                    outcome = new(cast, input.ExpectedRevision,
                        [NativeLocalMagicEffectTranslator.OutcomeId(cast.Identity.EventId, effect.DefinitionId)], []);
                }
                if (outcome is null) return new("effect-unresolved");
            }
            var translated = NativeCastingTransitionTranslator.Translate(context.Saved,
                context.Capabilities.Fingerprint, input, plan, outcome);
            if (translated.Status == "preview") return new("preview", Preview: translated.Context,
                RollRequirement: staged.RollRequirement, Revision: context.Saved.MutationRevision);
            if (translated.Batch is not { } batch) return new("unresolved", Reason: translated.Reason);
            if (intent.TableFacts is not null)
            {
                if (staged.TableEvidence is not { } table || batch.MagicCast is not { } castChange ||
                    !Guid.TryParse(context.Capabilities.OwnerId, out var actor) || table.ActorId != actor ||
                    table.RollRequirement != staged.RollRequirement || table.Facts != intent.TableFacts)
                    return new("unresolved", Reason: "table-evidence-unavailable");
                batch = batch with { ExpectedOriginRevision = table.OriginRevision, RequireNoInnateSpellLedger = true,
                    MagicCast = castChange with { Next = castChange.Next with { TableEvidence = table } } };
            }
            if (payload is not null)
            {
                var composed = NativeMagicLifecyclePlanTranslator.Translate(context.Saved,
                    context.Capabilities.Fingerprint, persisted, establishment!.EvaluatedPrior,
                    establishment.Steps, batch, payload);
                if (composed.Batch is null) return new("unresolved", Reason: composed.Reason);
                batch = composed.Batch;
            }
            var committed = await CommitAsync(characterId, batch, token);
            return committed with { RollRequirement = staged.RollRequirement, Revision = committed.State?.MutationRevision };
        }
        catch (RulesCoreGatewayException) { return new("casting-unavailable"); }
        catch (NotSupportedException) { return new("casting-unavailable"); }
        catch (InvalidOperationException) { return new("conflict"); }
        catch (Exception e) when (e is ArgumentException or JsonException or FormatException or OverflowException)
        { return new("invalid-native-response"); }
    }

    public async Task<NativeMagicVoluntaryEndView> ReadVoluntaryEndsAsync(Guid characterId, CancellationToken token = default)
    {
        try
        {
            var context = await LoadAsync(characterId, token);
            if (context is null || !context.Capabilities.Lifecycle) return new("unavailable");
            var scope = await store.GetMagicLifecycleAsync(characterId, token);
            if (scope is null) return new("unavailable");
            var ids = await authority!.ReadVoluntaryEndsAsync(context.Capabilities, context.Saved, scope, token);
            if ((await store.GetAsync(characterId, token))?.MutationRevision != context.Saved.MutationRevision)
                return new("conflict");
            return new("resolved", context.Saved.MutationRevision, scope.Revision, ids);
        }
        catch (Exception e) when (e is RulesCoreGatewayException or NotSupportedException or InvalidOperationException
            or ArgumentException or JsonException or FormatException or OverflowException)
        { return new("unavailable"); }
    }

    public async Task<NativeMagicOwnerResult> EndVoluntarilyAsync(Guid characterId,
        NativeMagicVoluntaryEndIntent intent, CancellationToken token = default)
    {
        if (intent.RequestId == Guid.Empty || !Id(intent.OccurrenceId) ||
            intent.ExpectedRevision < 0 || intent.ExpectedScopeRevision < 0)
            return new("invalid-request");
        try
        {
            var context = await LoadAsync(characterId, token);
            if (context is null || !context.Capabilities.Lifecycle) return new("lifecycle-unavailable");
            if (context.Saved.MutationRevision != intent.ExpectedRevision) return new("conflict");
            var persisted = await store.GetMagicLifecycleAsync(characterId, token);
            if (persisted is null || persisted.Revision != intent.ExpectedScopeRevision) return new("conflict");
            var plan = await authority!.PlanVoluntaryEndAsync(context.Capabilities, context.Saved, persisted, intent, token);
            if (plan is null || plan.Step.Command is not { Kind: VerifiedMagicLifecycleKind.VoluntaryEnd } command ||
                command.EventId != NativeMagicVoluntaryEnd.EventId(intent.RequestId) ||
                command.TargetId != intent.OccurrenceId || command.Tick != persisted.Tick)
                return new("unresolved");
            var translated = NativeMagicLifecyclePlanTranslator.Translate(context.Saved, context.Capabilities.Fingerprint,
                persisted, plan.EvaluatedPrior, [plan.Step]);
            return translated.Batch is null ? new("unresolved", Reason: translated.Reason)
                : await CommitAsync(characterId, translated.Batch, token);
        }
        catch (RulesCoreGatewayException) { return new("lifecycle-unavailable"); }
        catch (NotSupportedException) { return new("lifecycle-unavailable"); }
        catch (InvalidOperationException) { return new("conflict"); }
        catch (Exception e) when (e is ArgumentException or JsonException or FormatException or OverflowException)
        { return new("invalid-native-response"); }
    }

    // Server-side reference to an independently verified lifecycle event,
    // not a player declaration of elapsed time, outcome, or disposition.
    public async Task<NativeMagicOwnerResult> ApplyLifecycleAsync(Guid characterId,
        string verifiedEventReference, CancellationToken token = default)
    {
        if (!Id(verifiedEventReference)) return new("invalid-request");
        try
        {
            var context = await LoadAsync(characterId, token);
            if (context is null || !context.Capabilities.Lifecycle) return new("lifecycle-unavailable");
            var persisted = await store.GetMagicLifecycleAsync(characterId, token);
            var plan = await authority!.PlanLifecycleAsync(context.Capabilities, context.Saved,
                persisted, verifiedEventReference, token);
            if (plan is null || plan.Step.Command.EventId != verifiedEventReference)
                return new("unresolved");
            var translated = NativeMagicLifecyclePlanTranslator.Translate(context.Saved,
                context.Capabilities.Fingerprint, persisted, plan.EvaluatedPrior, [plan.Step]);
            return translated.Batch is null ? new("unresolved", Reason: translated.Reason)
                : await CommitAsync(characterId, translated.Batch, token);
        }
        catch (RulesCoreGatewayException) { return new("lifecycle-unavailable"); }
        catch (NotSupportedException) { return new("lifecycle-unavailable"); }
        catch (InvalidOperationException) { return new("conflict"); }
        catch (Exception e) when (e is ArgumentException or JsonException or FormatException or OverflowException)
        { return new("invalid-native-response"); }
    }
}
