using System.Text.Json.Serialization;
using CharacterSheet.Application.RulesCore;

namespace CharacterSheet.Application.Characters;

public enum CharacterPresentationAccessStatus
{
    Ready,
    NotFoundOrNotOwned,
    ProjectionUnavailable,
    Unauthenticated,
    SheetNotInitialized
}

public sealed record CharacterPresentationResult(
    CharacterPresentationAccessStatus Status,
    CharacterPresentationView? View = null,
    IReadOnlyList<string>? IntegrationDiagnostics = null,
    [property: JsonIgnore] VerifiedNativeRestPrimarySnapshot? RestPrimary = null,
    [property: JsonIgnore] NativeClassDecisionPrimarySnapshot? DecisionPrimary = null,
    [property: JsonIgnore] System.Text.Json.Nodes.JsonNode? ResourceChange = null);

/// <summary>
/// Combines always-available saved advancement with optional, separately
/// resolved mechanics. An unavailable mechanics projection does not erase
/// the Character's persisted advancement history.
/// </summary>
public sealed record CharacterPresentationView(
    CharacterAdvancementPresentationView Advancement,
    CharacterMechanicsPresentationView? Mechanics,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    RulesCoreCharacterRulesProjectionView? RuleProjection = null,
    string MechanicsStatus = "unavailable",
    string? MechanicsMessage = null);

public sealed record CharacterAdvancementPresentationView(
    IReadOnlyList<AdvancementOccurrencePresentationView> Occurrences);

public sealed record AdvancementProgressionPresentationView(
    string Label,
    object Value,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? FormattedValue = null);

public sealed record AdvancementOccurrencePresentationView(
    Guid OccurrenceId,
    string ConceptKey,
    string Kind,
    string DisplayName,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? KindLabel = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    AdvancementProgressionPresentationView? Progression = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    Guid? ParentOccurrenceId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<SourceAttributionPresentationView>? SourceAttributions = null);

public sealed record SourceAttributionPresentationView(
    string Key,
    string Label,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Detail = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? OfficialUrl = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? LinkLabel = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    bool PresentationRequired = false);

/// <summary>
/// Displays a value already calculated by Rules Core, together with optional
/// breakdown and provenance. EffectiveValue is not calculated by the browser.
/// </summary>
public sealed record CalculatedMechanicalValuePresentationView(
    string Key,
    string Label,
    object EffectiveValue,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? FormattedValue = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Unit = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<MechanicalContributionPresentationView>? Breakdown = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<RelatedMechanicalValuePresentationView>? RelatedValues = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<SourceAttributionPresentationView>? SourceAttributions = null);

public sealed record MechanicalContributionPresentationView(
    string Key,
    string Label,
    object EffectiveValue,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? FormattedValue = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Unit = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<SourceAttributionPresentationView>? SourceAttributions = null);

public sealed record RelatedMechanicalValuePresentationView(
    string Key,
    string Label,
    object EffectiveValue,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? FormattedValue = null);

public sealed record SavingThrowPresentationView(
    string Key,
    string Label,
    object EffectiveValue,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? FormattedValue = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Unit = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? GoverningAbility = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Training = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<MechanicalContributionPresentationView>? Breakdown = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<RelatedMechanicalValuePresentationView>? RelatedValues = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<SourceAttributionPresentationView>? SourceAttributions = null);

public sealed record DefensePresentationView(
    string Key,
    string Label,
    object EffectiveValue,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? FormattedValue = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Unit = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Role = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<MechanicalContributionPresentationView>? Breakdown = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<RelatedMechanicalValuePresentationView>? RelatedValues = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<SourceAttributionPresentationView>? SourceAttributions = null);

public sealed record DefenseGroupPresentationView(
    IReadOnlyList<DefensePresentationView> Values,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? PrimaryKey = null);

public sealed record HealthTrackPresentationView(
    string Key,
    string Label,
    string Role,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    object? Current = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    object? Maximum = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? FormattedValue = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Detail = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<SourceAttributionPresentationView>? SourceAttributions = null);

