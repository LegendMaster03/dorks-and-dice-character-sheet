/**
 * Defines the client-side state and reducer for sheet, builder, presentation, and modal
 * workflows. UI state does not replace persisted Character state or Rules Core calculations.
 */
import type {
    CharacterAbilityKey,
    CharacterBuildResponse,
    CharacterBuilderChoice
} from "./builder-api.js";
import type { CharacterSheetBootstrapResponse } from "./character-api.js";
import type { CraftingCheckResolutionResponse } from "./crafting-api.js";
import type { CharacterPresentationResponse } from "./character-presentation-api.js";
import type {
    CharacterRecoveryRequestInput,
    CharacterRecoveryResolutionResponse,
    CharacterStateResponse
} from "./character-state-api.js";
import type { RuleReferenceState } from "./builder-rules.js";
import type { NativeOptionSummary } from "./rules-core-native-api.js";
import type {
    HarvestingHelperInput,
    HarvestingOutcomeResponse,
    HarvestingResolvedTableResponse,
    HarvestingRulesCatalogResponse,
    HarvestingTableResolutionInput
} from "./rules-core-api.js";
import type { CharacterSheetRoute } from "./routes.js";
import type { GuidedBuilderSection, SheetSection } from "./ui/sheet-model.js";
import {
    createInitialBuilderState,
    reduceBuilderState
} from "./state/builder-state.js";
import {
    createInitialRoutineState,
    reduceRoutineState
} from "./state/routine-state.js";
import {
    createInitialPresentationState,
    reducePresentationState
} from "./state/presentation-state.js";

export type CharacterSheetScreen =
    | { kind: "new-character"; status: "ready" | "error"; message?: string; recoveryCharacterId?: string }
    | { kind: "loading" }
    | { kind: "submitting"; operation: "new-character" | "initialize-sheet"; character?: CharacterSheetBootstrapResponse }
    | { kind: "basic-character"; character: CharacterSheetBootstrapResponse }
    | { kind: "rich-character"; character: CharacterSheetBootstrapResponse }
    | { kind: "archived"; character: CharacterSheetBootstrapResponse }
    | { kind: "not-found" }
    | { kind: "error"; message: string }
    | { kind: "invalid"; route: string };

export type RuleChooserState =
    | { kind: "closed" }
    | {
        kind: "open";
        target: CharacterBuilderChoice;
        query: string;
        status: "idle" | "loading" | "ready" | "error";
        results: NativeOptionSummary[];
        message?: string;
    };

export type FeatChooserState =
    | { kind: "closed" }
    | {
        kind: "open";
        query: string;
        status: "idle" | "loading" | "ready" | "error";
        results: NativeOptionSummary[];
        message?: string;
    };

export interface CharacterBuilderUiState {
    status: "idle" | "loading" | "ready" | "error";
    build: CharacterBuildResponse | null;
    message?: string;
    references: Record<CharacterBuilderChoice, RuleReferenceState>;
    chooser: RuleChooserState;
    saving: CharacterBuilderChoice | null;
    saveError?: string;
    savingAbility: CharacterAbilityKey | null;
    savingAdvancementLevel: string | null;
    advancementLevelSaveError?: {
        occurrenceId: string;
        message: string;
    };
    abilitySaveError?: {
        abilityKey: CharacterAbilityKey;
        message: string;
    };
    featReferences: Record<string, RuleReferenceState>;
    featChooser: FeatChooserState;
    savingFeat: "add" | string | null;
    featSaveError?: string;
}

export type SheetMode = "view" | "edit";

export interface GuidedBuilderUiState {
    open: boolean;
    activeSection: GuidedBuilderSection;
    returnSheetMode: SheetMode;
}

export type RoutineMutationKind =
    | "currency-update"
    | "currency-delete"
    | "profile-update"
    | "progression-update"
    | "art-update"
    | "art-delete"
    | "health-update"
    | "death-saves-update"
    | "note-add"
    | "note-update"
    | "note-delete"
    | "inventory-add"
    | "inventory-transaction"
    | "inventory-update"
    | "inventory-delete"
    | "rules-input-update"
    | "native-resource-action"
    | "rules-input-delete"
    | "hit-point-gain-update"
    | "hit-point-gain-delete"
    | "condition-add"
    | "condition-update"
    | "condition-delete";

