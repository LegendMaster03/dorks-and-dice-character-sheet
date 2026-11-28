/**
 * Derives builder navigation and display policies from persisted choices and the current mechanics
 * projection; incomplete does not mean invalid.
 */
import {
    CHARACTER_ABILITY_KEYS,
    type BaseAbilityScoreInputResponse,
    type CharacterAbilityKey,
    type CharacterBuilderChoice
} from "../builder-api.js";
import type { CharacterBuilderUiState } from "../app-state.js";
import type { OriginUiState } from "../features/origin/origin-workflow.js";
import { hasLegacySpeciesSelections, isAuthorizedInitialNativeOrigin } from "../features/origin/origin-builder-model.js";
import { getStartingClassEntry, getStoredChoiceConceptKey } from "../builder-rules.js";
import type { RuleReferenceState } from "../builder-rules.js";
import type { CharacterSheetBootstrapResponse } from "../character-api.js";
import type { CharacterMechanicsView } from "./character-mechanics.js";
import type { NativeStartingEquipmentPreview } from "../features/inventory/starting-equipment-api.js";

export type SheetSection = "actions" | "spells" | "inventory" | "features" | "details" | "notes";

export interface SheetSectionDefinition {
    id: SheetSection;
    label: string;
    emptyTitle: string;
    emptyMessage: string;
}

export const SHEET_SECTIONS: readonly SheetSectionDefinition[] = [
    {
        id: "actions",
        label: "Actions",
        emptyTitle: "Actions are not available yet",
        emptyMessage: "Attack, action, bonus action, reaction, and other action mechanics will appear here when Character calculations are implemented."
    },
    {
        id: "spells",
        label: "Spells",
        emptyTitle: "Spellcasting is not available yet",
        emptyMessage: "Known, prepared, slotted, or point-based spellcasting will be presented here when Character spell state is implemented."
    },
    {
        id: "inventory",
        label: "Inventory",
        emptyTitle: "No items yet",
        emptyMessage: "Items added to this Character appear here as separate inventory entries."
    },
    {
        id: "features",
        label: "Features & Traits",
        emptyTitle: "No feats yet",
        emptyMessage: "Added feats appear here. Other granted features are not available in the sheet yet."
    },
    {
        id: "details",
        label: "Background",
        emptyTitle: "No Background details yet",
        emptyMessage: "Background, identity, and Character-authored profile details appear here."
    },
    {
        id: "notes",
        label: "Notes",
        emptyTitle: "No notes yet",
        emptyMessage: "Notes you add here are saved with this Character."
    }
];

export type GuidedBuilderSection = "class" | "background" | "species" | "abilities" | "other" | "equipment" | "review";
export type GuidedBuilderChoiceOwnerSection = "class" | "background" | "species" | "other";

export interface GuidedBuilderSectionDefinition {
    id: GuidedBuilderSection;
    label: string;
}

export const GUIDED_BUILDER_SECTIONS: readonly GuidedBuilderSectionDefinition[] = [
    { id: "class", label: "Class" },
    { id: "species", label: "Character Origins" },
    { id: "background", label: "Life Experiences" },
    { id: "abilities", label: "Ability Scores" },
    { id: "other", label: "Other Choices" },
    { id: "equipment", label: "Equipment" },
    { id: "review", label: "Review" }
];

export type GuidedBuilderSectionStatus = "resolved" | "incomplete" | "available" | "unavailable";

export interface GuidedBuilderSectionState extends GuidedBuilderSectionDefinition {
    status: GuidedBuilderSectionStatus;
    detail: string;
}

export function getGuidedBuilderChoiceSourceKeys(
    builder: CharacterBuilderUiState,
    section: GuidedBuilderChoiceOwnerSection
): readonly string[] {
    if (builder.status !== "ready" || builder.build === null) {
        return [];
    }

    const keys = new Set<string>();
    if (section === "class") {
        const startingClass = getStartingClassEntry(builder.build);
        if (startingClass === null) {
            return [];
        }
        keys.add(startingClass.ruleConceptKey);
        for (const entry of builder.build.progressionEntries) {
            if (entry.kind === "subclass" && entry.parentAdvancementEntryId === startingClass.id) {
                keys.add(entry.ruleConceptKey);
            }
        }
        return [...keys];
    }

    const targets: readonly CharacterBuilderChoice[] = section === "background"
        ? ["background"]
        : section === "other" ? ["deity"] : ["species", "subspecies"];
    for (const target of targets) {
        const conceptKey = getStoredChoiceConceptKey(builder.build, target);
        if (conceptKey !== null) {
            keys.add(conceptKey);
        }
    }
    return [...keys];
}

