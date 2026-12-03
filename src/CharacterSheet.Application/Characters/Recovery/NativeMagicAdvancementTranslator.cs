using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Characters;

/// <summary>Trusted planner must independently re-evaluate actual advancement,
/// authenticated owner, exact old/new native requests and selected balance
/// policy. Null means no authority is available, not "no entitlement".
/// No production implementation is registered on this branch.</summary>
public interface INativeMagicAdvancementAuthority
{
    bool IsConfigured => true;
    bool AcquisitionUsesCurrentLevel => false;
    Task<NativeMagicAdvancementDecision?> PlanAsync(CharacterBuildView build, CharacterStateView state,
        CharacterAdvancementPlanView reviewed, CharacterClassAdvancementRequest request,
        Guid occurrenceId, string eventId, CancellationToken token);
}

/// <summary>Operation 0=first entitlement, 2=managed advance. Operation -1
/// is an independently verified absence of ordinary entitlement before AND
/// after advancement (no managed or legacy balance). Not a Core enum value.
/// No player or HTTP binding is allowed for this decision.</summary>
public sealed record NativeMagicAdvancementDecision(string OwnerId, string Fingerprint,
    int Operation, JsonNode? OrdinaryResponse,
    JsonNode? ClassDecisionResponse = null);

public static class NativeMagicAdvancementTranslator
{
    public static CharacterVerifiedIntegerBatch? Translate(CharacterStateView state, CharacterBuildView build,
        CharacterAdvancementPlanView reviewed, CharacterClassAdvancementRequest request,
        Guid occurrence, string eventId, NativeMagicAdvancementDecision decision)
    {
        try
        {
            if (state.ReadOnly || build.ReadOnly || state.CharacterId != build.CharacterId ||
                state.MutationRevision is not long revision || revision < 0 || revision == long.MaxValue ||
                build.MutationRevision != revision || !reviewed.CanApply || request.ConfigureCurrentLevel ||
                occurrence == Guid.Empty || request.ClassAdvancementEntryId is Guid expected && expected != occurrence ||
                reviewed.ClassAdvancementEntryId != (request.ClassAdvancementEntryId ?? Guid.Empty) ||
                reviewed.TargetClassLevel != reviewed.CurrentClassLevel + 1 ||
                request.HitDieValue is not (> 0 and <= 1000) || reviewed.HitDieValue != request.HitDieValue ||
                decision.Fingerprint is not { Length: 64 } || !decision.Fingerprint.All(char.IsAsciiHexDigitLower) ||
                string.IsNullOrWhiteSpace(decision.OwnerId) || decision.OwnerId.Length > 160 ||
                decision.OwnerId != decision.OwnerId.Trim() || decision.OwnerId.Any(char.IsControl))
                return null;
            var track = build.ProgressionEntries.SingleOrDefault(x => x.Id == occurrence);
            if (reviewed.CurrentClassLevel == 0 ? track is not null :
                track is null || track.RuleConceptKey != reviewed.ClassConceptKey ||
                    track.Level != reviewed.CurrentClassLevel || track.Kind != CharacterBuildAdvancementKinds.Class)
                return null;
            var inputs = state.RulesInputs ?? [];
            if (inputs.Any(r => CharacterOrdinaryCastingState.IsLegacyOrdinary(r.Key))) return null;
            var rows = inputs.Where(r => CharacterNativeMagicKeys.IsManaged(r.Key)).ToArray();
            if (rows.Length > 1 || rows.Any(r => r.Key != CharacterOrdinaryCastingState.Key ||
                r.Kind != CharacterRulesInputKinds.StringFact || r.TextValue is null)) return null;
            var previous = rows.Length == 0 ? null : CharacterOrdinaryCastingState.Decode(rows[0].TextValue!);
            CharacterOrdinaryCastingChange? ordinary = null;
            if (decision.Operation == 0 && previous is null && decision.OrdinaryResponse is { } initial)
            {
                ordinary = NativeOrdinaryCastingPlanTranslator.TranslateVerifiedOperation(state, decision.OwnerId,
                    decision.Fingerprint, eventId, 0, initial)?.OrdinaryCasting;
                if (ordinary is null) return null;
            }
            else if (decision.Operation == 2 && previous is not null && decision.OrdinaryResponse is { } advance)
            {
                var translated = NativeOrdinaryCastingPlanTranslator.TranslateVerifiedAdvancement(state,
                    decision.OwnerId, decision.Fingerprint, eventId, advance);
                if (translated.Status != "resolved") return null;
                ordinary = translated.Change;
            }
            else if (decision.Operation != -1 || previous is not null || decision.OrdinaryResponse is not null)
                return null;
            // Both decisions originate from a trusted server-side planner.
            // No public request can supply resolved outcomes or opt out of a
            // required class decision. The same batch owns the Origin lock.
            CharacterEarnedClassDecisions? classDecisions = null;
            if (decision.ClassDecisionResponse is { } response)
            {
                classDecisions = ReadClassDecisions(response, state, reviewed,
                    occurrence, decision.Fingerprint);
                if (classDecisions is null) return null;
            }
            else if (reviewed.RequiresResolvedDecisions) return null;
            var change = new CharacterVerifiedAdvancementChange(eventId, occurrence, reviewed.ClassConceptKey,
                reviewed.CurrentClassLevel, reviewed.TargetClassLevel, request.HitDieValue.Value,
                request.SelectedOptions ?? new Dictionary<string, string>(), previous, decision.Fingerprint,
                classDecisions);
            change.Validate();
            return new(revision, [eventId], [], ExpectedOriginRevision: classDecisions?.ExpectedOriginRevision,
                OrdinaryCasting: ordinary, Advancement: change);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or
            System.Text.Json.JsonException or OverflowException or FormatException)
        { return null; }
    }

    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    // Generic wire shape shared by Core's detached acquisition plans.
    // Do not bind to a particular class, expression, feature or grant type.
    private sealed record ResolvedPlan(long ExpectedCharacterRevision, long? ExpectedOriginRevision,
        string RulesetId, string Fingerprint, string ClassConceptKey, Guid? AdvancementOccurrenceId,
        int TargetLevel, IReadOnlyList<CharacterResolvedClassDecision> Decisions, Guid ProposedOccurrenceId);