export type InventoryChooserState =
    | { kind: "closed" }
    | {
        kind: "open";
        query: string;
        status: "idle" | "loading" | "ready" | "error";
        results: NativeOptionSummary[];
        message?: string;
    };

export type SpellChooserState =
    | { kind: "closed" }
    | {
        kind: "open";
        query: string;
        status: "idle" | "loading" | "ready" | "error";
        results: NativeOptionSummary[];
        total?: number;
        offset?: number;
        message?: string;
    };

export type ConditionChooserState =
    | { kind: "closed" }
    | {
        kind: "open";
        query: string;
        status: "idle" | "loading" | "ready" | "error";
        results: NativeOptionSummary[];
        message?: string;
    };

export type RecoveryUiState =
    | { kind: "closed" }
    | {
        kind: "resolving";
        procedureKey: string;
        request: CharacterRecoveryRequestInput;
    }
    | {
        kind: "continuation";
        procedureKey: string;
        request: CharacterRecoveryRequestInput;
        resolution: CharacterRecoveryResolutionResponse;
    }
    | {
        kind: "error";
        procedureKey: string;
        request: CharacterRecoveryRequestInput;
        message: string;
    };

export interface CharacterRoutineUiState {
    status: "idle" | "loading" | "ready" | "error";
    state: CharacterStateResponse | null;
    message?: string;
    references: Record<string, RuleReferenceState>;
    inventoryChooser: InventoryChooserState;
    spellChooser: SpellChooserState;
    conditionChooser: ConditionChooserState;
    recovery: RecoveryUiState;
    mutation: { kind: RoutineMutationKind; entryId?: string } | null;
    mutationError?: string;
    mutationErrorKind?: RoutineMutationKind;
}

export interface CharacterPresentationUiState {
    equipmentPreviewStatus?: "loading" | "ready" | "error";
    equipmentPreview?: import("./features/inventory/starting-equipment-api.js").NativeStartingEquipmentPreview | null;
    equipmentPreviewMessage?: string;
    status: "idle" | "loading" | "ready" | "error";
    requestId: number;
    advancement: CharacterPresentationResponse["advancement"] | null;
    mechanics: CharacterPresentationResponse["mechanics"];
    mechanicsStatus?: CharacterPresentationResponse["mechanicsStatus"];
    mechanicsMessage?: CharacterPresentationResponse["mechanicsMessage"];
    message?: string;
}

export type HarvestingCraftingMode = "harvesting" | "crafting";

export interface HarvestingHelperUiState extends HarvestingHelperInput {
    characterId?: string | null;
    displayName?: string | null;
    source?: "manual" | "campaign-character";
    resolutionStatus?: "idle" | "loading" | "ready" | "error";
    resolvedSkillKey?: string;
}

export interface HarvestingCampaignCharacterOption {
    characterId: string;
    name: string;
}

