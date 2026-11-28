using CharacterSheet.Application.Characters;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Persistence;

public interface IConstructOperatingStore
{
    Task<CharacterConstructOperatingEvent?> GetCurrentAsync(Guid characterId, CancellationToken ct = default);
    Task<CharacterConstructOperatingEvent?> GetEventAsync(Guid characterId, Guid eventId, CancellationToken ct = default);

    // Only a source-authorized server operation may initialize revision zero
    // (expected OperatingRevision = -1). This is deliberately not a public
    // endpoint. No draft or rated output proves the initial live baseline.
    Task<ConstructOperatingResult> CommitVerifiedAsync(Guid characterId,
        ConstructOperatingRequest request, string sourceEvidenceId, string nativePlanJson,
        DateTimeOffset recordedAt, CancellationToken ct = default);
}
