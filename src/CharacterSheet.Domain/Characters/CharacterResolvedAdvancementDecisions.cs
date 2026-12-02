using System.Text.Json;

namespace CharacterSheet.Domain.Characters;

/// <summary>Server-owned immutable acquisition decisions in existing
/// RulesInputs. The rule-specific consumer interprets the payload; the
/// store does not calculate training or maintain a second advancement model.</summary>
public static class CharacterAdvancementDecisionKey
{
    public const string Prefix = "advancement-decision.";
    public static bool IsReserved(string? key) =>
        key is not null && (key.Trim().Equals("advancement-decision", StringComparison.OrdinalIgnoreCase) ||
            key.Trim().StartsWith(Prefix, StringComparison.OrdinalIgnoreCase));
    public static bool BelongsTo(string key, Guid occurrence) =>
        key.StartsWith(Prefix + occurrence.ToString("D") + ".", StringComparison.Ordinal);
    public static string For(Guid occurrence, int level, string decisionId)
    {
        if (occurrence == Guid.Empty || level <= 0 || !ValidDecisionId(decisionId))
            throw new ArgumentException("A valid advancement occurrence, level and decision identity are required.");
        return Prefix + occurrence.ToString("D") + "." +
            level.ToString(System.Globalization.CultureInfo.InvariantCulture) + "." + decisionId;
    }
    public static bool ValidDecisionId(string? id) =>
        id is { Length: > 0 and <= 160 } && id.All(c =>
            char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '.' or '-' or '_');
}

public sealed record CharacterResolvedAdvancementDecision(string DecisionId, JsonElement Outcome)
{
    public string Serialize(string rulesetId, string fingerprint)
    {
        if (!CharacterAdvancementDecisionKey.ValidDecisionId(DecisionId) ||
            Outcome.ValueKind != JsonValueKind.Object)
            throw new ArgumentException("A resolved acquisition decision requires an identified object payload.");
        return CharacterRulesInputKey.NormalizeTextValue(JsonSerializer.Serialize(new
        {
            contractVersion = 1, rulesetId, fingerprint, decisionId = DecisionId, outcome = Outcome
        }));
    }
}

/// <summary>Internal server result from the applicable Rules Core evaluator,
/// never a public advancement request. Bind it to the exact source snapshot
/// and target occurrence/level before the normal transaction.</summary>
public sealed record CharacterResolvedAdvancementDecisions(long ExpectedCharacterRevision,
    long? ExpectedOriginRevision, string RulesetId, string Fingerprint, string ClassConceptKey,
    Guid? AdvancementOccurrenceId, int TargetLevel, IReadOnlyList<CharacterResolvedAdvancementDecision> Decisions)
{
    public void Validate()
    {
        if (ExpectedCharacterRevision < 0 || TargetLevel <= 0 ||
            string.IsNullOrWhiteSpace(RulesetId) || RulesetId.Length > 160 ||
            Fingerprint is not { Length: 64 } || !Fingerprint.All(char.IsAsciiHexDigitLower) ||
            string.IsNullOrWhiteSpace(ClassConceptKey) ||
            Decisions is not { Count: > 0 and <= 64 } ||
            Decisions.Any(x => x is null || !CharacterAdvancementDecisionKey.ValidDecisionId(x.DecisionId)) ||
            Decisions.Select(x => x.DecisionId).Distinct(StringComparer.Ordinal).Count() != Decisions.Count)
            throw new ArgumentException("Invalid resolved advancement decisions.");
        foreach (var decision in Decisions) _ = decision.Serialize(RulesetId, Fingerprint);
    }
}
