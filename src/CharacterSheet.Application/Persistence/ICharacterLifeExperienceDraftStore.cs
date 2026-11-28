using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Persistence;

/// <summary>
/// Draft-only persistence. The aggregate mutation revision covers both
/// canonical source selections and proposed choices. No earned state is written.
/// </summary>
public interface ICharacterLifeExperienceDraftStore
{
    Task<CharacterSheetRoot?> GetAsync(Guid characterId, CancellationToken cancellationToken);
    Task<CharacterSheetRoot?> SaveAsync(Guid characterId, long expectedRevision,
        string? upbringingId, string? backgroundId, string choiceJson,
        DateTimeOffset changedAt, CancellationToken cancellationToken);
}