public sealed record ArmorCheckPenaltyPresentationView(bool Applies);

public sealed record CompetencyFacetPresentationView(
    string FacetType,
    bool SupportsRanks,
    bool SupportsClassSkillState,
    bool SupportsTrainingState,
    IReadOnlyList<string>? MechanicKeys = null);

public sealed record RelatedCompetencyPresentationView(
    string Kind,
    string TargetType,
    string TargetName,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Scope = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    bool SharesTrainingState = false);

/// <summary>
/// Preserves a competency's semantic identity and distinct optional mechanics,
/// including training, ranks, facets, family membership, and explicit rank-input keys.
/// </summary>
public sealed record CompetencyPresentationView(
    string Key,
    string Label,
    object EffectiveValue,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? FormattedValue = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Kind = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    object? Ranks = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? GoverningAbility = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Training = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    bool? ClassSkill = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    bool? TrainedOnly = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    ArmorCheckPenaltyPresentationView? ArmorCheckPenalty = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Family = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Specialty = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    bool? SupportsRanks = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    bool? SupportsClassSkillState = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    bool? SupportsTrainingState = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<SourceAttributionPresentationView>? SourceAttributions = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? IdentityKey = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? IdentityName = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? SharedTrainingKey = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    bool IsFamily = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<CompetencyFacetPresentationView>? Facets = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<RelatedCompetencyPresentationView>? RelatedCompetencies = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<MechanicalContributionPresentationView>? Breakdown = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<string>? ChildCompetencyKeys = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<string>? MechanicKeys = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<string>? CompatibilityMechanicKeys = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? PresentationCategory = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? RankInputKey = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    int? AllocatedRanks = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    int? ActivityCheckModifier = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? ActivityCheckAbility = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? TrainingDependency = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? LevelName = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    int? MaximumLevel = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    int? MaximumAllocatedRanks = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<string>? AssociatedAbilities = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<string>? AssociatedTools = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<string>? Description = null);

public sealed record CompetencyRelationshipPresentationView(
    string ParentKey,
    IReadOnlyList<string> ComponentKeys,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Composition = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? ResolutionKind = null);

public sealed record CompetencyCollectionPresentationView(
    IReadOnlyList<CompetencyPresentationView> Entries,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<CompetencyRelationshipPresentationView>? Relationships = null);

public sealed record DisplayFieldPresentationView(string Key, string Label, string Value);

public sealed record CharacterCheckPresentationView(
    string Key,
    string Name,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    DisplayFieldPresentationView? Ability = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    DisplayFieldPresentationView? CompetencyOrTool = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    CalculatedMechanicalValuePresentationView? EffectiveModifierOrResult = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    DisplayFieldPresentationView? Target = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<SourceAttributionPresentationView>? SourceAttributions = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    bool Supplemental = false);

public sealed record CharacterProcedurePresentationView(
    string Key,
    string Name,
    IReadOnlyList<CharacterCheckPresentationView> Components,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    DisplayFieldPresentationView? Result = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    DisplayFieldPresentationView? State = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<SourceAttributionPresentationView>? SourceAttributions = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    bool Supplemental = false);

public sealed record ActionAttackPresentationView(
    string Key,
    string Name,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? ActionType = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    CalculatedMechanicalValuePresentationView? AttackOrCheck = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Damage = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? DamageType = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Range = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Reach = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Target = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<string>? Notes = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<SourceAttributionPresentationView>? SourceAttributions = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? ActionKind = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? ActionStatus = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    bool LimitedUse = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? Description = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? UnresolvedReason = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? SourceOccurrenceId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    ClassActionGrantPresentationView? FeatureGrant = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    OrdinaryWeaponAccuracyPresentationView? OrdinaryAccuracy = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<OrdinaryActionDamagePresentationView>? OrdinaryDamage = null);

public sealed record OrdinaryActionDamagePresentationView(string ProfileId, string Delivery, string? GoverningAbility,
    int Count, int Sides, int Modifier, string DamageType);

