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
        return await MutateProgressionAsync(characterId, root =>
        {
        var starting = root.AdvancementEntries.SingleOrDefault(x => x.Kind == CharacterAdvancementKind.Class &&
            x.Ordinal == 0 && x.ParentAdvancementEntryId is null);
        if (starting is not null && starting.RuleConceptKey != CharacterRuleReference.NormalizeConceptKey(ruleConceptKey))
            RejectManagedOccurrence(root, starting.Id);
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
        }, cancellationToken);
    }

    public async Task<CharacterSheetRoot?> ClearStartingClassAsync(
        Guid characterId,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        return await MutateProgressionAsync(characterId, root =>
        {
            var starting = root.AdvancementEntries.SingleOrDefault(x => x.Kind == CharacterAdvancementKind.Class &&
                x.Ordinal == 0 && x.ParentAdvancementEntryId is null);
            if (starting is not null) RejectManagedOccurrence(root, starting.Id);
            root.ClearStartingClass(changedAt);
        }, cancellationToken);
    }

    public async Task<CharacterSheetRoot?> SetSubclassAsync(
        Guid characterId,
        Guid classAdvancementEntryId,
        string ruleConceptKey,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null) return null;
        root.SetSubclassForClass(classAdvancementEntryId, ruleConceptKey, changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        return root;
    }

    public async Task<CharacterSheetRoot?> ClearSubclassAsync(
        Guid characterId,
        Guid classAdvancementEntryId,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null) return null;
        root.ClearSubclassForClass(classAdvancementEntryId, changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        return root;
    }

    public async Task<CharacterSheetRoot?> SetAdvancementLevelAsync(
        Guid characterId,
        Guid advancementEntryId,
        int level,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        return await MutateProgressionAsync(characterId, root =>
        {
        RejectManagedOccurrence(root, advancementEntryId);
        var entry = root.AdvancementEntries.SingleOrDefault(value => value.Id == advancementEntryId)
            ?? throw new KeyNotFoundException("Character advancement entry was not found.");
        CharacterNormalProgressionPolicy.EnsureLevelChangeAllowed(
            root.AdvancementEntries,
            entry,
            level);
        root.SetAdvancementLevel(advancementEntryId, level, changedAt);
        }, cancellationToken);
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
        int? expectedClassLevel = null,
        CharacterResolvedAdvancementDecisions? resolvedDecisions = null)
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

        // Serialize the ordinary advancement transaction with all other
        // aggregate writers. Resolved decisions are never client choices.
        if (dbContext.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Advancement requires an unchanged persistence context.");
        dbContext.ChangeTracker.Clear();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var locked = await dbContext.CharacterSheets.FromSqlInterpolated(
                $"""SELECT * FROM character_sheet_roots WHERE "CharacterId" = {characterId} FOR UPDATE""")
            .AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (locked is null) return null;
        if (resolvedDecisions is not null && (resolvedDecisions.ExpectedCharacterRevision != locked.MutationRevision ||
            resolvedDecisions.ExpectedCharacterRevision < 0 ||
            resolvedDecisions.ExpectedCharacterRevision == long.MaxValue))
            throw new InvalidOperationException("Character changed since advancement decisions were resolved.");
        if (resolvedDecisions?.ExpectedOriginRevision is long expectedOrigin)
        {
            var originRevision = await dbContext.AuthorizedOrigins.AsNoTracking()
                .Where(x => x.CharacterId == characterId).Select(x => (long?)x.Revision)
                .SingleOrDefaultAsync(cancellationToken);
            if (expectedOrigin < 0 || (originRevision ?? 0) != expectedOrigin)
                throw new InvalidOperationException("Origin changed since advancement decisions were resolved.");
        }
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null || root.MutationRevision != locked.MutationRevision) return null;
        await dbContext.Entry(root).Collection(value => value.RulesInputs).LoadAsync(cancellationToken);

        var normalizedConceptKey = CharacterRuleReference.NormalizeConceptKey(conceptKey);
        if (selectedOptions?.Keys.Any(CharacterAdvancementDecisionKey.IsReserved) == true)
            throw new ArgumentException("Resolved advancement decisions are server-written.");
        if (advancementEntryId is Guid existingId && resolvedDecisions is null &&
            root.RulesInputs.Any(x => CharacterAdvancementDecisionKey.BelongsTo(x.Key, existingId)))
            throw new InvalidOperationException("This advancement requires resolved acquisition decisions.");
        var target = advancementEntryId is Guid id
            ? root.AdvancementEntries.SingleOrDefault(x => x.Id == id)?.Level : 0;
        if (resolvedDecisions is not null)
        {
            if (target is null || resolvedDecisions.TargetLevel != (configureCurrentLevel ? target : target + 1) ||
                resolvedDecisions.ClassConceptKey != normalizedConceptKey ||
                resolvedDecisions.AdvancementOccurrenceId != advancementEntryId)
                throw new InvalidOperationException("Resolved decisions do not match the reviewed advancement occurrence.");
            resolvedDecisions.Validate();
        }
        try
        {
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
        foreach (var pair in selectedOptions ?? new Dictionary<string, string>())
            root.SetRulesInput(CharacterRulesInputKind.Choice, pair.Key,
                null, null, pair.Value, changedAt);

        var appliedLevel = progressionEntry.Level
            ?? throw new InvalidOperationException("Applied progression advancement does not have a level.");
        if (resolvedDecisions is not null)
        {
            // Existing generic StringFact storage, one immutable acquisition
            // record per rule decision and occurrence/level. A zero result
            // is just as durable as a positive grant.
            foreach (var decision in resolvedDecisions.Decisions)
            {
                var key = CharacterAdvancementDecisionKey.For(progressionEntry.Id, appliedLevel, decision.DecisionId);
                if (root.RulesInputs.Any(x => x.Key == key))
                    throw new InvalidOperationException("An acquisition decision already exists at this occurrence.");
                root.SetRulesInput(CharacterRulesInputKind.StringFact, key, null, null,
                    decision.Serialize(resolvedDecisions.RulesetId, resolvedDecisions.Fingerprint), changedAt);
            }
        }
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
        catch
        {
            dbContext.ChangeTracker.Clear();
            throw;
        }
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
        root.RemoveFeatOccurrence(featAdvancementEntryId, changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        return root;
    }

    private static void RejectManagedOccurrence(CharacterSheetRoot root, Guid id)
    {
        if (root.RulesInputs.Any(x => CharacterAdvancementDecisionKey.BelongsTo(x.Key, id)))
            throw new InvalidOperationException("An occurrence with resolved acquisition decisions requires a reviewed rebuild.");
    }

    private async Task<CharacterSheetRoot?> MutateProgressionAsync(Guid characterId,
        Action<CharacterSheetRoot> mutate, CancellationToken cancellationToken)
    {
        if (dbContext.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Advancement requires an unchanged persistence context.");
        dbContext.ChangeTracker.Clear();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var locked = await dbContext.CharacterSheets.FromSqlInterpolated(
            $"""SELECT * FROM character_sheet_roots WHERE "CharacterId" = {characterId} FOR UPDATE""")
            .AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (locked is null) return null;
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null || root.MutationRevision != locked.MutationRevision) return null;
        await dbContext.Entry(root).Collection(x => x.RulesInputs).LoadAsync(cancellationToken);
        try
        {
            mutate(root);
            await dbContext.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
            return root;
        }
        catch
        {
            dbContext.ChangeTracker.Clear();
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
