using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Characters;

/// <summary>Bounded C adapter for independently verified, same-root outcomes.
/// The owner must establish the exact canonical definition/source, completed
/// cast proposal, authorized target, health snapshot, rolls and effect result.
/// No damage application, persistent effects, external targets, or rule
/// arithmetic is implemented here. Never expose this as a browser contract.</summary>
public static class NativeLocalMagicEffectTranslator
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    private sealed record Entitlement(string OccurrenceId, string SourceId, int Faces, int Maximum);
    private sealed record Pool(Entitlement Entitlement, int Remaining);
    private sealed record Temp(string GrantId, int Remaining);
    private sealed record Health(string OwnerId, long Revision, int MaximumHitPoints,
        int CurrentHitPoints, Temp? TemporaryHitPoints, bool Dead, bool StableAtZero, Pool[] HitDice);
    private sealed record Command(string EventId, long ExpectedRevision, int Operation, int Amount,
        string? TemporaryGrantId, int? TemporaryChoice);
    private sealed record HealthResult(string Status, Health State, int? HitPointsRegained, bool RecoveredFromZero);
    private sealed record Outcome(string TargetId, string ComponentId, int Kind, int? Amount,
        Command? HealthCommand, HealthResult? HealthResult);
    private sealed record Target(string TargetId, string DeliveryOutcome, Outcome[] Outcomes);
    private sealed record Result(string Status, string CastId, string DefinitionId, string SourceRelease,
        int SourcePage, Target[] Targets, JsonArray Persistent);
    private static bool Id(string? s) => s is { Length: > 0 and <= 160 } &&
        s == s.Trim() && !s.Any(char.IsControl);
    private static string ChildId(string castId, string targetId, string component) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(new[] { castId, targetId, component }))));
    internal static string OutcomeId(string castId, string definitionId) =>
        "native-effect:" + Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
            JsonSerializer.Serialize(new[] { castId, definitionId }))));

    public static VerifiedLocalCastingOutcome? Translate(CharacterStateView saved,
        CharacterMagicCastContext context, string verifiedDefinitionId, string verifiedSourceRelease,
        int verifiedSourcePage, JsonNode response, JsonNode? verifiedPriorHealth)
    {
        try
        {
            var id = context.Identity;
            var character = saved.CharacterId.ToString("D");
            if (saved.ReadOnly || saved.CharacterId == Guid.Empty ||
                saved.MutationRevision is not long revision || revision is < 0 or long.MaxValue ||
                id.CasterId != character || id.TargetRef != character || id.EncounterId is not null ||
                id.RulesetId != "first-party-001" || id.Fingerprint is not { Length: 64 } ||
                !id.Fingerprint.All(char.IsAsciiHexDigitLower) ||
                !Id(verifiedDefinitionId) || !Id(verifiedSourceRelease) || verifiedSourcePage <= 0 ||
                response.Deserialize<Result>(Wire) is not { Status: "resolved" } plan ||
                plan.CastId != id.EventId || plan.DefinitionId != verifiedDefinitionId ||
                plan.SourceRelease != verifiedSourceRelease || plan.SourcePage != verifiedSourcePage ||
                plan.Persistent is not { Count: 0 } || plan.Targets is not { Length: 1 } ||
                plan.Targets[0] is not { } target || target.TargetId != character ||
                target.DeliveryOutcome is not ("full" or "partial" or "negated") ||
                target.Outcomes is not { Length: <= 1 })
                return null;
            var resultEvent = OutcomeId(id.EventId, verifiedDefinitionId);
            if (target.Outcomes.Length == 0)
                // An authoritative miss/negated delivery is a legitimate
                // completed cast, but an unexplained empty full result is not.
                return target.DeliveryOutcome == "negated"
                    ? new(context, revision, [resultEvent], []) : null;

            if (target.DeliveryOutcome != "full" || target.Outcomes[0] is not { } effect ||
                effect.TargetId != character || !Id(effect.ComponentId) ||
                effect.Kind is not (1 or 2) || effect.Amount is not (>= 0 and <= 1_000_000) ||
                effect.HealthCommand is not { } command ||
                effect.HealthResult is not { Status: "resolved", RecoveredFromZero: false, State: { } next } healthResult ||
                command.EventId != ChildId(id.EventId, character, effect.ComponentId) ||
                command.ExpectedRevision != revision || command.Amount != effect.Amount ||
                command.Operation != (effect.Kind == 1 ? 0 : 2) ||
                verifiedPriorHealth?.Deserialize<Health>(Wire) is not { } before ||
                before.OwnerId != character || before.Revision != revision ||
                before.Dead || before.StableAtZero || saved.CurrentHitPoints is not > 0 ||
                saved.CurrentHitPoints != before.CurrentHitPoints ||
                before.MaximumHitPoints is not (>= 1 and <= 1_000_000) ||
                before.CurrentHitPoints > before.MaximumHitPoints ||
                saved.DeathSaves.Successes != 0 || saved.DeathSaves.Failures != 0 ||
                next.OwnerId != character || next.Revision != revision + 1 ||
                next.MaximumHitPoints != before.MaximumHitPoints || next.Dead || next.StableAtZero ||
                next.CurrentHitPoints < before.CurrentHitPoints || next.CurrentHitPoints > before.MaximumHitPoints ||
                before.HitDice is null || next.HitDice is null || !before.HitDice.SequenceEqual(next.HitDice))
                return null;
            var inputs = saved.RulesInputs ?? [];
            if (inputs.Any(x => CharacterNativeHealthKeys.IsLegacyDice(x.Key) ||
                CharacterNativeHealthKeys.IsLegacyTemporary(x.Key))) return null;
            var pools = inputs.Where(x => x.Key.StartsWith(CharacterNativeHealthKeys.HitDiePrefix,
                StringComparison.Ordinal)).ToArray();
            if (before.HitDice.Length > 100 || before.HitDice.Length != pools.Length ||
                before.HitDice.Any(p => p is null || p.Entitlement is null ||
                    !Guid.TryParseExact(p.Entitlement.OccurrenceId, "D", out var occurrence) ||
                    occurrence == Guid.Empty || p.Remaining < 0 ||
                    p.Remaining > p.Entitlement.Maximum ||
                    !pools.Any(row => row.Kind == CharacterRulesInputKinds.Resource &&
                        row.Key == CharacterNativeHealthKeys.HitDie(occurrence) &&
                        row.IntegerValue == p.Remaining)) ||
                before.HitDice.Select(p => p.Entitlement.OccurrenceId).Distinct(StringComparer.Ordinal).Count() != pools.Length)
                return null;

            var tempRow = inputs.SingleOrDefault(x => x.Key == CharacterNativeHealthKeys.TemporaryHitPoints);
            var grantRow = inputs.SingleOrDefault(x => x.Key == CharacterNativeHealthKeys.TemporaryGrant);
            if (tempRow is not null && (tempRow.Kind != CharacterRulesInputKinds.Resource ||
                    tempRow.IntegerValue is not (>= 0 and <= 1_000_000)) ||
                grantRow is not null && (grantRow.Kind != CharacterRulesInputKinds.StringFact || !Id(grantRow.TextValue)) ||
                (before.TemporaryHitPoints is { } old
                    ? !Id(old.GrantId) || old.Remaining <= 0 || old.Remaining != tempRow?.IntegerValue ||
                        old.GrantId != grantRow?.TextValue
                    : tempRow?.IntegerValue is not (null or 0) || grantRow is not null))
                return null;
            var events = new[] { resultEvent, command.EventId };
            if (effect.Kind == 1)
            {
                if (before.TemporaryHitPoints != next.TemporaryHitPoints ||
                    command.TemporaryGrantId is not null || command.TemporaryChoice is not null ||
                    healthResult.HitPointsRegained != next.CurrentHitPoints - before.CurrentHitPoints)
                    return null;
                // Apply only the already resolved final state, never the
                // original health command a second time.
                return new(context, revision, events, next.CurrentHitPoints == before.CurrentHitPoints ? [] :
                    [new(CharacterIntegerStateMutationTarget.CurrentHitPoints,
                        CharacterIntegerStateMutationOperation.Set, next.CurrentHitPoints,
                        ExpectedValue: before.CurrentHitPoints)]);
            }
            if (next.CurrentHitPoints != before.CurrentHitPoints ||
                healthResult.HitPointsRegained is not null ||
                command.TemporaryGrantId != command.EventId)
                return null;
            if (next.TemporaryHitPoints == before.TemporaryHitPoints)
                return new(context, revision, events, []);
            if (next.TemporaryHitPoints is not { } replacement || replacement.GrantId != command.EventId ||
                replacement.Remaining is not (> 0 and <= 1_000_000))
                return null;
            var changes = new List<CharacterHealthInputChange>();
            if (replacement.Remaining != tempRow?.IntegerValue)
                changes.Add(new(CharacterNativeHealthKeys.TemporaryHitPoints,
                    tempRow is null ? null : new(tempRow.IntegerValue), new(replacement.Remaining)));
            changes.Add(new(CharacterNativeHealthKeys.TemporaryGrant,
                grantRow is null ? null : new(TextValue: grantRow.TextValue), new(TextValue: replacement.GrantId)));
            return new(context, revision, events, [], changes);
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException or
            FormatException or OverflowException)
        { return null; }
    }
}
