using CharacterSheet.Application.Characters;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Persistence;

public interface ICharacterEstablishmentStore
{
    Task<CharacterEstablishmentReceipt?> GetAsync(Guid characterId,
        CancellationToken cancellationToken = default);

    // This method is not an authorizer. Only an independently verified
    // application plan may cross this boundary.
    Task<CharacterEstablishmentResult> CommitVerifiedAsync(
        VerifiedCharacterEstablishmentPlan plan, DateTimeOffset recordedAt,
        CancellationToken cancellationToken = default);
}