export interface HarvestingCraftingUiState {
    /** Browser retry record; inventory remains server-owned. */
    harvestAwardRecord?: import("./features/harvesting/harvesting-award-receipt.js").HarvestAwardRecord;
    harvestAwardRecordError?: string;
    open: boolean;
    mode: HarvestingCraftingMode;
    scopeCampaignId: string | null;
    catalogStatus: "idle" | "loading" | "ready" | "error";
    catalog: HarvestingRulesCatalogResponse | null;
    monsterQuery: string;
    monsterStatus: "idle" | "loading" | "ready" | "error";
    monsterResults: NativeOptionSummary[];
    sourceKind: "creature-type" | "monster";
    creatureType: string;
    creatureConceptKey: string;
    tableStatus: "idle" | "loading" | "ready" | "error";
    tableRequest: HarvestingTableResolutionInput | null;
    table: HarvestingResolvedTableResponse | null;
    assessmentResult: number | null;
    carvingResult: number | null;
    sameActor: boolean;
    creatureSize: string;
    harvestOrder: string[];
    harvestManualComponentName: string;
    harvestManualComponentDc: number | null;
    harvestManualComponentQuantity: number | null;
    helpers: HarvestingHelperUiState[];
    campaignContextStatus: "idle" | "loading" | "ready" | "error";
    campaignCharacters: HarvestingCampaignCharacterOption[];
    outcomeStatus: "idle" | "loading" | "ready" | "error";
    outcome: HarvestingOutcomeResponse | null;
    harvestInventoryStatus: "idle" | "loading" | "ready" | "error";
    harvestInventoryAwarded: boolean;
    craftingProcedure: "manufacturing" | "enchanting";
    craftingCompetencyMode: "resolved" | "manual";
    craftingCompetencyKey: string;
    craftingManualName: string;
    craftingManualContribution: number | null;
    craftingManualQualified: boolean;
    craftingHasQualifiedGuidance: boolean;
    craftingManufacturingAbilityMode: "character" | "manual";
    craftingManufacturingAbilityKey: string;
    craftingManufacturingManualAbilityModifier: number | null;
    craftingCreatureType: string;
    craftingSpellcastingKey: string;
    craftingTargetDc: number | null;
    craftingOtherModifier: number;
    craftingStatus: "idle" | "loading" | "ready" | "error";
    craftingResolution: CraftingCheckResolutionResponse | null;
    craftingRolls: number[];
    craftingSelectedRoll: number | null;
    craftingRollTie: boolean;
    craftingRecipeName: string;
    craftingOutputName: string;
    craftingOutputQuantity: number;
    craftingRequiresManufacturing: boolean;
    craftingRequiresEnchanting: boolean;
    craftingManufacturingRequiredHours: number | null;
    craftingManufacturingCompletedHours: number;
    craftingEnchantingRequiredHours: number | null;
    craftingEnchantingCompletedHours: number;
    craftingMaterials: Array<{ occurrenceId: string; quantity: number }>;
    craftingManufacturingSucceeded: boolean | null;
    craftingEnchantingSucceeded: boolean | null;
    craftingCompletionStatus: "idle" | "loading" | "ready" | "error";
    craftingCompleted: boolean;
    message?: string;
}

export interface CharacterSheetAppState {
    route: CharacterSheetRoute;
    screen: CharacterSheetScreen;
    builder: CharacterBuilderUiState;
    routine: CharacterRoutineUiState;
    presentation: CharacterPresentationUiState;
    harvestingCrafting: HarvestingCraftingUiState;
    activeSheetSection: SheetSection;
    sheetMode: SheetMode;
    editorSection?: string;
    guidedBuilder: GuidedBuilderUiState;
    renderRevision: number;
}

