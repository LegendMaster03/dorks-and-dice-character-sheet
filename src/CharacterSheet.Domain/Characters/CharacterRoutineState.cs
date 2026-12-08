namespace CharacterSheet.Domain.Characters;

// Represents mutable, character-owned runtime state such as hit points, conditions, resources, inventory, and notes. It is not a snapshot of calculated Rules Core mechanics.

public sealed record CharacterInventoryConsumption(
    Guid OccurrenceId,
    int Quantity);

public sealed record CharacterInventoryAddition(
    string? RuleConceptKey,
    string? CustomName,
    int Quantity = 1);

public sealed class CharacterInventoryItemOccurrence
{
    public const int MaxCustomNameLength = 200;

    private CharacterInventoryItemOccurrence()
    {
    }

    internal CharacterInventoryItemOccurrence(
        Guid id,
        Guid characterId,
        string? ruleConceptKey,
        string? customName,
        DateTimeOffset createdAt)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Inventory occurrence ID can not be empty.", nameof(id));
        }
        if (characterId == Guid.Empty)
        {
            throw new ArgumentException("Site CharacterId can not be empty.", nameof(characterId));
        }

        var hasRule = !string.IsNullOrWhiteSpace(ruleConceptKey);
        var hasCustom = !string.IsNullOrWhiteSpace(customName);
        if (hasRule == hasCustom)
        {
            throw new ArgumentException(
                "An inventory occurrence must identify exactly one Rules Core item or custom item name.");
        }

        Id = id;
        CharacterId = characterId;
        RuleConceptKey = hasRule
            ? CharacterRuleReference.NormalizeConceptKey(ruleConceptKey!)
            : null;
        CustomName = hasCustom
            ? RequireCustomName(customName!)
            : null;
        Quantity = 1;
        IsCarried = true;
        IsEquipped = false;
        IsAttuned = false;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public Guid CharacterId { get; private set; }

    /// <summary>
    /// Stable Rules Core RuleConcept.Key when this is a catalog-backed item.
    /// Custom/manual inventory occurrences use CustomName instead.
    /// </summary>
    public string? RuleConceptKey { get; private set; }

    public string? CustomName { get; private set; }

    public int Quantity { get; private set; }

    public bool IsCarried { get; private set; }

    public bool IsEquipped { get; private set; }

    public bool IsAttuned { get; private set; }

    public Guid? ContainerOccurrenceId { get; private set; }

    // Actual manufactured size and wearer-specific owner declarations; not
    // verified fit or a grant of armor mechanics.
    public int? ArmorManufacturedSizeIndex { get; private set; }
    public bool? ArmorFits { get; private set; }
    public bool? ArmorOrdinaryUnmodified { get; private set; }
    public bool? ShieldUsableOrdinaryUnmodified { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    internal void ReplaceState(
        int quantity,
        bool isCarried,
        bool isEquipped,
        bool isAttuned,
        Guid? containerOccurrenceId,
        DateTimeOffset changedAt)
    {
        if (quantity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(quantity), "Inventory quantity must be positive.");
        }
        if (containerOccurrenceId == Id)
        {
            throw new ArgumentException(
                "An inventory occurrence can not contain itself.",
                nameof(containerOccurrenceId));
        }

        Quantity = quantity;
        IsCarried = isCarried;
        IsEquipped = isEquipped;
        IsAttuned = isAttuned;
        ContainerOccurrenceId = containerOccurrenceId;
        if (changedAt > UpdatedAt)
        {
            UpdatedAt = changedAt;
        }
    }

    internal void ReplaceShieldDeclaration(bool? usableOrdinaryUnmodified)
    {
        if (usableOrdinaryUnmodified is not null &&
            (RuleConceptKey is null || Quantity != 1 || ArmorManufacturedSizeIndex is not null))
            throw new ArgumentException("Shield usability requires one linked shield occurrence without an armor fit declaration.");
        ShieldUsableOrdinaryUnmodified = usableOrdinaryUnmodified;
    }

    internal void ReplaceArmorFit(int? manufacturedSizeIndex, bool? fits, bool? ordinaryUnmodified)
    {
        if (manufacturedSizeIndex is null && fits is null && ordinaryUnmodified is null)
        {
            ArmorManufacturedSizeIndex = null;
            ArmorFits = null;
            ArmorOrdinaryUnmodified = null;
            return;
        }
        if (RuleConceptKey is null || Quantity != 1 || manufacturedSizeIndex is null ||
            fits is null || ordinaryUnmodified is null)
            throw new ArgumentException("Armor fit requires one linked item and a complete size, fit and composition declaration.");
        ArmorManufacturedSizeIndex = manufacturedSizeIndex;
        ArmorFits = fits;
        ArmorOrdinaryUnmodified = ordinaryUnmodified;
    }

    private static string RequireCustomName(string value)
    {
        var normalized = value.Trim();
        if (normalized.Length == 0)
        {
            throw new ArgumentException("Custom inventory item name can not be blank.", nameof(value));
        }
        if (normalized.Length > MaxCustomNameLength)
        {
            throw new ArgumentException(
                $"Custom inventory item name can not exceed {MaxCustomNameLength} characters.",
                nameof(value));
        }
        return normalized;
    }
}

