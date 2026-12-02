using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Characters;

// Exact D event shape, including field order for D's default-serializer
// semantic digest. Only independently verified server events enter this DTO.
public enum VerifiedMagicLifecycleKind
{
    Establish, AdvanceTime, AdvanceTurn, Rest, Damage, Condition, ActivityLost,
    AnchorLost, Sustain, VoluntaryEnd, Expire, Dispel, Suppress, Resume, Oppose, Trigger, InterferenceNoEffect
}
public sealed record VerifiedMagicLifecycleCommand(string EventId, long ExpectedRevision,
    VerifiedMagicLifecycleKind Kind, long Tick, string ActorId, string PolicyId,
    string? TargetId = null, CharacterMagicOccurrence? Establishment = null,
    int? Coexistence = null, string[]? ReplaceOccurrenceIds = null,
    int? Disposition = null, string? MaintenanceId = null,
    string? ActionReceiptId = null, string? ActionType = null, long? NextDeadline = null,
    string? SuppressionId = null, long? SuppressionExpiresAt = null,
    string? ObservableKind = null, int? OpposingEffectiveLevel = null, string? EvidenceId = null);

public sealed record VerifiedMagicLifecycleStep(VerifiedMagicLifecycleCommand Command, JsonNode Response);
public sealed record NativeMagicLifecycleTranslation(string Status,
    CharacterVerifiedIntegerBatch? Batch = null, string? Reason = null);

