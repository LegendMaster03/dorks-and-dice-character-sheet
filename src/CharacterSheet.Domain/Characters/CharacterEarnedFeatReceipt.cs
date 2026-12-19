using System.Text.Json;
using System.Text.Json.Serialization;

namespace CharacterSheet.Domain.Characters;

/// <summary>Receipt from an owner-verified Core choice, not a manual feat
/// entry and never a browser-supplied grant. The root revision is the revision
/// actually verified before committing with the shared event transaction.</summary>
public sealed record CharacterEarnedFeatReceipt(string EventId, Guid CharacterId,
    Guid AdvancementEntryId, long ExpectedRevision, string Fingerprint, string FeatId,
    string OpportunityId, string SourceOccurrenceId, string? AbilityAllocation = null,
    string? TrainingAllocation = null)
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web)
    {
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public const string GeneralSource = "rule.general-feat-progression";
    private const string OpportunityPrefix = "general-feat:character-level:";
    private static bool Key(string? value, int max = 160) => value is { Length: > 0 } &&
        value.Length <= max && value == value.Trim() && !value.Any(char.IsControl);

    public void Validate()
    {
        var levelText = OpportunityId?.StartsWith(OpportunityPrefix, StringComparison.Ordinal) == true
            ? OpportunityId[OpportunityPrefix.Length..] : null;
        if (CharacterId == Guid.Empty || AdvancementEntryId == Guid.Empty ||
            ExpectedRevision is < 0 or long.MaxValue ||
            !Key(EventId) || EventId == OpportunityId ||
            Fingerprint is not { Length: 64 } || !Fingerprint.All(Uri.IsHexDigit) ||
            !Key(FeatId) || !FeatId.StartsWith("feat.", StringComparison.Ordinal) ||
            CharacterRuleReference.NormalizeConceptKey(FeatId) != FeatId ||
            SourceOccurrenceId != GeneralSource ||
            !int.TryParse(levelText, System.Globalization.NumberStyles.None,
                System.Globalization.CultureInfo.InvariantCulture, out var level) ||
            level is < 1 or > 1000 ||
            levelText != level.ToString(System.Globalization.CultureInfo.InvariantCulture) ||
            (AbilityAllocation is not null && !Key(AbilityAllocation, 80) ||
            TrainingAllocation is not null && !Key(TrainingAllocation, 482)))
            throw new InvalidOperationException("Invalid earned feat receipt.");
    }

    public string Encode()
    {
        Validate();
        return JsonSerializer.Serialize(this, Wire);
    }

    public static CharacterEarnedFeatReceipt Decode(string json)
    {
        CharacterEarnedFeatReceipt? receipt;
        try { receipt = JsonSerializer.Deserialize<CharacterEarnedFeatReceipt>(json, Wire); }
        catch (JsonException e) { throw new InvalidOperationException("Invalid saved feat receipt.", e); }
        if (receipt is null) throw new InvalidOperationException("Missing saved feat receipt.");
        receipt.Validate();
        return receipt;
    }
}
