namespace CharacterSheet.Domain.Characters;

/// <summary>One earned class level with its independently reviewed options,
/// HP gain and exact ordinary state transition. Not a public request DTO.
/// The prior ordinary state is required even when balances do not change.</summary>
public sealed record CharacterVerifiedAdvancementChange(string EventId, Guid OccurrenceId,
    string ClassId, int PreviousLevel, int NextLevel, int HitDieValue,
    IReadOnlyDictionary<string, string> SelectedOptions,
    CharacterOrdinaryCastingState? ExpectedOrdinary, string? Fingerprint = null,
    CharacterEarnedClassDecisions? Decisions = null,
    bool FinalizeStartingLevel = false)
{
    public CharacterEarnedClassLevelReceipt Receipt(long revision) =>
        new(EventId, revision, Fingerprint ?? throw new InvalidOperationException("Earned level catalog is unavailable."),
            OccurrenceId, ClassId, NextLevel, Decisions);

    public void Validate()
    {
        if (string.IsNullOrWhiteSpace(EventId) || EventId.Length > 160 ||
            EventId != EventId.Trim() || EventId.Any(char.IsControl) || OccurrenceId == Guid.Empty ||
            string.IsNullOrWhiteSpace(ClassId) || ClassId.Length > 160 ||
            !ClassId.StartsWith("class.", StringComparison.Ordinal) ||
            ClassId != CharacterRuleReference.NormalizeConceptKey(ClassId) ||
            PreviousLevel < 0 || PreviousLevel >= CharacterAdvancementEntry.MaxSupportedLevel ||
            NextLevel != PreviousLevel + 1 || HitDieValue is < 1 or > 1000 ||
            SelectedOptions is null || SelectedOptions.Count > 64 ||
            SelectedOptions.Any(p => string.IsNullOrWhiteSpace(p.Key) ||
                p.Key != CharacterRulesInputKey.Normalize(p.Key) ||
                !(p.Key.StartsWith("native-option." + ClassId + ".", StringComparison.Ordinal) ||
                  p.Key.StartsWith("native-asi." + OccurrenceId.ToString("D") + ":", StringComparison.Ordinal)) ||
                string.IsNullOrWhiteSpace(p.Value) || p.Value.Length > 160 ||
                p.Value != p.Value.Trim() || p.Value.Any(char.IsControl)))
            throw new ArgumentException("Invalid verified class advancement change.");
        if (FinalizeStartingLevel && (PreviousLevel != 0 || NextLevel != 1 ||
            Fingerprint is null || ExpectedOrdinary is not null))
            throw new ArgumentException("Starting class finalization requires an exact first-level receipt.");
        ExpectedOrdinary?.Encode();
        if (Decisions is not null && Fingerprint is null)
            throw new ArgumentException("Resolved class decisions require earned level catalog evidence.");
        if (Fingerprint is not null) Receipt(0).Encode();
    }
}
