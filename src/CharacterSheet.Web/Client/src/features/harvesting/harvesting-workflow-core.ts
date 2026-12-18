/**
 * Orchestrates the harvesting and crafting workspace. Rules Core resolves tables and checks; only
 * explicitly accepted results are written to character inventory.
 */
import type {
    HarvestingCraftingMode,
    HarvestingCraftingUiState,
    HarvestingHelperUiState
} from "../../app-state.js";
import type { HostEnvironment } from "../../host-environment.js";
import type { CharacterSheetApplication } from "../../render-lifecycle.js";
import {
    loadHarvestingRules,
    resolveHarvestingOutcome,
    resolveHarvestingTable,
    type HarvestingComponentEditInput,
    type HarvestingResolvedTableResponse,
    type HarvestingRulesCatalogResponse,
    type HarvestingTableResolutionInput
} from "../../rules-core-api.js";
import { requestErrorMessage } from "../../core/application/request-error.js";
import { loadNativeRuleset, searchNativeOptions } from "../../rules-core-native-api.js";
import {
    resolveCharacterEnchanting,
    resolveCharacterManufacturing,
    type CraftingCompetencyInput
} from "../../crafting-api.js";
import { applyInventoryTransaction } from "../../character-state-api.js";
import { readHarvestAward, storeHarvestAward, clearCompletedHarvestAward, type HarvestAwardRecord } from "./harvesting-award-receipt.js";
import { loadCharacterPresentation } from "../../character-presentation-api.js";
import type { CharacterMechanicsView } from "../../ui/character-mechanics.js";
import { loadHostedCampaignContext } from "../../campaign-context-api.js";
import type { RoutineStateWorkflow } from "../../core/application/routine-state-workflow.js";
import type { PresentationWorkflow } from "../../core/application/presentation-workflow.js";
import {
    normalizeD20RollMode,
    rollD20
} from "../../dice/roll-selection.js";

// Read the exact resolved native Skill identity and proficiency status. In
// particular, "not proficient" is not a positive proficiency grant.
export function resolveHarvestingHelperTraining(
    mechanics: CharacterMechanicsView | null | undefined,
    skillKey: string | undefined
): { proficiencyBonus: number; isProficient: boolean } | null {
    if (!skillKey?.startsWith("skill.")) return null;
    const skill = mechanics?.competencies?.entries.find(value => value.key === skillKey);
    const training = skill?.training?.trim().toLowerCase();
    if (training !== "proficient" && training !== "not proficient") return null;
    const proficiency = mechanics?.combatFundamentals?.find(value =>
        value.key === "proficiency.standard" || value.key === "proficiency-bonus"
        || value.label.trim().toLowerCase() === "proficiency bonus");
    const raw = proficiency?.effectiveValue;
    const normalized = typeof raw === "string" ? raw.trim().replace(/^\+/, "") : raw;
    const bonus = typeof normalized === "number" ? normalized
        : typeof normalized === "string" && /^\d+$/.test(normalized) ? Number(normalized) : NaN;
    if (!Number.isInteger(bonus) || bonus < 0 || bonus > 1000) return null;
    return { proficiencyBonus: bonus, isProficient: training === "proficient" };
}

export function isHarvestingHelperCurrent(
    helper: HarvestingHelperUiState,
    skillKey: string
): boolean {
    return helper.source !== "campaign-character" ||
        (helper.resolutionStatus === "ready" && helper.resolvedSkillKey === skillKey);
}

export interface HarvestingCraftingWorkflow {
    open(): void;
    close(): void;
    setMode(mode: HarvestingCraftingMode): void;
    setScope(campaignId: string | null): void;
    setSourceKind(kind: "creature-type" | "monster"): void;
    setCreatureType(creatureType: string): void;
    searchMonsters(query: string): Promise<void>;
    selectMonster(conceptKey: string): void;
    setCreatureProgression(presetId: string | null, level: number | null): Promise<void>;
    resolveTable(): Promise<void>;
    setHarvestManualComponentName(value: string): void;
    setHarvestManualComponentDc(value: number | null): void;
    setHarvestManualComponentQuantity(value: number | null): void;
    editHarvestComponent(key: string, componentDc: number, quantity: number | null): Promise<void>;
    removeHarvestComponent(key: string): Promise<void>;
    addHarvestComponent(): Promise<void>;
    resetHarvestEdits(): Promise<void>;
    setAssessmentResult(value: number | null): void;
    setCarvingResult(value: number | null): void;
    setSameActor(value: boolean): void;
    setCreatureSize(value: string): void;
    addHelper(): void;
    updateHelper(index: number, helper: HarvestingHelperUiState): void;
    setHelperCharacter(index: number, characterId: string | null): Promise<void>;
    removeHelper(index: number): void;
    moveComponent(key: string, direction: -1 | 1): void;
    evaluate(): Promise<void>;
    awardHarvest(characterId: string): Promise<void>;
    retryHarvestAward(characterId: string): Promise<void>;
    beginNewHarvest(characterId: string): void;
    setCraftingProcedure(value: "manufacturing" | "enchanting"): void;
    setCraftingCompetencyMode(value: "resolved" | "manual"): void;
    setCraftingCompetencyKey(value: string): void;
    setCraftingManualName(value: string): void;
    setCraftingManualContribution(value: number | null): void;
    setCraftingManualQualified(value: boolean): void;
    setCraftingHasQualifiedGuidance(value: boolean): void;
    setCraftingManufacturingAbilityMode(value: "character" | "manual"): void;
    setCraftingManufacturingAbilityKey(value: string): void;
    setCraftingManufacturingManualAbilityModifier(value: number | null): void;
    setCraftingCreatureType(value: string): void;
    setCraftingSpellcastingKey(value: string): void;
    setCraftingTargetDc(value: number | null): void;
    setCraftingOtherModifier(value: number): void;
    prepareCrafting(characterId: string): Promise<void>;
    setCraftingSelectedRoll(value: number | null): void;
    submitCraftingRoll(characterId: string): Promise<void>;
    rollCrafting(characterId: string): Promise<void>;
    chooseCraftingRoll(characterId: string, value: number): Promise<void>;
    setCraftingRecipeName(value: string): void;
    setCraftingOutputName(value: string): void;
    setCraftingOutputQuantity(value: number): void;
    setCraftingRequiresManufacturing(value: boolean): void;
    setCraftingRequiresEnchanting(value: boolean): void;
    setCraftingManufacturingRequiredHours(value: number | null): void;
    setCraftingManufacturingCompletedHours(value: number): void;
    setCraftingEnchantingRequiredHours(value: number | null): void;
    setCraftingEnchantingCompletedHours(value: number): void;
    addCraftingMaterial(occurrenceId: string): void;
    updateCraftingMaterial(index: number, quantity: number): void;
    removeCraftingMaterial(index: number): void;
    completeCrafting(characterId: string): Promise<void>;
}

