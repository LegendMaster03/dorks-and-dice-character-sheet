/**
 * Adapts the backend mechanics presentation contract for UI components while preserving unknown
 * and unresolved results.
 */
export type MechanicalScalar = string | number;

export type ExtensiblePresentationKey<Known extends string> = Known | (string & {});

export interface DisplayFieldView {
    key: string;
    label: string;
    value: string;
}

export interface SourceAttributionView {
    key: string;
    label: string;
    detail?: string;
    officialUrl?: string;
    linkLabel?: string;
    presentationRequired?: boolean;
}

export interface MechanicalContributionView {
    key: string;
    label: string;
    effectiveValue: MechanicalScalar;
    formattedValue?: string;
    unit?: string;
    sourceAttributions?: readonly SourceAttributionView[];
}

export interface RelatedMechanicalValueView {
    key: string;
    label: string;
    effectiveValue: MechanicalScalar;
    formattedValue?: string;
    unit?: string;
}

export interface CalculatedMechanicalValueView {
    key: string;
    label: string;
    effectiveValue: MechanicalScalar;
    formattedValue?: string;
    unit?: string;
    breakdown?: readonly MechanicalContributionView[];
    relatedValues?: readonly RelatedMechanicalValueView[];
    sourceAttributions?: readonly SourceAttributionView[];
}

export interface SavingThrowView extends CalculatedMechanicalValueView {
    governingAbility?: string;
    training?: string;
}

export type DefensePresentationRole = ExtensiblePresentationKey<"primary" | "related" | "other">;

export interface DefenseView extends CalculatedMechanicalValueView {
    role?: DefensePresentationRole;
}

export interface DefenseGroupView {
    primaryKey?: string;
    values: readonly DefenseView[];
}

export type HealthTrackRole = ExtensiblePresentationKey<
    "hit-points" | "temporary-hit-points" | "nonlethal-damage" | "hit-dice" | "resource"
>;

export interface HealthTrackView {
    key: string;
    label: string;
    role: HealthTrackRole;
    current?: MechanicalScalar;
    maximum?: MechanicalScalar;
    formattedValue?: string;
    detail?: string;
    sourceAttributions?: readonly SourceAttributionView[];
}

export interface ArmorCheckPenaltyView {
    applies: boolean;
    formattedEffect?: string;
}

export type CompetencyKind = ExtensiblePresentationKey<"skill" | "specialized-skill" | "tool" | "other">;
export type CompetencyPresentationCategory = ExtensiblePresentationKey<"skill" | "competency" | "supporting">;

export interface CompetencyFacetView {
    facetType: string;
    supportsRanks: boolean;
    supportsClassSkillState: boolean;
    supportsTrainingState: boolean;
    mechanicKeys?: readonly string[];
}

export interface RelatedCompetencyView {
    kind: string;
    targetType: string;
    targetName: string;
    scope?: string;
    sharesTrainingState?: boolean;
}

export interface CompetencyView extends CalculatedMechanicalValueView {
    kind?: CompetencyKind;
    ranks?: MechanicalScalar;
    governingAbility?: string;
    training?: string;
    classSkill?: boolean;
    trainedOnly?: boolean;
    armorCheckPenalty?: ArmorCheckPenaltyView;
    family?: string;
    specialty?: string;
    supportsRanks?: boolean;
    supportsClassSkillState?: boolean;
    supportsTrainingState?: boolean;
    identityKey?: string;
    identityName?: string;
    sharedTrainingKey?: string;
    isFamily?: boolean;
    facets?: readonly CompetencyFacetView[];
    relatedCompetencies?: readonly RelatedCompetencyView[];
    childCompetencyKeys?: readonly string[];
    mechanicKeys?: readonly string[];
    compatibilityMechanicKeys?: readonly string[];
    presentationCategory?: CompetencyPresentationCategory;
    rankInputKey?: string;
    allocatedRanks?: number;
    levelName?: string;
    maximumLevel?: number;
    maximumAllocatedRanks?: number;
    activityCheckModifier?: number;
    trainingDependency?: string;
    activityCheckAbility?: string;
    associatedAbilities?: readonly string[];
    associatedTools?: readonly string[];
    description?: readonly string[];
}

export interface CompetencyRelationshipView {
    parentKey: string;
    componentKeys: readonly string[];
    composition?: string;
    resolutionKind?: string;
}

