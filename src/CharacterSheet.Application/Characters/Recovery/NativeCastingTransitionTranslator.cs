using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Characters;

/// <summary>Independently authorized operation and exact saved event.
/// Caller loads the owner, catalog, revision, grants, action claims and
/// applicable targets. This internal DTO is never a browser request.
/// </summary>
public sealed record VerifiedCastingTransitionInput(CharacterMagicCastIdentity Identity,
    long ExpectedRevision, int Phase, CharacterMagicCastEvent? PriorEvent,
    CharacterMagicTableFacts? TableFacts = null);

/// <summary>Already independently verified same-root effect outcome. Its
/// producer must bind the exact B/C handoff, target, rule fingerprint,
/// rolls and health authority. No pending/cross-root effect may use this
/// bounded adapter. Empty changes are legitimate for resolved no-effect.</summary>
public sealed record VerifiedLocalCastingOutcome(CharacterMagicCastContext Context,
    long ExpectedRevision, IReadOnlyList<string> EventIds,
    IReadOnlyList<CharacterIntegerStateMutation> Mutations,
    IReadOnlyList<CharacterHealthInputChange>? HealthInputs = null);

public sealed record NativeCastingTransitionTranslation(string Status,
    CharacterMagicCastContext? Context = null, CharacterVerifiedIntegerBatch? Batch = null,
    string? Reason = null);

