using CharacterSheet.Application.Characters;
using CharacterSheet.Domain.Characters;
using Microsoft.EntityFrameworkCore;

namespace CharacterSheet.Infrastructure.Persistence;

/// <summary>Stages exact first entitlement inside the existing root-locked
/// aggregate establishment transaction. No nested transaction or separate save.</summary>
public sealed class PostgresNativeMagicEstablishmentWriter(TimeProvider clock) : ICharacterEstablishmentParticipantWriter
{
    public string ParticipantId => NativeMagicEstablishmentPlan.ParticipantId;

    public async Task<bool> StageAsync(CharacterSheetDbContext db, Guid characterId,
        CharacterEstablishmentRequest request, VerifiedEstablishmentParticipantPlan participant, CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("Initial magic requires the establishment transaction.");
        var plan = NativeMagicEstablishmentPlan.Read(participant, characterId, request);
        if (plan is null) return false;
        var root = await db.CharacterSheets.Include(r => r.AdvancementEntries).Include(r => r.RulesInputs)
            .AsSplitQuery().SingleOrDefaultAsync(r => r.CharacterId == characterId, cancellationToken);
        if (root is null || !root.CreationCandidate ||
            db.Entry(root).Property(r => r.MutationRevision).OriginalValue != request.ExpectedCharacterRevision ||
            root.AdvancementEntries.Count != 1 ||
            root.AdvancementEntries.Single() is not { Kind: CharacterAdvancementKind.Class, Level: 1, Ordinal: 0 } track ||
            track.Id != plan.EarnedLevel.OccurrenceId || track.RuleConceptKey != plan.EarnedLevel.ClassId ||
            root.RulesInputs.Any(r => CharacterOrdinaryCastingState.IsManagedOrLegacy(r.Key) ||
                r.Kind == CharacterRulesInputKind.KnownSpell || CharacterNativeMagicKeys.IsLearned(r.Key))) return false;
        var existing = await db.Database.SqlQuery<int>(
            $"""SELECT 1 AS "Value" FROM character_verified_state_events WHERE "CharacterId" = {characterId} AND ("EventId" = {plan.EarnedLevel.EventId} OR "EarnedClassLevel" IS NOT NULL OR "SpellAcquisition" IS NOT NULL) LIMIT 1""")
            .ToArrayAsync(cancellationToken);
        if (existing.Length != 0) return false;
        var profiles = root.RulesInputs.Where(r => r.Key == "spellcasting.resource-system").ToArray();
        if (profiles.Length > 1 || profiles.Any(r => r.Kind != CharacterRulesInputKind.Choice ||
            r.TextValue is not ("spell-points" or "spell-slots")) ||
            plan.InitialOrdinary is { } initial && (profiles.SingleOrDefault()?.TextValue ?? "spell-points") != initial.Profile)
            return false;
        var now = clock.GetUtcNow();
        var proposals = root.RulesInputs.Where(r => r.Key.StartsWith("native-decision.", StringComparison.Ordinal)).ToArray();
        if (proposals.Length > 0 && (plan.EarnedLevel.Decisions is null ||
            proposals.Any(p => p.Kind != CharacterRulesInputKind.Choice ||
                !p.Key.StartsWith("native-decision." + track.RuleConceptKey + ".", StringComparison.Ordinal))))
            return false;
        foreach (var proposal in proposals)
            root.RemoveRulesInput(proposal.Kind, proposal.Key, now);
        if (plan.InitialOrdinary is { } ordinary)
            root.SetRulesInput(CharacterRulesInputKind.StringFact, CharacterOrdinaryCastingState.Key,
                null, null, ordinary.Encode(), now);
        var encoded = plan.EarnedLevel.Encode();
        await db.Database.ExecuteSqlInterpolatedAsync(
            $"""INSERT INTO character_verified_state_events ("CharacterId", "EventId", "CreatedAt", "EarnedClassLevel") VALUES ({characterId}, {plan.EarnedLevel.EventId}, {now}, {encoded})""",
            cancellationToken);
        // Existing aggregate writer owns final SaveChanges/revision/receipt.
        return true;
    }
}
