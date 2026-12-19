using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Application.Persistence;

/// <summary>
/// Persistence boundary for routine Character-owned state that is neither a Rules Core definition
/// nor calculated/effective Character state.
/// </summary>
public interface ICharacterStateStore
{
    Task<CharacterSheetRoot?> GetAsync(
        Guid characterId,
        CancellationToken cancellationToken = default);

    Task<CharacterSheetRoot?> SetAdvancementProgressAsync(
        Guid characterId,
        int? value,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default);

    Task<CharacterSheetRoot?> SetCurrencyBalanceAsync(
        Guid characterId,
        string currencyKey,
        long amount,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default);

    Task<CharacterSheetRoot?> RemoveCurrencyBalanceAsync(
        Guid characterId,
        string currencyKey,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default);

    Task<CharacterSheetRoot?> SetProfileAsync(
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
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default);

    Task<CharacterSheetRoot?> SetCurrentHitPointsAsync(
        Guid characterId,
        int? currentHitPoints,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default);

    Task<CharacterSheetRoot?> SetDeathSavesAsync(
        Guid characterId,
        int successes,
        int failures,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default);

    Task<CharacterSheetRoot?> ApplyIntegerStateMutationsAsync(
        Guid characterId,
        IReadOnlyList<CharacterIntegerStateMutation> mutations,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default);

    /// <summary>
    /// Trusted server-side evaluated batch only. The caller captures the root
    /// revision before evaluation and independently verifies event/source
    /// evidence. All integer changes and event receipts commit together.
    /// Not a client-facing mutation contract.
    /// </summary>
    Task<CharacterSheetRoot?> CommitVerifiedIntegerBatchAsync(
        Guid characterId,
        CharacterVerifiedIntegerBatch batch,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Verified integer batch persistence is unavailable.");

    /// <summary>Complete verified root/child event IDs for the trusted evaluator.
    /// The caller must pair this with the same saved root revision.</summary>
    Task<IReadOnlyList<string>> GetVerifiedEventIdsAsync(Guid characterId,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Verified event history is unavailable.");

    /// <summary>Read server-owned acquisition provenance, not a spell entitlement projection.
    /// A caller must bind this read to the same root revision before evaluation.</summary>
    Task<IReadOnlyList<CharacterSpellAcquisitionReceipt>> GetSpellAcquisitionReceiptsAsync(
        Guid characterId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Verified spell acquisition history is unavailable.");

    /// <summary>Server-only current casting event; not an authorization.
    /// Read at the same root revision as the other verified inputs.</summary>
    Task<IReadOnlyList<CharacterEarnedClassLevelReceipt>> GetEarnedClassLevelReceiptsAsync(Guid characterId,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Earned class level history is unavailable.");

    /// <summary>Read exact owner-persisted feat provenance; pair with the same root revision.</summary>
    Task<IReadOnlyList<CharacterEarnedFeatReceipt>> GetEarnedFeatReceiptsAsync(Guid characterId,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Earned feat history is unavailable.");

    /// <summary>Pending local table cast receipts; no inference from resource balances.</summary>
    Task<IReadOnlyList<CharacterMagicCastReceipt>> GetPendingTableCastsAsync(Guid characterId,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Pending table casting history is unavailable.");

    Task<CharacterMagicCastEvent?> GetMagicCastAsync(Guid characterId, string castId,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Verified casting history is unavailable.");

    /// <summary>Read the independently revisioned same-character magical
    /// scope. Null means absent, never an initialized empty snapshot.</summary>
    Task<CharacterMagicLifecycleState?> GetMagicLifecycleAsync(Guid characterId,
        CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("Verified magical lifecycle state is unavailable.");

    /// <summary>Read display evidence at the exact supplied root revision.
    /// Null means the read is unavailable or the root changed.</summary>
    Task<CharacterMagicDisplaySnapshot?> GetMagicDisplayAsync(Guid characterId, long expectedRevision,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<CharacterMagicDisplaySnapshot?>(null);

    Task<CharacterSheetRoot?> AddInventoryItemOccurrenceAsync(
        Guid characterId,
        string ruleConceptKey,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default);

    Task<CharacterSheetRoot?> AddCustomInventoryItemOccurrenceAsync(
        Guid characterId,
        string customName,
        int quantity,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default);

    Task<CharacterSheetRoot?> ApplyInventoryTransactionAsync(
        Guid characterId,
        IReadOnlyList<CharacterInventoryConsumption> consumptions,
        IReadOnlyList<CharacterInventoryAddition> additions,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default,
        Guid? operationId = null);

    Task<CharacterSheetRoot?> UpdateInventoryItemOccurrenceAsync(
        Guid characterId,
        Guid occurrenceId,
        int quantity,
        bool isCarried,
        bool isEquipped,
        bool isAttuned,
        Guid? containerOccurrenceId,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default,
        int? armorManufacturedSizeIndex = null, bool? shieldUsableOrdinaryUnmodified = null);

    Task<CharacterSheetRoot?> RemoveInventoryItemOccurrenceAsync(
        Guid characterId,
        Guid occurrenceId,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default);

    Task<CharacterSheetRoot?> SetRulesInputAsync(
        Guid characterId,
        CharacterRulesInputKind kind,
        string key,
        int? integerValue,
        bool? booleanValue,
        string? textValue,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default);

    Task<CharacterSheetRoot?> RemoveRulesInputAsync(
        Guid characterId,
        CharacterRulesInputKind kind,
        string key,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default);

    Task<CharacterSheetRoot?> SetHitPointGainAsync(
        Guid characterId,
        Guid advancementOccurrenceId,
        int classLevel,
        int hitDieValue,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default);

    Task<CharacterSheetRoot?> RemoveHitPointGainAsync(
        Guid characterId,
        Guid advancementOccurrenceId,
        int classLevel,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default);

    Task<CharacterSheetRoot?> AddNoteAsync(
        Guid characterId,
        string content,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default);

    Task<CharacterSheetRoot?> UpdateNoteAsync(
        Guid characterId,
        Guid noteId,
        string content,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default);

    Task<CharacterSheetRoot?> RemoveNoteAsync(
        Guid characterId,
        Guid noteId,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default);

    Task<CharacterSheetRoot?> AddConditionAsync(
        Guid characterId,
        string? ruleConceptKey,
        string? customName,
        int? level,
        int? counterCurrent,
        int? counterMaximum,
        string? duration,
        string? notes,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default);

    Task<CharacterSheetRoot?> UpdateConditionAsync(
        Guid characterId,
        Guid conditionId,
        string? customName,
        int? level,
        int? counterCurrent,
        int? counterMaximum,
        string? duration,
        string? notes,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default);

    Task<CharacterSheetRoot?> RemoveConditionAsync(
        Guid characterId,
        Guid conditionId,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default);
}