export type CompetencyPresentationItem =
    | { kind: "standalone"; competency: CompetencyView }
    | {
        kind: "family";
        parent: CompetencyView;
        members: readonly CompetencyView[];
    }
    | {
        kind: "composite";
        parent: CompetencyView;
        components: readonly [CompetencyView, ...CompetencyView[]];
        relationship: CompetencyRelationshipView;
    };

export interface CompetencyCollectionView {
    entries: readonly CompetencyView[];
    relationships?: readonly CompetencyRelationshipView[];
}

export interface OrdinaryWeaponAttackOptionView {
    profileId: string;
    delivery: string;
    governingAbility: string;
    modifier: number;
    baseAttackBonus: number;
    proficiencyModifier: number;
    trainingContribution: number;
    abilityModifier: number;
    armorAdjustment: number;
    conditionAdjustment: number;
    featAdjustment?: number;
    rollMode?: string | null;
    rollModeReason?: string | null;
}

export interface OrdinaryWeaponAccuracyView {
    knownSourcesOnly?: boolean;
    status: string;
    trainingLevel?: number | null;
    options?: readonly OrdinaryWeaponAttackOptionView[] | null;
    reason?: string | null;
}

export interface OrdinaryActionDamageView {
    profileId: string;
    delivery: string;
    governingAbility?: string | null;
    count: number;
    sides: number;
    modifier: number;
    damageType: string;
}

export interface ActionAttackView {
    featureGrant?: { classId: string; classOccurrenceId: string; acquisitionLevel: number };
    ordinaryDamage?: readonly OrdinaryActionDamageView[];
    ordinaryAccuracy?: OrdinaryWeaponAccuracyView;
    key: string;
    name: string;
    actionType?: string;
    actionKind?: string;
    actionStatus?: string;
    limitedUse?: boolean;
    description?: string;
    unresolvedReason?: string;
    sourceOccurrenceId?: string;
    attackOrCheck?: CalculatedMechanicalValueView;
    damage?: string;
    damageType?: string;
    criticalRange?: string;
    criticalMultiplier?: string;
    range?: string;
    reach?: string;
    ammunition?: string;
    target?: string;
    notes?: readonly string[];
    sourceAttributions?: readonly SourceAttributionView[];
}

export interface ItemOccurrenceMechanicsView {
    occurrenceId: string;
    values?: readonly CalculatedMechanicalValueView[];
    facts?: readonly DisplayFieldView[];
    sourceAttributions?: readonly SourceAttributionView[];
}

export const ENCUMBRANCE_OPTION_KEY = "native-encumbrance.enabled";

export interface CarryingLoadView {
    carried?: DisplayFieldView;
    load?: DisplayFieldView;
    capacity?: DisplayFieldView;
    encumbranceEnabled?: boolean;
    encumbranceStatus?: string;
    speedReductionFeet?: number;
    disadvantagedAbilityIds?: readonly string[];
    thresholds?: readonly DisplayFieldView[];
    sourceAttributions?: readonly SourceAttributionView[];
}

export interface CharacterCheckView {
    key: string;
    name: string;
    ability?: DisplayFieldView;
    competencyOrTool?: DisplayFieldView;
    effectiveModifierOrResult?: CalculatedMechanicalValueView;
    target?: DisplayFieldView;
    sourceAttributions?: readonly SourceAttributionView[];
    supplemental?: boolean;
}

export interface CharacterProcedureView {
    key: string;
    name: string;
    components: readonly CharacterCheckView[];
    result?: DisplayFieldView;
    state?: DisplayFieldView;
    sourceAttributions?: readonly SourceAttributionView[];
    supplemental?: boolean;
}

export interface ComponentMaterialView {
    key: string;
    label: string;
    quantity?: string;
    fields?: readonly DisplayFieldView[];
    sourceAttributions?: readonly SourceAttributionView[];
}

export interface CraftingProcedureView {
    key: string;
    name: string;
    targetOutput?: DisplayFieldView;
    requiredInputs?: readonly DisplayFieldView[];
    competenciesOrTools?: readonly DisplayFieldView[];
    procedure?: CharacterProcedureView;
    progress?: DisplayFieldView;
    result?: DisplayFieldView;
    sourceAttributions?: readonly SourceAttributionView[];
}

