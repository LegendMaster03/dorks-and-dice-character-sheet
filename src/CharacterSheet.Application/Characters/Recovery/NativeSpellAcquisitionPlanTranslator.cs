using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Characters;

/// <summary>Adapter for independently authorized Core A results. The owner,
/// event, opportunity, catalog, current decisions and receipt history come
/// from the trusted host, not a browser. No grant or capacity calculation.
/// </summary>
public static class NativeSpellAcquisitionPlanTranslator
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    private sealed record Acquisition(string AcquisitionEventId, string ClassId,
        string OccurrenceId, string SpellId, string OpportunityId);
    private sealed record Decision(string OccurrenceId, string SpellId);
    private static Acquisition ToAcquired(CharacterSpellAcquisitionReceipt r) =>
        new(r.EventId, r.ClassId, r.OccurrenceId.ToString("D"), r.SpellId!, r.OpportunityId);

    private static bool SetMatches<T>(IEnumerable<T> expected, JsonNode? node) where T : notnull
    {
        var values = node?.Deserialize<T[]>(Wire);
        if (values is null || values.Any(v => v is null)) return false;
        var set = expected.ToHashSet();
        return values.Length == set.Count && set.SetEquals(values);
    }

    public static CharacterVerifiedIntegerBatch? Translate(CharacterStateView saved,
        string verifiedOwnerId, CharacterSpellAcquisitionReceipt expected,
        IReadOnlyList<CharacterSpellAcquisitionReceipt> history,
        IReadOnlyList<string> acceptedEventIds, JsonNode response)
    {
        try
        {
            expected.Encode();
            if (saved.ReadOnly || saved.CharacterId == Guid.Empty ||
                saved.MutationRevision != expected.ExpectedRevision ||
                string.IsNullOrWhiteSpace(verifiedOwnerId) || verifiedOwnerId.Length > 256 ||
                verifiedOwnerId != verifiedOwnerId.Trim() || verifiedOwnerId.Any(char.IsControl) ||
                acceptedEventIds.Count > 16384 ||
                acceptedEventIds.Distinct(StringComparer.Ordinal).Count() != acceptedEventIds.Count ||
                acceptedEventIds.Contains(expected.EventId, StringComparer.Ordinal) ||
                history.Any(r => r.ExpectedRevision >= expected.ExpectedRevision ||
                    !acceptedEventIds.Contains(r.EventId, StringComparer.Ordinal)) ||
                response["status"]?.GetValue<string>() != "resolved" ||
                response["committed"]?.GetValue<bool>() != false ||
                response["ownerId"]?.GetValue<string>() != verifiedOwnerId ||
                response["characterId"]?.GetValue<string>() != saved.CharacterId.ToString("D") ||
                response["rulesetId"]?.GetValue<string>() != "first-party-001" ||
                response["fingerprint"]?.GetValue<string>() != expected.Fingerprint ||
                response["eventId"]?.GetValue<string>() != expected.EventId ||
                response["expectedRevision"]?.GetValue<long>() != expected.ExpectedRevision ||
                response["previous"] is not JsonObject before ||
                response["next"] is not JsonObject after ||
                response["opportunity"] is not JsonObject opportunity)
                return null;

            int operation = expected.PriorAcquisitionEventId is null ? 0 : expected.SpellId is null ? 2 : 1;
            if (opportunity["id"]?.GetValue<string>() != expected.OpportunityId ||
                opportunity["classId"]?.GetValue<string>() != expected.ClassId ||
                opportunity["occurrenceId"]?.GetValue<string>() != expected.OccurrenceId.ToString("D") ||
                opportunity["classLevel"]?.GetValue<int>() != expected.ClassLevel ||
                opportunity["operation"]?.GetValue<int>() != operation ||
                opportunity["grantSourceId"]?.GetValue<string>() != expected.GrantSourceId ||
                opportunity["grantOccurrenceId"]?.GetValue<string>() != expected.GrantOccurrenceId)
                return null;
            var active = CharacterSpellAcquisitionReceipt.Replay(history);
            var nextActive = CharacterSpellAcquisitionReceipt.Replay(history.Append(expected));
            var decisions = new HashSet<Decision>();
            foreach (var input in (saved.RulesInputs ?? []).Where(i => i.Kind == CharacterRulesInputKinds.KnownSpell || CharacterNativeMagicKeys.IsLearned(i.Key)))
            {
                if (input.Kind != CharacterRulesInputKinds.KnownSpell ||
                    input.TextValue is not null || input.IntegerValue is not null || input.BooleanValue is not null ||
                    !CharacterNativeMagicKeys.TryReadLearned(input.Key, out var occurrence, out var spell) ||
                    !decisions.Add(new(occurrence.ToString("D"), spell)))
                    return null;
            }
            if (decisions.Count != active.Count ||
                active.Any(a => !decisions.Contains(new(a.OccurrenceId.ToString("D"), a.SpellId!))) ||
                !SetMatches(decisions, response["previousDecisions"]) ||
                !SetMatches(active.Select(ToAcquired), before["acquired"]) ||
                !SetMatches(nextActive.Select(ToAcquired), after["acquired"]) ||
                !SetMatches(history.Select(r => r.OpportunityId), before["consumedOpportunityIds"]) ||
                !SetMatches(history.Select(r => r.OpportunityId).Append(expected.OpportunityId),
                    after["consumedOpportunityIds"]) ||
                !SetMatches(acceptedEventIds, before["acceptedEventIds"]) ||
                !SetMatches(acceptedEventIds.Append(expected.EventId), after["acceptedEventIds"]) ||
                before["openSpellAccess"] is null ||
                before["openSpellAccess"]!.GetValue<bool>() != after["openSpellAccess"]?.GetValue<bool>() ||
                !JsonNode.DeepEquals(before["additionalGrants"], after["additionalGrants"]) ||
                !JsonNode.DeepEquals(before["methodGrants"], after["methodGrants"]))
                return null;
            if (expected.PriorAcquisitionEventId is { } prior)
            {
                var removed = active.Single(a => a.EventId == prior);
                decisions.Remove(new(removed.OccurrenceId.ToString("D"), removed.SpellId!));
            }
            if (expected.SpellId is { } newSpell &&
                !decisions.Add(new(expected.OccurrenceId.ToString("D"), newSpell))) return null;
            if (!SetMatches(decisions, response["nextDecisions"])) return null;
            return new(expected.ExpectedRevision, [expected.EventId], [],
                SpellAcquisition: new(expected));
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException or
            FormatException or OverflowException)
        { return null; }
    }
}
