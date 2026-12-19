using CharacterSheet.Application.Persistence;
using CharacterSheet.Domain.Characters;
using Microsoft.EntityFrameworkCore;

namespace CharacterSheet.Infrastructure.Persistence;

/// <summary>
/// Stores stable builder and advancement selections transactionally, not the calculated mechanics
/// supplied by Rules Core.
/// </summary>
public sealed class PostgresCharacterBuildStore(CharacterSheetDbContext dbContext)
    : ICharacterBuildStore
{
    public Task<CharacterSheetRoot?> GetAsync(
        Guid characterId,
        CancellationToken cancellationToken = default) =>
        BuildQuery(tracking: false)
            .SingleOrDefaultAsync(value => value.CharacterId == characterId, cancellationToken);

    public async Task<CharacterSheetRoot?> SetFoundationalSelectionAsync(
        Guid characterId,
        CharacterFoundationalSelectionCategory category,
        string ruleConceptKey,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        if (IsSpeciesOrSubspecies(category) || category is CharacterFoundationalSelectionCategory.Upbringing or CharacterFoundationalSelectionCategory.Background)
            return await MutateLockedSelectionAsync(characterId, category,
                root => root.SetFoundationalSelection(category, ruleConceptKey, changedAt),
                cancellationToken);
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null) return null;
        root.SetFoundationalSelection(category, ruleConceptKey, changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        return root;
    }

    public async Task<CharacterSheetRoot?> ClearFoundationalSelectionAsync(
        Guid characterId,
        CharacterFoundationalSelectionCategory category,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        if (IsSpeciesOrSubspecies(category) || category is CharacterFoundationalSelectionCategory.Upbringing or CharacterFoundationalSelectionCategory.Background)
            return await MutateLockedSelectionAsync(characterId, category,
                root => root.ClearFoundationalSelection(category, changedAt),
                cancellationToken);
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null) return null;
        root.ClearFoundationalSelection(category, changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        return root;
    }

    /// <summary>
    /// The older Species/Subspecies controls can edit only characters that do
    /// not have a canonical committed Origin. Both this mutation and initial
    /// Origin commit acquire the character root row lock first, so a selection
    /// cannot race in between canonical Origin activation and this check.
    /// Upbringing uses the same lock to serialize competing first selections.
    /// </summary>
    private async Task<CharacterSheetRoot?> MutateLockedSelectionAsync(
        Guid characterId, CharacterFoundationalSelectionCategory category, Action<CharacterSheetRoot> mutation,
        CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(
            cancellationToken);
        var locked = await dbContext.CharacterSheets.FromSqlInterpolated(
                $"""SELECT * FROM character_sheet_roots WHERE "CharacterId" = {characterId} FOR UPDATE""")
            .AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (locked is null)
            return null;
        if (IsSpeciesOrSubspecies(category) && await dbContext.AuthorizedOrigins.AsNoTracking().AnyAsync(
                value => value.CharacterId == characterId, cancellationToken))
            throw new CharacterOriginManagedException();

        if (locked.LifeExperienceGrantReceiptJson is not null &&
            category is CharacterFoundationalSelectionCategory.Upbringing or CharacterFoundationalSelectionCategory.Background)
            throw new CharacterLifeExperienceManagedException();

        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null || root.MutationRevision != locked.MutationRevision)
            return null;
        mutation(root);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return root;
    }

    private static bool IsSpeciesOrSubspecies(CharacterFoundationalSelectionCategory category) =>
        category is CharacterFoundationalSelectionCategory.Species
            or CharacterFoundationalSelectionCategory.Subspecies
            or CharacterFoundationalSelectionCategory.RaceSpecies;

    public async Task<CharacterSheetRoot?> SetBaseAbilityScoreInputAsync(
        Guid characterId,
        string abilityKey,
        int score,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null) return null;
        root.SetBaseAbilityScoreInput(abilityKey, score, changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        return root;
    }

    public async Task<CharacterSheetRoot?> ClearBaseAbilityScoreInputAsync(
        Guid characterId,
        string abilityKey,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null) return null;
        root.ClearBaseAbilityScoreInput(abilityKey, changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        return root;
    }

    public async Task<CharacterSheetRoot?> SetStartingClassAsync(
        Guid characterId,
        string ruleConceptKey,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await LockUnmanagedProgressionAsync(characterId, cancellationToken);
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null) return null;
        if (!root.AdvancementEntries.Any(value =>
                value.Kind == CharacterAdvancementKind.Class
                && value.Ordinal == 0
                && value.ParentAdvancementEntryId is null))
        {
            CharacterNormalProgressionPolicy.EnsureNewProgressionAllowed(
                root.AdvancementEntries,
                CharacterAdvancementKind.Class);
        }
        root.SetStartingClass(ruleConceptKey, changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return root;
    }

    public async Task<CharacterSheetRoot?> ClearStartingClassAsync(
        Guid characterId,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await LockUnmanagedProgressionAsync(characterId, cancellationToken);
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null) return null;
        root.ClearStartingClass(changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return root;
    }

    public async Task<CharacterSheetRoot?> SetSubclassAsync(
        Guid characterId,
        Guid classAdvancementEntryId,
        string ruleConceptKey,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await LockUnmanagedProgressionAsync(characterId, cancellationToken);
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null) return null;
        root.SetSubclassForClass(classAdvancementEntryId, ruleConceptKey, changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return root;
    }

    public async Task<CharacterSheetRoot?> ClearSubclassAsync(
        Guid characterId,
        Guid classAdvancementEntryId,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await LockUnmanagedProgressionAsync(characterId, cancellationToken);
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null) return null;
        root.ClearSubclassForClass(classAdvancementEntryId, changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return root;
    }

    public async Task<CharacterSheetRoot?> SetAdvancementLevelAsync(
        Guid characterId,
        Guid advancementEntryId,
        int level,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        await using var transaction = await LockUnmanagedProgressionAsync(characterId, cancellationToken);
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null) return null;
        var entry = root.AdvancementEntries.SingleOrDefault(value => value.Id == advancementEntryId)
            ?? throw new KeyNotFoundException("Character advancement entry was not found.");
        CharacterNormalProgressionPolicy.EnsureLevelChangeAllowed(
            root.AdvancementEntries,
            entry,
            level);
        root.SetAdvancementLevel(advancementEntryId, level, changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return root;
    }

    // Apply the reviewed level change, option choices and hit-point gain
    // together in one EF SaveChanges operation, not as separate UI writes.
    public async Task<CharacterSheetRoot?> ApplyProgressionAdvancementAsync(
        Guid characterId,
        Guid? advancementEntryId,
        CharacterAdvancementKind kind,
        string conceptKey,
        int? hitDieValue,
        string? subclassConceptKey,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default,
        IReadOnlyDictionary<string, string>? selectedOptions = null,
        bool configureCurrentLevel = false,
        int? expectedClassLevel = null)
    {
        if (kind is not CharacterAdvancementKind.Class and not CharacterAdvancementKind.PrestigeClass)
        {
            throw new ArgumentOutOfRangeException(
                nameof(kind),
                "Only Class and Prestige Class progression can be advanced through this transaction.");
        }
        if (kind != CharacterAdvancementKind.Class && !string.IsNullOrWhiteSpace(subclassConceptKey))
        {
            throw new InvalidOperationException("Only a base Class advancement can acquire a Subclass.");
        }

        await using var transaction = await LockUnmanagedProgressionAsync(characterId, cancellationToken);
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null) return null;

        var normalizedConceptKey = CharacterRuleReference.NormalizeConceptKey(conceptKey);
        if (selectedOptions?.Keys.Any(key => key.StartsWith("native-decision.", StringComparison.Ordinal)) == true &&
            (!root.CreationCandidate || !configureCurrentLevel || expectedClassLevel != 1 ||
                selectedOptions.Keys.Any(key => key.StartsWith("native-decision.", StringComparison.Ordinal) &&
                    !key.StartsWith("native-decision." + normalizedConceptKey + ".", StringComparison.Ordinal))))
            throw new InvalidOperationException("Class decision proposals may only be saved for an unearned starting class.");
        CharacterAdvancementEntry progressionEntry;
        if (advancementEntryId is Guid occurrenceId)
        {
            progressionEntry = root.AdvancementEntries.SingleOrDefault(value => value.Id == occurrenceId)
                ?? throw new KeyNotFoundException("Character progression advancement entry was not found.");
            if (progressionEntry.Kind != kind)
            {
                throw new InvalidOperationException(
                    "The progression occurrence kind no longer matches the reviewed advancement plan.");
            }
            if (!string.Equals(progressionEntry.RuleConceptKey, normalizedConceptKey, StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "The progression occurrence no longer matches the reviewed advancement plan.");
            }
            var currentLevel = progressionEntry.Level
                ?? throw new InvalidOperationException("Progression advancement does not have a level.");
            // Reject a plan whose reviewed class level differs from the
            // currently loaded progression occurrence.
            if (expectedClassLevel is int expected && currentLevel != expected)
                throw new InvalidOperationException("The Class level changed since review.");
            var targetLevel = configureCurrentLevel ? currentLevel : checked(currentLevel + 1);
            if (!configureCurrentLevel)
            {
                CharacterNormalProgressionPolicy.EnsureLevelChangeAllowed(
                    root.AdvancementEntries, progressionEntry, targetLevel);
                root.SetAdvancementLevel(progressionEntry.Id, targetLevel, changedAt);
            }
        }
        else
        {
            if (root.AdvancementEntries.Any(value =>
                    value.Kind == kind
                    && string.Equals(value.RuleConceptKey, normalizedConceptKey, StringComparison.Ordinal)))
            {
                throw new InvalidOperationException("Character already has that progression occurrence.");
            }
            CharacterNormalProgressionPolicy.EnsureNewProgressionAllowed(
                root.AdvancementEntries,
                kind);
            var nextOrdinal = root.AdvancementEntries
                .Where(value => value.Kind == kind)
                .Select(value => value.Ordinal ?? -1)
                .DefaultIfEmpty(-1)
                .Max() + 1;
            if (kind == CharacterAdvancementKind.Class && nextOrdinal == 0)
            {
                nextOrdinal = 1;
            }
            progressionEntry = root.AddAdvancement(
                kind,
                normalizedConceptKey,
                nextOrdinal,
                null,
                changedAt);
        }

        // Build reads do not load routine RulesInputs. Load existing slots before
        // replacing options so a replacement updates rather than inserting a
        // duplicate (kind, key) row in this same SaveChanges transaction.
        if (selectedOptions is { Count: > 0 })
            await dbContext.Entry(root).Collection(value => value.RulesInputs)
                .LoadAsync(cancellationToken);
        foreach (var pair in selectedOptions ?? new Dictionary<string, string>())
            root.SetRulesInput(CharacterRulesInputKind.Choice, pair.Key,
                null, null, pair.Value, changedAt);

        var appliedLevel = progressionEntry.Level
            ?? throw new InvalidOperationException("Applied progression advancement does not have a level.");
        if (hitDieValue is int gain)
        {
            root.SetHitPointGain(progressionEntry.Id, appliedLevel, gain, changedAt);
        }
        if (!string.IsNullOrWhiteSpace(subclassConceptKey))
        {
            root.SetSubclassForClass(progressionEntry.Id, subclassConceptKey, changedAt);
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return root;
    }

    public Task<CharacterSheetRoot?> ApplyClassAdvancementAsync(
        Guid characterId,
        Guid? classAdvancementEntryId,
        string classConceptKey,
        int? hitDieValue,
        string? subclassConceptKey,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default) =>
        ApplyProgressionAdvancementAsync(
            characterId,
            classAdvancementEntryId,
            CharacterAdvancementKind.Class,
            classConceptKey,
            hitDieValue,
            subclassConceptKey,
            changedAt,
            cancellationToken);

    public async Task<CharacterSheetRoot?> AddFeatOccurrenceAsync(
        Guid characterId,
        string ruleConceptKey,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null) return null;
        root.AddFeatOccurrence(ruleConceptKey, changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        return root;
    }

    public async Task<CharacterSheetRoot?> RemoveFeatOccurrenceAsync(
        Guid characterId,
        Guid featAdvancementEntryId,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null) return null;
        var earned = await dbContext.Database.SqlQuery<int>(
            $"""SELECT 1 AS "Value" FROM character_verified_state_events WHERE "CharacterId" = {characterId} AND "EarnedFeat" IS NOT NULL AND "EarnedFeat"::jsonb->>'advancementEntryId' = {featAdvancementEntryId.ToString("D")} LIMIT 1""")
            .ToArrayAsync(cancellationToken);
        if (earned.Length != 0)
            throw new InvalidOperationException("An earned feat can not be removed through the manual feat editor.");
        root.RemoveFeatOccurrence(featAdvancementEntryId, changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        return root;
    }

    // Serialize structural/progression edits with verified magic writes.
    // No uncoordinated class/source change is permitted once managed balances
    // or verified acquisition history exist. Other edits retain their existing path.
    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction> LockUnmanagedProgressionAsync(
        Guid characterId, CancellationToken cancellationToken)
    {
        if (dbContext.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Progression editing requires a clean persistence context.");
        dbContext.ChangeTracker.Clear();
        var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            var locked = await dbContext.CharacterSheets.FromSqlInterpolated(
                $"""SELECT * FROM character_sheet_roots WHERE "CharacterId" = {characterId} FOR UPDATE""")
                .AsNoTracking().SingleOrDefaultAsync(cancellationToken);
            if (locked is not null &&
                (await dbContext.CharacterRulesInputs.AsNoTracking().AnyAsync(r =>
                    r.CharacterId == characterId && r.Key.StartsWith("native-magic."), cancellationToken) ||
                 (await dbContext.Database.SqlQuery<int>(
                    $"""SELECT 1 AS "Value" FROM character_verified_state_events WHERE "CharacterId" = {characterId} AND ("SpellAcquisition" IS NOT NULL OR "EarnedClassLevel" IS NOT NULL) LIMIT 1""")
                    .ToArrayAsync(cancellationToken)).Length > 0))
                throw new InvalidOperationException("Managed spellcasting requires a verified progression transition.");
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    private Task<CharacterSheetRoot?> GetTrackedAsync(
        Guid characterId,
        CancellationToken cancellationToken) =>
        BuildQuery(tracking: true)
            .SingleOrDefaultAsync(value => value.CharacterId == characterId, cancellationToken);

    private IQueryable<CharacterSheetRoot> BuildQuery(bool tracking)
    {
        var query = dbContext.CharacterSheets
            .Include(value => value.FoundationalSelections)
            .Include(value => value.BaseAbilityScoreInputs)
            .Include(value => value.AdvancementEntries)
            .Include(value => value.HitPointGains)
            .AsQueryable();
        return tracking ? query : query.AsNoTracking();
    }
}