export function getGuidedBuilderOwnedChoiceSourceKeys(
    builder: CharacterBuilderUiState
): readonly string[] {
    return [...new Set([
        ...getGuidedBuilderChoiceSourceKeys(builder, "class"),
        ...getGuidedBuilderChoiceSourceKeys(builder, "background"),
        ...getGuidedBuilderChoiceSourceKeys(builder, "species"),
        ...getGuidedBuilderChoiceSourceKeys(builder, "other")
    ])];
}

/** A section is resolved only when its selections and projected follow-up choices are complete. */
export function getGuidedBuilderSectionStates(
    builder: CharacterBuilderUiState,
    mechanics: CharacterMechanicsView | null = null,
    nativeEquipment: NativeStartingEquipmentPreview | null = null,
    equipmentReceived = false,
    origin?: OriginUiState
): readonly GuidedBuilderSectionState[] {
    if (builder.status !== "ready" || builder.build === null) {
        return GUIDED_BUILDER_SECTIONS.map(section => ({
            ...section,
            status: "unavailable",
            detail: "Character setup is not available."
        }));
    }

    const speciesSelected = getStoredChoiceConceptKey(builder.build, "species") !== null;
    const backgroundSelected = getStoredChoiceConceptKey(builder.build, "background") !== null;
    const startingClassSelected = getStartingClassEntry(builder.build) !== null;
    const classSourceKeys = new Set(getGuidedBuilderChoiceSourceKeys(builder, "class"));
    const backgroundSourceKeys = new Set(getGuidedBuilderChoiceSourceKeys(builder, "background"));
    const speciesSourceKeys = new Set(getGuidedBuilderChoiceSourceKeys(builder, "species"));
    const ownedSourceKeys = new Set(getGuidedBuilderOwnedChoiceSourceKeys(builder));
    const ruleChoices = mechanics?.ruleChoices ?? [];
    const projectionConflicts = mechanics?.projectionConflicts ?? [];
    const nonEquipmentConflicts = projectionConflicts.filter(conflict =>
        !conflict.conflictKey.includes("starting-equipment"));
    // Persisted choices alone do not establish a completed setup section:
    // required Rules Core choices and projection conflicts must also resolve.
    const rulesVerificationAvailable = mechanics !== null;

    const pendingClassChoices = ruleChoices.filter(choice =>
        choice.kind !== "starting-equipment"
        && choice.state !== "resolved"
        && choice.sourceConceptKey !== undefined
        && classSourceKeys.has(choice.sourceConceptKey));
    const pendingBackgroundChoices = ruleChoices.filter(choice =>
        choice.kind !== "starting-equipment"
        && choice.state !== "resolved"
        && choice.sourceConceptKey !== undefined
        && backgroundSourceKeys.has(choice.sourceConceptKey));
    const pendingSpeciesChoices = ruleChoices.filter(choice =>
        choice.kind !== "starting-equipment"
        && choice.state !== "resolved"
        && choice.sourceConceptKey !== undefined
        && speciesSourceKeys.has(choice.sourceConceptKey));

    const otherSourceKeys = new Set(getGuidedBuilderChoiceSourceKeys(builder, "other"));
    const pendingOtherChoices = ruleChoices.filter(choice =>
        choice.kind !== "starting-equipment" && choice.state !== "resolved" &&
        ((choice.sourceConceptKey !== undefined && otherSourceKeys.has(choice.sourceConceptKey)) ||
         ((choice.sourceConceptKey === undefined || !ownedSourceKeys.has(choice.sourceConceptKey)) &&
          choice.kind !== "ability-score" && choice.kind !== "ability-score-set")));
    const otherHasConflict = nonEquipmentConflicts.some(conflict =>
        hasRelatedProjectionConflict([conflict], otherSourceKeys) ||
        !(conflict.relatedConceptKeys ?? []).some(key => ownedSourceKeys.has(key)));
    const otherResolved = rulesVerificationAvailable && pendingOtherChoices.length === 0 && !otherHasConflict;
    const classHasConflict = hasRelatedProjectionConflict(nonEquipmentConflicts, classSourceKeys);
    const backgroundHasConflict = hasRelatedProjectionConflict(nonEquipmentConflicts, backgroundSourceKeys);
    const speciesHasConflict = hasRelatedProjectionConflict(nonEquipmentConflicts, speciesSourceKeys);

    const configuredAbilities = new Set(
        builder.build.baseAbilityScoreInputs.map(input => input.abilityKey)
    ).size;
    const allBaseAbilitiesConfigured = configuredAbilities === CHARACTER_ABILITY_KEYS.length;
    const pendingAbilityChoices = ruleChoices.filter(choice =>
        (choice.kind === "ability-score" || choice.kind === "ability-score-set")
        && choice.state !== "resolved"
        && (choice.sourceConceptKey === undefined || !ownedSourceKeys.has(choice.sourceConceptKey)));

    const nativeClass = mechanics?.nativeClassConfiguration;
    // A partial native mechanics view is not evidence that class choices are complete.
    // Legacy choice projections explicitly provide their own ruleChoices collection.
    const classVerificationAvailable = nativeClass?.status === "resolved" ||
        (nativeClass === undefined && rulesVerificationAvailable &&
            !getStartingClassEntry(builder.build)?.ruleConceptKey.startsWith("class."));
    const configurationSaving = builder.saving != null || builder.savingAbility != null ||
        builder.savingAdvancementLevel != null || builder.savingFeat != null;
    const classResolved = startingClassSelected
        && !configurationSaving
        && classVerificationAvailable
        && pendingClassChoices.length === 0
        && !classHasConflict;
    const backgroundResolved = backgroundSelected
        && rulesVerificationAvailable
        && pendingBackgroundChoices.length === 0
        && !backgroundHasConflict;
    // A committed native initial Origin completes its construction step, not
    // downstream effective-mechanics projection. Keep legacy reconciliation
    // conflicts visible rather than treating mixed legacy state as completed.
    const speciesResolved = origin === undefined
        ? speciesSelected && rulesVerificationAvailable &&
            pendingSpeciesChoices.length === 0 && !speciesHasConflict
        : origin.status === "ready" && origin.savedState !== null &&
            !hasLegacySpeciesSelections(builder.build.foundationalSelections);
    const abilitiesResolved = allBaseAbilitiesConfigured
        && rulesVerificationAvailable
        && pendingAbilityChoices.length === 0;

    const nativeRequirements = nativeClass?.requirements.map(key => {
        const leaf = key.split(".").at(-1) ?? key;
        const [name, count] = leaf.split(":");
        return count ? `${name === "invocations" ? "Invocation points" : name}: ${count} remaining` : name.replaceAll("-", " ");
    }) ?? [];
    const classDetail = configurationSaving ? "Saving configuration. Class readiness will be rechecked." :
        startingClassSelected && nativeClass && nativeClass.status !== "resolved"
        ? [nativeClass.status === "unavailable" ? "Native class configuration is unavailable." :
            nativeClass.status === "invalid" ? "Review ineligible or conflicting class choices." :
                "Complete the mandatory class configuration.",
            ...nativeRequirements, ...nativeClass.issues].join(" ")
        : guidedSelectionDetail(
        "Starting Class",
        startingClassSelected,
        pendingClassChoices.length,
        "Class",
        classVerificationAvailable,
        classHasConflict);
    const backgroundDetail = guidedSelectionDetail(
        "Background",
        backgroundSelected,
        pendingBackgroundChoices.length,
        "Background",
        rulesVerificationAvailable,
        backgroundHasConflict);
    const speciesDetail = origin === undefined
        ? guidedSelectionDetail(
            "Species", speciesSelected, pendingSpeciesChoices.length,
            "Species", rulesVerificationAvailable, speciesHasConflict)
        : hasLegacySpeciesSelections(builder.build.foundationalSelections)
            ? "Legacy Species/Subspecies selections require explicit Origin reconciliation."
            : origin.status !== "ready"
                ? "Origin native state and selections have not been loaded."
                : origin.savedState !== null
                    ? "Native Origin is committed; current cross-pillar mechanics still need integration."
                    : origin.draft !== null &&
                        (origin.draft.proposal.intent === 1 ||
                         origin.draft.proposal.intent === "Mixed")
                        ? "Mixed biological sources are draft evidence only; inheritance and DM authorization remain unresolved."
                        : isAuthorizedInitialNativeOrigin(origin.preview)
                            ? "Native first-party Origin is eligible, but the draft has not been activated."
                        : origin.draft !== null
                            ? "Origin draft is saved but not mechanically authorized or complete."
                            : "Choose a Species in the new Origin editor.";

    let abilityDetail: string;
    if (!allBaseAbilitiesConfigured) {
        abilityDetail = `${configuredAbilities} of ${CHARACTER_ABILITY_KEYS.length} base Ability Score inputs are configured.`;
    } else if (!rulesVerificationAvailable) {
        abilityDetail = "Base Ability Scores are configured, but rules-derived choices could not be verified.";
    } else if (pendingAbilityChoices.length > 0) {
        abilityDetail = pendingAbilityChoices.length === 1
            ? "1 required Ability Score choice remains."
            : `${pendingAbilityChoices.length} required Ability Score choices remain.`;
    } else {
        abilityDetail = "All base Ability Scores and required Ability Score choices are configured.";
    }

    const equipmentAvailable = equipmentReceived || nativeEquipment !== null
        || startingClassSelected;
    // Once granted, equipment remains ordinary inventory; it does not become
    // incomplete merely because a later ruleset no longer resolves its grant.
    const equipmentResolved = equipmentReceived ||
        (nativeEquipment?.status === "resolved" &&
            nativeEquipment.issues.length === 0);

    let equipmentDetail: string;
    if (equipmentReceived) {
        equipmentDetail = "Starting equipment has been added to ordinary Inventory. Any later changes are managed there.";
    } else if (nativeEquipment?.status === "unavailable") {
        equipmentDetail = "The current native starting-equipment rules are not yet executable. Inventory remains editable.";
    } else if (nativeEquipment?.status === "needs-choices") {
        equipmentDetail = "Choose a native starting-equipment package before applying grants.";
    } else if (nativeEquipment?.status === "resolved") {
        equipmentDetail = "Native starting-equipment package and grants are resolved.";
    } else if (!equipmentAvailable) {
        equipmentDetail = "Select a starting class to inspect available equipment.";
    } else {
        equipmentDetail = "Native starting-equipment options have not yet been resolved. Inventory remains editable.";
    }

    return [
        {
            id: "class",
            label: "Class",
            status: classResolved ? "resolved" : "incomplete",
            detail: classDetail
        },
        {
            id: "species",
            label: "Character Origins",
            status: speciesResolved ? "resolved" : "incomplete",
            detail: speciesDetail
        },
        {
            id: "background",
            label: "Life Experiences",
            // The current Background picker remains operational during the
            // migration. It does not establish an earned Life Experiences pair.
            status: "incomplete",
            detail: backgroundResolved
                ? builder.build.upbringingId
                    ? "Upbringing and Background selected. Combined benefits are pending."
                    : "Background configured. Choose an Upbringing. Combined Life Experiences integration is pending."
                : backgroundDetail
        },
        {
            id: "abilities",
            label: "Ability Scores",
            status: abilitiesResolved ? "resolved" : "incomplete",
            detail: abilityDetail
        },
        {
            id: "other",
            label: "Other Choices",
            status: otherResolved ? "resolved" : "incomplete",
            detail: !rulesVerificationAvailable ? "Current rules choices could not be verified."
                : otherHasConflict ? "Review unresolved character-wide rules conflicts."
                : pendingOtherChoices.length ? pendingOtherChoices.length + " required choices remain."
                : "No unresolved additional choices were reported."
        },
        {
            id: "equipment",
            label: "Equipment",
            status: equipmentAvailable
                ? (equipmentResolved ? "resolved" : "incomplete")
                : "unavailable",
            detail: equipmentDetail
        },
        {
            id: "review",
            label: "Review",
            status: "available",
            detail: "Review the Character setup currently available in the sheet."
        }
    ];
}

