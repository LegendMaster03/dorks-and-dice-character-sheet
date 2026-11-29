using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.RulesCore;

namespace CharacterSheet.Application.Characters;

/// <summary>
/// Only choices in the native-option namespace participate in native eligibility.
/// Other Character-owned choices (such as starting equipment) retain their own
/// validation and do not become class features. Malformed native slots fail closed.
/// </summary>
public static class NativeCharacterOptionSelections
{
    public const string SlotPrefix = "native-option.";

    public sealed record Result(IReadOnlyList<string> Ids, bool HasUnmappedChoices);

    /// <summary>
    /// Core may return partial projections for unrelated rules (such as AC).
    /// These issue codes specifically mean selected native options are invalid
    /// or have unresolved prerequisites and must block option-dependent actions.
    /// </summary>
    public static bool BlocksNativeOptionMechanics(string? code) => code is
        "exclusive-selection-conflict" or "option-not-native" or
        "option-occurrence-unresolved" or "option-parent-unavailable" or
        "option-evaluation-unavailable" or "option-advancement-unresolved" or
        "prerequisite-failed" or "invocation-cost-unresolved" or
        "invocation-budget-exceeded";

    public sealed record Eligibility(string Status, IReadOnlyList<string> Requirements);

    /// <summary>Ask Core about the candidate against the proposed state with
    /// the replaced slot excluded. This is a read-only eligibility check.</summary>
    public static async Task<Eligibility> EvaluateAsync(INativeRulesCoreGateway gateway,
        JsonElement characterInput, string candidateId, string? replacedId, CancellationToken token)
    {
        var character = CandidateCharacter(characterInput, replacedId);
        var rulesetId = character["rulesetId"]!.GetValue<string>();
        var fingerprint = character["fingerprint"]!.GetValue<string>();
        var response = await gateway.EvaluateNativeAdvancementAsync(
            JsonSerializer.SerializeToElement(new { rulesetId, fingerprint, candidateId, character }), token);
        return ReadEligibility(response, rulesetId, fingerprint, candidateId);
    }

    /// <summary>Reuse the exact same prospective state for all candidates in a
    /// slot group. A replacement excludes its own saved option, not other choices.</summary>
    public static async Task<IReadOnlyDictionary<string, Eligibility>> EvaluateBatchAsync(
        INativeRulesCoreGateway gateway, JsonElement characterInput,
        IEnumerable<string> candidateIds, string? replacedId, CancellationToken token)
    {
        var character = CandidateCharacter(characterInput, replacedId);
        var rulesetId = character["rulesetId"]!.GetValue<string>();
        var fingerprint = character["fingerprint"]!.GetValue<string>();
        var outcomes = new Dictionary<string, Eligibility>(StringComparer.Ordinal);
        foreach (var ids in candidateIds.Distinct(StringComparer.Ordinal).Chunk(100))
        {
            var response = await gateway.EvaluateNativeAdvancementBatchAsync(
                JsonSerializer.SerializeToElement(new { rulesetId, fingerprint, character, candidateIds = ids }), token);
            if (response.Count != ids.Length)
                throw new RulesCoreGatewayException("Native option eligibility batch is incomplete.");
            for (var i = 0; i < ids.Length; i++)
                outcomes.Add(ids[i], ReadEligibility(response[i], rulesetId, fingerprint, ids[i]));
        }
        return outcomes;
    }

    private static JsonObject CandidateCharacter(JsonElement characterInput, string? replacedId)
    {
        var character = JsonNode.Parse(characterInput.GetRawText())!.AsObject();
        var others = character["selectedOptions"]!.AsArray()
            .Select(item => item!.GetValue<string>()).Where(id => id != replacedId).ToArray();
        character["selectedOptions"] = JsonSerializer.SerializeToNode(others);
        return character;
    }

    private static Eligibility ReadEligibility(JsonNode? response, string rulesetId,
        string fingerprint, string candidateId)
    {
        if (response is not JsonObject)
            throw new RulesCoreGatewayException("Native option eligibility response is missing.");
        if (response["rulesetId"]?.GetValue<string>() != rulesetId ||
            response["fingerprint"]?.GetValue<string>() != fingerprint ||
            response["candidateId"]?.GetValue<string>() != candidateId ||
            response["contractVersion"]?.GetValue<int>() != 1 ||
            response["requirements"] is not JsonArray requirements)
            throw new RulesCoreGatewayException("Native option eligibility result is inconsistent.");
        var status = response["status"]?.GetValue<string>();
        if (status is not ("eligible" or "ineligible" or "unresolved" or "invalid") ||
            status == "eligible" && response["eligible"]?.GetValue<bool>() != true)
            throw new RulesCoreGatewayException("Native option eligibility status is inconsistent.");
        return new(status, requirements.Where(item =>
            item?["key"]?.GetValue<string>() != "parent-class" ||
            item?["status"]?.GetValue<string>() != "satisfied")
            .Select(item => item?["detail"]?.GetValue<string>() ?? "Native requirement could not be read.")
            .ToArray());
    }

    public static Result FromState(CharacterStateView? state)
    {
        var ids = new List<string>();
        var slots = new HashSet<string>(StringComparer.Ordinal);
        var distinct = new HashSet<string>(StringComparer.Ordinal);
        var unmapped = false;

        foreach (var choice in state?.RulesInputs ?? [])
        {
            if (choice.Kind != CharacterRulesInputKinds.Choice) continue;
            // Sheet-owned choices must not invalidate native class mechanics.
            // The bare namespace name remains an invalid native-option slot.
            if (!choice.Key.StartsWith(SlotPrefix, StringComparison.Ordinal))
            {
                if (choice.Key == "native-option") unmapped = true;
                continue;
            }
            var value = choice.TextValue;
            if (choice.Key.Length <= SlotPrefix.Length ||
                choice.Key.Length > 160 ||
                string.IsNullOrWhiteSpace(value) ||
                value.Length > 160 || value != value.Trim() ||
                !slots.Add(choice.Key) ||
                !distinct.Add(value))
            {
                unmapped = true;
                continue;
            }
            ids.Add(value);
        }
        return new(ids.ToArray(), unmapped);
    }
}