export type CharacterSheetAction =
    | { type: "character-loaded"; character: CharacterSheetBootstrapResponse | null }
    | { type: "load-failed"; message: string }
    | { type: "new-submit-started" }
    | { type: "new-submit-failed"; message: string; recoveryCharacterId?: string }
    | { type: "sheet-submit-started"; character: CharacterSheetBootstrapResponse }
    | { type: "builder-load-started" }
    | { type: "builder-loaded"; build: CharacterBuildResponse }
    | { type: "builder-load-failed"; message: string }
    | { type: "rule-reference-resolved"; target: CharacterBuilderChoice; conceptKey: string; reference: RuleReferenceState }
    | { type: "chooser-opened"; target: CharacterBuilderChoice }
    | { type: "chooser-query-changed"; query: string }
    | { type: "chooser-load-started"; target: CharacterBuilderChoice; query: string }
    | { type: "chooser-loaded"; target: CharacterBuilderChoice; query: string; results: NativeOptionSummary[] }
    | { type: "chooser-load-failed"; target: CharacterBuilderChoice; query: string; message: string }
    | { type: "chooser-closed" }
    | { type: "selection-save-started"; target: CharacterBuilderChoice }
    | { type: "selection-saved"; build: CharacterBuildResponse }
    | { type: "selection-save-failed"; message: string }
    | { type: "ability-save-started"; abilityKey: CharacterAbilityKey }
    | { type: "ability-saved"; build: CharacterBuildResponse; refreshPending?: boolean }
    | { type: "ability-refresh-finished"; abilityKey: CharacterAbilityKey }
    | { type: "ability-save-failed"; abilityKey: CharacterAbilityKey; message: string }
    | { type: "advancement-level-save-started"; occurrenceId: string }
    | { type: "advancement-level-saved"; build: CharacterBuildResponse }
    | { type: "advancement-level-save-failed"; occurrenceId: string; message: string }
    | { type: "feat-reference-resolved"; occurrenceId: string; conceptKey: string; reference: RuleReferenceState }
    | { type: "feat-chooser-opened" }
    | { type: "feat-chooser-query-changed"; query: string }
    | { type: "feat-chooser-load-started"; query: string }
    | { type: "feat-chooser-loaded"; query: string; results: NativeOptionSummary[] }
    | { type: "feat-chooser-load-failed"; query: string; message: string }
    | { type: "feat-chooser-closed" }
    | { type: "feat-save-started"; occurrenceId?: string }
    | { type: "feat-saved"; build: CharacterBuildResponse }
    | { type: "feat-save-failed"; message: string }
    | { type: "routine-load-started" }
    | { type: "routine-loaded"; state: CharacterStateResponse }
    | { type: "routine-load-failed"; message: string }
    | { type: "routine-reference-resolved"; occurrenceId: string; conceptKey: string; reference: RuleReferenceState }
    | { type: "inventory-chooser-opened" }
    | { type: "inventory-chooser-query-changed"; query: string }
    | { type: "inventory-chooser-load-started"; query: string }
    | { type: "inventory-chooser-loaded"; query: string; results: NativeOptionSummary[] }
    | { type: "inventory-chooser-load-failed"; query: string; message: string }
    | { type: "inventory-chooser-closed" }
    | { type: "spell-chooser-opened" }
    | { type: "spell-chooser-query-changed"; query: string }
    | { type: "spell-chooser-load-started"; query: string; offset?: number }
    | { type: "spell-chooser-loaded"; query: string; results: NativeOptionSummary[]; total?: number; offset?: number }
    | { type: "spell-chooser-load-failed"; query: string; message: string }
    | { type: "spell-chooser-closed" }
    | { type: "condition-chooser-opened" }
    | { type: "condition-chooser-query-changed"; query: string }
    | { type: "condition-chooser-load-started"; query: string }
    | { type: "condition-chooser-loaded"; query: string; results: NativeOptionSummary[] }
    | { type: "condition-chooser-load-failed"; query: string; message: string }
    | { type: "condition-chooser-closed" }
    | { type: "recovery-started"; procedureKey: string; request: CharacterRecoveryRequestInput }
    | { type: "recovery-continuation"; procedureKey: string; request: CharacterRecoveryRequestInput; resolution: CharacterRecoveryResolutionResponse }
    | { type: "recovery-succeeded"; state: CharacterStateResponse }
    | { type: "recovery-failed"; procedureKey: string; request: CharacterRecoveryRequestInput; message: string }
    | { type: "recovery-cancelled" }
    | { type: "routine-mutation-started"; kind: RoutineMutationKind; entryId?: string }
    | { type: "routine-mutation-succeeded"; state: CharacterStateResponse }
    | { type: "routine-mutation-failed"; message: string }
    | { type: "presentation-load-started"; requestId: number; withEquipment: boolean }
    | { type: "presentation-loaded"; requestId: number; presentation: CharacterPresentationResponse }
    | { type: "presentation-load-failed"; requestId: number; message: string }
    | { type: "starting-equipment-preview-loaded"; requestId: number; preview: import("./features/inventory/starting-equipment-api.js").NativeStartingEquipmentPreview }
    | { type: "starting-equipment-preview-failed"; requestId: number; message: string }
    | { type: "sheet-edit-entered"; section?: string }
    | { type: "sheet-edit-exited" }
    | { type: "character-editor-section-selected"; section: string }
    | { type: "guided-builder-opened" }
    | { type: "guided-builder-closed" }
    | { type: "guided-builder-section-selected"; section: GuidedBuilderSection }
    | { type: "sheet-section-selected"; section: SheetSection }
    | { type: "harvesting-crafting-updated"; state: HarvestingCraftingUiState }
    | { type: "rerender" };

export function createInitialState(route: CharacterSheetRoute): CharacterSheetAppState {
    let screen: CharacterSheetScreen;
    switch (route.kind) {
        case "new":
            screen = { kind: "new-character", status: "ready" };
            break;
        case "character":
            screen = { kind: "loading" };
            break;
        case "invalid":
            screen = { kind: "invalid", route: route.route };
            break;
    }

    return {
        route,
        screen,
        builder: createInitialBuilderState(),
        routine: createInitialRoutineState(),
        presentation: createInitialPresentationState(),
        harvestingCrafting: createInitialHarvestingCraftingState(),
        activeSheetSection: "actions",
        sheetMode: "view",
        guidedBuilder: createInitialGuidedBuilderState(),
        renderRevision: 0
    };
}