/// <summary>B wire adapter. Does not authorize a cast or construct local
/// outcomes. No public endpoint consumes this adapter, and no production
/// effect/claim provider is installed. A completion cannot be reduced to
/// a resource debit; it requires a separately verified local effect result.</summary>
public static class NativeCastingTransitionTranslator
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    private sealed record Material(string InventoryOccurrenceId, int ExpectedQuantity, int NextQuantity);
    private sealed record Handoff(CharacterMagicCastContext Context, long ExpectedRevision);
    private static bool Id(string? x) => x is { Length: > 0 and <= 160 } &&
        x == x.Trim() && !x.Any(char.IsControl);

    public static NativeCastingTransitionTranslation Translate(CharacterStateView saved,
        string fingerprint, VerifiedCastingTransitionInput input, JsonNode response,
        VerifiedLocalCastingOutcome? outcome = null)
    {
        NativeCastingTransitionTranslation Fail(string reason) => new("unresolved", Reason: reason);
        try
        {
            var id = input.Identity;
            if (saved.ReadOnly || saved.CharacterId == Guid.Empty ||
                saved.MutationRevision != input.ExpectedRevision || input.ExpectedRevision is < 0 or long.MaxValue ||
                id.CasterId != saved.CharacterId.ToString("D") || id.RulesetId != "first-party-001" ||
                fingerprint is not { Length: 64 } || !fingerprint.All(char.IsAsciiHexDigitLower) ||
                id.Fingerprint != fingerprint || input.Phase is < 0 or > 3 ||
                response["status"]?.GetValue<string>() != "resolved" ||
                response["committed"]?.GetValue<bool>() != false ||
                response["context"]?.Deserialize<CharacterMagicCastContext>(Wire) is not { } context ||
                context.Identity != id)
                return Fail("casting-plan-identity-mismatch");

            // B's phase zero is only a read-only evaluation. Never create a
            // receipt or accept a payment preview as expenditure.
            if (input.Phase == 0)
                return input.PriorEvent is null && outcome is null &&
                    response["nextEvent"] is null && response["completionPayment"] is null &&
                    response["completionMaterials"] is null && response["completionHandoff"] is null
                    ? new("preview", context) : Fail("invalid-preflight");

            // No encounter state is owned by this root. Even a self-targeted
            // encounter cast requires an external action transaction.
            if (id.EncounterId is not null || id.TargetRef != saved.CharacterId.ToString("D"))
                return Fail("external-casting-scope-unsupported");
            var next = response["nextEvent"]?.Deserialize<CharacterMagicCastEvent>(Wire);
            if (next is null || next.Context != context || (int)next.State != input.Phase - 1)
                return Fail("casting-event-phase-mismatch");
            var receipt = new CharacterMagicCastReceipt(input.ExpectedRevision, next);
            if (!CharacterMagicCastReceipt.MatchesPrior(input.PriorEvent, receipt))
                return Fail("casting-event-conflict");

            if (input.Phase != 2)
            {
                if (outcome is not null || response["completionPayment"] is not null ||
                    response["completionMaterials"] is not null || response["completionHandoff"] is not null ||
                    input.Phase == 3 && response["paymentPreview"] is not null)
                    return Fail("unexpected-casting-completion");
                return new("resolved", context, new(input.ExpectedRevision, [receipt.ReceiptId], [],
                    MagicCast: new(input.PriorEvent, receipt)));
            }

            // B's completion handoff is staged only. An independently
            // verified C outcome for this same root must be available
            // before the payment and terminal receipt can be committed.
            if (response["paymentPreview"] is not null ||
                response["completionHandoff"]?.Deserialize<Handoff>(Wire) is not { } handoff ||
                handoff.Context != context || handoff.ExpectedRevision != input.ExpectedRevision ||
                outcome is null || outcome.Context != context ||
                outcome.ExpectedRevision != input.ExpectedRevision ||
                outcome.EventIds is not { Count: >= 1 and <= 1199 } outcomeEvents ||
                outcomeEvents.Any(x => !Id(x) || x == receipt.ReceiptId) ||
                outcomeEvents.Distinct(StringComparer.Ordinal).Count() != outcomeEvents.Count ||
                outcome.Mutations is null ||
                outcome.Mutations.Any(m => m is null ||
                    m.Target != CharacterIntegerStateMutationTarget.CurrentHitPoints))
                return Fail("verified-local-effect-outcome-unavailable");

            CharacterOrdinaryCastingChange? payment = null;
            if (id.PaymentRoute == 0)
            {
                var inputs = saved.RulesInputs ?? [];
                var managed = inputs.Where(x => CharacterNativeMagicKeys.IsManaged(x.Key)).ToArray();
                if (managed.Length != 1 || managed[0].Kind != CharacterRulesInputKinds.StringFact ||
                    managed[0].Key != CharacterOrdinaryCastingState.Key || managed[0].TextValue is not string encoded ||
                    inputs.Any(x => CharacterOrdinaryCastingState.IsLegacyOrdinary(x.Key)) ||
                    response["completionPayment"]?.Deserialize<OrdinaryCastingPlan>(Wire) is not { } plan ||
                    plan.Mutations is not { Count: 1 } ||
                    plan.Mutations[0] is not { } debit || debit.Next >= debit.Expected ||
                    plan.TierUsage is { } tier && (tier.NextMask & tier.ExpectedMask) != tier.ExpectedMask)
                    return Fail("ordinary-payment-unavailable");
                var translated = NativeOrdinaryCastingPlanTranslator.Translate(
                    CharacterOrdinaryCastingState.Decode(encoded), plan);
                if (translated.Status != "resolved" || translated.Change is null)
                    return Fail(translated.Reason ?? "ordinary-payment-unresolved");
                payment = translated.Change;
            }
            else if (id.PaymentRoute != 1 || response["completionPayment"] is not null)
                return Fail("casting-payment-route-unresolved");
            var materials = response["completionMaterials"]?.Deserialize<Material[]>(Wire);
            if (materials is null || materials.Length > 64) return Fail("casting-materials-unresolved");
            var debits = new List<CharacterMagicMaterialDebit>();
            foreach (var material in materials)
            {
                if (material is null || !Guid.TryParseExact(material.InventoryOccurrenceId, "D", out var occurrence) ||
                    occurrence == Guid.Empty || material.InventoryOccurrenceId != occurrence.ToString("D") ||
                    material.NextQuantity < 0 || material.ExpectedQuantity <= material.NextQuantity ||
                    saved.InventoryItemOccurrences.SingleOrDefault(x => x.Id == occurrence)?.Quantity != material.ExpectedQuantity ||
                    debits.Any(x => x.OccurrenceId == occurrence))
                    return Fail("casting-material-state-stale");
                debits.Add(new(occurrence, material.ExpectedQuantity, material.NextQuantity));
            }
            return new("resolved", context, new(input.ExpectedRevision,
                new[] { receipt.ReceiptId }.Concat(outcomeEvents).ToArray(), outcome.Mutations,
                outcome.HealthInputs, OrdinaryCasting: payment,
                MagicCast: new(input.PriorEvent, receipt, debits)));
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException or
            FormatException or OverflowException)
        { return Fail("invalid-casting-transition"); }
    }
}
