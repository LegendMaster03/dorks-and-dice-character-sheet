namespace CharacterSheet.Domain.Characters;

/// <summary>
/// Durable one-time establishment audit. A receipt certifies only the verified
/// supported build at the recorded revision; it is not a current gameplay
/// projection, a Site lifecycle state, or permission to re-award any grant.
/// </summary>
public sealed class CharacterEstablishmentReceipt
{
    private CharacterEstablishmentReceipt() { }

    public CharacterEstablishmentReceipt(Guid characterId, Guid requestId,
        string requestJson, long committedOriginRevision, long committedCharacterRevision,
        string deferredContentJson, string participantEvidenceJson, DateTimeOffset recordedAt)
    {
        if (characterId == Guid.Empty || requestId == Guid.Empty ||
            committedOriginRevision < 1 || committedCharacterRevision < 1)
            throw new ArgumentException("A valid establishment identity and revisions are required.");
        CharacterId = characterId;
        RequestId = requestId;
        RequestJson = requestJson;
        CommittedOriginRevision = committedOriginRevision;
        CommittedCharacterRevision = committedCharacterRevision;
        DeferredContentJson = deferredContentJson;
        ParticipantEvidenceJson = participantEvidenceJson;
        RecordedAt = recordedAt;
    }

    public Guid CharacterId { get; private set; }
    public Guid RequestId { get; private set; }
    public string RequestJson { get; private set; } = string.Empty;
    public long CommittedOriginRevision { get; private set; }
    public long CommittedCharacterRevision { get; private set; }
    public string DeferredContentJson { get; private set; } = string.Empty;
    public string ParticipantEvidenceJson { get; private set; } = string.Empty;
    public DateTimeOffset RecordedAt { get; private set; }
}