export interface InventoryMechanicsView {
    snapshot?: readonly {
        id: string;
        ruleConceptKey: string | null;
        quantity: number;
        isCarried: boolean;
        isEquipped: boolean;
        isAttuned: boolean;
        containerOccurrenceId: string | null;
        armorManufacturedSizeIndex?: number | null;
        shieldUsableOrdinaryUnmodified?: boolean | null;
    }[];
    itemOccurrences?: readonly ItemOccurrenceMechanicsView[];
    carrying?: CarryingLoadView;
    components?: readonly ComponentMaterialView[];
    procedures?: readonly CharacterProcedureView[];
    crafting?: readonly CraftingProcedureView[];
}

/** The native payload is valid only for the exact saved inventory occurrences. */
export function inventorySnapshotMatches(
    mechanics: InventoryMechanicsView | undefined,
    occurrences: NonNullable<InventoryMechanicsView["snapshot"]>
): boolean {
    if (!mechanics?.snapshot) return false;
    const previous = new Map(mechanics.snapshot.map(item => [item.id, item]));
    return previous.size === occurrences.length && occurrences.every(item => {
        const saved = previous.get(item.id);
        return saved !== undefined && saved.ruleConceptKey === item.ruleConceptKey &&
            saved.quantity === item.quantity && saved.isCarried === item.isCarried &&
            saved.isEquipped === item.isEquipped && saved.isAttuned === item.isAttuned &&
            (saved.containerOccurrenceId ?? null) === (item.containerOccurrenceId ?? null) &&
            (saved.armorManufacturedSizeIndex ?? null) === (item.armorManufacturedSizeIndex ?? null) &&
            (saved.shieldUsableOrdinaryUnmodified ?? null) === (item.shieldUsableOrdinaryUnmodified ?? null);
    });
}

export interface CharacterFeatureView {
    key: string;
    label: string;
    kind: string;
    state: string;
    sourceConceptKey?: string;
    grantingSourceKind?: string;
    acquisitionLevel?: number;
    parentFeatureId?: string;
    classOccurrenceId?: string;
    acquisitionDecisionId?: string;
    decisionAcquisitionLevel?: number;
    effects?: readonly DisplayFieldView[];
    sourceAttributions?: readonly SourceAttributionView[];
}

export interface SpellcastingResourceView {
    key: string;
    label: string;
    state: string;
    spellLevel?: number;
    current?: number;
    maximum?: number;
    recoveryProcedureKey?: string;
    readOnlyPreview?: boolean;
    sourceAttributions?: readonly SourceAttributionView[];
}

export interface SpellcastingProfileView {
    key: string;
    label: string;
    spellConceptKey?: string;
    spellReference?: import("../rules-core-native-api.js").NativeSpellPresentation & { name: string };
    castingSource?: string;
    castingAbility?: string;
    saveDc?: CalculatedMechanicalValueView;
    spellAttack?: CalculatedMechanicalValueView;
    resourceSystem?: DisplayFieldView;
    resources?: readonly SpellcastingResourceView[];
    domains?: readonly string[];
    specialtySchool?: string;
    prohibitedSchools?: readonly string[];
    arcaneSpellFailure?: DisplayFieldView;
    bonusSpells?: readonly DisplayFieldView[];
    metadata?: readonly DisplayFieldView[];
    sourceAttributions?: readonly SourceAttributionView[];
}

export interface CharacterRuleChoiceOptionView {
    value: string;
    displayName: string;
    conceptKey?: string;
}

export interface CharacterRuleChoiceView {
    choiceKey: string;
    groupKey: string;
    displayName: string;
    kind: string;
    state: string;
    options: readonly CharacterRuleChoiceOptionView[];
    selectedValue?: string;
    sourceConceptKey?: string;
    sourceAttributions?: readonly SourceAttributionView[];
}

export interface CharacterRecoveryInputView {
    key: string;
    valueKind: string;
    origin: string;
    required: boolean;
    defaultInteger?: number | null;
}

export interface CharacterRecoveryProcedureView {
    procedureKey: string;
    displayName: string;
    applicabilityState: string;
    presentationRole?: string;
    requiresCharacterState?: boolean;
    requiresPlayerChoices?: boolean;
    requiresRolls?: boolean;
    requiresResourceExpenditure?: boolean;
    requiresOtherRuntimeFacts?: boolean;
    missingCapabilityKeys?: readonly string[];
    inputs?: readonly CharacterRecoveryInputView[];
    sourceAttributions?: readonly SourceAttributionView[];
}