function guidedSelectionDetail(
    selectionLabel: string,
    selected: boolean,
    pendingChoiceCount: number,
    choiceLabel: string,
    rulesVerificationAvailable: boolean,
    hasConflict: boolean
): string {
    if (!selected) {
        return `No ${selectionLabel} is selected.`;
    }
    if (!rulesVerificationAvailable) {
        return `${selectionLabel} selected. Rules-derived choices could not be verified.`;
    }
    if (hasConflict) {
        return `${selectionLabel} selected. Resolve the related Rules Core conflict before this section is complete.`;
    }
    if (pendingChoiceCount === 1) {
        return `${selectionLabel} selected. 1 required ${choiceLabel} choice remains.`;
    }
    if (pendingChoiceCount > 1) {
        return `${selectionLabel} selected. ${pendingChoiceCount} required ${choiceLabel} choices remain.`;
    }
    return `${selectionLabel} and current ${choiceLabel} choices are configured.`;
}

function hasRelatedProjectionConflict(
    conflicts: readonly { relatedConceptKeys: readonly string[] }[],
    sourceKeys: ReadonlySet<string>
): boolean {
    if (sourceKeys.size === 0) return false;
    return conflicts.some(conflict =>
        conflict.relatedConceptKeys.some(key => sourceKeys.has(key)));
}

