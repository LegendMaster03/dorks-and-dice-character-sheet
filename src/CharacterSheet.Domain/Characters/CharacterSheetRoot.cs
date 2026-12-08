namespace CharacterSheet.Domain.Characters;

public enum CharacterBuilderStatus
{
    BuildInProgress = 1
}

/// <summary>
/// Root of Character Sheet-owned state. CharacterId is exactly the canonical identifier issued by
/// the Dorks & Dice Site; Character Sheet has no second character ID.
/// </summary>
public sealed class CharacterSheetRoot
{
    public const int CurrentSchemaVersion = 1;

    private CharacterSheetRoot()
    {
    }

    public CharacterSheetRoot(Guid characterId, DateTimeOffset createdAt)
    {
        if (characterId == Guid.Empty)
        {
            throw new ArgumentException("Site CharacterId can not be empty.", nameof(characterId));
        }

        CharacterId = characterId;
        SchemaVersion = CurrentSchemaVersion;
        BuilderStatus = CharacterBuilderStatus.BuildInProgress;
        CreationCandidate = true;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public Guid CharacterId { get; private set; }

    public int SchemaVersion { get; private set; }

    public CharacterBuilderStatus BuilderStatus { get; private set; }

    // New rich sheets are eligible for explicit creation review. Historical
    // roots are not silently reopened by the migration.
    public bool CreationCandidate { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    /// <summary>
    /// Monotonic revision of every aggregate mutation, including changes to
    /// child mechanics rows. Unlike UpdatedAt, it advances when a caller's
    /// timestamp is equal to or earlier than the previous timestamp.
    /// Native ledger evaluation captures this token and the ledger store
    /// compares it under the same character-root lock as its CAS commit.
    /// </summary>
    public long MutationRevision { get; private set; }

    /// <summary>
    /// Non-authoritative Life Experiences choice evidence. Source identities
    /// remain the canonical foundational selections; this never stores grants.
    /// </summary>
    public string? LifeExperienceDraftJson { get; private set; }

    /// <summary>
    /// Immutable source-only receipt written within whole-character establishment.
    /// It preserves the verified native grant occurrences and acquisition audit,
    /// not current inventory balances or an aggregate training projection.
    /// </summary>
    public string? LifeExperienceGrantReceiptJson { get; private set; }

    public void RecordLifeExperienceGrantReceipt(string json, DateTimeOffset changedAt)
    {
        if (LifeExperienceGrantReceiptJson is not null)
            throw new CharacterLifeExperienceManagedException();
        LifeExperienceGrantReceiptJson = CharacterAuthorizedOriginState.ValidateProfileJson(json);
        Touch(changedAt);
    }

    private void RequireUnawardedLifeExperiences(CharacterFoundationalSelectionCategory category)
    {
        if (LifeExperienceGrantReceiptJson is not null &&
            category is CharacterFoundationalSelectionCategory.Upbringing or CharacterFoundationalSelectionCategory.Background)
            throw new CharacterLifeExperienceManagedException();
    }

    public void SetLifeExperienceDraftJson(string json, DateTimeOffset changedAt)
    {
        if (LifeExperienceGrantReceiptJson is not null)
            throw new CharacterLifeExperienceManagedException();
        LifeExperienceDraftJson = CharacterOriginDraftState.ValidateProposalJson(json);
        Touch(changedAt);
    }

    public int? CurrentHitPoints { get; private set; }

    public int? AdvancementProgress { get; private set; }

    public int DeathSaveSuccesses { get; private set; }

    public int DeathSaveFailures { get; private set; }

    public ICollection<CharacterFoundationalRuleSelection> FoundationalSelections { get; private set; } =
        new List<CharacterFoundationalRuleSelection>();

    public ICollection<CharacterAdvancementEntry> AdvancementEntries { get; private set; } =
        new List<CharacterAdvancementEntry>();

    public ICollection<CharacterBaseAbilityScoreInput> BaseAbilityScoreInputs { get; private set; } =
        new List<CharacterBaseAbilityScoreInput>();

    public ICollection<CharacterInventoryItemOccurrence> InventoryItemOccurrences { get; private set; } =
        new List<CharacterInventoryItemOccurrence>();

    public ICollection<CharacterNote> Notes { get; private set; } =
        new List<CharacterNote>();

    public ICollection<CharacterConditionOccurrence> Conditions { get; private set; } =
        new List<CharacterConditionOccurrence>();

    public ICollection<CharacterRulesInputState> RulesInputs { get; private set; } =
        new List<CharacterRulesInputState>();

    public ICollection<CharacterHitPointGainState> HitPointGains { get; private set; } =
        new List<CharacterHitPointGainState>();

    public CharacterProfileState? Profile { get; private set; }

    public ICollection<CharacterCurrencyBalance> CurrencyBalances { get; private set; } =
        new List<CharacterCurrencyBalance>();

    public void SetAdvancementProgress(int? value, DateTimeOffset changedAt)
    {
        if (value is < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(value), "Advancement progress can not be negative.");
        }

        AdvancementProgress = value;
        Touch(changedAt);
    }

    public CharacterCurrencyBalance SetCurrencyBalance(
        string currencyKey,
        long amount,
        DateTimeOffset changedAt)
    {
        var normalizedKey = CharacterCurrencyBalance.NormalizeKey(currencyKey);
        var balance = CurrencyBalances.SingleOrDefault(value => value.CurrencyKey == normalizedKey);
        if (balance is null)
        {
            balance = new CharacterCurrencyBalance(
                Guid.NewGuid(),
                CharacterId,
                normalizedKey,
                amount,
                changedAt);
            CurrencyBalances.Add(balance);
        }
        else
        {
            balance.ReplaceAmount(amount, changedAt);
        }

        Touch(changedAt);
        return balance;
    }

    public bool RemoveCurrencyBalance(string currencyKey, DateTimeOffset changedAt)
    {
        var normalizedKey = CharacterCurrencyBalance.NormalizeKey(currencyKey);
        var balance = CurrencyBalances.SingleOrDefault(value => value.CurrencyKey == normalizedKey);
        if (balance is null) return false;

        CurrencyBalances.Remove(balance);
        Touch(changedAt);
        return true;
    }

    public CharacterProfileState SetProfile(
        string? alignment,
        string? deity,
        string? age,
        string? height,
        string? weight,
        string? appearance,
        string? personalityTraits,
        string? ideals,
        string? bonds,
        string? flaws,
        string? backstory,
        string? alliesAndOrganizations,
        string? symbol,
        DateTimeOffset changedAt)
    {
        if (Profile is null)
        {
            Profile = new CharacterProfileState(
                CharacterId,
                alignment,
                deity,
                age,
                height,
                weight,
                appearance,
                personalityTraits,
                ideals,
                bonds,
                flaws,
                backstory,
                alliesAndOrganizations,
                symbol,
                changedAt);
        }
        else
        {
            Profile.Replace(
                alignment,
                deity,
                age,
                height,
                weight,
                appearance,
                personalityTraits,
                ideals,
                bonds,
                flaws,
                backstory,
                alliesAndOrganizations,
                symbol,
                changedAt);
        }

        Touch(changedAt);
        return Profile;
    }

    public CharacterRulesInputState SetRulesInput(
        CharacterRulesInputKind kind,
        string key,
        int? integerValue,
        bool? booleanValue,
        string? textValue,
        DateTimeOffset changedAt)
    {
        var normalizedKey = CharacterRulesInputKey.Normalize(key);
        var input = RulesInputs.SingleOrDefault(value =>
            value.Kind == kind && value.Key == normalizedKey);
        if (input is null)
        {
            input = new CharacterRulesInputState(
                Guid.NewGuid(),
                CharacterId,
                kind,
                normalizedKey,
                integerValue,
                booleanValue,
                textValue,
                changedAt);
            RulesInputs.Add(input);
        }
        else
        {
            input.Replace(integerValue, booleanValue, textValue, changedAt);
        }

        Touch(changedAt);
        return input;
    }

    public bool RemoveRulesInput(
        CharacterRulesInputKind kind,
        string key,
        DateTimeOffset changedAt)
    {
        var normalizedKey = CharacterRulesInputKey.Normalize(key);
        var input = RulesInputs.SingleOrDefault(value =>
            value.Kind == kind && value.Key == normalizedKey);
        if (input is null)
        {
            return false;
        }

        RulesInputs.Remove(input);
        Touch(changedAt);
        return true;
    }

    public CharacterHitPointGainState SetHitPointGain(
        Guid advancementOccurrenceId,
        int classLevel,
        int hitDieValue,
        DateTimeOffset changedAt)
    {
        var advancement = AdvancementEntries.SingleOrDefault(value =>
            value.Id == advancementOccurrenceId)
            ?? throw new KeyNotFoundException("Character advancement entry was not found.");
        if (advancement.Kind is not CharacterAdvancementKind.Class
            and not CharacterAdvancementKind.PrestigeClass)
        {
            throw new InvalidOperationException(
                "Hit point gains must belong to a Class or Prestige Class advancement occurrence.");
        }
        if (classLevel <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(classLevel), "Class level must be positive.");
        }
        if (advancement.Level is not int advancementLevel || classLevel > advancementLevel)
        {
            throw new ArgumentOutOfRangeException(
                nameof(classLevel),
                "Hit point gain level can not exceed the advancement occurrence level.");
        }

        var gain = HitPointGains.SingleOrDefault(value =>
            value.AdvancementOccurrenceId == advancementOccurrenceId
            && value.ClassLevel == classLevel);
        if (gain is null)
        {
            gain = new CharacterHitPointGainState(
                Guid.NewGuid(),
                CharacterId,
                advancementOccurrenceId,
                classLevel,
                hitDieValue,
                changedAt);
            HitPointGains.Add(gain);
        }
        else
        {
            gain.ReplaceValue(hitDieValue, changedAt);
        }

        Touch(changedAt);
        return gain;
    }

