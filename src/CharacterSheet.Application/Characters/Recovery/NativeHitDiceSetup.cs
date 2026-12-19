using System.Text.Json.Nodes;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Characters;

public sealed record NativeHitDiceSetupPool(Guid OccurrenceId, string ClassId, int Faces, int Maximum);
public sealed record NativeHitDiceSetupDeclaration(Guid EventId, long ExpectedRevision,
    IReadOnlyList<CharacterHealthPoolAllocation>? Balances);

public static class NativeHitDiceSetup
{
    public static IReadOnlyList<NativeHitDiceSetupPool> Inspect(CharacterStateView state,
        VerifiedNativeRestPrimarySnapshot primary)
    {
        if (state.ReadOnly || state.CharacterId != primary.CharacterId ||
            state.MutationRevision is not (>= 0 and < long.MaxValue) ||
            state.MutationRevision != primary.CharacterRevision || primary.OriginRevision < 0 ||
            primary.Fingerprint is not { Length: 64 } fingerprint || !fingerprint.All(char.IsAsciiHexDigitLower) ||
            (state.RulesInputs ?? []).Any(x => CharacterNativeHealthKeys.IsLegacyDice(x.Key) ||
                x.Key.StartsWith(CharacterNativeHealthKeys.HitDiePrefix, StringComparison.Ordinal)))
            return [];
        if (primary.Projection is not JsonObject projection || Integer(projection, "contractVersion") != 1 ||
            Text(projection, "rulesetId") != "first-party-001" || Text(projection, "fingerprint") != fingerprint ||
            Text(projection, "status") is not ("resolved" or "partial"))
            return [];
        return ReadEntitlements(projection);
    }

    public static IReadOnlyList<NativeHitDiceSetupPool> ReadEntitlements(JsonNode projection)
    {
        if (projection["hitDieEntitlements"] is not JsonObject dice || Text(dice, "status") != "resolved" ||
            dice["pools"] is not JsonArray { Count: >= 1 and <= 100 } pools)
            return [];
        var result = new List<NativeHitDiceSetupPool>();
        var ids = new HashSet<Guid>();
        foreach (var source in pools)
        {
            if (source is not JsonObject pool || !Guid.TryParseExact(Text(pool, "occurrenceId"), "D", out var id) ||
                id == Guid.Empty || id.ToString("D") != Text(pool, "occurrenceId") || !ids.Add(id) ||
                Text(pool, "sourceId") is not { Length: > 0 } classId ||
                Integer(pool, "faces") is not (>= 1 and <= 1000) ||
                Integer(pool, "maximum") is not (>= 1 and <= 1000))
                return [];
            result.Add(new(id, classId, Integer(pool, "faces")!.Value, Integer(pool, "maximum")!.Value));
        }
        return result.AsReadOnly();
    }

    public static CharacterVerifiedIntegerBatch? Plan(CharacterStateView state,
        VerifiedNativeRestPrimarySnapshot primary, NativeHitDiceSetupDeclaration? declaration)
    {
        if (declaration is null || declaration.EventId == Guid.Empty ||
            declaration.ExpectedRevision != state.MutationRevision ||
            declaration.Balances is not { Count: >= 1 and <= 100 } balances)
            return null;
        var pools = Inspect(state, primary);
        if (pools.Count != balances.Count ||
            balances.Any(b => b is null || b.Remaining < 0) ||
            balances.Select(b => b.OccurrenceId).Distinct().Count() != balances.Count ||
            !pools.All(pool => balances.Any(b => b.OccurrenceId == pool.OccurrenceId && b.Remaining <= pool.Maximum)))
            return null;
        return new(declaration.ExpectedRevision, ["native-hit-dice-setup:" + declaration.EventId.ToString("D")],
            [], balances.Select(balance => new CharacterHealthInputChange(
                CharacterNativeHealthKeys.HitDie(balance.OccurrenceId), null, new(balance.Remaining))).ToArray(),
            ExpectedOriginRevision: primary.OriginRevision);
    }

    private static string? Text(JsonObject obj, string key) =>
        obj[key] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
    private static int? Integer(JsonObject obj, string key) =>
        obj[key] is JsonValue value && value.TryGetValue<int>(out var number) ? number : null;
}
