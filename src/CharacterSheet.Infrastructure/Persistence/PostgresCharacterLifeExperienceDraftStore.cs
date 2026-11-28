using CharacterSheet.Application.Persistence;
using CharacterSheet.Domain.Characters;
using Microsoft.EntityFrameworkCore;

namespace CharacterSheet.Infrastructure.Persistence;

public sealed class PostgresCharacterLifeExperienceDraftStore(CharacterSheetDbContext dbContext)
    : ICharacterLifeExperienceDraftStore
{
    public Task<CharacterSheetRoot?> GetAsync(Guid characterId, CancellationToken cancellationToken) =>
        dbContext.CharacterSheets.AsNoTracking().Include(root => root.FoundationalSelections)
            .AsSingleQuery().SingleOrDefaultAsync(root => root.CharacterId == characterId, cancellationToken);

    public async Task<CharacterSheetRoot?> SaveAsync(Guid characterId, long expectedRevision,
        string? upbringingId, string? backgroundId, string choiceJson,
        DateTimeOffset changedAt, CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        // The shared root lock and database revision trigger bind the source pair
        // and choices to one mutation. No separate establishment transaction.
        var locked = await dbContext.CharacterSheets.FromSqlInterpolated(
                $"""SELECT * FROM character_sheet_roots WHERE "CharacterId" = {characterId} FOR UPDATE""")
            .AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (locked is null || locked.MutationRevision != expectedRevision || expectedRevision == long.MaxValue ||
            locked.LifeExperienceGrantReceiptJson is not null)
            return null;

        // The lock query must read database state, not a previously tracked
        // instance. A stale context must never overwrite a newer draft.
        var root = await dbContext.CharacterSheets.SingleAsync(
            value => value.CharacterId == characterId, cancellationToken);
        if (root.MutationRevision != locked.MutationRevision ||
            root.LifeExperienceGrantReceiptJson is not null)
            return null;
        await dbContext.Entry(root).Collection(value => value.FoundationalSelections).LoadAsync(cancellationToken);
        SetSource(root, CharacterFoundationalSelectionCategory.Upbringing, upbringingId, changedAt);
        SetSource(root, CharacterFoundationalSelectionCategory.Background, backgroundId, changedAt);
        root.SetLifeExperienceDraftJson(choiceJson, changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        // Reload under the lock: the PostgreSQL trigger advances the root
        // revision once per UPDATE, independent of the number of source changes.
        await dbContext.Entry(root).ReloadAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return root;
    }

    private static void SetSource(CharacterSheetRoot root, CharacterFoundationalSelectionCategory category,
        string? id, DateTimeOffset changedAt)
    {
        var existing = root.FoundationalSelections.SingleOrDefault(value => value.Category == category);
        if (existing?.RuleConceptKey == id) return;
        if (id is null) root.ClearFoundationalSelection(category, changedAt);
        else root.SetFoundationalSelection(category, id, changedAt);
    }
}