    public static CharacterEarnedClassDecisions? ReadClassDecisions(JsonNode response, CharacterStateView state,
        CharacterAdvancementPlanView review, Guid occurrence, string fingerprint)
    {
        if (response is not JsonObject envelope ||
            envelope["contractVersion"]?.GetValue<int>() != 1 ||
            envelope["rulesetId"]?.GetValue<string>() != "first-party-001" ||
            envelope["fingerprint"]?.GetValue<string>() != fingerprint ||
            envelope["characterId"]?.GetValue<string>() != state.CharacterId.ToString("D") ||
            envelope["committed"]?.GetValue<bool>() != false ||
            envelope["result"] is not JsonObject result ||
            result["status"]?.GetValue<string>() != "resolved" ||
            result["plan"]?.Deserialize<ResolvedPlan>(Wire) is not { } plan ||
            review.NativeFingerprint != fingerprint ||
            plan.ExpectedCharacterRevision != state.MutationRevision ||
            plan.ExpectedOriginRevision is not >= 0 ||
            plan.RulesetId != "first-party-001" || plan.Fingerprint != fingerprint ||
            plan.ClassConceptKey != review.ClassConceptKey ||
            plan.AdvancementOccurrenceId != (review.CurrentClassLevel == 0 ? (Guid?)null : occurrence) ||
            plan.ProposedOccurrenceId != occurrence ||
            plan.TargetLevel != review.TargetClassLevel ||
            plan.Decisions is not { Count: > 0 and <= 64 })
            return null;
        return new(plan.RulesetId, plan.ExpectedOriginRevision, plan.Decisions);
    }
}