export interface MechanicPlaceholderDefinition {
    id: string;
    label: string;
    message: string;
    group: "quick" | "support" | "combat";
}

export const MECHANIC_PLACEHOLDERS: readonly MechanicPlaceholderDefinition[] = [
    { id: "movement", label: "Movement", message: "Speed is not available yet.", group: "quick" },
    { id: "skills", label: "Skills", message: "Combined skill values are not available yet.", group: "support" },
    { id: "armor-class", label: "Armor Class", message: "Armor Class is not available yet.", group: "combat" },
    { id: "initiative", label: "Initiative", message: "Initiative is not available yet.", group: "combat" },
    { id: "hit-points", label: "Hit Points", message: "Hit points are not available yet.", group: "combat" },
    { id: "hit-dice", label: "Hit Dice", message: "Hit dice are not available yet.", group: "combat" }
];

export interface AbilityScoreDefinition {
    key: CharacterAbilityKey;
    label: string;
}

const ABILITY_LABELS: Record<CharacterAbilityKey, string> = {
    strength: "Strength",
    dexterity: "Dexterity",
    constitution: "Constitution",
    intelligence: "Intelligence",
    wisdom: "Wisdom",
    charisma: "Charisma"
};

export const ABILITY_SCORE_DEFINITIONS: readonly AbilityScoreDefinition[] =
    CHARACTER_ABILITY_KEYS.map(key => ({ key, label: ABILITY_LABELS[key] }));