export interface CharacterProjectionConflictView {
    conflictKey: string;
    kind: string;
    message: string;
    relatedMechanicKeys: readonly string[];
    relatedConceptKeys: readonly string[];
}

export interface NativeClassConfigurationView {
    status: "resolved" | "incomplete" | "invalid" | "unavailable";
    requirements: readonly string[];
    issues: readonly string[];
}

export interface CharacterMechanicsView {
    nativeClassConfiguration?: NativeClassConfigurationView;
    unavailableChecks?: readonly { key: string; label: string; reason: string }[];
    abilityValues?: readonly CalculatedMechanicalValueView[];
    inspiration?: CalculatedMechanicalValueView;
    passiveValues?: readonly CalculatedMechanicalValueView[];
    training?: readonly CalculatedMechanicalValueView[];
    senses?: readonly CalculatedMechanicalValueView[];
    savingThrows?: readonly SavingThrowView[];
    defenses?: DefenseGroupView;
    resistances?: readonly CalculatedMechanicalValueView[];
    immunities?: readonly CalculatedMechanicalValueView[];
    vulnerabilities?: readonly CalculatedMechanicalValueView[];
    combatFundamentals?: readonly CalculatedMechanicalValueView[];
    healthTracks?: readonly HealthTrackView[];
    competencies?: CompetencyCollectionView;
    actions?: readonly ActionAttackView[];
    actionProjectionStatus?: string;
    armorRolls?: ArmorRollView;
    movement?: readonly CalculatedMechanicalValueView[];
    inventory?: InventoryMechanicsView;
    checks?: readonly CharacterCheckView[];
    procedures?: readonly CharacterProcedureView[];
    spellcastingProfiles?: readonly SpellcastingProfileView[];
    features?: readonly CharacterFeatureView[];
    characterMetadata?: readonly CalculatedMechanicalValueView[];
    ruleChoices?: readonly CharacterRuleChoiceView[];
    projectionConflicts?: readonly CharacterProjectionConflictView[];
    recoveryProcedures?: readonly CharacterRecoveryProcedureView[];
    sourceAttributions?: readonly SourceAttributionView[];
}

export interface ArmorRollView {
    trainingResolved: boolean;
    attackAdjustment?: number;
    affectedSkills: readonly string[];
}

export function formatMechanicalValue(value: {
    effectiveValue: MechanicalScalar;
    formattedValue?: string;
    unit?: string;
}): string {
    if (value.formattedValue !== undefined && value.formattedValue.trim().length > 0) {
        return value.formattedValue;
    }
    const raw = String(value.effectiveValue);
    return value.unit === undefined || value.unit.trim().length === 0
        ? raw
        : `${raw} ${value.unit}`;
}

export function formatHealthTrack(track: HealthTrackView): string {
    if (track.formattedValue !== undefined && track.formattedValue.trim().length > 0) {
        return track.formattedValue;
    }
    if (track.current !== undefined && track.maximum !== undefined) {
        return `${track.current} / ${track.maximum}`;
    }
    if (track.current !== undefined) return String(track.current);
    if (track.maximum !== undefined) return `Max ${track.maximum}`;
    return "-";
}

export function hasMechanicalDetails(value: CalculatedMechanicalValueView): boolean {
    return (value.breakdown?.length ?? 0) > 0
        || (value.relatedValues?.length ?? 0) > 0
        || (value.sourceAttributions?.length ?? 0) > 0;
}

export interface CompetencyCollectionPartition {
    skills: CompetencyCollectionView;
    competencies: CompetencyCollectionView;
}

// Presentation categories, rather than guesses from labels or rank support,
// decide whether an entry belongs on the Skills or Competencies card.
export function partitionCompetencyCollection(
    collection: CompetencyCollectionView
): CompetencyCollectionPartition {
    const skillKeys = new Set(
        collection.entries
            .filter(entry =>
                entry.presentationCategory === undefined
                || entry.presentationCategory === "skill")
            .map(entry => entry.key));
    const competencyKeys = new Set(
        collection.entries
            .filter(entry =>
                entry.presentationCategory !== undefined
                && entry.presentationCategory !== "skill"
                && entry.presentationCategory !== "supporting")
            .map(entry => entry.key));

    return {
        skills: filterCompetencyCollection(collection, skillKeys),
        competencies: filterCompetencyCollection(collection, competencyKeys)
    };
}

