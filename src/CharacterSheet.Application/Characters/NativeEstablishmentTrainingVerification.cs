using System.Text.Json;
using System.Text.Json.Nodes;

namespace CharacterSheet.Application.Characters;

/// <summary>
/// Read-only gate over the same prospective source composition consumed by the
/// ordinary projection. A detached source grant plan alone is insufficient.
/// No second training calculation, persistent grant, or exception for a class.
/// </summary>
internal static class NativeEstablishmentTrainingVerification
{
    public static bool Matches(NativeClassDecisionPrimarySnapshot snapshot, VerifiedLifeExperienceGrantPlan plan,
        CharacterEstablishmentRequest request, Guid character, JsonNode? projection)
    {
        try
        {
            if (!snapshot.TrainingSourcesComplete || snapshot.CharacterId != character ||
                snapshot.CharacterRevision != request.ExpectedCharacterRevision ||
                snapshot.OriginRevision != request.ExpectedOriginRevision ||
                snapshot.RulesetId != request.RulesetId || snapshot.Fingerprint != request.Fingerprint ||
                !NativeLifeExperienceEstablishmentVerifier.Matches(plan, character, request) ||
                !plan.TryReadGrants(out _) || snapshot.LifeTraining is not JsonArray local ||
                projection is not JsonObject || Text(projection, "rulesetId") != request.RulesetId ||
                Text(projection, "fingerprint") != request.Fingerprint ||
                projection["contractVersion"]?.GetValue<int>() != 1 ||
                Text(projection, "status") is not ("resolved" or "partial") ||
                projection["classSkillChoices"] is not JsonArray classChoices ||
                projection["skillDuplicateChoices"] is not JsonArray duplicateChoices ||
                classChoices.Concat(duplicateChoices).Any(c => Text(c, "status") != "resolved") ||
                projection["issues"] is not JsonArray issues ||
                issues.Any(i => IsTrainingIssue(Text(i, "code"))))
                return false;
            var expected = plan.NativeResult.GetProperty("earnedProjection").GetProperty("grants").EnumerateArray()
                .Where(g => g.GetProperty("kind").GetString() is "skill-training" or "competency-training")
                .Select(g => JsonNode.Parse(g.GetRawText())).ToArray();
            // Match the actual training occurrences and values, not merely
            // counts or resulting totals. Preserve duplicates as separate grants.
            var left = local.Select(Key).Order(StringComparer.Ordinal).ToArray();
            var right = expected.Select(Key).Order(StringComparer.Ordinal).ToArray();
            return left.All(k => k is not null) && right.All(k => k is not null) &&
                left.SequenceEqual(right, StringComparer.Ordinal) &&
                left.Distinct(StringComparer.Ordinal).Count() == left.Length;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or ArgumentException or FormatException)
        { return false; }
    }

    private static bool IsTrainingIssue(string? code) => code is null ||
        code.StartsWith("class-skill-", StringComparison.Ordinal) ||
        code.StartsWith("training-skill-", StringComparison.Ordinal) ||
        code.StartsWith("training-competency-", StringComparison.Ordinal) ||
        code.StartsWith("competency-", StringComparison.Ordinal) ||
        code.StartsWith("skill-modifier-", StringComparison.Ordinal) ||
        code is "duplicate-skill-modifier-occurrence" or "unknown-skill-modifier-target";

    private static string? Key(JsonNode? grant)
    {
        if (grant is not JsonObject || Text(grant, "kind") is not ("skill-training" or "competency-training") ||
            Text(grant, "sourceId") is not { Length: > 0 } source ||
            Text(grant, "occurrenceId") is not { Length: > 0 } occurrence ||
            Text(grant, "benefitId") is not { Length: > 0 } benefit ||
            Text(grant, "targetId") is not { Length: > 0 } target ||
            grant["ranks"]?.GetValue<int>() is not int ranks || ranks < 0 ||
            grant["proficient"]?.GetValue<bool>() is not bool proficient)
            return null;
        return JsonSerializer.Serialize(new { source, occurrence, benefit, target,
            kind = Text(grant, "kind"), path = Text(grant, "grantPath"),
            option = Text(grant, "optionId"), original = Text(grant, "originalTargetId"), ranks, proficient });
    }
    private static string? Text(JsonNode? obj, string key) =>
        obj is JsonObject && obj[key] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
