namespace CharacterSheet.Domain.Characters;

/// <summary>
/// Source-scoped acquired spells use the existing KnownSpell flag in the
/// owned rule-input store. Their active acquisition receipts establish
/// provenance; current casting entitlement is independently resolved.
/// </summary>
public static class CharacterNativeMagicKeys
{
    public const string LearnedPrefix = "native-spell.learned.";
    public const string HighTierMask = "native-magic.high-tier-mask";

    public static bool IsLearned(string? key) => key?.Trim().StartsWith(
        LearnedPrefix, StringComparison.OrdinalIgnoreCase) == true;

    // Reserve the verified state namespace before any trusted writer exists.
    public static bool IsManaged(string? key) => key?.Trim().StartsWith(
        "native-magic.", StringComparison.OrdinalIgnoreCase) == true;

    public static string Learned(Guid occurrenceId, string spellId)
    {
        if (occurrenceId == Guid.Empty || !ValidSpellId(spellId))
            throw new ArgumentException("A canonical spell and exact advancement occurrence are required.");
        return LearnedPrefix + occurrenceId.ToString("D") + "." + spellId;
    }

    public static bool TryReadLearned(string? key, out Guid occurrenceId, out string spellId)
    {
        occurrenceId = Guid.Empty;
        spellId = "";
        if (key is null || !key.StartsWith(LearnedPrefix, StringComparison.Ordinal) ||
            key.Length <= LearnedPrefix.Length + 37 ||
            key[LearnedPrefix.Length + 36] != '.' ||
            !Guid.TryParseExact(key.AsSpan(LearnedPrefix.Length, 36), "D", out var id) ||
            id == Guid.Empty) return false;
        var candidate = key[(LearnedPrefix.Length + 37)..];
        if (!ValidSpellId(candidate) || key != Learned(id, candidate)) return false;
        occurrenceId = id;
        spellId = candidate;
        return true;
    }

    private static bool ValidSpellId(string? id) =>
        id is { Length: > 6 and <= 160 } &&
        id.StartsWith("spell.", StringComparison.Ordinal) &&
        id.Split('.').All(segment => segment.Length > 0 && segment.All(c =>
            c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-'));
}
