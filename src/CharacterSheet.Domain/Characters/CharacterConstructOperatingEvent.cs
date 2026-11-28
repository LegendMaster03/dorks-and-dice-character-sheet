namespace CharacterSheet.Domain.Characters;

/// <summary>
/// Append-only operating preference receipt for one installed Construct.
/// Source evidence is independent of rated output; an event records the
/// verified result at its revision, not continuing proof of fuel or power.
/// </summary>
public sealed class CharacterConstructOperatingEvent
{
    private CharacterConstructOperatingEvent() { }

    public CharacterConstructOperatingEvent(Guid characterId, Guid eventId,
        long originRevision, long operatingRevision, long reviewedCharacterRevision,
        string rulesetId, string fingerprint, string presetJson, string planJson,
        string sourceEvidenceId, DateTimeOffset recordedAt)
    {
        if (characterId == Guid.Empty || eventId == Guid.Empty || originRevision < 1 ||
            operatingRevision < 0 || reviewedCharacterRevision < 0 ||
            string.IsNullOrWhiteSpace(sourceEvidenceId) || sourceEvidenceId.Length > 320)
            throw new ArgumentException("Invalid verified Construct operating event.");
        CharacterId = characterId;
        EventId = eventId;
        OriginRevision = originRevision;
        OperatingRevision = operatingRevision;
        ReviewedCharacterRevision = reviewedCharacterRevision;
        RulesetId = CharacterOriginDraftState.NormalizeRulesetId(rulesetId);
        Fingerprint = CharacterOriginDraftState.NormalizeFingerprint(fingerprint)
            ?? throw new ArgumentException("Native fingerprint required.");
        PresetJson = CharacterAuthorizedOriginState.ValidateProfileJson(presetJson);
        PlanJson = CharacterAuthorizedOriginState.ValidateProfileJson(planJson);
        SourceEvidenceId = sourceEvidenceId;
        RecordedAt = recordedAt;
    }

    public Guid CharacterId { get; private set; }
    public Guid EventId { get; private set; }
    public long OriginRevision { get; private set; }
    public long OperatingRevision { get; private set; }
    public long ReviewedCharacterRevision { get; private set; }
    public string RulesetId { get; private set; } = string.Empty;
    public string Fingerprint { get; private set; } = string.Empty;
    public string PresetJson { get; private set; } = string.Empty;
    public string PlanJson { get; private set; } = string.Empty;
    public string SourceEvidenceId { get; private set; } = string.Empty;
    public DateTimeOffset RecordedAt { get; private set; }
}
