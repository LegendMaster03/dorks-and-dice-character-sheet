using System.Text.Json;

namespace CharacterSheet.Domain.Characters;

/// <summary>Exact earned class level associated with an already committed
/// root event. A current class row alone is not acquisition-window evidence.</summary>
public sealed record CharacterEarnedClassLevelReceipt(string EventId, long ExpectedRevision,
    string Fingerprint, Guid OccurrenceId, string ClassId, int ClassLevel)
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