export function createHarvestingCraftingWorkflow(
    application: CharacterSheetApplication,
    routine: RoutineStateWorkflow,
    presentation: PresentationWorkflow,
    environment: HostEnvironment
): HarvestingCraftingWorkflow {
    let tableRequestVersion = 0;

    function update(
        transform: (state: HarvestingCraftingUiState) => HarvestingCraftingUiState
    ): void {
        const current = application.getState().harvestingCrafting;
        application.dispatch({
            type: "harvesting-crafting-updated",
            state: transform(current)
        });
    }

    function clearResolution(
        state: HarvestingCraftingUiState
    ): HarvestingCraftingUiState {
        tableRequestVersion++;
        return {
            ...state,
            tableStatus: "idle",
            tableRequest: null,
            table: null,
            harvestOrder: [],
            outcomeStatus: "idle",
            outcome: null,
            harvestInventoryStatus: "idle",
            harvestInventoryAwarded: false,
            message: undefined
        };
    }

    const awardsInFlight = new Set<string>();

    function loadHarvestAward(characterId: string): HarvestAwardRecord | null {
        try {
            const record = readHarvestAward(window.localStorage, characterId);
            update(state => ({ ...state, harvestAwardRecord: record ?? undefined, harvestAwardRecordError: undefined }));
            return record;
        } catch (error) {
            update(state => ({ ...state, harvestAwardRecordError: requestErrorMessage(error), harvestInventoryStatus: "error" }));
            throw error;
        }
    }

    // An outcome preview never changes inventory. Awarding requires a reviewed,
    // current outcome and a successful character inventory transaction.
    async function awardHarvest(characterId: string): Promise<void> {
        const state = application.getState().harvestingCrafting;
        if (state.harvestInventoryAwarded || state.outcomeStatus === "loading"
            || state.harvestInventoryStatus === "loading" || awardsInFlight.has(characterId)) return;
        if (state.outcome === null) {
            // Draft edits deliberately preserve the clicked DOM control. Its
            // previous award button may still be visible after inputs invalidate
            // the outcome. Recalculate, then require review before any mutation.
            await evaluate();
            if (application.getState().harvestingCrafting.outcome !== null)
                update(current => ({
                    ...current,
                    message: "Harvest inputs changed. Review the updated result before adding components to Inventory."
                }));
            return;
        }

        const awarded = state.outcome.components.filter(component => component.awarded);
        if (awarded.length === 0) {
            update(current => ({
                ...current,
                harvestInventoryStatus: "error",
                message: "No harvested components are available to add to Inventory."
            }));
            return;
        }
        if (awarded.some(component => component.quantity === null
            || !Number.isInteger(component.quantity) || component.quantity <= 0)) {
            update(current => ({
                ...current,
                harvestInventoryStatus: "error",
                message: "Set a quantity for every harvested component before adding the harvest to Inventory."
            }));
            return;
        }

        // Store before issuing the request. An uncertain result must be retried
        // with the exact original payload and operation ID, not the current draft.
        let record: HarvestAwardRecord;
        try {
            if (loadHarvestAward(characterId) !== null) return;
            record = {
                operationId: window.crypto.randomUUID(),
                additions: awarded.map(component => ({
                    customName: component.displayName,
                    quantity: component.quantity!
                })),
                status: "pending"
            };
            storeHarvestAward(window.localStorage, characterId, record);
        } catch (error) {
            update(current => ({
                ...current,
                harvestInventoryStatus: "error",
                harvestAwardRecordError: requestErrorMessage(error)
            }));
            return;
        }
        await submitHarvestAward(characterId, record);
    }

    async function submitHarvestAward(characterId: string, record: HarvestAwardRecord): Promise<void> {
        if (record.status !== "pending" || awardsInFlight.has(characterId)) return;
        awardsInFlight.add(characterId);
        try {
            update(current => ({
                ...current,
                harvestAwardRecord: record,
                harvestInventoryStatus: "loading",
                message: undefined
            }));
            const changed = await routine.mutate(
                "inventory-add",
                () => applyInventoryTransaction(environment, characterId, {
                    operationId: record.operationId,
                    additions: record.additions
                }),
                undefined,
                { render: false });
            if (!changed) {
                update(current => ({
                    ...current,
                    harvestInventoryStatus: "error",
                    message: routine.current().mutationError
                        ?? "Inventory award was not confirmed. Retry the saved award rather than starting another."
                }));
                return;
            }

            // The server acknowledged this exact receipt. Keep a completion
            // marker through reload until a new attempt is explicitly started.
            const completed: HarvestAwardRecord = { ...record, status: "completed" };
            try {
                storeHarvestAward(window.localStorage, characterId, completed);
            } catch (error) {
                // The saved pending record is still safe to replay. Do not
                // advertise a new attempt while the acknowledgement is unsaved.
                update(current => ({
                    ...current,
                    harvestInventoryStatus: "error",
                    message: "Inventory was updated, but the local acknowledgement could not be saved. Retry the same award to confirm it."
                }));
                await presentation.load(characterId);
                return;
            }
            update(current => ({
                ...current,
                harvestAwardRecord: completed,
                harvestInventoryStatus: "ready",
                harvestInventoryAwarded: true,
                message: `Added ${record.additions.length} harvested component type${record.additions.length === 1 ? "" : "s"} to Inventory.`
            }));
            await presentation.load(characterId);
        } finally {
            awardsInFlight.delete(characterId);
        }
    }

    async function retryHarvestAward(characterId: string): Promise<void> {
        if (awardsInFlight.has(characterId)) return;
        let record: HarvestAwardRecord | null;
        try { record = loadHarvestAward(characterId); }
        catch { return; }
        if (record?.status === "pending") await submitHarvestAward(characterId, record);
    }

    function beginNewHarvest(characterId: string): void {
        if (awardsInFlight.has(characterId)) return;
        try {
            clearCompletedHarvestAward(window.localStorage, characterId);
            update(state => ({
                ...state,
                harvestAwardRecord: undefined,
                harvestAwardRecordError: undefined,
                harvestInventoryStatus: "idle",
                harvestInventoryAwarded: false,
                assessmentResult: null,
                carvingResult: null,
                outcome: null,
                outcomeStatus: "idle",
                message: undefined
            }));
        } catch (error) {
            update(state => ({ ...state, harvestAwardRecordError: requestErrorMessage(error) }));
        }
    }

    function clearCraftingResult(
        state: HarvestingCraftingUiState
    ): HarvestingCraftingUiState {
        return {
            ...state,
            craftingStatus: "idle",
            craftingResolution: null,
            craftingRolls: [],
            craftingSelectedRoll: null,
            craftingRollTie: false,
            message: undefined
        };
    }

    // Changing a stage's inputs invalidates its previous success without
    // discarding the result of the other, independently completed stage.
    function invalidateCurrentCraftingStage(
        state: HarvestingCraftingUiState
    ): HarvestingCraftingUiState {
        return {
            ...state,
            craftingManufacturingSucceeded: state.craftingProcedure === "manufacturing"
                ? null
                : state.craftingManufacturingSucceeded,
            craftingEnchantingSucceeded: state.craftingProcedure === "enchanting"
                ? null
                : state.craftingEnchantingSucceeded,
            craftingCompletionStatus: "idle",
            craftingCompleted: false
        };
    }

    function resetCraftingCompletion(
        state: HarvestingCraftingUiState
    ): HarvestingCraftingUiState {
        return {
            ...state,
            craftingCompletionStatus: "idle",
            craftingCompleted: false
        };
    }

    function craftingCompetency(
        state: HarvestingCraftingUiState
    ): CraftingCompetencyInput | null {
        if (state.craftingCompetencyMode === "manual") {
            const displayName = state.craftingManualName.trim();
            if (displayName.length === 0 || state.craftingManualContribution === null) {
                return null;
            }
            return {
                manual: {
                    displayName,
                    contribution: state.craftingManualContribution,
                    isQualified: state.craftingManualQualified
                }
            };
        }

        const key = state.craftingCompetencyKey.trim();
        return key.length === 0 ? null : { competencyKey: key };
    }

    // Request the authoritative check for the current crafting inputs rather
    // than duplicating ability and competency calculations in the client.
    async function resolveCrafting(
        characterId: string,
        d20Roll: number | null
    ): Promise<void> {
        const state = application.getState().harvestingCrafting;
        const competency = craftingCompetency(state);
        if (state.craftingProcedure === "manufacturing" && competency === null) {
            update(current => ({
                ...current,
                craftingStatus: "error",
                message: state.craftingCompetencyMode === "manual"
                    ? "Enter a manual competency name and modifier."
                    : "Choose a universal competency or use manual entry."
            }));
            return;
        }
        if (state.craftingProcedure === "manufacturing"
            && state.craftingManufacturingAbilityMode === "character"
            && state.craftingManufacturingAbilityKey.trim().length === 0) {
            update(current => ({
                ...current,
                craftingStatus: "error",
                message: "Choose the Ability required by the Manufacturing tool/product, or use a manual Ability modifier."
            }));
            return;
        }
        if (state.craftingProcedure === "manufacturing"
            && state.craftingManufacturingAbilityMode === "manual"
            && state.craftingManufacturingManualAbilityModifier === null) {
            update(current => ({
                ...current,
                craftingStatus: "error",
                message: "Enter the manual Ability modifier required for this Manufacturing check."
            }));
            return;
        }
        if (state.craftingProcedure === "enchanting"
            && competency === null
            && state.craftingCreatureType.trim().length === 0) {
            update(current => ({
                ...current,
                craftingStatus: "error",
                message: "Choose a creature type, a universal competency, or manual entry for Enchanting."
            }));
            return;
        }

        update(current => ({
            ...current,
            craftingStatus: "loading",
            craftingResolution: d20Roll === null ? null : current.craftingResolution,
            message: undefined
        }));
        try {
            const common = {
                campaignId: state.scopeCampaignId,
                d20Roll,
                otherModifier: state.craftingOtherModifier,
                targetDc: state.craftingTargetDc
            };
            const resolution = state.craftingProcedure === "manufacturing"
                ? await resolveCharacterManufacturing(
                    environment,
                    characterId,
                    {
                        ...common,
                        competency: competency!,
                        hasQualifiedGuidance: state.craftingHasQualifiedGuidance,
                        abilityKey: state.craftingManufacturingAbilityMode === "character"
                            ? state.craftingManufacturingAbilityKey.trim()
                            : null,
                        manualAbilityModifier: state.craftingManufacturingAbilityMode === "manual"
                            ? state.craftingManufacturingManualAbilityModifier
                            : null
                    })
                : await resolveCharacterEnchanting(
                    environment,
                    characterId,
                    {
                        ...common,
                        creatureType: competency === null
                            ? state.craftingCreatureType.trim()
                            : null,
                        competency,
                        spellcastingKey: state.craftingSpellcastingKey.trim().length > 0
                            ? state.craftingSpellcastingKey.trim()
                            : null
                    });

            update(current => ({
                ...current,
                craftingStatus: "ready",
                craftingResolution: resolution,
                craftingSelectedRoll: d20Roll,
                craftingManufacturingSucceeded:
                    state.craftingProcedure === "manufacturing"
                        && d20Roll !== null
                        && resolution.outcome !== "pending"
                        ? resolution.producesFunctionalOutput
                        : current.craftingManufacturingSucceeded,
                craftingEnchantingSucceeded:
                    state.craftingProcedure === "enchanting"
                        && d20Roll !== null
                        && resolution.outcome !== "pending"
                        ? resolution.producesFunctionalOutput
                        : current.craftingEnchantingSucceeded,
                craftingCompletionStatus: d20Roll !== null
                    ? "idle"
                    : current.craftingCompletionStatus,
                craftingCompleted: d20Roll !== null
                    ? false
                    : current.craftingCompleted,
                message: undefined
            }));
        } catch (error) {
            update(current => ({
                ...current,
                craftingStatus: "error",
                message: requestErrorMessage(error)
            }));
        }
    }

    async function rollCrafting(characterId: string): Promise<void> {
        let state = application.getState().harvestingCrafting;
        if (state.craftingResolution === null || state.craftingResolution.d20Roll !== null) {
            await resolveCrafting(characterId, null);
            state = application.getState().harvestingCrafting;
        }
        if (state.craftingResolution === null) return;

        const selection = rollD20(normalizeD20RollMode(state.craftingResolution.rollMode));
        update(current => ({
            ...current,
            craftingRolls: [...selection.rolls],
            craftingSelectedRoll: selection.selected,
            craftingRollTie: false,
            message: selection.cancelledPairs?.length
                ? "Emphasis cancelled and rerolled: " + selection.cancelledPairs.map(pair => pair.join(" + ")).join("; ")
                : undefined
        }));
        await resolveCrafting(characterId, selection.selected);
    }

    function inferredCampaignScope(): string | null {
        const screen = application.getState().screen;
        if (screen.kind !== "rich-character" && screen.kind !== "archived") {
            return null;
        }

        const campaignIds = screen.character.campaignIds;
        if (campaignIds.length === 0) return null;

        const current = application.getState().harvestingCrafting.scopeCampaignId;
        return current !== null && campaignIds.includes(current)
            ? current
            : campaignIds[0] ?? null;
    }

    function typeTable(
        catalog: HarvestingRulesCatalogResponse,
        creatureType: string
    ): HarvestingResolvedTableResponse | null {
        const definition = catalog.creatureTypes.find(value => value.key === creatureType);
        if (definition === undefined) return null;
        return {
            source: catalog.source,
            creatureType: definition.key,
            creatureTypeDisplayName: definition.displayName,
            skillKey: definition.skillKey,
            skillDisplayName: definition.skillDisplayName,
            components: definition.defaultComponents.map(component => ({ ...component })),
            creatureConceptKey: null,
            creatureDisplayName: null,
            creatureSize: null,
            creatureOverridesApplied: false,
            manualEditsApplied: false
        };
    }

    function selectCreatureType(
        state: HarvestingCraftingUiState,
        creatureType: string
    ): HarvestingCraftingUiState {
        const table = state.catalog === null
            ? null
            : typeTable(state.catalog, creatureType);
        return {
            ...clearResolution(state),
            creatureType,
            tableStatus: table === null ? "idle" : "ready",
            tableRequest: table === null ? null : { creatureType },
            table,
            harvestOrder: table?.components.map(component => component.key) ?? []
        };
    }

    async function ensureCatalog(): Promise<void> {
        const current = application.getState().harvestingCrafting;
        if (current.catalogStatus === "loading" || current.catalogStatus === "ready") return;

        update(state => ({ ...state, catalogStatus: "loading", message: undefined }));
        try {
            const catalog = await loadHarvestingRules(environment);
            update(state => {
                const creatureType = state.creatureType.length > 0
                    ? state.creatureType
                    : (catalog.creatureTypes[0]?.key ?? "");
                const table = state.sourceKind === "creature-type"
                    ? typeTable(catalog, creatureType)
                    : null;
                return {
                    ...state,
                    catalogStatus: "ready",
                    catalog,
                    creatureType,
                    craftingCreatureType: state.craftingCreatureType,
                    tableStatus: table === null ? state.tableStatus : "ready",
                    tableRequest: table === null ? state.tableRequest : { creatureType },
                    table: table ?? state.table,
                    harvestOrder: table?.components.map(component => component.key)
                        ?? state.harvestOrder,
                    message: undefined
                };
            });
        } catch (error) {
            update(state => ({
                ...state,
                catalogStatus: "error",
                message: requestErrorMessage(error)
            }));
        }
    }

    // Helper identities come from the selected campaign context. Failure to
    // fetch the roster leaves manual helper entry available.
    // Campaign membership selects the roster, not a campaign-specific rules override.
    // Native harvesting always uses the authoritative first-party procedure.
    async function ensureCampaignContext(campaignId: string | null): Promise<void> {
        if (campaignId === null) {
            update(state => state.scopeCampaignId !== campaignId ? state : ({
                ...state,
                campaignContextStatus: "idle",
                campaignCharacters: []
            }));
            return;
        }

        update(state => state.scopeCampaignId !== campaignId ? state : ({
            ...state,
            campaignContextStatus: "loading",
            campaignCharacters: []
        }));
        try {
            const context = await loadHostedCampaignContext(environment, campaignId);
            update(state => state.scopeCampaignId !== campaignId ? state : ({
                ...state,
                campaignContextStatus: "ready",
                campaignCharacters: context.characters.map(character => ({
                    characterId: character.characterId,
                    name: character.name
                })),
                message: undefined
            }));
        } catch (error) {
            update(state => state.scopeCampaignId !== campaignId ? state : ({
                ...state,
                campaignContextStatus: "error",
                campaignCharacters: [],
                message: `Campaign helper roster could not be loaded. Manual helper entry remains available. ${requestErrorMessage(error)}`
            }));
        }
    }

    // Resolve the helper's displayed training and proficiency from that
    // character's presentation rather than assuming all helpers are alike.
    async function setHelperCharacter(
        index: number,
        characterId: string | null
    ): Promise<void> {
        const state = application.getState().harvestingCrafting;
        if (index < 0 || index >= state.helpers.length) return;

        if (characterId === null || characterId.trim().length === 0) {
            update(current => {
                const helpers = [...current.helpers];
                helpers[index] = {
                    ...helpers[index]!,
                    characterId: null,
                    displayName: null,
                    source: "manual",
                    resolvedSkillKey: undefined,
                    proficiencyBonus: 0,
                    isProficient: false,
                    resolutionStatus: "idle"
                };
                return {
                    ...current,
                    helpers,
                    outcomeStatus: "idle",
                    outcome: null,
                    message: undefined
                };
            });
            return;
        }

        const normalized = characterId.trim();
        const skillKey = state.table?.skillKey;
        const campaignId = state.scopeCampaignId;
        const selected = state.campaignCharacters.find(
            character => character.characterId === normalized);
        if (!campaignId || !selected || !skillKey) {
            update(current => ({ ...current, message: "Choose a character from the current campaign roster and resolve the Harvesting table." }));
            return;
        }
        update(current => {
            const helpers = [...current.helpers];
            helpers[index] = {
                ...helpers[index]!,
                characterId: normalized,
                displayName: selected?.name ?? "Campaign Character",
                source: "campaign-character",
                resolvedSkillKey: undefined,
                proficiencyBonus: 0,
                isProficient: false,
                resolutionStatus: "loading"
            };
            return { ...current, helpers, outcomeStatus: "idle", outcome: null };
        });

        const pending = application.getState().harvestingCrafting.helpers[index];
        const matches = (current: HarvestingCraftingUiState) =>
            current.helpers[index] === pending && current.table?.skillKey === skillKey &&
            current.scopeCampaignId === campaignId;

        try {
            const presentation = await loadCharacterPresentation(environment, normalized);
            const training = resolveHarvestingHelperTraining(presentation.mechanics, skillKey);
            if (training === null) {
                update(current => {
                    if (!matches(current)) return current;
                    const helpers = [...current.helpers];
                    helpers[index] = {
                        ...helpers[index]!,
                        resolutionStatus: "error"
                    };
                    return {
                        ...current,
                        helpers,
                        message: "The selected campaign Character does not expose enough resolved helper mechanics. Select manual helper entry to enter values."
                    };
                });
                return;
            }

            update(current => {
                if (!matches(current)) return current;
                const helpers = [...current.helpers];
                helpers[index] = {
                    ...helpers[index]!,
                    ...training,
                    resolvedSkillKey: skillKey,
                    resolutionStatus: "ready"
                };
                return {
                    ...current,
                    helpers,
                    outcomeStatus: "idle",
                    outcome: null,
                    message: undefined
                };
            });
        } catch (error) {
            update(current => {
                if (!matches(current)) return current;
                const helpers = [...current.helpers];
                helpers[index] = {
                    ...helpers[index]!,
                    resolutionStatus: "error"
                };
                return {
                    ...current,
                    helpers,
                    message: `The selected campaign Character could not be resolved. Manual helper entry remains available. ${requestErrorMessage(error)}`
                };
            });
        }
    }

    async function searchMonsters(query: string): Promise<void> {
        const normalized = query.trim();
        update(state => ({
            ...state,
            monsterQuery: normalized,
            monsterStatus: "loading",
            message: undefined
        }));
        try {
            const metadata = await loadNativeRuleset(environment);
            const catalog = await searchNativeOptions(environment, metadata, "monster", normalized, 100);
            update(state => ({
                ...state,
                monsterStatus: "ready",
                monsterResults: catalog.options,
                message: undefined
            }));
        } catch (error) {
            update(state => ({
                ...state,
                monsterStatus: "error",
                message: requestErrorMessage(error)
            }));
        }
    }

    async function resolveTable(): Promise<void> {
        const state = application.getState().harvestingCrafting;
        const request = state.sourceKind === "monster"
            ? {
                creatureConceptKey: state.creatureConceptKey.trim()
            }
            : {
                creatureType: state.creatureType.trim()
            };
        const selected = state.sourceKind === "monster"
            ? request.creatureConceptKey
            : request.creatureType;
        if (selected === undefined || selected.length === 0) {
            update(current => ({
                ...current,
                tableStatus: "error",
                message: state.sourceKind === "monster"
                    ? "Choose a creature before resolving its Harvesting table."
                    : "Choose a creature type before resolving its Harvesting table."
            }));
            return;
        }

        const version = ++tableRequestVersion;
        update(current => ({
            ...current,
            tableStatus: "loading",
            table: null,
            tableRequest: null,
            harvestOrder: [],
            outcomeStatus: "idle",
            outcome: null,
            harvestInventoryStatus: "idle",
            harvestInventoryAwarded: false,
            message: undefined
        }));
        try {
            const table = await resolveHarvestingTable(
                environment,
                request);
            if (version !== tableRequestVersion) return;
            update(current => ({
                ...current,
                tableStatus: "ready",
                tableRequest: request,
                table,
                creatureSize: table.creatureSize ?? current.creatureSize,
                harvestOrder: table.components.map(component => component.key),
                outcomeStatus: "idle",
                outcome: null,
                message: undefined
            }));
        } catch (error) {
            if (version !== tableRequestVersion) return;
            update(current => ({
                ...current,
                tableStatus: "error",
                message: requestErrorMessage(error)
            }));
        }
    }

    // Re-resolving edited tables preserves the order of surviving components
    // and appends new components without resurrecting removed identities.
    async function applyHarvestTableRequest(
        request: HarvestingTableResolutionInput,
        clearDraft = false
    ): Promise<void> {
        const state = application.getState().harvestingCrafting;
        const previousOrder = state.harvestOrder;
        const version = ++tableRequestVersion;
        update(current => ({
            ...current,
            tableStatus: "loading",
            outcomeStatus: "idle",
            outcome: null,
            harvestInventoryStatus: "idle",
            harvestInventoryAwarded: false,
            message: undefined
        }));
        try {
            const table = await resolveHarvestingTable(
                environment,
                request);
            if (version !== tableRequestVersion) return;
            const availableKeys = new Set(table.components.map(component => component.key));
            const retainedOrder = previousOrder.filter(key => availableKeys.has(key));
            const retainedKeys = new Set(retainedOrder);
            const harvestOrder = [
                ...retainedOrder,
                ...table.components
                    .map(component => component.key)
                    .filter(key => !retainedKeys.has(key))
            ];
            update(current => ({
                ...current,
                tableStatus: "ready",
                tableRequest: request,
                table,
                creatureSize: current.creatureSize === (state.table?.creatureSize ?? "")
                    ? table.creatureSize ?? current.creatureSize : current.creatureSize,
                harvestOrder,
                harvestManualComponentName: clearDraft ? "" : current.harvestManualComponentName,
                harvestManualComponentDc: clearDraft ? null : current.harvestManualComponentDc,
                harvestManualComponentQuantity: clearDraft ? null : current.harvestManualComponentQuantity,
                message: undefined
            }));
        } catch (error) {
            if (version !== tableRequestVersion) return;
            update(current => ({
                ...current,
                tableStatus: "error",
                message: requestErrorMessage(error)
            }));
        }
    }

    function nextHarvestEdits(
        state: HarvestingCraftingUiState,
        key: string,
        edit: HarvestingComponentEditInput | null,
        remove: boolean
    ): HarvestingTableResolutionInput["manualEdits"] {
        const previous = state.tableRequest?.manualEdits;
        const removals = new Set(previous?.removeComponentKeys ?? []);
        const upserts = (previous?.upsertComponents ?? [])
            .filter(value => value.key !== key);

        if (remove) {
            removals.add(key);
        } else {
            removals.delete(key);
            if (edit !== null) upserts.push(edit);
        }

        return {
            removeComponentKeys: [...removals],
            upsertComponents: upserts
        };
    }

    async function editHarvestComponent(
        key: string,
        componentDc: number,
        quantity: number | null
    ): Promise<void> {
        const state = application.getState().harvestingCrafting;
        const request = state.tableRequest;
        const component = state.table?.components.find(value => value.key === key);
        if (request === null || component === undefined) return;
        if (!Number.isInteger(componentDc) || componentDc <= 0
            || (quantity !== null && (!Number.isInteger(quantity) || quantity <= 0))) {
            update(current => ({
                ...current,
                message: "Component DC and quantity must be positive whole numbers."
            }));
            return;
        }

        await applyHarvestTableRequest({
            ...request,
            manualEdits: nextHarvestEdits(
                state,
                key,
                {
                    key,
                    displayName: component.displayName,
                    componentDc,
                    quantity
                },
                false)
        });
    }

    async function removeHarvestComponent(key: string): Promise<void> {
        const state = application.getState().harvestingCrafting;
        if (state.tableRequest === null) return;
        await applyHarvestTableRequest({
            ...state.tableRequest,
            manualEdits: nextHarvestEdits(state, key, null, true)
        });
    }

    async function addHarvestComponent(): Promise<void> {
        const state = application.getState().harvestingCrafting;
        if (state.tableRequest === null) return;
        const displayName = state.harvestManualComponentName.trim();
        const componentDc = state.harvestManualComponentDc;
        const quantity = state.harvestManualComponentQuantity;
        if (displayName.length === 0 || componentDc === null
            || !Number.isInteger(componentDc) || componentDc <= 0
            || (quantity !== null && (!Number.isInteger(quantity) || quantity <= 0))) {
            update(current => ({
                ...current,
                message: "Enter a component name, a positive whole-number Component DC, and an optional positive whole-number quantity."
            }));
            return;
        }

        const slug = displayName.toLowerCase()
            .replace(/[^a-z0-9]+/g, "-")
            .replace(/^-+|-+$/g, "");
        if (slug.length === 0) {
            update(current => ({
                ...current,
                message: "The component name can not be converted to a usable key."
            }));
            return;
        }
        const key = `manual-${slug}`;
        if (state.table?.components.some(component => component.key === key)) {
            update(current => ({
                ...current,
                message: "A manual component with that name already exists. Edit the existing row instead."
            }));
            return;
        }

        await applyHarvestTableRequest({
            ...state.tableRequest,
            manualEdits: nextHarvestEdits(
                state,
                key,
                { key, displayName, componentDc, quantity },
                false)
        }, true);
    }

    async function resetHarvestEdits(): Promise<void> {
        const state = application.getState().harvestingCrafting;
        if (state.tableRequest === null) return;
        const { manualEdits: _manualEdits, ...baseRequest } = state.tableRequest;
        await applyHarvestTableRequest(baseRequest, true);
    }

    // Assessment, Carving, helper participation and order are sent to Rules
    // Core together; the client displays the resolved harvesting outcome.
    async function evaluate(): Promise<void> {
        const state = application.getState().harvestingCrafting;
        if (state.table === null || state.tableRequest === null) {
            update(current => ({
                ...current,
                outcomeStatus: "error",
                message: "Resolve a Harvesting table before calculating the outcome."
            }));
            return;
        }
        if (state.helpers.some(helper => !isHarvestingHelperCurrent(helper, state.table!.skillKey))) {
            update(current => ({
                ...current,
                outcomeStatus: "error",
                message: "Refresh campaign helpers for the current Harvesting Skill or select manual helper entry."
            }));
            return;
        }
        if (state.assessmentResult === null || state.carvingResult === null) {
            update(current => ({
                ...current,
                outcomeStatus: "error",
                message: "Enter both Assessment and Carving results."
            }));
            return;
        }
        if (state.harvestOrder.length === 0) {
            update(current => ({
                ...current,
                outcomeStatus: "error",
                message: "The harvest list must contain at least one component."
            }));
            return;
        }

        update(current => ({
            ...current,
            outcomeStatus: "loading",
            outcome: null,
            message: undefined
        }));
        try {
            const outcome = await resolveHarvestingOutcome(
                environment,
                {
                    table: state.tableRequest,
                    assessmentResult: state.assessmentResult,
                    carvingResult: state.carvingResult,
                    sameActor: state.sameActor,
                    harvestOrderComponentKeys: state.harvestOrder,
                    creatureSize: state.creatureSize.trim().length > 0
                        ? state.creatureSize.trim()
                        : null,
                    helpers: state.helpers.map(helper => ({
                        proficiencyBonus: helper.proficiencyBonus,
                        isProficient: helper.isProficient,
                        participatedForEntireDuration: helper.participatedForEntireDuration,
                        isAssessmentParticipant: helper.isAssessmentParticipant,
                        isCarvingParticipant: helper.isCarvingParticipant
                    }))
                });
            // A changed rules snapshot must not silently apply old helper training.
            if (outcome.table.skillKey !== state.table.skillKey)
                throw new Error("The required Harvesting Skill changed. Resolve the table again.");
            update(current => current.outcomeStatus !== "loading" ||
                current.tableRequest !== state.tableRequest || current.helpers !== state.helpers
                ? current : ({
                ...current,
                outcomeStatus: "ready",
                outcome,
                message: undefined
            }));
        } catch (error) {
            update(current => ({
                ...current,
                outcomeStatus: "error",
                message: requestErrorMessage(error)
            }));
        }
    }

    // Completion validates required stages and material quantities before
    // submitting the inventory transaction. A failed stage yields no output.
    async function completeCrafting(characterId: string): Promise<void> {
        const state = application.getState().harvestingCrafting;
        if (state.craftingCompleted || state.craftingCompletionStatus === "loading") return;
        const recipeName = state.craftingRecipeName.trim();
        const outputName = state.craftingOutputName.trim();

        if (recipeName.length === 0 || outputName.length === 0) {
            update(current => ({
                ...current,
                craftingCompletionStatus: "error",
                message: "Enter a recipe name and crafted output before completing Crafting."
            }));
            return;
        }
        if (!Number.isInteger(state.craftingOutputQuantity) || state.craftingOutputQuantity <= 0) {
            update(current => ({
                ...current,
                craftingCompletionStatus: "error",
                message: "Crafted output quantity must be a positive whole number."
            }));
            return;
        }
        if (!state.craftingRequiresManufacturing && !state.craftingRequiresEnchanting) {
            update(current => ({
                ...current,
                craftingCompletionStatus: "error",
                message: "The recipe must require Manufacturing, Enchanting, or both."
            }));
            return;
        }
        if (state.craftingRequiresManufacturing
            && state.craftingManufacturingSucceeded === null) {
            update(current => ({
                ...current,
                craftingCompletionStatus: "error",
                message: "Resolve the required Manufacturing check before finalizing the recipe attempt."
            }));
            return;
        }

        if (state.craftingRequiresManufacturing) {
            if (state.craftingManufacturingRequiredHours === null
                || state.craftingManufacturingRequiredHours <= 0) {
                update(current => ({
                    ...current,
                    craftingCompletionStatus: "error",
                    message: "Enter the required Manufacturing time for this recipe."
                }));
                return;
            }
            if (state.craftingManufacturingCompletedHours
                < state.craftingManufacturingRequiredHours) {
                update(current => ({
                    ...current,
                    craftingCompletionStatus: "error",
                    message: "Complete the required Manufacturing time before finalizing the recipe attempt."
                }));
                return;
            }
        }

        if (state.craftingRequiresEnchanting) {
            if (state.craftingEnchantingRequiredHours === null
                || state.craftingEnchantingRequiredHours <= 0) {
                update(current => ({
                    ...current,
                    craftingCompletionStatus: "error",
                    message: "Enter the required Enchanting time for this recipe."
                }));
                return;
            }
            if (state.craftingEnchantingCompletedHours
                < state.craftingEnchantingRequiredHours) {
                update(current => ({
                    ...current,
                    craftingCompletionStatus: "error",
                    message: "Complete the required Enchanting time before finalizing the recipe attempt."
                }));
                return;
            }
        }

        const manufacturingFailed =
            state.craftingRequiresManufacturing
            && state.craftingManufacturingSucceeded === false;
        if (!manufacturingFailed
            && state.craftingRequiresEnchanting
            && state.craftingEnchantingSucceeded === null) {
            update(current => ({
                ...current,
                craftingCompletionStatus: "error",
                message: "Resolve the required Enchanting check before finalizing the recipe attempt."
            }));
            return;
        }

        const producesOutput =
            (!state.craftingRequiresManufacturing
                || state.craftingManufacturingSucceeded === true)
            && (!state.craftingRequiresEnchanting
                || state.craftingEnchantingSucceeded === true);

        const inventory = routine.current().state?.inventoryItemOccurrences ?? [];
        for (const material of state.craftingMaterials) {
            const occurrence = inventory.find(item => item.id === material.occurrenceId);
            if (occurrence === undefined || material.quantity <= 0 || occurrence.quantity < material.quantity) {
                update(current => ({
                    ...current,
                    craftingCompletionStatus: "error",
                    message: "One or more recipe materials are unavailable in the required quantity."
                }));
                return;
            }
        }

        update(current => ({
            ...current,
            craftingCompletionStatus: "loading",
            message: undefined
        }));

        const changed = await routine.mutate(
            "inventory-transaction",
            () => applyInventoryTransaction(
                environment,
                characterId,
                {
                    consumptions: state.craftingMaterials.map(material => ({
                        occurrenceId: material.occurrenceId,
                        quantity: material.quantity
                    })),
                    additions: producesOutput
                        ? [{
                            customName: outputName,
                            quantity: state.craftingOutputQuantity
                        }]
                        : []
                }),
            undefined,
            { render: false });

        if (!changed) {
            update(current => ({
                ...current,
                craftingCompletionStatus: "error",
                message: routine.current().mutationError
                    ?? "The crafting inventory transaction could not be completed."
            }));
            return;
        }

        // Do not leave the completed attempt available during projection refresh.
        update(current => ({
            ...current,
            craftingCompletionStatus: "ready",
            craftingCompleted: true,
            message: producesOutput
                ? `${recipeName} completed. Inventory materials were consumed and ${state.craftingOutputQuantity} × ${outputName} was added.`
                : `${recipeName} did not produce a functional output. The selected inputs were consumed according to the resolved crafting outcome.`
        }));
        await presentation.load(characterId);
    }

    return {
        open(): void {
            const campaignId = inferredCampaignScope();
            update(state => ({
                ...state,
                open: true,
                scopeCampaignId: campaignId,
                helpers: campaignId === state.scopeCampaignId ? state.helpers :
                    state.helpers.filter(helper => helper.source !== "campaign-character"),
                outcomeStatus: campaignId === state.scopeCampaignId ? state.outcomeStatus : "idle",
                outcome: campaignId === state.scopeCampaignId ? state.outcome : null,
                message: undefined
            }));
            const screen = application.getState().screen;
            if (screen.kind === "rich-character" || screen.kind === "archived") {
                try { loadHarvestAward(screen.character.characterId); }
                catch { /* The workspace displays the retry storage error. */ }
            }
            void ensureCatalog();
            void ensureCampaignContext(campaignId);
        },

        close(): void {
            update(state => ({ ...state, open: false, message: undefined }));
        },

        setMode(mode): void {
            update(state => ({ ...state, mode, message: undefined }));
        },

        setScope(campaignId): void {
            update(state => {
                const scoped = {
                    ...state,
                    scopeCampaignId: campaignId,
                    helpers: campaignId === state.scopeCampaignId ? state.helpers :
                        state.helpers.filter(helper => helper.source !== "campaign-character"),
                    campaignContextStatus: campaignId === null ? "idle" as const : "loading" as const,
                    campaignCharacters: []
                };
                const harvesting = state.sourceKind === "creature-type"
                    ? selectCreatureType(scoped, state.creatureType)
                    : clearResolution(scoped);
                return clearCraftingResult(harvesting);
            });
            void ensureCampaignContext(campaignId);
            const current = application.getState().harvestingCrafting;
            if (current.sourceKind === "monster"
                && current.creatureConceptKey.trim().length > 0) {
                void resolveTable();
            }
        },

        setSourceKind(kind): void {
            update(state => {
                if (kind === "creature-type") {
                    return selectCreatureType(
                        {
                            ...state,
                            sourceKind: kind,
                            creatureConceptKey: ""
                        },
                        state.creatureType);
                }
                return clearResolution({
                    ...state,
                    sourceKind: kind
                });
            });
            if (kind === "monster"
                && application.getState().harvestingCrafting.monsterStatus === "idle") {
                void searchMonsters("");
            }
        },

        setCreatureType(creatureType): void {
            update(state => selectCreatureType(state, creatureType));
        },

        searchMonsters,

        selectMonster(conceptKey): void {
            const normalized = conceptKey.trim();
            update(state => clearResolution({
                ...state,
                creatureConceptKey: normalized
            }));
            if (normalized.length > 0) {
                void resolveTable();
            }
        },

        async setCreatureProgression(presetId, level): Promise<void> {
            const state = application.getState().harvestingCrafting;
            const progression = state.table?.creatureProgression;
            const request = state.tableRequest;
            if (state.sourceKind !== "monster" || !progression || !request?.creatureConceptKey ||
                (presetId !== null && !progression.presets.some(preset => preset.id === presetId)) ||
                (level !== null && (!Number.isInteger(level) ||
                    level < progression.minimumLevel || level > progression.maximumLevel))) return;
            await applyHarvestTableRequest({
                ...request,
                creaturePresetId: presetId ?? undefined,
                creatureLevel: level ?? undefined
            });
        },

        resolveTable,

        setHarvestManualComponentName(value): void {
            update(state => ({ ...state, harvestManualComponentName: value, message: undefined }));
        },

        setHarvestManualComponentDc(value): void {
            update(state => ({ ...state, harvestManualComponentDc: value, message: undefined }));
        },

        setHarvestManualComponentQuantity(value): void {
            update(state => ({ ...state, harvestManualComponentQuantity: value, message: undefined }));
        },

        editHarvestComponent,
        removeHarvestComponent,
        addHarvestComponent,
        resetHarvestEdits,

        setAssessmentResult(value): void {
            update(state => ({
                ...state,
                assessmentResult: value,
                outcomeStatus: "idle",
                outcome: null,
                message: undefined
            }));
        },

        setCarvingResult(value): void {
            update(state => ({
                ...state,
                carvingResult: value,
                outcomeStatus: "idle",
                outcome: null,
                message: undefined
            }));
        },

        setSameActor(value): void {
            update(state => ({
                ...state,
                sameActor: value,
                outcomeStatus: "idle",
                outcome: null,
                message: undefined
            }));
        },

        setCreatureSize(value): void {
            update(state => ({
                ...state,
                creatureSize: value,
                outcomeStatus: "idle",
                outcome: null,
                message: undefined
            }));
        },

        addHelper(): void {
            update(state => ({
                ...state,
                helpers:
                [
                    ...state.helpers,
                    {
                        proficiencyBonus: 0,
                        isProficient: false,
                        participatedForEntireDuration: true,
                        isAssessmentParticipant: false,
                        isCarvingParticipant: false,
                        characterId: null,
                        displayName: null,
                        source: "manual",
                        resolutionStatus: "idle"
                    }
                ],
                outcomeStatus: "idle",
                outcome: null,
                message: undefined
            }));
        },

        updateHelper(index, helper): void {
            update(state => {
                if (index < 0 || index >= state.helpers.length) return state;
                const helpers = [...state.helpers];
                helpers[index] = helper;
                return {
                    ...state,
                    helpers,
                    outcomeStatus: "idle",
                    outcome: null,
                    message: undefined
                };
            });
        },

        setHelperCharacter,

        removeHelper(index): void {
            update(state => ({
                ...state,
                helpers: state.helpers.filter((_, current) => current !== index),
                outcomeStatus: "idle",
                outcome: null,
                message: undefined
            }));
        },

        moveComponent(key, direction): void {
            update(state => {
                const index = state.harvestOrder.indexOf(key);
                const next = index + direction;
                if (index < 0 || next < 0 || next >= state.harvestOrder.length) return state;
                const order = [...state.harvestOrder];
                [order[index], order[next]] = [order[next]!, order[index]!];
                return {
                    ...state,
                    harvestOrder: order,
                    outcomeStatus: "idle",
                    outcome: null,
                    message: undefined
                };
            });
        },

        evaluate,
        awardHarvest,
        retryHarvestAward,
        beginNewHarvest,

        setCraftingProcedure(value): void {
            update(state => {
                if (state.craftingProcedure === value) return state;
                return clearCraftingResult({
                    ...state,
                    craftingProcedure: value,
                    craftingCompetencyMode: "resolved",
                    craftingCompetencyKey: "",
                    craftingManualName: "",
                    craftingManualContribution: null,
                    craftingManualQualified: false,
                    craftingTargetDc: null,
                    craftingOtherModifier: 0
                });
            });
        },

        setCraftingCompetencyMode(value): void {
            update(state => clearCraftingResult(invalidateCurrentCraftingStage({
                ...state,
                craftingCompetencyMode: value
            })));
        },

        setCraftingCompetencyKey(value): void {
            update(state => clearCraftingResult(invalidateCurrentCraftingStage({
                ...state,
                craftingCompetencyKey: value
            })));
        },

        setCraftingManualName(value): void {
            update(state => clearCraftingResult(invalidateCurrentCraftingStage({
                ...state,
                craftingManualName: value
            })));
        },

        setCraftingManualContribution(value): void {
            update(state => clearCraftingResult(invalidateCurrentCraftingStage({
                ...state,
                craftingManualContribution: value
            })));
        },

        setCraftingManualQualified(value): void {
            update(state => clearCraftingResult(invalidateCurrentCraftingStage({
                ...state,
                craftingManualQualified: value
            })));
        },

        setCraftingHasQualifiedGuidance(value): void {
            update(state => clearCraftingResult(invalidateCurrentCraftingStage({
                ...state,
                craftingHasQualifiedGuidance: value
            })));
        },

        setCraftingManufacturingAbilityMode(value): void {
            update(state => clearCraftingResult(invalidateCurrentCraftingStage({
                ...state,
                craftingManufacturingAbilityMode: value
            })));
        },

        setCraftingManufacturingAbilityKey(value): void {
            update(state => clearCraftingResult(invalidateCurrentCraftingStage({
                ...state,
                craftingManufacturingAbilityKey: value
            })));
        },

        setCraftingManufacturingManualAbilityModifier(value): void {
            update(state => clearCraftingResult(invalidateCurrentCraftingStage({
                ...state,
                craftingManufacturingManualAbilityModifier: value
            })));
        },

        setCraftingCreatureType(value): void {
            update(state => clearCraftingResult(invalidateCurrentCraftingStage({
                ...state,
                craftingCreatureType: value
            })));
        },

        setCraftingSpellcastingKey(value): void {
            update(state => clearCraftingResult(invalidateCurrentCraftingStage({
                ...state,
                craftingSpellcastingKey: value
            })));
        },

        setCraftingTargetDc(value): void {
            update(state => clearCraftingResult(invalidateCurrentCraftingStage({
                ...state,
                craftingTargetDc: value
            })));
        },

        setCraftingOtherModifier(value): void {
            update(state => clearCraftingResult(invalidateCurrentCraftingStage({
                ...state,
                craftingOtherModifier: value
            })));
        },

        async prepareCrafting(characterId): Promise<void> {
            await resolveCrafting(characterId, null);
        },

        setCraftingSelectedRoll(value): void {
            update(state => ({
                ...state,
                craftingSelectedRoll: value,
                craftingResolution: state.craftingResolution === null
                    ? null
                    : {
                        ...state.craftingResolution,
                        d20Roll: null,
                        total: null,
                        meetsTarget: null
                    },
                message: undefined
            }));
        },

        async submitCraftingRoll(characterId): Promise<void> {
            const value = application.getState().harvestingCrafting.craftingSelectedRoll;
            if (value === null || !Number.isInteger(value) || value < 1 || value > 20) {
                update(state => ({
                    ...state,
                    craftingStatus: "error",
                    message: "Enter a whole-number d20 result from 1 through 20."
                }));
                return;
            }
            await resolveCrafting(characterId, value);
        },

        rollCrafting,

        async chooseCraftingRoll(characterId, value): Promise<void> {
            const state = application.getState().harvestingCrafting;
            if (!state.craftingRollTie || !state.craftingRolls.includes(value)) return;
            update(current => ({
                ...current,
                craftingSelectedRoll: value,
                craftingRollTie: false,
                message: undefined
            }));
            await resolveCrafting(characterId, value);
        },

        setCraftingRecipeName(value): void {
            update(state => resetCraftingCompletion({
                ...state,
                craftingRecipeName: value
            }));
        },

        setCraftingOutputName(value): void {
            update(state => resetCraftingCompletion({
                ...state,
                craftingOutputName: value
            }));
        },

        setCraftingOutputQuantity(value): void {
            update(state => resetCraftingCompletion({
                ...state,
                craftingOutputQuantity: value
            }));
        },

        setCraftingRequiresManufacturing(value): void {
            update(state => {
                const procedure = !value
                    && state.craftingProcedure === "manufacturing"
                    && state.craftingRequiresEnchanting
                    ? "enchanting"
                    : value
                        ? "manufacturing"
                        : state.craftingProcedure;
                const changedStage = procedure !== state.craftingProcedure;
                const next = resetCraftingCompletion({
                    ...state,
                    craftingRequiresManufacturing: value,
                    craftingManufacturingSucceeded:
                        value === state.craftingRequiresManufacturing
                            ? state.craftingManufacturingSucceeded
                            : null,
                    craftingProcedure: procedure
                });
                return changedStage
                    ? clearCraftingResult({
                        ...next,
                        craftingCompetencyMode: "resolved",
                        craftingCompetencyKey: "",
                        craftingManualName: "",
                        craftingManualContribution: null,
                        craftingManualQualified: false,
                        craftingTargetDc: null,
                        craftingOtherModifier: 0
                    })
                    : next;
            });
        },

        setCraftingRequiresEnchanting(value): void {
            update(state => {
                const procedure = !value
                    && state.craftingProcedure === "enchanting"
                    && state.craftingRequiresManufacturing
                    ? "manufacturing"
                    : value
                        && !state.craftingRequiresManufacturing
                        ? "enchanting"
                        : state.craftingProcedure;
                const changedStage = procedure !== state.craftingProcedure;
                const next = resetCraftingCompletion({
                    ...state,
                    craftingRequiresEnchanting: value,
                    craftingEnchantingSucceeded:
                        value === state.craftingRequiresEnchanting
                            ? state.craftingEnchantingSucceeded
                            : null,
                    craftingProcedure: procedure
                });
                return changedStage
                    ? clearCraftingResult({
                        ...next,
                        craftingCompetencyMode: "resolved",
                        craftingCompetencyKey: "",
                        craftingManualName: "",
                        craftingManualContribution: null,
                        craftingManualQualified: false,
                        craftingTargetDc: null,
                        craftingOtherModifier: 0
                    })
                    : next;
            });
        },

        setCraftingManufacturingRequiredHours(value): void {
            update(state => resetCraftingCompletion({
                ...state,
                craftingManufacturingRequiredHours: value
            }));
        },

        setCraftingManufacturingCompletedHours(value): void {
            update(state => resetCraftingCompletion({
                ...state,
                craftingManufacturingCompletedHours: Math.max(0, value)
            }));
        },

        setCraftingEnchantingRequiredHours(value): void {
            update(state => resetCraftingCompletion({
                ...state,
                craftingEnchantingRequiredHours: value
            }));
        },

        setCraftingEnchantingCompletedHours(value): void {
            update(state => resetCraftingCompletion({
                ...state,
                craftingEnchantingCompletedHours: Math.max(0, value)
            }));
        },

        addCraftingMaterial(occurrenceId): void {
            const normalized = occurrenceId.trim();
            if (normalized.length === 0) return;
            update(state => {
                if (state.craftingMaterials.some(material => material.occurrenceId === normalized)) {
                    return state;
                }
                return resetCraftingCompletion({
                    ...state,
                    craftingMaterials: [
                        ...state.craftingMaterials,
                        { occurrenceId: normalized, quantity: 1 }
                    ]
                });
            });
        },

        updateCraftingMaterial(index, quantity): void {
            update(state => {
                if (index < 0 || index >= state.craftingMaterials.length) return state;
                const materials = [...state.craftingMaterials];
                materials[index] = {
                    ...materials[index]!,
                    quantity
                };
                return resetCraftingCompletion({
                    ...state,
                    craftingMaterials: materials
                });
            });
        },

        removeCraftingMaterial(index): void {
            update(state => resetCraftingCompletion({
                ...state,
                craftingMaterials: state.craftingMaterials.filter((_, current) => current !== index)
            }));
        },

        completeCrafting
    };
}
