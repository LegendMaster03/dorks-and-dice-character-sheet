using CharacterSheet.Application.Characters;

namespace CharacterSheet.Infrastructure.Persistence;

/// <summary>
/// Adapts the source-only native plan to the shared establishment transaction.
/// Only the aggregate store owns locking, commit, rollback and replay.
/// </summary>
public sealed class PostgresLifeExperienceEstablishmentWriter(TimeProvider clock)
    : ICharacterEstablishmentParticipantWriter
{
    public string ParticipantId => NativeLifeExperienceEstablishmentVerifier.ParticipantId;

    public async Task<bool> StageAsync(CharacterSheetDbContext db, Guid characterId,
        CharacterEstablishmentRequest request, VerifiedEstablishmentParticipantPlan participant,
        CancellationToken cancellationToken)
    {
        var plan = NativeLifeExperienceEstablishmentVerifier.ReadParticipant(participant);
        if (plan is null || !NativeLifeExperienceEstablishmentVerifier.Matches(plan, characterId, request))
            return false;
        return await PostgresCharacterLifeExperienceGrantStager.StageAsync(
            db, request.RequestId, plan, clock.GetUtcNow(), cancellationToken);
    }
}