public sealed record OrdinaryWeaponAccuracyPresentationView(string Status, int? TrainingLevel = null,
    IReadOnlyList<OrdinaryWeaponAttackOptionPresentationView>? Options = null, string? Reason = null,
    bool KnownSourcesOnly = false);

public sealed record OrdinaryWeaponAttackOptionPresentationView(string ProfileId, string Delivery,
    string GoverningAbility, int Modifier, int BaseAttackBonus, int ProficiencyModifier,
    int TrainingContribution, int AbilityModifier, int ArmorAdjustment, int ConditionAdjustment,
    string? RollMode, string? RollModeReason, int FeatAdjustment = 0);

public sealed record ClassActionGrantPresentationView(string ClassId, string ClassOccurrenceId,
    int AcquisitionLevel, string? AcquisitionDecisionId, int? DecisionAcquisitionLevel);

public sealed record ItemOccurrenceMechanicsPresentationView(
    Guid OccurrenceId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<CalculatedMechanicalValuePresentationView>? Values = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<DisplayFieldPresentationView>? Facts = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<SourceAttributionPresentationView>? SourceAttributions = null);

public sealed record InventoryCarryingPresentationView(
    DisplayFieldPresentationView? Carried = null,
    DisplayFieldPresentationView? Load = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    DisplayFieldPresentationView? Capacity = null,
    bool EncumbranceEnabled = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? EncumbranceStatus = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    int? SpeedReductionFeet = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<string>? DisadvantagedAbilityIds = null);

public sealed record InventoryOccurrenceSnapshotView(
    Guid Id, string? RuleConceptKey, int Quantity, bool IsCarried,
    bool IsEquipped, bool IsAttuned, Guid? ContainerOccurrenceId,
    int? ArmorManufacturedSizeIndex = null, bool? ShieldUsableOrdinaryUnmodified = null);

public sealed record InventoryMechanicsPresentationView(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<ItemOccurrenceMechanicsPresentationView>? ItemOccurrences = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    InventoryCarryingPresentationView? Carrying = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<InventoryOccurrenceSnapshotView>? Snapshot = null);

public sealed record CharacterFeaturePresentationView(
    string Key,
    string Label,
    string Kind,
    string State,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? SourceConceptKey = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? GrantingSourceKind = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    int? AcquisitionLevel = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<DisplayFieldPresentationView>? Effects = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<SourceAttributionPresentationView>? SourceAttributions = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? ParentFeatureId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? ClassOccurrenceId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? AcquisitionDecisionId = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    int? DecisionAcquisitionLevel = null);

public sealed record SpellcastingResourcePresentationView(
    string Key,
    string Label,
    string State,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    int? Current = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    int? Maximum = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? RecoveryProcedureKey = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<SourceAttributionPresentationView>? SourceAttributions = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    int? SpellLevel = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    bool ReadOnlyPreview = false);

// Bounded, non-executable spell reference from the same native snapshot as the grant.
public sealed record NativeSpellReferencePresentationView(
    string Name,
    int? Level = null,
    string? School = null,
    string? CastingTime = null,
    string? Range = null,
    string? Components = null,
    string? Duration = null,
    string? SourceRelease = null,
    string? SourceUrl = null,
    string? SourceAttribution = null,
    string? SourceLicense = null,
    bool? Ritual = null,
    bool? Concentration = null,
    IReadOnlyList<string>? AttackKinds = null,
    IReadOnlyList<string>? SavingThrowAbilities = null,
    IReadOnlyList<string>? DamageTypes = null);

public sealed record SpellcastingProfilePresentationView(
    string Key,
    string Label,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? CastingSource = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? CastingAbility = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    CalculatedMechanicalValuePresentationView? SaveDc = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    CalculatedMechanicalValuePresentationView? SpellAttack = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    DisplayFieldPresentationView? ResourceSystem = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<SpellcastingResourcePresentationView>? Resources = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<DisplayFieldPresentationView>? Metadata = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<SourceAttributionPresentationView>? SourceAttributions = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? SpellConceptKey = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    NativeSpellReferencePresentationView? SpellReference = null);

