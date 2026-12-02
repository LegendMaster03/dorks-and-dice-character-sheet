using System.Text.Json;

namespace CharacterSheet.Domain.Characters;

/// <summary>Provenance of one independently authorized acquisition decision.
/// This is stored on the existing verified event receipt. It is not a grant
/// calculation, a client command, or a duplicate learned-spell inventory.
/// Null SpellId denotes removal; null PriorAcquisitionEventId denotes addition.
/// </summary>
public sealed record CharacterSpellAcquisitionReceipt(
    string EventId, long ExpectedRevision, string Fingerprint, string ClassId,
    Guid OccurrenceId, string OpportunityId, int ClassLevel, string? SpellId,
    string? PriorAcquisitionEventId = null, string? GrantSourceId = null,
    string? GrantOccurrenceId = null)
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    private static bool Id(string? value, int max = 256) =>
        value is { Length: > 0 } && value.Length <= max &&
        value == value.Trim() && !value.Any(char.IsControl);

    public string Encode()
    {
        if (!Id(EventId, 160) || ExpectedRevision is < 0 or long.MaxValue ||
            Fingerprint is not { Length: 64 } || !Fingerprint.All(char.IsAsciiHexDigitLower) ||
            !Id(ClassId) || !ClassId.StartsWith("class.", StringComparison.Ordinal) ||
            OccurrenceId == Guid.Empty || !Id(OpportunityId) || ClassLevel is < 1 or > 20 ||
            SpellId is null && PriorAcquisitionEventId is null ||
            PriorAcquisitionEventId is not null &&
                (!Id(PriorAcquisitionEventId, 160) || PriorAcquisitionEventId == EventId) ||
            GrantSourceId is not null && !Id(GrantSourceId) ||
            GrantOccurrenceId is not null && (!Id(GrantOccurrenceId) || GrantSourceId is null))
            throw new ArgumentException("Invalid verified spell acquisition receipt.");
        if (SpellId is not null) CharacterNativeMagicKeys.Learned(OccurrenceId, SpellId);
        return JsonSerializer.Serialize(this, Wire);
    }

    public static CharacterSpellAcquisitionReceipt Decode(string encoded)
    {
        try
        {
            var receipt = JsonSerializer.Deserialize<CharacterSpellAcquisitionReceipt>(encoded, Wire)
                ?? throw new ArgumentException("Invalid spell acquisition receipt.");
            if (receipt.Encode() != encoded)
                throw new ArgumentException("Noncanonical spell acquisition receipt.");
            return receipt;
        }
        catch (JsonException e)
        {
            throw new ArgumentException("Invalid spell acquisition receipt.", e);
        }
    }

    /// <summary>Reconstruct active provenance, including consumed opportunities
    /// of subsequently removed decisions. No repertoire rules are evaluated.</summary>
    public static IReadOnlyList<CharacterSpellAcquisitionReceipt> Replay(
        IEnumerable<CharacterSpellAcquisitionReceipt> receipts)
    {
        var active = new Dictionary<string, CharacterSpellAcquisitionReceipt>(StringComparer.Ordinal);
        var events = new HashSet<string>(StringComparer.Ordinal);
        var opportunities = new HashSet<string>(StringComparer.Ordinal);
        var selections = new HashSet<(Guid, string)>();
        long lastRevision = -1;
        foreach (var receipt in receipts.OrderBy(x => x.ExpectedRevision))
        {
            receipt.Encode();
            if (receipt.ExpectedRevision <= lastRevision || !events.Add(receipt.EventId) ||
                !opportunities.Add(receipt.OpportunityId))
                throw new InvalidOperationException("Spell acquisition history contains a repeated event or opportunity.");
            lastRevision = receipt.ExpectedRevision;
            if (receipt.PriorAcquisitionEventId is { } prior)
            {
                if (!active.Remove(prior, out var removed) || removed.OccurrenceId != receipt.OccurrenceId ||
                    removed.ClassId != receipt.ClassId)
                    throw new InvalidOperationException("Spell acquisition history has an invalid prior source.");
                selections.Remove((removed.OccurrenceId, removed.SpellId!));
                if (removed.SpellId == receipt.SpellId)
                    throw new InvalidOperationException("A replacement must change the selected spell.");
            }
            if (receipt.SpellId is { } spell)
            {
                if (!selections.Add((receipt.OccurrenceId, spell)))
                    throw new InvalidOperationException("Spell acquisition history contains a duplicate scoped selection.");
                active.Add(receipt.EventId, receipt);
            }
        }
        return active.Values.ToArray();
    }
}

/// <summary>Exact prior recorded-choice presence for the new spell, if any.
/// A provisional existing choice may be attached to an authorized acquisition;
/// this does not promote any other provisional or unscoped record.</summary>
public sealed record CharacterSpellAcquisitionChange(
    CharacterSpellAcquisitionReceipt Receipt, bool ExpectedNewDecisionExists = false);
