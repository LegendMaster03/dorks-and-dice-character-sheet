namespace CharacterSheet.Domain.Characters;

/// <summary>
/// Candidate from an independently verified server-side mechanics procedure.
/// ExpectedRevision is the root revision read before native evaluation. EventIds
/// include the root event and every consumed child event. Exact current values
/// must be initialized and verified; this contract never bootstraps resources.
/// </summary>
public sealed record CharacterVerifiedIntegerBatch(
    long ExpectedRevision,
    IReadOnlyList<string> EventIds,
    IReadOnlyList<CharacterIntegerStateMutation> Mutations,
    IReadOnlyList<CharacterHealthInputChange>? HealthInputs = null,
    long? ExpectedOriginRevision = null, bool RequireNoInnateSpellLedger = false,
    CharacterOrdinaryCastingChange? OrdinaryCasting = null,
    CharacterSpellAcquisitionChange? SpellAcquisition = null,
    CharacterMagicCastChange? MagicCast = null,
    CharacterMagicLifecycleChange? MagicLifecycle = null,
    CharacterVerifiedAdvancementChange? Advancement = null,
    bool RequireNoLiveMagicEffects = false, CharacterEarnedFeatReceipt? EarnedFeat = null);
