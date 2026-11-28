namespace CharacterSheet.Application.Characters;

/// <summary>
/// Opaque server-to-server proof of an exact saved proposal and authorized
/// actor. Never serialize this evidence into a browser response or log it.
/// </summary>
public sealed record LifeExperienceSignedEvidence(string Payload, string Signature);

public interface ILifeExperiencePlanEvidenceIssuer
{
    Task<LifeExperienceSignedEvidence?> IssueAsync(Guid characterId,
        long expectedCharacterRevision, long expectedOriginRevision,
        string rulesetId, string fingerprint, LifeExperienceDraftProposal expectedProposal,
        CancellationToken cancellationToken);
}
