using System.Text.Json;

namespace CharacterSheet.Domain.Characters;

/// <summary>Saved ordinary casting state, not a calculated maximum, class grant,
/// or authorized operation. One profile and its balances/history are stored
/// as one canonical value. The native evaluator supplies validated limits.
/// </summary>
public sealed record CharacterOrdinaryCastingState(string Profile, int? Points = null,
    int? HighTierMask = null, IReadOnlyList<int>? SlotsByTier = null)
{
    public const string Key = "native-magic.ordinary-state";

    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    public string Encode()
    {
        if (Profile == "spell-points"
            ? Points is not (>= 0 and <= 1_000_000) || HighTierMask is not (>= 0 and <= 15) ||
                SlotsByTier is not null
            : Profile != "spell-slots" || Points is not null || HighTierMask is not null ||
                SlotsByTier is not { Count: >= 1 and <= 9 } ||
                SlotsByTier.Any(count => count is < 0 or > 1_000_000))
            throw new ArgumentException("Invalid ordinary casting state.");
        return JsonSerializer.Serialize(this, Wire);
    }

    public static CharacterOrdinaryCastingState Decode(string value)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > CharacterRulesInputKey.MaxTextValueLength)
            throw new ArgumentException("Invalid ordinary casting state.");
        try
        {
            var state = JsonSerializer.Deserialize<CharacterOrdinaryCastingState>(value, Wire)
                ?? throw new ArgumentException("Invalid ordinary casting state.");
            if (state.Encode() != value)
                throw new ArgumentException("Noncanonical ordinary casting state.");
            return state;
        }
        catch (JsonException e)
        {
            throw new ArgumentException("Invalid ordinary casting state.", e);
        }
    }

    public static bool IsLegacyOrdinary(string? key)
    {
        var normalized = key?.Trim().ToLowerInvariant();
        return normalized == "resource.spell-points" ||
            normalized?.StartsWith("resource.spell-slot.", StringComparison.Ordinal) == true;
    }

    public static bool IsManagedOrLegacy(string? key) =>
        CharacterNativeMagicKeys.IsManaged(key) || IsLegacyOrdinary(key);
}

/// <summary>Trusted evaluator's complete expected and next ordinary state.
/// Null Expected means independently authorized initialization, never an
/// instruction to infer a full balance. Profile changes and legacy migrations
/// are outside this first persistence slice. The store checks structural
/// integrity and exact before state; it does not verify a cast or rest.</summary>
public sealed record CharacterOrdinaryCastingChange(
    CharacterOrdinaryCastingState? Expected, CharacterOrdinaryCastingState Next);
