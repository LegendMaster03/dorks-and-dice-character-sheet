using System.Text.Json;

namespace CharacterSheet.Application.Characters;

/// <summary>
/// Trusted server event producer's already verified evidence. The producer
/// establishes completion, physiology, active rules and source effects.
/// This is not a public request DTO, declaration of player intent, or
/// authority to accept arbitrary client-provided context/command JSON.
/// </summary>
public sealed record VerifiedCompletedRestSnapshot(string RestEventId, long CharacterRevision,
    string RulesetId, string Fingerprint, JsonElement Context, JsonElement Command,
    long? ExpectedOriginRevision = null, bool RequireNoInnateSpellLedger = false,
    VerifiedRestMagicEvidence? MagicLifecycle = null);
public sealed record CompletedRestSignedEvidence(string Payload, string Signature);

public interface ICompletedRestEvidenceIssuer
{
    Task<CompletedRestSignedEvidence?> IssueAsync(Guid characterId,
        VerifiedCompletedRestSnapshot completed, CancellationToken cancellationToken);
}