/** Keeps UI transitions deterministic; server-side writes are performed by workflows. */
export function reduceAppState(
    state: CharacterSheetAppState,
    action: CharacterSheetAction
): CharacterSheetAppState {
    let screen = state.screen;
    let builder = reduceBuilderState(state.builder, action);
    let routine = reduceRoutineState(state.routine, action);
    let presentation = reducePresentationState(state.presentation, action);
    let harvestingCrafting = state.harvestingCrafting;
    let activeSheetSection = state.activeSheetSection;
    let sheetMode = state.sheetMode;
    let editorSection = state.editorSection;
    let guidedBuilder = state.guidedBuilder;

    switch (action.type) {
        case "character-loaded":
            builder = createInitialBuilderState();
            routine = createInitialRoutineState();
            presentation = createInitialPresentationState();
            harvestingCrafting = createInitialHarvestingCraftingState();
            activeSheetSection = "actions";
            sheetMode = "view";
            editorSection = undefined;
            guidedBuilder = createInitialGuidedBuilderState();
            if (action.character === null) {
                screen = { kind: "not-found" };
            } else if (action.character.lifecycle === "Archived") {
                screen = { kind: "archived", character: action.character };
            } else if (action.character.hasRichSheet) {
                screen = { kind: "rich-character", character: action.character };
            } else {
                screen = { kind: "basic-character", character: action.character };
            }
            break;
        case "load-failed":
            screen = { kind: "error", message: action.message };
            builder = createInitialBuilderState();
            routine = createInitialRoutineState();
            presentation = createInitialPresentationState();
            harvestingCrafting = createInitialHarvestingCraftingState();
            sheetMode = "view";
            guidedBuilder = createInitialGuidedBuilderState();
            break;
        case "new-submit-started":
            screen = { kind: "submitting", operation: "new-character" };
            break;
        case "new-submit-failed":
            screen = {
                kind: "new-character",
                status: "error",
                message: action.message,
                recoveryCharacterId: action.recoveryCharacterId
            };
            break;
        case "sheet-submit-started":
            screen = { kind: "submitting", operation: "initialize-sheet", character: action.character };
            break;

        case "builder-loaded":
            if (action.build.readOnly) {
                sheetMode = "view";
                guidedBuilder = createInitialGuidedBuilderState();
            }
            break;
        case "sheet-edit-entered":
            if (canEditStructuralConfiguration(screen, builder)) {
                sheetMode = "edit";
                editorSection = action.section;
                guidedBuilder = { ...guidedBuilder, open: false, returnSheetMode: "view" };
                builder = {
                    ...builder,
                    chooser: { kind: "closed" },
                    featChooser: { kind: "closed" }
                };
            }
            break;
        case "character-editor-section-selected":
            if (sheetMode === "edit" && canEditStructuralConfiguration(screen, builder)) {
                editorSection = action.section;
                builder = { ...builder, chooser: { kind: "closed" }, featChooser: { kind: "closed" } };
            }
            break;
        case "sheet-edit-exited":
            sheetMode = "view";
            editorSection = undefined;
            builder = {
                    ...builder,
                    chooser: { kind: "closed" },
                    featChooser: { kind: "closed" }
                };
            break;
        case "guided-builder-opened":
            if (canEditStructuralConfiguration(screen, builder)) {
                guidedBuilder = {
                    ...guidedBuilder,
                    open: true,
                    returnSheetMode: sheetMode
                };
                sheetMode = "view";
                builder = {
                    ...builder,
                    chooser: { kind: "closed" },
                    featChooser: { kind: "closed" }
                };
            }
            break;
        case "guided-builder-closed":
            if (guidedBuilder.open) {
                const returnSheetMode = guidedBuilder.returnSheetMode;
                guidedBuilder = {
                    ...guidedBuilder,
                    open: false,
                    returnSheetMode: "view"
                };
                sheetMode = canEditStructuralConfiguration(screen, builder)
                    ? returnSheetMode
                    : "view";
                builder = {
                    ...builder,
                    chooser: { kind: "closed" },
                    featChooser: { kind: "closed" }
                };
            }
            break;
        case "guided-builder-section-selected":
            if (guidedBuilder.open) {
                guidedBuilder = { ...guidedBuilder, activeSection: action.section };
                builder = {
                    ...builder,
                    chooser: { kind: "closed" },
                    featChooser: { kind: "closed" }
                };
            }
            break;
        case "sheet-section-selected":
            activeSheetSection = action.section;
            break;
        case "harvesting-crafting-updated":
            harvestingCrafting = action.state;
            break;
        case "rerender":
            break;

    }

    // Acknowledged structural changes invalidate the preceding guided
    // readiness snapshot immediately, even while reference resolution awaits
    // the next presentation request. Reject late responses to that snapshot.
    if (guidedBuilder.open && (action.type === "selection-saved" ||
        action.type === "ability-saved" || action.type === "advancement-level-saved" ||
        action.type === "feat-saved" ||
        (action.type === "builder-loaded" && state.builder.status === "ready"))) {
        presentation = {
            ...presentation, status: "loading", requestId: -1,
            mechanics: null, mechanicsStatus: undefined,
            mechanicsMessage: undefined, equipmentPreview: null,
            equipmentPreviewStatus: undefined, equipmentPreviewMessage: undefined
        };
    }

    return {
        ...state,
        screen,
        builder,
        routine,
        presentation,
        harvestingCrafting,
        activeSheetSection,
        sheetMode,
        editorSection,
        guidedBuilder,
        renderRevision: state.renderRevision + 1
    };
}