function filterCompetencyCollection(
    collection: CompetencyCollectionView,
    keys: ReadonlySet<string>
): CompetencyCollectionView {
    const entries = collection.entries.filter(entry => keys.has(entry.key));
    // Dropping an endpoint also drops its relationship; otherwise a card
    // could render a composite referencing a hidden category.
    const relationships = (collection.relationships ?? []).filter(relationship =>
        keys.has(relationship.parentKey)
        && relationship.componentKeys.every(key => keys.has(key)));
    return {
        entries,
        relationships: relationships.length === 0 ? undefined : relationships
    };
}

// Group only relationships that the backend supplied. Grouping changes
// presentation, not the stored rank or identity of any component.
export function buildCompetencyPresentation(
    collection: CompetencyCollectionView
): readonly CompetencyPresentationItem[] {
    const byKey = new Map(collection.entries.map(entry => [entry.key, entry] as const));
    const consumed = new Set<string>();
    const groups = new Map<string, CompetencyPresentationItem>();

    for (const relationship of collection.relationships ?? []) {
        if (consumed.has(relationship.parentKey)) continue;
        const parent = byKey.get(relationship.parentKey);
        if (parent === undefined) continue;

        const componentKeys = [...new Set(relationship.componentKeys)]
            .filter(key => key !== relationship.parentKey && !consumed.has(key));
        const components = componentKeys
            .map(key => byKey.get(key))
            .filter((entry): entry is CompetencyView => entry !== undefined);
        if (components.length === 0) continue;

        const presentedParent = parent.governingAbility === undefined
            ? withConsensusGoverningAbility(parent, components)
            : parent;

        consumed.add(parent.key);
        for (const component of components) consumed.add(component.key);
        groups.set(parent.key, {
            kind: "composite",
            parent: presentedParent,
            components: components as [CompetencyView, ...CompetencyView[]],
            relationship
        });
    }

    for (const parent of collection.entries) {
        if (consumed.has(parent.key) || parent.isFamily !== true) continue;

        const familyName = normalizedFamilyName(parent.family)
            ?? normalizedFamilyName(parent.label);
        if (familyName === undefined) continue;

        const explicitChildren = parent.childCompetencyKeys === undefined
            ? undefined
            : new Set(parent.childCompetencyKeys);
        const members = collection.entries.filter(entry =>
            entry.key !== parent.key
            && !consumed.has(entry.key)
            && entry.isFamily !== true
            && (explicitChildren !== undefined
                ? explicitChildren.has(entry.key)
                : normalizedFamilyName(entry.family) === familyName));

        consumed.add(parent.key);
        for (const member of members) consumed.add(member.key);
        groups.set(parent.key, {
            kind: "family",
            parent,
            members
        });
    }

    const result: CompetencyPresentationItem[] = [];
    for (const entry of collection.entries) {
        const group = groups.get(entry.key);
        if (group !== undefined) {
            result.push(group);
            continue;
        }
        if (!consumed.has(entry.key)) {
            result.push({ kind: "standalone", competency: entry });
        }
    }
    return result;
}

function normalizedFamilyName(value: string | undefined): string | undefined {
    const normalized = value?.trim().toLowerCase();
    return normalized === undefined || normalized.length === 0
        ? undefined
        : normalized;
}

function withConsensusGoverningAbility(
    parent: CompetencyView,
    components: readonly CompetencyView[]
): CompetencyView {
    const abilities = components
        .map(value => value.governingAbility?.trim())
        .filter((value): value is string => value !== undefined && value.length > 0);
    if (abilities.length !== components.length) return parent;

    const normalized = [...new Set(abilities.map(value => value.toLowerCase()))];
    return normalized.length === 1
        ? { ...parent, governingAbility: abilities[0] }
        : parent;
}

export function findAbilityValue(
    values: readonly CalculatedMechanicalValueView[] | undefined,
    abilityKey: string
): CalculatedMechanicalValueView | undefined {
    return values?.find(value => value.key === abilityKey);
}

export function findItemOccurrenceMechanics(
    mechanics: InventoryMechanicsView | undefined,
    occurrenceId: string
): ItemOccurrenceMechanicsView | undefined {
    return mechanics?.itemOccurrences?.find(value => value.occurrenceId === occurrenceId);
}