public sealed class CharacterNote
{
    private CharacterNote()
    {
    }

    internal CharacterNote(
        Guid id,
        Guid characterId,
        string content,
        DateTimeOffset createdAt)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Note ID can not be empty.", nameof(id));
        }
        if (characterId == Guid.Empty)
        {
            throw new ArgumentException("Site CharacterId can not be empty.", nameof(characterId));
        }

        Id = id;
        CharacterId = characterId;
        Content = RequireContent(content);
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public Guid Id { get; private set; }

    public Guid CharacterId { get; private set; }

    public string Content { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    internal void ReplaceContent(string content, DateTimeOffset changedAt)
    {
        Content = RequireContent(content);
        if (changedAt > UpdatedAt)
        {
            UpdatedAt = changedAt;
        }
    }

    private static string RequireContent(string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            throw new ArgumentException("Character note content can not be blank.", nameof(content));
        }

        return content;
    }
}


public sealed class CharacterConditionOccurrence
{
    public const int MaxCustomNameLength = 120;
    public const int MaxDurationLength = 160;
    public const int MaxNotesLength = 2000;

    private CharacterConditionOccurrence()
    {
    }

    internal CharacterConditionOccurrence(
        Guid id,
        Guid characterId,
        string? ruleConceptKey,
        string? customName,
        int? level,
        int? counterCurrent,
        int? counterMaximum,
        string? duration,
        string? notes,
        DateTimeOffset createdAt)
    {
        if (id == Guid.Empty)
        {
            throw new ArgumentException("Condition occurrence ID can not be empty.", nameof(id));
        }
        if (characterId == Guid.Empty)
        {
            throw new ArgumentException("Site CharacterId can not be empty.", nameof(characterId));
        }

        var hasRule = !string.IsNullOrWhiteSpace(ruleConceptKey);
        var hasCustom = !string.IsNullOrWhiteSpace(customName);
        if (hasRule == hasCustom)
        {
            throw new ArgumentException(
                "A condition must identify exactly one Rules Core condition or custom condition name.");
        }

        Id = id;
        CharacterId = characterId;
        RuleConceptKey = hasRule
            ? CharacterRuleReference.NormalizeConceptKey(ruleConceptKey!)
            : null;
        CustomName = hasCustom
            ? RequireBoundedText(customName!, MaxCustomNameLength, "Custom condition name")
            : null;
        ApplyState(level, counterCurrent, counterMaximum, duration, notes);
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
    }

    public Guid Id { get; private set; }
    public Guid CharacterId { get; private set; }
    public string? RuleConceptKey { get; private set; }
    public string? CustomName { get; private set; }
    public int? Level { get; private set; }
    public int? CounterCurrent { get; private set; }
    public int? CounterMaximum { get; private set; }
    public string? Duration { get; private set; }
    public string? Notes { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    internal void ReplaceState(
        string? customName,
        int? level,
        int? counterCurrent,
        int? counterMaximum,
        string? duration,
        string? notes,
        DateTimeOffset changedAt)
    {
        if (RuleConceptKey is null && customName is not null)
        {
            CustomName = RequireBoundedText(
                customName,
                MaxCustomNameLength,
                "Custom condition name");
        }
        else if (RuleConceptKey is not null && customName is not null)
        {
            throw new ArgumentException(
                "Rules-defined conditions can not be renamed as custom conditions.",
                nameof(customName));
        }

        ApplyState(level, counterCurrent, counterMaximum, duration, notes);
        if (changedAt > UpdatedAt)
        {
            UpdatedAt = changedAt;
        }
    }

    private void ApplyState(
        int? level,
        int? counterCurrent,
        int? counterMaximum,
        string? duration,
        string? notes)
    {
        if (level < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(level), "Condition level can not be negative.");
        }
        if (counterCurrent < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(counterCurrent), "Condition counter can not be negative.");
        }
        if (counterMaximum < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(counterMaximum), "Condition counter maximum can not be negative.");
        }
        if (counterCurrent is int current
            && counterMaximum is int maximum
            && current > maximum)
        {
            throw new ArgumentException("Condition counter can not exceed its maximum.");
        }

        Level = level;
        CounterCurrent = counterCurrent;
        CounterMaximum = counterMaximum;
        Duration = OptionalBoundedText(duration, MaxDurationLength, "Condition duration");
        Notes = OptionalBoundedText(notes, MaxNotesLength, "Condition notes");
    }

    private static string RequireBoundedText(string value, int maxLength, string label)
    {
        var normalized = value.Trim();
        if (normalized.Length == 0)
        {
            throw new ArgumentException($"{label} can not be blank.");
        }
        if (normalized.Length > maxLength)
        {
            throw new ArgumentException($"{label} can not exceed {maxLength} characters.");
        }
        return normalized;
    }

    private static string? OptionalBoundedText(string? value, int maxLength, string label)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        return RequireBoundedText(value, maxLength, label);
    }
}