export function createInitialHarvestingCraftingState(): HarvestingCraftingUiState {
    return {
        open: false,
        mode: "harvesting",
        scopeCampaignId: null,
        catalogStatus: "idle",
        catalog: null,
        monsterQuery: "",
        monsterStatus: "idle",
        monsterResults: [],
        sourceKind: "creature-type",
        creatureType: "",
        creatureConceptKey: "",
        tableStatus: "idle",
        tableRequest: null,
        table: null,
        assessmentResult: null,
        carvingResult: null,
        sameActor: false,
        creatureSize: "",
        harvestOrder: [],
        harvestManualComponentName: "",
        harvestManualComponentDc: null,
        harvestManualComponentQuantity: null,
        helpers: [],
        campaignContextStatus: "idle",
        campaignCharacters: [],
        outcomeStatus: "idle",
        outcome: null,
        harvestInventoryStatus: "idle",
        harvestInventoryAwarded: false,
        craftingProcedure: "manufacturing",
        craftingCompetencyMode: "resolved",
        craftingCompetencyKey: "",
        craftingManualName: "",
        craftingManualContribution: null,
        craftingManualQualified: false,
        craftingHasQualifiedGuidance: false,
        craftingManufacturingAbilityMode: "character",
        craftingManufacturingAbilityKey: "",
        craftingManufacturingManualAbilityModifier: null,
        craftingCreatureType: "",
        craftingSpellcastingKey: "",
        craftingTargetDc: null,
        craftingOtherModifier: 0,
        craftingStatus: "idle",
        craftingResolution: null,
        craftingRolls: [],
        craftingSelectedRoll: null,
        craftingRollTie: false,
        craftingRecipeName: "",
        craftingOutputName: "",
        craftingOutputQuantity: 1,
        craftingRequiresManufacturing: true,
        craftingRequiresEnchanting: false,
        craftingManufacturingRequiredHours: null,
        craftingManufacturingCompletedHours: 0,
        craftingEnchantingRequiredHours: null,
        craftingEnchantingCompletedHours: 0,
        craftingMaterials: [],
        craftingManufacturingSucceeded: null,
        craftingEnchantingSucceeded: null,
        craftingCompletionStatus: "idle",
        craftingCompleted: false
    };
}

function createInitialGuidedBuilderState(): GuidedBuilderUiState {
    return {
        open: false,
        activeSection: "class",
        returnSheetMode: "view"
    };
}

function canEditStructuralConfiguration(
    screen: CharacterSheetScreen,
    builder: CharacterBuilderUiState
): boolean {
    return screen.kind === "rich-character"
        && screen.character.lifecycle !== "Archived"
        && builder.status === "ready"
        && builder.build !== null
        && !builder.build.readOnly;
}
