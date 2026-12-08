using CharacterSheet.Application.Persistence;
using CharacterSheet.Application.Site;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Characters;

public enum CharacterStateAccessStatus
{
    Ready,
    NotFoundOrNotOwned,
    ProjectionUnavailable,
    Unauthenticated,
    SheetNotInitialized,
    ArchivedReadOnly,
    EntryNotFound
}

public sealed record CharacterInventoryItemOccurrenceView(
    Guid Id,
    string? RuleConceptKey,
    DateTimeOffset CreatedAt,
    int Quantity = 1,
    bool IsCarried = true,
    bool IsEquipped = false,
    bool IsAttuned = false,
    Guid? ContainerOccurrenceId = null,
    DateTimeOffset? UpdatedAt = null,
    string? CustomName = null,
    int? ArmorManufacturedSizeIndex = null, bool? ArmorFits = null, bool? ArmorOrdinaryUnmodified = null, bool? ShieldUsableOrdinaryUnmodified = null);

public sealed record CharacterNoteView(
    Guid Id,
    string Content,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record CharacterDeathSavesView(
    int Successes,
    int Failures);

public static class CharacterRulesInputKinds
{
    public const string Choice = "choice";
    public const string CompetencyRank = "competencyRank";
    public const string Training = "training";
    public const string ClassSkill = "classSkill";
    public const string KnownSpell = "knownSpell";
    public const string Resource = "resource";
    public const string IntegerFact = "integerFact";
    public const string BooleanFact = "booleanFact";
    public const string StringFact = "stringFact";
}

public sealed record CharacterRulesInputStateView(
    Guid Id,
    string Kind,
    string Key,
    int? IntegerValue,
    bool? BooleanValue,
    string? TextValue,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record CharacterHitPointGainStateView(
    Guid Id,
    Guid AdvancementOccurrenceId,
    int ClassLevel,
    int HitDieValue,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record CharacterConditionOccurrenceView(
    Guid Id,
    string? RuleConceptKey,
    string? CustomName,
    int? Level,
    int? CounterCurrent,
    int? CounterMaximum,
    string? Duration,
    string? Notes,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record CharacterCurrencyBalanceView(
    Guid Id,
    string CurrencyKey,
    long Amount,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record CharacterProfileView(
    string? Alignment,
    string? Deity,
    string? Age,
    string? Height,
    string? Weight,
    string? Appearance,
    string? PersonalityTraits,
    string? Ideals,
    string? Bonds,
    string? Flaws,
    string? Backstory,
    string? AlliesAndOrganizations,
    string? Symbol,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public sealed record CharacterSpellAcquisitionDisplayView(string SpellId, Guid OccurrenceId,
    string ClassId, int ClassLevel, string EventId);
public sealed record CharacterMagicMaintenanceDisplayView(int Kind, string PolicyId, long? Deadline, string? ActionType);
public sealed record CharacterMagicOccurrenceDisplayView(string Id, string EffectId, string? SpellId,
    string SourceId, string SourceOccurrenceId, string Phase, int? PaidTier, int EffectiveTier,
    long? ExpiresAt, IReadOnlyList<CharacterMagicMaintenanceDisplayView> Maintenance,
    string? ReservedPoolId, int? ReservedAmount, int SuppressionCount, bool PayloadRecorded);
public sealed record CharacterMagicDisplayView(string Status,
    IReadOnlyList<CharacterSpellAcquisitionDisplayView> Acquisitions,
    long? GameTick, IReadOnlyList<CharacterMagicOccurrenceDisplayView> Occurrences);

public sealed record CharacterStateView(
    Guid CharacterId,
    bool ReadOnly,
    int? CurrentHitPoints,
    CharacterDeathSavesView DeathSaves,
    IReadOnlyList<CharacterInventoryItemOccurrenceView> InventoryItemOccurrences,
    IReadOnlyList<CharacterNoteView> Notes,
    IReadOnlyList<CharacterConditionOccurrenceView> Conditions,
    IReadOnlyList<CharacterRulesInputStateView>? RulesInputs = null,
    IReadOnlyList<CharacterHitPointGainStateView>? HitPointGains = null,
    CharacterProfileView? Profile = null,
    IReadOnlyList<CharacterCurrencyBalanceView>? CurrencyBalances = null,
    IReadOnlyList<CharacterArtAssetView>? ArtAssets = null,
    int? AdvancementProgress = null,
    [property: System.Text.Json.Serialization.JsonIgnore] long? MutationRevision = null,
    CharacterMagicDisplayView? MagicDisplay = null);

public sealed record CharacterStateResult(
    CharacterStateAccessStatus Status,
    CharacterStateView? View = null);

/// <summary>
/// Application boundary for persisted Character-owned routine state. This service deliberately does
/// not resolve Rules Core mechanics or calculate effective Character values.
/// </summary>
public sealed class CharacterStateService(
    ISiteCharacterAccessGateway siteCharacterAccess,
    ICharacterStateStore stateStore,
    TimeProvider timeProvider,
    ICharacterArtStore? artStore = null)
{
    public async Task<CharacterStateResult> GetAsync(
        Guid characterId,
        CancellationToken cancellationToken = default)
    {
        var access = await siteCharacterAccess.GetAuthorizedCharacterAsync(characterId, cancellationToken);
        var denied = MapDeniedAccess(access.Status);
        if (denied is not null)
        {
            return denied;
        }

        var root = await stateStore.GetAsync(characterId, cancellationToken);
        if (root is null)
        {
            return new CharacterStateResult(CharacterStateAccessStatus.SheetNotInitialized);
        }

        return await ReadyAsync(root, access.Character!, cancellationToken);
    }

    public Task<CharacterStateResult> SetAdvancementProgressAsync(
        Guid characterId,
        int? value,
        CancellationToken cancellationToken = default) =>
        MutateAsync(
            characterId,
            (changedAt, token) => stateStore.SetAdvancementProgressAsync(
                characterId,
                value,
                changedAt,
                token),
            cancellationToken);

    public Task<CharacterStateResult> SetCurrencyBalanceAsync(
        Guid characterId,
        string currencyKey,
        long amount,
        CancellationToken cancellationToken = default) =>
        MutateAsync(
            characterId,
            (changedAt, token) => stateStore.SetCurrencyBalanceAsync(
                characterId,
                currencyKey,
                amount,
                changedAt,
                token),
            cancellationToken);

    public Task<CharacterStateResult> RemoveCurrencyBalanceAsync(
        Guid characterId,
        string currencyKey,
        CancellationToken cancellationToken = default) =>
        MutateAsync(
            characterId,
            (changedAt, token) => stateStore.RemoveCurrencyBalanceAsync(
                characterId,
                currencyKey,
                changedAt,
                token),
            cancellationToken);

    public Task<CharacterStateResult> SetProfileAsync(
        Guid characterId,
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
        CancellationToken cancellationToken = default) =>
        MutateAsync(
            characterId,
            (changedAt, token) => stateStore.SetProfileAsync(
                characterId,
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
                changedAt,
                token),
            cancellationToken);

    public Task<CharacterStateResult> SetCurrentHitPointsAsync(
        Guid characterId,
        int? currentHitPoints,
        CancellationToken cancellationToken = default) =>
        MutateAsync(
            characterId,
            (changedAt, token) => stateStore.SetCurrentHitPointsAsync(
                characterId,
                currentHitPoints,
                changedAt,
                token),
            cancellationToken);

    public Task<CharacterStateResult> SetDeathSavesAsync(
        Guid characterId,
        int successes,
        int failures,
        CancellationToken cancellationToken = default) =>
        MutateAsync(
            characterId,
            (changedAt, token) => stateStore.SetDeathSavesAsync(
                characterId,
                successes,
                failures,
                changedAt,
                token),
            cancellationToken);

    public Task<CharacterStateResult> ApplyIntegerStateMutationsAsync(
        Guid characterId,
        IReadOnlyList<CharacterIntegerStateMutation> mutations,
        CancellationToken cancellationToken = default) =>
        MutateAsync(
            characterId,
            (changedAt, token) => stateStore.ApplyIntegerStateMutationsAsync(
                characterId,
                mutations,
                changedAt,
                token),
            cancellationToken);

    // No HTTP endpoint accepts a verified batch. A server-side evaluator
    // must establish source/event evidence before calling this boundary.
    internal Task<CharacterStateResult> CommitVerifiedIntegerBatchAsync(
        Guid characterId,
        CharacterVerifiedIntegerBatch batch,
        CancellationToken cancellationToken = default) =>
        MutateAsync(
            characterId,
            (changedAt, token) => stateStore.CommitVerifiedIntegerBatchAsync(
                characterId, batch, changedAt, token),
            cancellationToken);

    public Task<CharacterStateResult> AddInventoryItemOccurrenceAsync(
        Guid characterId,
        string ruleConceptKey,
        CancellationToken cancellationToken = default) =>
        MutateAsync(
            characterId,
            (changedAt, token) => stateStore.AddInventoryItemOccurrenceAsync(
                characterId,
                ruleConceptKey,
                changedAt,
                token),
            cancellationToken);

    public Task<CharacterStateResult> AddCustomInventoryItemOccurrenceAsync(
        Guid characterId,
        string customName,
        int quantity = 1,
        CancellationToken cancellationToken = default) =>
        MutateAsync(
            characterId,
            (changedAt, token) => stateStore.AddCustomInventoryItemOccurrenceAsync(
                characterId,
                customName,
                quantity,
                changedAt,
                token),
            cancellationToken);

    public Task<CharacterStateResult> ApplyInventoryTransactionAsync(
        Guid characterId,
        IReadOnlyList<CharacterInventoryConsumption> consumptions,
        IReadOnlyList<CharacterInventoryAddition> additions,
        CancellationToken cancellationToken = default,
        Guid? operationId = null) =>
        MutateAsync(
            characterId,
            (changedAt, token) => stateStore.ApplyInventoryTransactionAsync(
                characterId,
                consumptions,
                additions,
                changedAt,
                token,
                operationId),
            cancellationToken);

    public Task<CharacterStateResult> UpdateInventoryItemOccurrenceAsync(
        Guid characterId,
        Guid occurrenceId,
        int quantity,
        bool isCarried,
        bool isEquipped,
        bool isAttuned,
        Guid? containerOccurrenceId,
        CancellationToken cancellationToken = default,
        int? armorManufacturedSizeIndex = null, bool? armorFits = null, bool? armorOrdinaryUnmodified = null, bool? shieldUsableOrdinaryUnmodified = null) =>
        MutateAsync(
            characterId,
            (changedAt, token) => stateStore.UpdateInventoryItemOccurrenceAsync(
                characterId,
                occurrenceId,
                quantity,
                isCarried,
                isEquipped,
                isAttuned,
                containerOccurrenceId,
                changedAt,
                token, armorManufacturedSizeIndex, armorFits, armorOrdinaryUnmodified, shieldUsableOrdinaryUnmodified),
            cancellationToken);

    public Task<CharacterStateResult> RemoveInventoryItemOccurrenceAsync(
        Guid characterId,
        Guid occurrenceId,
        CancellationToken cancellationToken = default) =>
        MutateAsync(
            characterId,
            (changedAt, token) => stateStore.RemoveInventoryItemOccurrenceAsync(
                characterId,
                occurrenceId,
                changedAt,
                token),
            cancellationToken);

    public Task<CharacterStateResult> SetRulesInputAsync(
        Guid characterId,
        string kind,
        string key,
        int? integerValue,
        bool? booleanValue,
        string? textValue,
        CancellationToken cancellationToken = default)
    {
        RejectSystemOwnedRulesInput(kind, key);
        // The native owner-facing state API must not create new retired training
        // records. Deletion remains available for old records; the generic
        // storage model and historical profile contracts are not changed.
        var normalizedKind = kind?.Trim();
        var normalizedKey = key?.Trim();
        if (normalizedKind == CharacterRulesInputKinds.CompetencyRank &&
            normalizedKey?.StartsWith("skill.", StringComparison.Ordinal) == true)
            throw new ArgumentException("Native Skills do not use ranks.");
        if (normalizedKind == CharacterRulesInputKinds.Training &&
            normalizedKey?.StartsWith("competency.", StringComparison.Ordinal) == true)
            throw new ArgumentException("Native Competencies do not use proficiency.");
        if (kind == CharacterRulesInputKinds.IntegerFact && key is not null &&
            key.StartsWith("native-defense.", StringComparison.Ordinal) &&
            (!NativeCharacterPresentationBridge.IsManualDefenseKey(key) ||
             integerValue is null or < -1_000_000 or > 1_000_000))
            throw new ArgumentException("Supply a supported defense contribution and bounded integer value.");
        return MutateAsync(
            characterId,
            (changedAt, token) => stateStore.SetRulesInputAsync(
                characterId,
                ParseRulesInputKind(kind),
                key,
                integerValue,
                booleanValue,
                textValue,
                changedAt,
                token),
            cancellationToken);
    }

    public Task<CharacterStateResult> RemoveRulesInputAsync(
        Guid characterId,
        string kind,
        string key,
        CancellationToken cancellationToken = default)
    {
        RejectSystemOwnedRulesInput(kind, key);
        return MutateAsync(
            characterId,
            (changedAt, token) => stateStore.RemoveRulesInputAsync(
                characterId,
                ParseRulesInputKind(kind),
                key,
                changedAt,
                token),
            cancellationToken);
    }

    // The starting-equipment receipt is server-owned and participates in
    // idempotency; accepting arbitrary client edits would permit re-granting.
    private static void RejectSystemOwnedRulesInput(string kind, string key)
    {
        if (string.Equals(kind?.Trim(), CharacterRulesInputKinds.KnownSpell, StringComparison.OrdinalIgnoreCase) ||
            CharacterNativeHealthKeys.IsManaged(key) || CharacterNativeMagicKeys.IsManaged(key) || CharacterNativeMagicKeys.IsLearned(key))
            throw new ArgumentException("Managed native inputs require a verified transition.");
        if (string.Equals(kind, CharacterRulesInputKinds.BooleanFact,
                StringComparison.OrdinalIgnoreCase) &&
            string.Equals(key?.Trim(), CharacterStartingEquipmentReceipt.Key,
                StringComparison.Ordinal))
            throw new ArgumentException(
                "Starting equipment acquisition is recorded by the server and can not be edited.");
    }

    public Task<CharacterStateResult> SetHitPointGainAsync(
        Guid characterId,
        Guid advancementOccurrenceId,
        int classLevel,
        int hitDieValue,
        CancellationToken cancellationToken = default) =>
        MutateAsync(
            characterId,
            (changedAt, token) => stateStore.SetHitPointGainAsync(
                characterId,
                advancementOccurrenceId,
                classLevel,
                hitDieValue,
                changedAt,
                token),
            cancellationToken);

    public Task<CharacterStateResult> RemoveHitPointGainAsync(
        Guid characterId,
        Guid advancementOccurrenceId,
        int classLevel,
        CancellationToken cancellationToken = default) =>
        MutateAsync(
            characterId,
            (changedAt, token) => stateStore.RemoveHitPointGainAsync(
                characterId,
                advancementOccurrenceId,
                classLevel,
                changedAt,
                token),
            cancellationToken);

    public Task<CharacterStateResult> AddNoteAsync(
        Guid characterId,
        string content,
        CancellationToken cancellationToken = default) =>
        MutateAsync(
            characterId,
            (changedAt, token) => stateStore.AddNoteAsync(
                characterId,
                content,
                changedAt,
                token),
            cancellationToken);

    public Task<CharacterStateResult> UpdateNoteAsync(
        Guid characterId,
        Guid noteId,
        string content,
        CancellationToken cancellationToken = default) =>
        MutateAsync(
            characterId,
            (changedAt, token) => stateStore.UpdateNoteAsync(
                characterId,
                noteId,
                content,
                changedAt,
                token),
            cancellationToken);

    public Task<CharacterStateResult> RemoveNoteAsync(
        Guid characterId,
        Guid noteId,
        CancellationToken cancellationToken = default) =>
        MutateAsync(
            characterId,
            (changedAt, token) => stateStore.RemoveNoteAsync(
                characterId,
                noteId,
                changedAt,
                token),
            cancellationToken);

    public Task<CharacterStateResult> AddConditionAsync(
        Guid characterId,
        string? ruleConceptKey,
        string? customName,
        int? level,
        int? counterCurrent,
        int? counterMaximum,
        string? duration,
        string? notes,
        CancellationToken cancellationToken = default) =>
        MutateAsync(
            characterId,
            (changedAt, token) => stateStore.AddConditionAsync(
                characterId,
                ruleConceptKey,
                customName,
                level,
                counterCurrent,
                counterMaximum,
                duration,
                notes,
                changedAt,
                token),
            cancellationToken);

    public Task<CharacterStateResult> UpdateConditionAsync(
        Guid characterId,
        Guid conditionId,
        string? customName,
        int? level,
        int? counterCurrent,
        int? counterMaximum,
        string? duration,
        string? notes,
        CancellationToken cancellationToken = default) =>
        MutateAsync(
            characterId,
            (changedAt, token) => stateStore.UpdateConditionAsync(
                characterId,
                conditionId,
                customName,
                level,
                counterCurrent,
                counterMaximum,
                duration,
                notes,
                changedAt,
                token),
            cancellationToken);

    public Task<CharacterStateResult> RemoveConditionAsync(
        Guid characterId,
        Guid conditionId,
        CancellationToken cancellationToken = default) =>
        MutateAsync(
            characterId,
            (changedAt, token) => stateStore.RemoveConditionAsync(
                characterId,
                conditionId,
                changedAt,
                token),
            cancellationToken);

    private async Task<CharacterStateResult> MutateAsync(
        Guid characterId,
        Func<DateTimeOffset, CancellationToken, Task<CharacterSheetRoot?>> mutation,
        CancellationToken cancellationToken)
    {
        var access = await siteCharacterAccess.GetAuthorizedCharacterAsync(characterId, cancellationToken);
        var denied = MapDeniedAccess(access.Status);
        if (denied is not null)
        {
            return denied;
        }

        var character = access.Character!;
        if (!character.AllowsOrdinaryEditingByLifecycle)
        {
            return new CharacterStateResult(CharacterStateAccessStatus.ArchivedReadOnly);
        }

        CharacterSheetRoot? root;
        try
        {
            root = await mutation(timeProvider.GetUtcNow(), cancellationToken);
        }
        catch (KeyNotFoundException)
        {
            return new CharacterStateResult(CharacterStateAccessStatus.EntryNotFound);
        }

        if (root is null)
        {
            return new CharacterStateResult(CharacterStateAccessStatus.SheetNotInitialized);
        }

        return await ReadyAsync(root, character, cancellationToken);
    }

    private async Task<CharacterStateResult> ReadyAsync(
        CharacterSheetRoot root,
        SiteCharacterProjection character,
        CancellationToken cancellationToken)
    {
        var art = artStore is null
            ? Array.Empty<CharacterArtAsset>()
            : await artStore.ListAsync(root.CharacterId, cancellationToken);
        CharacterMagicDisplayView? magic = null;
        try
        {
            var display = await stateStore.GetMagicDisplayAsync(root.CharacterId, root.MutationRevision, cancellationToken);
            if (display is not null)
            {
                var learned = root.RulesInputs.Where(row => row.Kind == CharacterRulesInputKind.KnownSpell ||
                    CharacterNativeMagicKeys.IsLearned(row.Key)).ToArray();
                if (learned.Length != display.Acquisitions.Count ||
                    learned.Any(row => row.Kind != CharacterRulesInputKind.KnownSpell ||
                        row.TextValue is not null || row.IntegerValue is not null || row.BooleanValue is not null) ||
                    display.Acquisitions.Any(receipt => learned.Count(row => row.Key ==
                        CharacterNativeMagicKeys.Learned(receipt.OccurrenceId, receipt.SpellId!)) != 1))
                    throw new InvalidOperationException("Acquired spell records do not match verified display receipts.");
                var lifecycle = display.Lifecycle;
                magic = new("recorded", display.Acquisitions
                    .Select(a => new CharacterSpellAcquisitionDisplayView(a.SpellId!, a.OccurrenceId,
                        a.ClassId, a.ClassLevel, a.EventId)).ToArray(), lifecycle?.Tick,
                    (lifecycle?.Occurrences ?? []).Where(o => o.Phase != CharacterMagicEffectPhase.Terminated)
                    .Select(o =>
                    {
                        var payload = lifecycle!.PersistentPayloads.SingleOrDefault(p => p.OccurrenceId == o.Id);
                        return new CharacterMagicOccurrenceDisplayView(o.Id, o.EffectId, payload?.Plan.SpellId,
                            o.SourceId, o.SourceOccurrenceId, o.Phase.ToString().ToLowerInvariant(),
                            o.PaidTier, o.EffectiveMagicalLevel, o.ExpiresAt,
                            o.Maintenance.Select(m => new CharacterMagicMaintenanceDisplayView(m.Kind,
                                m.PolicyId, m.Deadline, m.ActionType)).ToArray(),
                            o.Reservation?.PoolId, o.Reservation?.Amount, o.Suppressions.Length, payload is not null);
                    }).ToArray());
            }
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.Text.Json.JsonException)
        {
            // Do not present corrupted provenance as an entitlement or
            // disable unrelated character editing. The execution store
            // still rejects inconsistent state.
            magic = new("unavailable", [], null, []);
        }
        return new(
            CharacterStateAccessStatus.Ready,
            ToView(root, !character.AllowsOrdinaryEditingByLifecycle, art) with { MagicDisplay = magic });
    }

    private static CharacterStateResult? MapDeniedAccess(SiteCharacterAccessStatus status) => status switch
    {
        SiteCharacterAccessStatus.Authorized => null,
        SiteCharacterAccessStatus.NotFoundOrNotOwned =>
            new(CharacterStateAccessStatus.NotFoundOrNotOwned),
        SiteCharacterAccessStatus.ProjectionUnavailable =>
            new(CharacterStateAccessStatus.ProjectionUnavailable),
        SiteCharacterAccessStatus.Unauthenticated =>
            new(CharacterStateAccessStatus.Unauthenticated),
        _ => new(CharacterStateAccessStatus.ProjectionUnavailable)
    };

    private static CharacterStateView ToView(
        CharacterSheetRoot root,
        bool readOnly,
        IReadOnlyList<CharacterArtAsset> artAssets) =>
        new(
            root.CharacterId,
            readOnly,
            root.CurrentHitPoints,
            new CharacterDeathSavesView(root.DeathSaveSuccesses, root.DeathSaveFailures),
            root.InventoryItemOccurrences
                .OrderBy(value => value.CreatedAt)
                .ThenBy(value => value.Id)
                .Select(value => new CharacterInventoryItemOccurrenceView(
                    value.Id,
                    value.RuleConceptKey,
                    value.CreatedAt,
                    value.Quantity,
                    value.IsCarried,
                    value.IsEquipped,
                    value.IsAttuned,
                    value.ContainerOccurrenceId,
                    value.UpdatedAt,
                    value.CustomName, value.ArmorManufacturedSizeIndex, value.ArmorFits, value.ArmorOrdinaryUnmodified, value.ShieldUsableOrdinaryUnmodified))
                .ToArray(),
            root.Notes
                .OrderBy(value => value.CreatedAt)
                .ThenBy(value => value.Id)
                .Select(value => new CharacterNoteView(
                    value.Id,
                    value.Content,
                    value.CreatedAt,
                    value.UpdatedAt))
                .ToArray(),
            root.Conditions
                .OrderBy(value => value.CreatedAt)
                .ThenBy(value => value.Id)
                .Select(value => new CharacterConditionOccurrenceView(
                    value.Id,
                    value.RuleConceptKey,
                    value.CustomName,
                    value.Level,
                    value.CounterCurrent,
                    value.CounterMaximum,
                    value.Duration,
                    value.Notes,
                    value.CreatedAt,
                    value.UpdatedAt))
                .ToArray(),
            root.RulesInputs
                .OrderBy(value => value.Kind)
                .ThenBy(value => value.Key, StringComparer.Ordinal)
                .Select(value => new CharacterRulesInputStateView(
                    value.Id,
                    MapRulesInputKind(value.Kind),
                    value.Key,
                    value.IntegerValue,
                    value.BooleanValue,
                    value.TextValue,
                    value.CreatedAt,
                    value.UpdatedAt))
                .ToArray(),
            root.HitPointGains
                .OrderBy(value => value.AdvancementOccurrenceId)
                .ThenBy(value => value.ClassLevel)
                .Select(value => new CharacterHitPointGainStateView(
                    value.Id,
                    value.AdvancementOccurrenceId,
                    value.ClassLevel,
                    value.HitDieValue,
                    value.CreatedAt,
                    value.UpdatedAt))
                .ToArray(),
            root.Profile is null
                ? null
                : new CharacterProfileView(
                    root.Profile.Alignment,
                    root.Profile.Deity,
                    root.Profile.Age,
                    root.Profile.Height,
                    root.Profile.Weight,
                    root.Profile.Appearance,
                    root.Profile.PersonalityTraits,
                    root.Profile.Ideals,
                    root.Profile.Bonds,
                    root.Profile.Flaws,
                    root.Profile.Backstory,
                    root.Profile.AlliesAndOrganizations,
                    root.Profile.Symbol,
                    root.Profile.CreatedAt,
                    root.Profile.UpdatedAt),
            root.CurrencyBalances
                .OrderBy(value => value.CurrencyKey, StringComparer.Ordinal)
                .Select(value => new CharacterCurrencyBalanceView(
                    value.Id,
                    value.CurrencyKey,
                    value.Amount,
                    value.CreatedAt,
                    value.UpdatedAt))
                .ToArray(),
            artAssets
                .Select(value => new CharacterArtAssetView(
                    value.Id,
                    value.OriginalFileName,
                    value.ContentType,
                    value.ByteLength,
                    value.IsPortrait,
                    value.CreatedAt,
                    value.UpdatedAt))
                .ToArray(),
            root.AdvancementProgress, root.MutationRevision);
    private static CharacterRulesInputKind ParseRulesInputKind(string value) =>
        value?.Trim() switch
        {
            CharacterRulesInputKinds.Choice => CharacterRulesInputKind.Choice,
            CharacterRulesInputKinds.CompetencyRank => CharacterRulesInputKind.CompetencyRank,
            CharacterRulesInputKinds.Training => CharacterRulesInputKind.Training,
            CharacterRulesInputKinds.ClassSkill => CharacterRulesInputKind.ClassSkill,
            CharacterRulesInputKinds.KnownSpell => CharacterRulesInputKind.KnownSpell,
            CharacterRulesInputKinds.Resource => CharacterRulesInputKind.Resource,
            CharacterRulesInputKinds.IntegerFact => CharacterRulesInputKind.IntegerFact,
            CharacterRulesInputKinds.BooleanFact => CharacterRulesInputKind.BooleanFact,
            CharacterRulesInputKinds.StringFact => CharacterRulesInputKind.StringFact,
            _ => throw new ArgumentException($"Unsupported rules input kind '{value}'.", nameof(value))
        };

    private static string MapRulesInputKind(CharacterRulesInputKind kind) => kind switch
    {
        CharacterRulesInputKind.Choice => CharacterRulesInputKinds.Choice,
        CharacterRulesInputKind.CompetencyRank => CharacterRulesInputKinds.CompetencyRank,
        CharacterRulesInputKind.Training => CharacterRulesInputKinds.Training,
        CharacterRulesInputKind.ClassSkill => CharacterRulesInputKinds.ClassSkill,
        CharacterRulesInputKind.KnownSpell => CharacterRulesInputKinds.KnownSpell,
        CharacterRulesInputKind.Resource => CharacterRulesInputKinds.Resource,
        CharacterRulesInputKind.IntegerFact => CharacterRulesInputKinds.IntegerFact,
        CharacterRulesInputKind.BooleanFact => CharacterRulesInputKinds.BooleanFact,
        CharacterRulesInputKind.StringFact => CharacterRulesInputKinds.StringFact,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), "Unsupported rules input kind.")
    };
}
