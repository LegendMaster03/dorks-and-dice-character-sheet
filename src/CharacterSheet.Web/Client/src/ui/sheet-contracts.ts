import type { NativeManualHealthInput } from "../character-state-api.js";
/**
 * Defines the callbacks handed to sheet rendering; mutation effects belong to workflows, not DOM
 * construction.
 */
import type {
    CharacterBuilderUiState,
    CharacterRoutineUiState
} from "../app-state.js";
import type { CharacterAbilityKey } from "../builder-api.js";
import type {
    CharacterConditionStateInput,
    CharacterInventoryItemOccurrenceStateInput,
    CharacterProfileInput,
    CharacterRecoveryRequestInput
} from "../character-state-api.js";
import type { ExperienceKind } from "../features/life-experiences/model.js";
import type { CharacterBuilderHandlers } from "./builder.js";
import type { GuidedBuilderSection, SheetSection } from "./sheet-model.js";
import type { HarvestingCraftingWorkflow } from "../features/harvesting/harvesting-workflow.js";
import type { AdvancementCandidateTarget } from "../features/advancement/advancement-workflow.js";

export interface StructuralCharacterHandlers extends CharacterBuilderHandlers {
    guidedAbilityDrafts?: import("../features/abilities/ability-stats.js").GuidedAbilityDrafts;
    setAdvancementLevel(occurrenceId: string, level: number): void;
    setBaseAbilityScore(abilityKey: CharacterAbilityKey, score: number): void;
    clearBaseAbilityScore(abilityKey: CharacterAbilityKey): void;
}

export interface PlayerAdvancementHandlers {
    open(): void;
    close(): void;
    backToSelection(): void;
    previewExistingProgression(occurrenceId: string): void;
    openCandidateChooser(target: AdvancementCandidateTarget): void;
    closeCandidateChooser(): void;
    searchCandidates(target: AdvancementCandidateTarget, query: string): void;
    selectCandidate(target: AdvancementCandidateTarget, conceptKey: string): void;
    reviewHitPointGain(hitDieValue: number): void;
    resolveChoice(choiceKey: string, value: string): void;
    apply(): void;
}

export interface RoutineCharacterHandlers {
    setInspiration(inspired: boolean): Promise<boolean>;
    setEncumbranceEnabled?(enabled: boolean): Promise<boolean>;
    setCurrencyBalance(currencyKey: string, amount: number): void;
    removeCurrencyBalance(currencyKey: string): void;
    setProfile(input: CharacterProfileInput): void;
    setAdvancementProgress(value: number | null): void;
    uploadArt(file: File): void;
    setPortrait(assetId: string): void;
    clearPortrait(): void;
    deleteArt(assetId: string): void;
    artContentUrl(assetId: string): string;
    adjustNativeHealth?(input: NativeManualHealthInput): Promise<boolean>;
    setCurrentHitPoints(currentHitPoints: number | null): void;
    setDeathSaves(successes: number, failures: number): void;
    addNote(content: string): void;
    updateNote(noteId: string, content: string): void;
    deleteNote(noteId: string): void;
    openInventoryChooser(): void;
    closeInventoryChooser(): void;
    searchInventory(query: string): void;
    addInventoryItem(conceptKey: string): void;
    addCustomInventoryItem(name: string, quantity: number): void;
    updateInventoryItem(
        occurrenceId: string,
        input: CharacterInventoryItemOccurrenceStateInput
    ): void;
    removeInventoryItem(occurrenceId: string): void;
    materializeStartingEquipment(): void;
    openConditionChooser(): void;
    closeConditionChooser(): void;
    searchConditions(query: string): void;
    addRuleCondition(conceptKey: string, input: CharacterConditionStateInput): void;
    addCustomCondition(customName: string, input: CharacterConditionStateInput): void;
    updateCondition(conditionId: string, input: CharacterConditionStateInput): void;
    removeCondition(conditionId: string): void;
    recover?(procedureKey: string): void;
    recordNativeHitDiceSetup?(declaration: import("../character-state-api.js").NativeHitDiceSetupDeclaration): Promise<boolean>;
    inspectNativeLongRest?(): Promise<import("../character-state-api.js").NativeShortRestAvailability>;
    recordNativeLongRest?(declaration: import("../character-state-api.js").NativeLongRestDeclaration): Promise<boolean>;
    inspectNativeShortRest?(): Promise<import("../character-state-api.js").NativeShortRestAvailability>;
    recordNativeShortRest?(declaration: import("../character-state-api.js").NativeShortRestDeclaration): Promise<boolean>;
    continueRecovery?(input: CharacterRecoveryRequestInput): void;
    cancelRecovery?(): void;
}