export type BaseAbilityScoreDisplayStatus = "loading" | "unavailable" | "unconfigured" | "configured";

export interface BaseAbilityScoreDisplay {
    status: BaseAbilityScoreDisplayStatus;
    value: string;
    detail: string;
    score: number | null;
}

export interface AbilityScoreActionPolicy {
    canSave: boolean;
    canClear: boolean;
    saveLabel: "Set" | "Replace";
}

export function hasPendingBuildMutation(builder: CharacterBuilderUiState): boolean {
    return builder.saving !== null
        || builder.savingAbility !== null
        || builder.savingAdvancementLevel != null
        || builder.savingFeat !== null;
}

export function getBaseAbilityScoreInput(
    builder: CharacterBuilderUiState,
    abilityKey: CharacterAbilityKey
): BaseAbilityScoreInputResponse | null {
    return builder.build?.baseAbilityScoreInputs.find(value => value.abilityKey === abilityKey) ?? null;
}

export function getBaseAbilityScoreDisplay(
    builder: CharacterBuilderUiState,
    abilityKey: CharacterAbilityKey
): BaseAbilityScoreDisplay {
    if (builder.status === "idle" || builder.status === "loading") {
        return { status: "loading", value: "Loading…", detail: "Base Score", score: null };
    }
    if (builder.status === "error" || builder.build === null) {
        return { status: "unavailable", value: "Unavailable", detail: "Base Score unavailable", score: null };
    }
    const input = getBaseAbilityScoreInput(builder, abilityKey);
    if (input === null) {
        return { status: "unconfigured", value: "-", detail: "Base Score", score: null };
    }
    return { status: "configured", value: String(input.score), detail: "Base Score", score: input.score };
}

export function getAbilityScoreActionPolicy(
    builder: CharacterBuilderUiState,
    readOnly: boolean,
    configured: boolean
): AbilityScoreActionPolicy {
    const canMutate =
        builder.status === "ready"
        && builder.build !== null
        && !builder.build.readOnly
        && !readOnly
        && !hasPendingBuildMutation(builder);
    return {
        canSave: canMutate,
        canClear: canMutate && configured,
        saveLabel: configured ? "Replace" : "Set"
    };
}

export type ParsedBaseAbilityScoreInput =
    | { ok: true; score: number }
    | { ok: false; message: string };

const BACKEND_INT32_MIN = -2147483648;
const BACKEND_INT32_MAX = 2147483647;

