using System.Text.Json;
using System.Text.Json.Serialization;

namespace CharacterSheet.Domain.Characters;

/// <summary>One resolved, authority-produced decision. The outcome is retained as
/// evidence, not interpreted as a new client option or a current rules grant.</summary>
public sealed record CharacterResolvedClassDecision(string DecisionId, JsonElement Outcome);

/// <summary>Ruleset and Origin evidence for decisions earned in one class-level transaction.</summary>
public sealed record CharacterEarnedClassDecisions(string RulesetId, long? ExpectedOriginRevision,
    IReadOnlyList<CharacterResolvedClassDecision> Outcomes)
{
    internal void Validate()
    {
        if (string.IsNullOrWhiteSpace(RulesetId) || RulesetId.Length > 160 ||
            RulesetId != RulesetId.Trim() || RulesetId.Any(char.IsControl) ||
            ExpectedOriginRevision is < 0 || Outcomes is null || Outcomes.Count is < 1 or > 64)
            throw new ArgumentException("Invalid earned class decision set.");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        var total = 0;
        foreach (var decision in Outcomes)
        {
            if (decision is null || string.IsNullOrWhiteSpace(decision.DecisionId) ||
                decision.DecisionId.Length > 160 ||
                !decision.DecisionId.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '-' or '_' or '.') ||
                !ids.Add(decision.DecisionId) || decision.Outcome.ValueKind != JsonValueKind.Object)
                throw new ArgumentException("Invalid or duplicate earned class decision.");
            var length = decision.Outcome.GetRawText().Length;
            if (length > 8192 || (total += length) > 65536)
                throw new ArgumentException("Earned class decision evidence exceeds its size limit.");
        }
    }
}

/// <summary>Exact earned class level associated with an already committed
/// root event. A current class row alone is not acquisition-window evidence.</summary>
public sealed record CharacterEarnedClassLevelReceipt(string EventId, long ExpectedRevision,
    string Fingerprint, Guid OccurrenceId, string ClassId, int ClassLevel,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CharacterEarnedClassDecisions? Decisions = null)
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    public string Encode()
    {
        if (string.IsNullOrWhiteSpace(EventId) || EventId.Length > 160 || EventId != EventId.Trim() ||
            EventId.Any(char.IsControl) || ExpectedRevision is < 0 or long.MaxValue ||
            Fingerprint is not { Length: 64 } || !Fingerprint.All(char.IsAsciiHexDigitLower) ||
            OccurrenceId == Guid.Empty || string.IsNullOrWhiteSpace(ClassId) || ClassId.Length > 160 ||
            !ClassId.StartsWith("class.", StringComparison.Ordinal) ||
            ClassId != CharacterRuleReference.NormalizeConceptKey(ClassId) ||
            ClassLevel is < 1 or > CharacterAdvancementEntry.MaxSupportedLevel)
            throw new ArgumentException("Invalid earned class level receipt.");
        Decisions?.Validate();
        return JsonSerializer.Serialize(this, Wire);
    }
    public static CharacterEarnedClassLevelReceipt Decode(string encoded)
    {
        try
        {
            var receipt = JsonSerializer.Deserialize<CharacterEarnedClassLevelReceipt>(encoded, Wire)
                ?? throw new ArgumentException("Invalid earned level receipt.");
            if (receipt.Encode() != encoded) throw new ArgumentException("Noncanonical earned level receipt.");
            return receipt;
        }
        catch (JsonException e) { throw new ArgumentException("Invalid earned level receipt.", e); }
    }
}