    public bool RemoveHitPointGain(
        Guid advancementOccurrenceId,
        int classLevel,
        DateTimeOffset changedAt)
    {
        if (classLevel <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(classLevel), "Class level must be positive.");
        }

        var gain = HitPointGains.SingleOrDefault(value =>
            value.AdvancementOccurrenceId == advancementOccurrenceId
            && value.ClassLevel == classLevel);
        if (gain is null)
        {
            return false;
        }

        HitPointGains.Remove(gain);
        Touch(changedAt);
        return true;
    }

    public CharacterFoundationalRuleSelection SetFoundationalSelection(
        CharacterFoundationalSelectionCategory category,
        string ruleConceptKey,
        DateTimeOffset changedAt)
    {
        RequireUnawardedLifeExperiences(category);
        var normalizedConceptKey = CharacterRuleReference.NormalizeConceptKey(ruleConceptKey);
        var selection = FoundationalSelections.SingleOrDefault(value => value.Category == category);
        if (selection is null)
        {
            selection = new CharacterFoundationalRuleSelection(
                Guid.NewGuid(),
                CharacterId,
                category,
                normalizedConceptKey,
                changedAt);
            FoundationalSelections.Add(selection);
        }
        else
        {
            selection.ReplaceRule(normalizedConceptKey, changedAt);
        }

        Touch(changedAt);
        return selection;
    }

    public bool ClearFoundationalSelection(
        CharacterFoundationalSelectionCategory category,
        DateTimeOffset changedAt)
    {
        RequireUnawardedLifeExperiences(category);
        var selection = FoundationalSelections.SingleOrDefault(value => value.Category == category);
        if (selection is null)
        {
            return false;
        }

        FoundationalSelections.Remove(selection);
        Touch(changedAt);
        return true;
    }

    public CharacterBaseAbilityScoreInput SetBaseAbilityScoreInput(
        string abilityKey,
        int score,
        DateTimeOffset changedAt)
    {
        var normalizedAbilityKey = CharacterAbilityKey.Normalize(abilityKey);
        var input = BaseAbilityScoreInputs.SingleOrDefault(value =>
            value.AbilityKey == normalizedAbilityKey);
        if (input is null)
        {
            input = new CharacterBaseAbilityScoreInput(
                Guid.NewGuid(),
                CharacterId,
                normalizedAbilityKey,
                score,
                changedAt);
            BaseAbilityScoreInputs.Add(input);
        }
        else
        {
            input.ReplaceScore(score, changedAt);
        }

        Touch(changedAt);
        return input;
    }

    public bool ClearBaseAbilityScoreInput(string abilityKey, DateTimeOffset changedAt)
    {
        var normalizedAbilityKey = CharacterAbilityKey.Normalize(abilityKey);
        var input = BaseAbilityScoreInputs.SingleOrDefault(value =>
            value.AbilityKey == normalizedAbilityKey);
        if (input is null)
        {
            return false;
        }

        BaseAbilityScoreInputs.Remove(input);
        Touch(changedAt);
        return true;
    }

    public CharacterAdvancementEntry SetStartingClass(string ruleConceptKey, DateTimeOffset changedAt)
    {
        var normalizedConceptKey = CharacterRuleReference.NormalizeConceptKey(ruleConceptKey);
        var matches = AdvancementEntries.Where(IsStartingClass).ToArray();
        if (matches.Length > 1)
        {
            throw new InvalidOperationException("Character has more than one starting Class advancement entry.");
        }

        var entry = matches.SingleOrDefault();
        if (entry is null)
        {
            entry = new CharacterAdvancementEntry(
                Guid.NewGuid(),
                CharacterId,
                CharacterAdvancementKind.Class,
                normalizedConceptKey,
                0,
                null,
                changedAt,
                level: 1);
            AdvancementEntries.Add(entry);
        }
        else
        {
            if (!string.Equals(entry.RuleConceptKey, normalizedConceptKey, StringComparison.Ordinal))
            {
                RemoveSubclassChildren(entry.Id);
                RemoveHitPointGainsForAdvancement(entry.Id);
            }
            entry.ReplaceRule(normalizedConceptKey, changedAt);
        }

        Touch(changedAt);
        return entry;
    }

    public bool ClearStartingClass(DateTimeOffset changedAt)
    {
        var matches = AdvancementEntries.Where(IsStartingClass).ToArray();
        if (matches.Length > 1)
        {
            throw new InvalidOperationException("Character has more than one starting Class advancement entry.");
        }

        var entry = matches.SingleOrDefault();
        if (entry is null)
        {
            return false;
        }

        RemoveSubclassChildren(entry.Id);
        RemoveHitPointGainsForAdvancement(entry.Id);
        AdvancementEntries.Remove(entry);
        Touch(changedAt);
        return true;
    }

    public CharacterAdvancementEntry SetSubclassForClass(
        Guid classAdvancementEntryId,
        string ruleConceptKey,
        DateTimeOffset changedAt)
    {
        var parent = RequireClassAdvancement(classAdvancementEntryId);
        var matches = AdvancementEntries
            .Where(value => value.Kind == CharacterAdvancementKind.Subclass
                && value.ParentAdvancementEntryId == parent.Id)
            .ToArray();
        if (matches.Length > 1)
        {
            throw new InvalidOperationException("Class advancement has more than one Subclass advancement entry.");
        }

        var normalizedConceptKey = CharacterRuleReference.NormalizeConceptKey(ruleConceptKey);
        var entry = matches.SingleOrDefault();
        if (entry is null)
        {
            entry = new CharacterAdvancementEntry(
                Guid.NewGuid(),
                CharacterId,
                CharacterAdvancementKind.Subclass,
                normalizedConceptKey,
                null,
                parent.Id,
                changedAt);
            AdvancementEntries.Add(entry);
        }
        else
        {
            entry.ReplaceRule(normalizedConceptKey, changedAt);
        }

        Touch(changedAt);
        return entry;
    }

    public bool ClearSubclassForClass(Guid classAdvancementEntryId, DateTimeOffset changedAt)
    {
        var parent = RequireClassAdvancement(classAdvancementEntryId);
        var matches = AdvancementEntries
            .Where(value => value.Kind == CharacterAdvancementKind.Subclass
                && value.ParentAdvancementEntryId == parent.Id)
            .ToArray();
        if (matches.Length > 1)
        {
            throw new InvalidOperationException("Class advancement has more than one Subclass advancement entry.");
        }

        var entry = matches.SingleOrDefault();
        if (entry is null)
        {
            return false;
        }

        AdvancementEntries.Remove(entry);
        Touch(changedAt);
        return true;
    }

    /// <summary>
    /// Adds one Character-owned Feat occurrence. Duplicate Rules Core concept keys are intentional:
    /// occurrence identity, not concept identity, distinguishes multiple grants of the same Feat.
    /// Acquisition provenance is deliberately deferred until grant/level-up semantics are defined.
    /// </summary>
    public CharacterAdvancementEntry AddFeatOccurrence(
        string ruleConceptKey,
        DateTimeOffset createdAt) =>
        AddAdvancement(
            CharacterAdvancementKind.Feat,
            ruleConceptKey,
            null,
            null,
            createdAt);

    public bool RemoveFeatOccurrence(Guid featAdvancementEntryId, DateTimeOffset changedAt)
    {
        if (featAdvancementEntryId == Guid.Empty)
        {
            throw new ArgumentException(
                "Feat advancement entry ID can not be empty.",
                nameof(featAdvancementEntryId));
        }

        var entry = AdvancementEntries.SingleOrDefault(value => value.Id == featAdvancementEntryId);
        if (entry is null)
        {
            return false;
        }

        if (entry.Kind != CharacterAdvancementKind.Feat)
        {
            throw new InvalidOperationException(
                "Advancement entry does not identify a Feat occurrence for this Character.");
        }

        AdvancementEntries.Remove(entry);
        Touch(changedAt);
        return true;
    }

    /// <summary>
    /// General progression primitive for later level-up, prestige-class, subclass, and feat work.
    /// This deliberately does not impose mature level-slot or prerequisite semantics.
    /// </summary>
    public CharacterAdvancementEntry AddAdvancement(
        CharacterAdvancementKind kind,
        string ruleConceptKey,
        int? ordinal,
        Guid? parentAdvancementEntryId,
        DateTimeOffset createdAt,
        Guid? verifiedOccurrenceId = null)
    {
        if (verifiedOccurrenceId is Guid proposed &&
            (proposed == Guid.Empty || AdvancementEntries.Any(x => x.Id == proposed)))
            throw new ArgumentException("Invalid verified advancement occurrence identity.");
        if (ordinal < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(ordinal), "Advancement ordinal can not be negative.");
        }

        if (IsStartingClass(kind, ordinal, parentAdvancementEntryId)
            && AdvancementEntries.Any(IsStartingClass))
        {
            throw new InvalidOperationException("Character can have at most one starting Class advancement entry.");
        }

        CharacterAdvancementEntry? parent = null;
        if (parentAdvancementEntryId is Guid parentId)
        {
            parent = AdvancementEntries.SingleOrDefault(value => value.Id == parentId);
            if (parent is null || parent.CharacterId != CharacterId)
            {
                throw new InvalidOperationException(
                    "Parent advancement entry must belong to the same Character.");
            }
        }

        if (kind == CharacterAdvancementKind.Subclass)
        {
            if (parent is null || parent.Kind != CharacterAdvancementKind.Class)
            {
                throw new InvalidOperationException("A Subclass advancement must belong to a Class advancement entry.");
            }
            if (AdvancementEntries.Any(value => value.Kind == CharacterAdvancementKind.Subclass
                && value.ParentAdvancementEntryId == parent.Id))
            {
                throw new InvalidOperationException("A Class advancement can have at most one Subclass advancement entry.");
            }
        }

        var entry = new CharacterAdvancementEntry(
            verifiedOccurrenceId ?? Guid.NewGuid(),
            CharacterId,
            kind,
            CharacterRuleReference.NormalizeConceptKey(ruleConceptKey),
            ordinal,
            parentAdvancementEntryId,
            createdAt,
            level: kind is CharacterAdvancementKind.Class or CharacterAdvancementKind.PrestigeClass
                ? 1
                : null);
        AdvancementEntries.Add(entry);
        Touch(createdAt);
        return entry;
    }

    public CharacterAdvancementEntry SetAdvancementLevel(
        Guid advancementEntryId,
        int level,
        DateTimeOffset changedAt)
    {
        if (advancementEntryId == Guid.Empty)
        {
            throw new ArgumentException("Advancement entry ID can not be empty.", nameof(advancementEntryId));
        }

        var entry = AdvancementEntries.SingleOrDefault(value => value.Id == advancementEntryId)
            ?? throw new KeyNotFoundException("Character advancement entry was not found.");

        if (entry.Kind is not CharacterAdvancementKind.Class
            and not CharacterAdvancementKind.PrestigeClass)
        {
            throw new InvalidOperationException(
                "Only Class and Prestige Class advancement occurrences own an independent level.");
        }

        entry.SetLevel(level, changedAt);
        foreach (var staleGain in HitPointGains
            .Where(value =>
                value.AdvancementOccurrenceId == advancementEntryId
                && value.ClassLevel > level)
            .ToArray())
        {
            HitPointGains.Remove(staleGain);
        }

        Touch(changedAt);
        return entry;
    }

    // Evaluate the entire batch against local copies before writing any
    // state. A failed validation must not leave part of the batch applied.
    public void ApplyIntegerStateMutations(
        IReadOnlyList<CharacterIntegerStateMutation> mutations,
        DateTimeOffset changedAt)
    {
        ArgumentNullException.ThrowIfNull(mutations);
        if (mutations.Count == 0) return;

        var currentHitPoints = CurrentHitPoints;
        var deathSaveSuccesses = DeathSaveSuccesses;
        var deathSaveFailures = DeathSaveFailures;
        var resourceValues = RulesInputs
            .Where(value => value.Kind == CharacterRulesInputKind.Resource && value.IntegerValue is not null)
            .ToDictionary(value => value.Key, value => value.IntegerValue!.Value, StringComparer.Ordinal);
        var resourceKeysTouched = new HashSet<string>(StringComparer.Ordinal);
        var hitPointsTouched = false;
        var deathSavesTouched = false;

        foreach (var mutation in mutations)
        {
            switch (mutation.Target)
            {
                case CharacterIntegerStateMutationTarget.CurrentHitPoints:
                    currentHitPoints = ApplyMutation(
                        currentHitPoints,
                        mutation,
                        "Current Hit Points");
                    hitPointsTouched = true;
                    break;
                case CharacterIntegerStateMutationTarget.DeathSaveSuccesses:
                    deathSaveSuccesses = ApplyMutation(
                        deathSaveSuccesses,
                        mutation,
                        "Death Save successes")
                        ?? throw new InvalidOperationException("Death Save successes can not be unset.");
                    ValidateDeathSaveCount(deathSaveSuccesses, nameof(deathSaveSuccesses));
                    deathSavesTouched = true;
                    break;
                case CharacterIntegerStateMutationTarget.DeathSaveFailures:
                    deathSaveFailures = ApplyMutation(
                        deathSaveFailures,
                        mutation,
                        "Death Save failures")
                        ?? throw new InvalidOperationException("Death Save failures can not be unset.");
                    ValidateDeathSaveCount(deathSaveFailures, nameof(deathSaveFailures));
                    deathSavesTouched = true;
                    break;
                case CharacterIntegerStateMutationTarget.Resource:
                    var resourceKey = CharacterRulesInputKey.Normalize(
                        mutation.ResourceKey
                            ?? throw new ArgumentException(
                                "A resource mutation requires a resource key.",
                                nameof(mutations)));
                    resourceValues.TryGetValue(resourceKey, out var currentResourceValue);
                    var hasResource = resourceValues.ContainsKey(resourceKey);
                    if (mutation.ExpectedValue is int expected &&
                        (!hasResource || currentResourceValue != expected))
                        throw new InvalidOperationException(
                            $"Resource '{resourceKey}' changed since the operation was evaluated.");
                    int? nextResourceValue = ApplyMutation(
                        hasResource ? currentResourceValue : null,
                        mutation,
                        $"Resource '{resourceKey}'");
                    resourceValues[resourceKey] = nextResourceValue
                        ?? throw new InvalidOperationException("Character resources can not be unset by an integer mutation.");
                    resourceKeysTouched.Add(resourceKey);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(
                        nameof(mutations),
                        $"Unsupported Character state mutation target '{mutation.Target}'.");
            }
        }

        if (hitPointsTouched)
        {
            SetCurrentHitPoints(currentHitPoints, changedAt);
        }
        if (deathSavesTouched)
        {
            SetDeathSaves(deathSaveSuccesses, deathSaveFailures, changedAt);
        }
        foreach (var resourceKey in resourceKeysTouched)
        {
            SetRulesInput(
                CharacterRulesInputKind.Resource,
                resourceKey,
                resourceValues[resourceKey],
                null,
                null,
                changedAt);
        }
    }

    private static int? ApplyMutation(
        int? current,
        CharacterIntegerStateMutation mutation,
        string targetLabel)
    {
        if (mutation.Operation == CharacterIntegerStateMutationOperation.Set)
        {
            return mutation.Amount;
        }
        if (current is null)
        {
            throw new InvalidOperationException(
                $"{targetLabel} must already have a Character-owned value before it can be adjusted or expended.");
        }

        return mutation.Operation switch
        {
            CharacterIntegerStateMutationOperation.Adjust => checked(current.Value + mutation.Amount),
            CharacterIntegerStateMutationOperation.Expend => checked(current.Value - mutation.Amount),
            _ => throw new ArgumentOutOfRangeException(
                nameof(mutation),
                $"Unsupported Character state mutation operation '{mutation.Operation}'.")
        };
    }

    public void SetCurrentHitPoints(int? currentHitPoints, DateTimeOffset changedAt)
    {
        CurrentHitPoints = currentHitPoints;
        Touch(changedAt);
    }

    public void SetDeathSaves(int successes, int failures, DateTimeOffset changedAt)
    {
        ValidateDeathSaveCount(successes, nameof(successes));
        ValidateDeathSaveCount(failures, nameof(failures));

        DeathSaveSuccesses = successes;
        DeathSaveFailures = failures;
        Touch(changedAt);
    }

    private static void ValidateDeathSaveCount(int value, string parameterName)
    {
        if (value is < 0 or > 3)
        {
            throw new ArgumentOutOfRangeException(
                parameterName,
                "Death save successes and failures must be between 0 and 3.");
        }
    }

    public CharacterInventoryItemOccurrence AddInventoryItemOccurrence(
        string ruleConceptKey,
        DateTimeOffset createdAt,
        int quantity = 1) =>
        AddInventoryItemOccurrence(
            ruleConceptKey,
            customName: null,
            createdAt,
            quantity);

    public CharacterInventoryItemOccurrence AddCustomInventoryItemOccurrence(
        string customName,
        DateTimeOffset createdAt,
        int quantity = 1) =>
        AddInventoryItemOccurrence(
            ruleConceptKey: null,
            customName,
            createdAt,
            quantity);

    private CharacterInventoryItemOccurrence AddInventoryItemOccurrence(
        string? ruleConceptKey,
        string? customName,
        DateTimeOffset createdAt,
        int quantity = 1)
    {
        if (quantity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(quantity), "Inventory quantity must be positive.");
        }

        var occurrence = new CharacterInventoryItemOccurrence(
            Guid.NewGuid(),
            CharacterId,
            ruleConceptKey,
            customName,
            createdAt);
        if (quantity != 1)
        {
            occurrence.ReplaceState(
                quantity,
                isCarried: true,
                isEquipped: false,
                isAttuned: false,
                containerOccurrenceId: null,
                createdAt);
        }
        InventoryItemOccurrences.Add(occurrence);
        Touch(createdAt);
        return occurrence;
    }

    public void ApplyInventoryTransaction(
        IReadOnlyList<CharacterInventoryConsumption> consumptions,
        IReadOnlyList<CharacterInventoryAddition> additions,
        DateTimeOffset changedAt)
    {
        ArgumentNullException.ThrowIfNull(consumptions);
        ArgumentNullException.ThrowIfNull(additions);

        // Coalesce repeated occurrence IDs so splitting a consumption across
        // request entries cannot bypass the available-quantity check.
        var requested = consumptions
            .GroupBy(value => value.OccurrenceId)
            .Select(group => new CharacterInventoryConsumption(
                group.Key,
                checked(group.Sum(value => value.Quantity))))
            .ToArray();

        foreach (var consumption in requested)
        {
            if (consumption.OccurrenceId == Guid.Empty)
            {
                throw new ArgumentException("Inventory consumption occurrence ID can not be empty.");
            }
            if (consumption.Quantity <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(consumptions),
                    "Inventory consumption quantity must be positive.");
            }

            var occurrence = InventoryItemOccurrences.SingleOrDefault(
                value => value.Id == consumption.OccurrenceId)
                ?? throw new KeyNotFoundException("Inventory occurrence was not found.");
            if (occurrence.Quantity < consumption.Quantity)
            {
                throw new InvalidOperationException(
                    $"Inventory occurrence '{consumption.OccurrenceId:D}' does not contain enough quantity.");
            }
        }

        foreach (var addition in additions)
        {
            if (addition.Quantity <= 0)
            {
                throw new ArgumentOutOfRangeException(
                    nameof(additions),
                    "Inventory addition quantity must be positive.");
            }
            var hasRule = !string.IsNullOrWhiteSpace(addition.RuleConceptKey);
            var hasCustom = !string.IsNullOrWhiteSpace(addition.CustomName);
            if (hasRule == hasCustom)
            {
                throw new ArgumentException(
                    "Each inventory addition must identify exactly one Rules Core item or custom item name.");
            }
        }

        foreach (var consumption in requested)
        {
            var occurrence = InventoryItemOccurrences.Single(value =>
                value.Id == consumption.OccurrenceId);
            if (occurrence.Quantity == consumption.Quantity)
            {
                RemoveInventoryItemOccurrence(occurrence.Id, changedAt);
                continue;
            }

            occurrence.ReplaceState(
                occurrence.Quantity - consumption.Quantity,
                occurrence.IsCarried,
                occurrence.IsEquipped,
                occurrence.IsAttuned,
                occurrence.ContainerOccurrenceId,
                changedAt);
        }

        foreach (var addition in additions)
        {
            AddInventoryItemOccurrence(
                addition.RuleConceptKey,
                addition.CustomName,
                changedAt,
                addition.Quantity);
        }

        Touch(changedAt);
    }

    public bool RemoveInventoryItemOccurrence(
        Guid occurrenceId,
        DateTimeOffset changedAt)
    {
        if (occurrenceId == Guid.Empty)
        {
            throw new ArgumentException(
                "Inventory occurrence ID can not be empty.",
                nameof(occurrenceId));
        }

        var occurrence = InventoryItemOccurrences.SingleOrDefault(value => value.Id == occurrenceId);
        if (occurrence is null)
        {
            return false;
        }

        // Removing a container preserves its contents as uncontained items
        // rather than deleting the child occurrences with it.
        foreach (var child in InventoryItemOccurrences.Where(
            value => value.ContainerOccurrenceId == occurrence.Id))
        {
            child.ReplaceState(
                child.Quantity,
                child.IsCarried,
                child.IsEquipped,
                child.IsAttuned,
                null,
                changedAt);
        }

        InventoryItemOccurrences.Remove(occurrence);
        Touch(changedAt);
        return true;
    }

    public CharacterInventoryItemOccurrence UpdateInventoryItemOccurrence(
        Guid occurrenceId,
        int quantity,
        bool isCarried,
        bool isEquipped,
        bool isAttuned,
        Guid? containerOccurrenceId,
        DateTimeOffset changedAt, int? armorManufacturedSizeIndex = null,
        bool? armorFits = null, bool? armorOrdinaryUnmodified = null, bool? shieldUsableOrdinaryUnmodified = null)
    {
        if (occurrenceId == Guid.Empty)
        {
            throw new ArgumentException(
                "Inventory occurrence ID can not be empty.",
                nameof(occurrenceId));
        }

        var occurrence = InventoryItemOccurrences.SingleOrDefault(value => value.Id == occurrenceId)
            ?? throw new KeyNotFoundException("Inventory occurrence was not found.");

        if (containerOccurrenceId is Guid containerId)
        {
            var container = InventoryItemOccurrences.SingleOrDefault(value => value.Id == containerId)
                ?? throw new KeyNotFoundException("Inventory container occurrence was not found.");
            if (container.CharacterId != CharacterId)
            {
                throw new InvalidOperationException(
                    "Inventory container must belong to the same Character.");
            }

            // Check existing ancestors before assigning a new container to
            // avoid attaching an occurrence beneath one of its descendants.
            var cursor = container;
            while (cursor.ContainerOccurrenceId is Guid parentId)
            {
                if (parentId == occurrence.Id)
                {
                    throw new InvalidOperationException(
                        "Inventory containers can not form a cycle.");
                }

                cursor = InventoryItemOccurrences.SingleOrDefault(value => value.Id == parentId)
                    ?? throw new InvalidOperationException(
                        "Inventory container hierarchy contains an unavailable occurrence.");
            }
        }

        // Validate the complete declaration before modifying the tracked occurrence.
        if ((armorManufacturedSizeIndex is not null || armorFits is not null || armorOrdinaryUnmodified is not null) &&
            (occurrence.RuleConceptKey is null || quantity != 1 || armorManufacturedSizeIndex is null ||
                armorFits is null || armorOrdinaryUnmodified is null))
            throw new ArgumentException("Armor fit requires one linked item and a complete declaration.");
        if (shieldUsableOrdinaryUnmodified is not null &&
            (occurrence.RuleConceptKey is null || quantity != 1 || armorManufacturedSizeIndex is not null))
            throw new ArgumentException("Shield usability requires one linked shield occurrence without an armor fit declaration.");
        if (isEquipped && (armorManufacturedSizeIndex is not null || occurrence.ArmorManufacturedSizeIndex is not null))
        {
            if (armorManufacturedSizeIndex is null || armorFits != true || armorOrdinaryUnmodified != true ||
                isAttuned || !isCarried || containerOccurrenceId is not null)
                throw new ArgumentException("Equipped ordinary armor requires an individual, compatible, unmodified suit.");
            if (InventoryItemOccurrences.Any(item =>
                item.Id != occurrence.Id && item.IsEquipped && item.ArmorManufacturedSizeIndex is not null))
                throw new ArgumentException("Remove the equipped armor before equipping another suit.");
        }
        if (isEquipped && (shieldUsableOrdinaryUnmodified is not null || occurrence.ShieldUsableOrdinaryUnmodified is not null))
        {
            if (shieldUsableOrdinaryUnmodified != true || isAttuned || !isCarried || containerOccurrenceId is not null)
                throw new ArgumentException("Confirm the equipped ordinary shield is usable.");
            if (InventoryItemOccurrences.Any(item =>
                item.Id != occurrence.Id && item.IsEquipped && item.ShieldUsableOrdinaryUnmodified is not null))
                throw new ArgumentException("Remove the equipped shield before equipping another shield.");
        }
        occurrence.ReplaceState(
            quantity,
            isCarried,
            isEquipped,
            isAttuned,
            containerOccurrenceId,
            changedAt);
        occurrence.ReplaceArmorFit(armorManufacturedSizeIndex, armorFits, armorOrdinaryUnmodified);
        occurrence.ReplaceShieldDeclaration(shieldUsableOrdinaryUnmodified);
        Touch(changedAt);
        return occurrence;
    }

    public CharacterNote AddNote(string content, DateTimeOffset createdAt)
    {
        var note = new CharacterNote(
            Guid.NewGuid(),
            CharacterId,
            content,
            createdAt);
        Notes.Add(note);
        Touch(createdAt);
        return note;
    }

    public CharacterNote UpdateNote(
        Guid noteId,
        string content,
        DateTimeOffset changedAt)
    {
        if (noteId == Guid.Empty)
        {
            throw new ArgumentException("Note ID can not be empty.", nameof(noteId));
        }

        var note = Notes.SingleOrDefault(value => value.Id == noteId)
            ?? throw new KeyNotFoundException("Character note was not found.");
        note.ReplaceContent(content, changedAt);
        Touch(changedAt);
        return note;
    }

    public bool RemoveNote(Guid noteId, DateTimeOffset changedAt)
    {
        if (noteId == Guid.Empty)
        {
            throw new ArgumentException("Note ID can not be empty.", nameof(noteId));
        }

        var note = Notes.SingleOrDefault(value => value.Id == noteId);
        if (note is null)
        {
            return false;
        }

        Notes.Remove(note);
        Touch(changedAt);
        return true;
    }

    public CharacterConditionOccurrence AddCondition(
        string? ruleConceptKey,
        string? customName,
        int? level,
        int? counterCurrent,
        int? counterMaximum,
        string? duration,
        string? notes,
        DateTimeOffset createdAt)
    {
        var occurrence = new CharacterConditionOccurrence(
            Guid.NewGuid(),
            CharacterId,
            ruleConceptKey,
            customName,
            level,
            counterCurrent,
            counterMaximum,
            duration,
            notes,
            createdAt);
        Conditions.Add(occurrence);
        Touch(createdAt);
        return occurrence;
    }

    public CharacterConditionOccurrence UpdateCondition(
        Guid conditionId,
        string? customName,
        int? level,
        int? counterCurrent,
        int? counterMaximum,
        string? duration,
        string? notes,
        DateTimeOffset changedAt)
    {
        if (conditionId == Guid.Empty)
        {
            throw new ArgumentException("Condition occurrence ID can not be empty.", nameof(conditionId));
        }

        var condition = Conditions.SingleOrDefault(value => value.Id == conditionId)
            ?? throw new KeyNotFoundException("Character condition was not found.");
        condition.ReplaceState(
            customName,
            level,
            counterCurrent,
            counterMaximum,
            duration,
            notes,
            changedAt);
        Touch(changedAt);
        return condition;
    }

    public bool RemoveCondition(Guid conditionId, DateTimeOffset changedAt)
    {
        if (conditionId == Guid.Empty)
        {
            throw new ArgumentException("Condition occurrence ID can not be empty.", nameof(conditionId));
        }

        var condition = Conditions.SingleOrDefault(value => value.Id == conditionId);
        if (condition is null)
        {
            return false;
        }

        Conditions.Remove(condition);
        Touch(changedAt);
        return true;
    }

    private CharacterAdvancementEntry RequireClassAdvancement(Guid classAdvancementEntryId)
    {
        if (classAdvancementEntryId == Guid.Empty)
        {
            throw new ArgumentException("Class advancement entry ID can not be empty.", nameof(classAdvancementEntryId));
        }

        var parent = AdvancementEntries.SingleOrDefault(value => value.Id == classAdvancementEntryId);
        if (parent is null || parent.CharacterId != CharacterId || parent.Kind != CharacterAdvancementKind.Class)
        {
            throw new InvalidOperationException("Subclass parent must be a Class advancement entry for the same Character.");
        }
        return parent;
    }

    private void RemoveHitPointGainsForAdvancement(Guid advancementEntryId)
    {
        foreach (var gain in HitPointGains
            .Where(value => value.AdvancementOccurrenceId == advancementEntryId)
            .ToArray())
        {
            HitPointGains.Remove(gain);
        }
    }

    private void RemoveSubclassChildren(Guid classAdvancementEntryId)
    {
        foreach (var subclass in AdvancementEntries
                     .Where(value => value.Kind == CharacterAdvancementKind.Subclass
                         && value.ParentAdvancementEntryId == classAdvancementEntryId)
                     .ToArray())
        {
            AdvancementEntries.Remove(subclass);
        }
    }

    private static bool IsStartingClass(CharacterAdvancementEntry value) =>
        IsStartingClass(value.Kind, value.Ordinal, value.ParentAdvancementEntryId);

    private static bool IsStartingClass(
        CharacterAdvancementKind kind,
        int? ordinal,
        Guid? parentAdvancementEntryId) =>
        kind == CharacterAdvancementKind.Class
        && ordinal == 0
        && parentAdvancementEntryId is null;

    // Verified receipt-only transitions must advance the same root revision
    // even when no ordinary aggregate value changes (e.g. a cast initiation).
    public void RecordVerifiedStateChange(DateTimeOffset changedAt) => Touch(changedAt);

    private void Touch(DateTimeOffset changedAt)
    {
        MutationRevision = checked(MutationRevision + 1);
        if (changedAt > UpdatedAt)
        {
            UpdatedAt = changedAt;
        }
    }
}
