namespace CharacterSheet.Application.Characters;

/// <summary>
/// Request-local integration boundary for workstreams B, C and D. Only an
/// authoritative server-side producer may construct these inputs after checking
/// ownership, persisted revisions, applicability, and the native fingerprint.
/// Null means unresolved, never a verified empty collection. The same build
/// and routine-state snapshots must be used for consumption. This is not a
/// persistence model, browser input, or substitute for native grant verification.
/// </summary>
public sealed record VerifiedPrimaryProjectionInputs(
    CharacterBuildView Build, CharacterStateView State,
    string RulesetId, string Fingerprint, long? OriginRevision,
    IReadOnlyDictionary<string, VerifiedPrimaryTrainingInput>? Skills = null,
    IReadOnlyDictionary<string, VerifiedPrimaryTrainingInput>? Competencies = null,
    IReadOnlyDictionary<string, int>? DefenseContributions = null,
    // Only a separate authoritative ability composition may replace the
    // raw saved creation scores. Verified training alone is not that proof.
    IReadOnlyDictionary<string, int>? EffectiveAbilityScores = null);

public sealed record VerifiedPrimaryTrainingInput(
    int Ranks, bool Proficient, int MiscModifier = 0, string? Ability = null);