export function parseBaseAbilityScoreInput(value: string): ParsedBaseAbilityScoreInput {
    const normalized = value.trim();
    if (!/^-?\d+$/.test(normalized)) {
        return { ok: false, message: "Enter a whole-number base score." };
    }
    const score = Number(normalized);
    if (!Number.isSafeInteger(score) || score < BACKEND_INT32_MIN || score > BACKEND_INT32_MAX) {
        return { ok: false, message: "Enter an integer that can be represented by the Character Sheet API." };
    }
    return { ok: true, score };
}

export type ReferenceTone = "empty" | "loading" | "resolved" | "unavailable" | "error";

export interface RuleReferenceDisplay {
    value: string;
    detail?: string;
    tone: ReferenceTone;
}

export function toRuleReferenceDisplay(reference: RuleReferenceState): RuleReferenceDisplay {
    switch (reference.status) {
        case "none":
            return { value: "Not selected", tone: "empty" };
        case "loading":
            return { value: "Resolving selection", detail: reference.conceptKey, tone: "loading" };
        case "resolved":
            return {
                value: reference.rule.name,
                detail: reference.rule.id,
                tone: "resolved"
            };
        case "unavailable":
            return {
                value: "Unavailable saved selection",
                detail: reference.conceptKey,
                tone: "unavailable"
            };
        case "error":
            return {
                value: "Saved selection could not be loaded",
                detail: `${reference.conceptKey} • ${reference.message}`,
                tone: "error"
            };
    }
}

export interface CharacterHeaderModel {
    name: string;
    lifecycleLabel: string;
    readOnly: boolean;
    builderStatus: string | null;
    campaignContext: string | null;
    species: RuleReferenceDisplay;
    subspecies: RuleReferenceDisplay;
    startingClass: RuleReferenceDisplay;
    subclass: RuleReferenceDisplay;
}

export function createCharacterHeaderModel(
    character: CharacterSheetBootstrapResponse,
    builder: CharacterBuilderUiState,
    forceReadOnly: boolean
): CharacterHeaderModel {
    const readOnly = forceReadOnly || builder.build?.readOnly === true || character.lifecycle === "Archived";
    return {
        name: character.name,
        lifecycleLabel: character.lifecycle === "Archived" ? "Archived" : "Active Character",
        readOnly,
        builderStatus: builder.build?.builderStatus ?? character.sheet?.builderStatus ?? null,
        campaignContext: formatCampaignContext(character),
        species: builderReferenceDisplay(builder, "species"),
        subspecies: builderReferenceDisplay(builder, "subspecies"),
        startingClass: builderReferenceDisplay(builder, "startingClass"),
        subclass: builderReferenceDisplay(builder, "subclass")
    };
}

function formatCampaignContext(character: CharacterSheetBootstrapResponse): string | null {
    const namedCampaigns = (character.campaigns ?? [])
        .filter(value => value.name.trim().length > 0)
        .map(value => value.name.trim());
    const names = [...new Set(namedCampaigns)];
    if (names.length === 1) return names[0]!;
    if (names.length > 1) return names.join(" • ");
    if (character.campaignIds.length === 0) return null;
    return character.campaignIds.length === 1
        ? "1 Campaign association"
        : `${character.campaignIds.length} Campaign associations`;
}

export function builderReferenceDisplay(
    builder: CharacterBuilderUiState,
    target: CharacterBuilderChoice
): RuleReferenceDisplay {
    if (builder.status === "idle" && builder.build === null) {
        return { value: "Character Sheet not set up", tone: "empty" };
    }
    if (builder.status === "loading") {
        return { value: "Loading Character setup", tone: "loading" };
    }
    if (builder.status === "error") {
        return {
            value: "Character setup unavailable",
            detail: builder.message,
            tone: "error"
        };
    }
    return toRuleReferenceDisplay(builder.references[target] ?? { status: "none" });
}

export interface ChoiceActionPolicy {
    canChoose: boolean;
    canClear: boolean;
    chooseLabel: "Choose" | "Replace";
}

export function getChoiceActionPolicy(
    reference: RuleReferenceState,
    readOnly: boolean,
    available: boolean,
    mutationPending: boolean
): ChoiceActionPolicy {
    return {
        canChoose: available && !readOnly && !mutationPending,
        canClear: available && !readOnly && !mutationPending && reference.status !== "none",
        chooseLabel: reference.status === "none" ? "Choose" : "Replace"
    };
}

export function humanizeBuilderStatus(value: string | null): string | null {
    if (value === null || value.trim().length === 0) return null;
    return value
        .replace(/([a-z0-9])([A-Z])/g, "$1 $2")
        .replace(/[_-]+/g, " ")
        .replace(/^./, first => first.toUpperCase());
}