export interface RulesInputCharacterHandlers {
    setChoice(choiceKey: string, value: string): void;
    clearChoice(choiceKey: string): void;
    setDefenseContribution?(key: string, value: number): void;
    clearDefenseContribution?(key: string): void;
    setResource(resourceKey: string, currentValue: number): void;
    spendResource(resourceKey: string, amount: number): void;
    recoverResource(resourceKey: string, rest: "short-rest" | "long-rest"): void;
    setCompetencyRank(competencyKey: string, ranks: number): void;
    clearCompetencyRank(competencyKey: string): void;
    setHitPointGain(
        advancementOccurrenceId: string,
        classLevel: number,
        hitDieValue: number
    ): void;
    clearHitPointGain(
        advancementOccurrenceId: string,
        classLevel: number
    ): void;
}

export interface KnownSpellCharacterHandlers {
    castingCharacterId?: string;
    loadVoluntaryMagicEnds?(): Promise<import("../character-state-api.js").NativeMagicVoluntaryEndResponse>;
    endVoluntaryMagic?(intent: import("../character-state-api.js").NativeMagicVoluntaryEndRequest): Promise<boolean>;
    castVerified?(intent: import("../character-state-api.js").NativeCastingRequest): Promise<import("../character-state-api.js").NativeCastingResponse | null>;
    loadVerifiedAccess?(): Promise<import("../character-state-api.js").NativeMagicAccessResponse>;
    recordTableSpellPayment?(intent: import("../character-state-api.js").NativeTableSpellPaymentRequest): Promise<boolean>;
    recordTableOrdinaryRest?(intent: import("../character-state-api.js").NativeTableOrdinaryRestRequest): Promise<boolean>;
    acquireVerified?(intent: import("../character-state-api.js").NativeSpellAcquisitionRequest): Promise<boolean>;
}

export interface FeatCharacterHandlers {
    earned?: import("../features/features/earned-feats.js").EarnedFeatHandlers;
    openChooser(): void;
    closeChooser(): void;
    search(query: string): void;
    add(conceptKey: string): void;
    remove(occurrenceId: string): void;
}

export interface CharacterSheetHandlers {
    resolveOrdinaryCheckMode?: import("../features/checks/ordinary-checks.js").ResolveOrdinaryCheckMode;
    resolveTaskCheck?: import("../features/checks/ordinary-checks.js").ResolveTaskCheck;
    resolveMagicRoll?: import("../features/checks/ordinary-checks.js").ResolveMagicRoll;
    renderInnateLedger?(profiles: readonly import("./character-mechanics.js").SpellcastingProfileView[], readOnly: boolean, usageTargets?: ReadonlyMap<string, HTMLElement>): HTMLElement;
    renderLifeExperiences?(mode?: "equipment"): HTMLElement;
    establishmentReview?: import("../features/guided/establishment-review.js").EstablishmentReview;
    refreshEstablishmentReview?(): void;
    renderExperiencePicker?(kind: ExperienceKind): HTMLElement;
    upbringingLabel?(id: string): string | undefined;
    structural: StructuralCharacterHandlers;
    feats: FeatCharacterHandlers;
    spells: KnownSpellCharacterHandlers;
    rules: RulesInputCharacterHandlers;
    routine: RoutineCharacterHandlers;
    harvestingCrafting?: HarvestingCraftingWorkflow;
    selectSection(section: SheetSection): void;
    editorSection?: string;
    editorRefresh?: {
        mechanics: import("./character-mechanics.js").CharacterMechanicsView | null;
        advancement: import("./character-advancement.js").CharacterAdvancementView | null;
    };
    selectEditorSection?(section: string): void;
    enterEditMode(): void;
    leaveEditMode(): void;
    openGuidedBuilder(section?: GuidedBuilderSection): void;
    closeGuidedBuilder(): void;
    selectGuidedBuilderSection(section: GuidedBuilderSection): void;
}

export type CharacterSheetBuilderState = CharacterBuilderUiState;
export type CharacterSheetRoutineState = CharacterRoutineUiState;