/// <summary>Consume D's independently authorized results, not caller-created
/// lifecycle state. Scope and root revisions are independent. Multi-step
/// operations must pass each successive exact Core result in order. No
/// external action consumption or deferred payload execution is supported
/// by this first character-local adapter; reject rather than partially apply.
/// </summary>
public static class NativeMagicLifecyclePlanTranslator
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    private static bool Id(string? id) => id is { Length: > 0 and <= 256 } &&
        id == id.Trim() && !id.Any(char.IsControl);
    public static string Digest(VerifiedMagicLifecycleCommand command) =>
        Convert.ToHexString(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(
            command with { ExpectedRevision = 0 })));

    public static NativeMagicLifecycleTranslation Translate(CharacterStateView saved, string fingerprint,
        CharacterMagicLifecycleState? persisted, CharacterMagicLifecycleState evaluatedPrior,
        IReadOnlyList<VerifiedMagicLifecycleStep> steps, CharacterVerifiedIntegerBatch? enclosing = null,
        CharacterMagicPersistentPayload? persistentPayload = null)
    {
        NativeMagicLifecycleTranslation Fail(string reason) => new("unresolved", Reason: reason);
        try
        {
            if (saved.ReadOnly || saved.CharacterId == Guid.Empty ||
                saved.MutationRevision is not long rootRevision || rootRevision is < 0 or long.MaxValue ||
                fingerprint is not { Length: 64 } || !fingerprint.All(char.IsAsciiHexDigitLower) ||
                evaluatedPrior.ScopeId != saved.CharacterId.ToString("D") ||
                evaluatedPrior.Fingerprint != fingerprint || evaluatedPrior.RulesetId != "first-party-001" ||
                steps is not { Count: >= 1 and <= 1200 } ||
                enclosing is not null && (enclosing.ExpectedRevision != rootRevision ||
                    enclosing.MagicLifecycle is not null || enclosing.SpellAcquisition is not null ||
                    enclosing.MagicCast is { Next.Event.State: not CharacterMagicCastState.Completed }))
                return Fail("lifecycle-scope-mismatch");

            if (persistentPayload is not null && enclosing?.MagicCast is null)
                return Fail("persistent-cast-required");
            var current = evaluatedPrior;
            bool payloadAttached = false;
            foreach (var step in steps)
            {
                var command = step.Command;
                if (command is null || !Id(command.EventId) || !Id(command.PolicyId) ||
                    !Id(command.EvidenceId) || !Enum.IsDefined(command.Kind) ||
                    command.ActorId != current.ScopeId || command.ExpectedRevision != current.Revision ||
                    command.Tick < current.Tick)
                    return Fail("lifecycle-command-mismatch");
                if (command.Kind is VerifiedMagicLifecycleKind.Trigger or VerifiedMagicLifecycleKind.Sustain ||
                    command.ActionReceiptId is not null || command.ActionType is not null)
                    return Fail("external-action-or-activation-unavailable");
                if (command.Kind == VerifiedMagicLifecycleKind.Establish && enclosing?.MagicCast is not null &&
                    (persistentPayload is null || payloadAttached ||
                        persistentPayload.OccurrenceId != command.Establishment?.Id))
                    return Fail("persistent-cast-payload-unavailable");
                var response = step.Response;
                if (response["status"]?.GetValue<string>() != "resolved" ||
                    response["activation"] is not null ||
                    response["snapshot"]?.Deserialize<CharacterMagicLifecycleState>(Wire) is not { } next ||
                    next.Tick != command.Tick || next.Revision != current.Revision + 1)
                    return Fail("lifecycle-result-unresolved");
                // D does not carry consumer-owned frozen C payloads.
                next = next with { PersistentPayloads = current.PersistentPayloads };
                if (command.Kind == VerifiedMagicLifecycleKind.Establish && persistentPayload is not null)
                {
                    var cast = enclosing!.MagicCast!.Next.Event.Context;
                    var plan = persistentPayload.Plan;
                    if (plan.CastId != cast.Identity.EventId || plan.SpellId != cast.Identity.SpellId ||
                        plan.SourceOccurrenceId != cast.Identity.OccurrenceId ||
                        plan.CasterId != cast.Identity.CasterId || plan.TargetId != cast.Identity.TargetRef ||
                        plan.ActualTier != cast.Identity.ActualTier || plan.EffectiveTier != cast.EffectiveTier ||
                        persistentPayload.GrantId != cast.Identity.GrantId ||
                        persistentPayload.SourceId != cast.SourceId || persistentPayload.FormId != cast.Identity.FormId)
                        return Fail("persistent-payload-cast-mismatch");
                    next = next with { PersistentPayloads = current.PersistentPayloads.Append(persistentPayload).ToArray() };
                    payloadAttached = true;
                }
                var added = CharacterMagicLifecycleState.ValidateTransition(current, next);
                if (added.Length != 1 || next.Receipts[^1] is not { } receipt ||
                    receipt.EventId != command.EventId || receipt.Digest != Digest(command) ||
                    receipt.ConsumedActionId is not null)
                    return Fail("lifecycle-receipt-mismatch");
                // Check identity of the newly established occurrence, not
                // its policy. D resolves the allowed lifecycle changes.
                var created = next.Occurrences.Where(x =>
                    !current.Occurrences.Any(o => o.Id == x.Id)).ToArray();
                if (command.Kind == VerifiedMagicLifecycleKind.Establish)
                {
                    if (command.Establishment is not { } establishment ||
                        created.Length != 1 ||
                        JsonSerializer.Serialize(created[0], Wire) != JsonSerializer.Serialize(establishment, Wire))
                        return Fail("lifecycle-establishment-mismatch");
                }
                else if (created.Length != 0 || command.Establishment is not null)
                    return Fail("unexpected-lifecycle-establishment");
                current = next;
            }
            if (persistentPayload is not null && !payloadAttached)
                return Fail("persistent-payload-not-established");
            var change = new CharacterMagicLifecycleChange(persisted, evaluatedPrior, current);
            var events = change.Validate(saved.CharacterId);
            var allEvents = (enclosing?.EventIds ?? []).Concat(events).ToArray();
            if (allEvents.Length > 1200 || allEvents.Distinct(StringComparer.Ordinal).Count() != allEvents.Length)
                return Fail("lifecycle-event-conflict");
            var batch = (enclosing ?? new CharacterVerifiedIntegerBatch(rootRevision, [], []))
                with { EventIds = allEvents, MagicLifecycle = change };
            return new("resolved", batch);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException or
            FormatException or OverflowException)
        { return Fail("invalid-lifecycle-result"); }
    }
}