public sealed record CharacterRuleChoiceOptionPresentationView(
    string Value,
    string DisplayName,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? ConceptKey = null);

public sealed record CharacterRuleChoicePresentationView(
    string ChoiceKey,
    string GroupKey,
    string DisplayName,
    string Kind,
    string State,
    IReadOnlyList<CharacterRuleChoiceOptionPresentationView> Options,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? SelectedValue = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? SourceConceptKey = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<SourceAttributionPresentationView>? SourceAttributions = null);

public sealed record CharacterRecoveryInputPresentationView(
    string Key,
    string ValueKind,
    string Origin,
    bool Required,
    int? DefaultInteger = null);

public sealed record CharacterRecoveryProcedurePresentationView(
    string ProcedureKey,
    string DisplayName,
    string ApplicabilityState,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? PresentationRole = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    bool RequiresCharacterState = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    bool RequiresPlayerChoices = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    bool RequiresRolls = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    bool RequiresResourceExpenditure = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    bool RequiresOtherRuntimeFacts = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<string>? MissingCapabilityKeys = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<CharacterRecoveryInputPresentationView>? Inputs = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<SourceAttributionPresentationView>? SourceAttributions = null);

public sealed record CharacterProjectionConflictPresentationView(
    string ConflictKey,
    string Kind,
    string Message,
    IReadOnlyList<string> RelatedMechanicKeys,
    IReadOnlyList<string> RelatedConceptKeys);

/// <summary>
/// Frontend-facing collections of effective mechanics. Nullable collections
/// represent unconfigured or unavailable features, not implicit zero values.
/// </summary>
public sealed record NativeClassConfigurationPresentationView(
    string Status, IReadOnlyList<string> Requirements, IReadOnlyList<string> Issues);

public sealed record CharacterMechanicsPresentationView(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<CalculatedMechanicalValuePresentationView>? AbilityValues = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    CalculatedMechanicalValuePresentationView? Inspiration = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<CalculatedMechanicalValuePresentationView>? PassiveValues = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<CalculatedMechanicalValuePresentationView>? Training = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<CalculatedMechanicalValuePresentationView>? Senses = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<SavingThrowPresentationView>? SavingThrows = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    DefenseGroupPresentationView? Defenses = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<CalculatedMechanicalValuePresentationView>? Resistances = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<CalculatedMechanicalValuePresentationView>? Immunities = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<CalculatedMechanicalValuePresentationView>? Vulnerabilities = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<CalculatedMechanicalValuePresentationView>? CombatFundamentals = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<HealthTrackPresentationView>? HealthTracks = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    CompetencyCollectionPresentationView? Competencies = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<CharacterCheckPresentationView>? Checks = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<CharacterProcedurePresentationView>? Procedures = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    InventoryMechanicsPresentationView? Inventory = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<CalculatedMechanicalValuePresentationView>? Movement = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<ActionAttackPresentationView>? Actions = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<SpellcastingProfilePresentationView>? SpellcastingProfiles = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<CharacterFeaturePresentationView>? Features = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<CalculatedMechanicalValuePresentationView>? CharacterMetadata = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<CharacterRuleChoicePresentationView>? RuleChoices = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<CharacterProjectionConflictPresentationView>? ProjectionConflicts = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<CharacterRecoveryProcedurePresentationView>? RecoveryProcedures = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    NativeClassConfigurationPresentationView? NativeClassConfiguration = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<UnavailableCheckPresentationView>? UnavailableChecks = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    string? ActionProjectionStatus = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    ArmorRollPresentationView? ArmorRolls = null,
    [property: JsonIgnore]
    IReadOnlyList<OrdinaryWeaponAttackOptionPresentationView>? OrdinarySpellAccuracy = null);

public sealed record ArmorRollPresentationView(bool TrainingResolved, int? AttackAdjustment,
    IReadOnlyList<string> AffectedSkills);
public sealed record UnavailableCheckPresentationView(string Key, string Label, string Reason);
