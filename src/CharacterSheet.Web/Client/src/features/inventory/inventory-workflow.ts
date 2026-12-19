/**
 * Coordinates inventory transactions and state refreshes, preserving occurrence identity instead
 * of rebuilding items from rule definitions.
 */
import {
    addInventoryItemOccurrence,
    addCustomInventoryItemOccurrence,
    removeCharacterCurrencyBalance,
    removeInventoryItemOccurrence,
    setCharacterCurrencyBalance,
    updateInventoryItemOccurrence,
    type CharacterInventoryItemOccurrenceStateInput
} from "../../character-state-api.js";
import type { HostEnvironment } from "../../host-environment.js";
import type { CharacterSheetApplication, EquipmentRenderHint } from "../../render-lifecycle.js";
import { loadNativeRuleset, searchNativeOptions } from "../../rules-core-native-api.js";
import type { RoutineStateWorkflow } from "../../core/application/routine-state-workflow.js";
import type { PresentationWorkflow } from "../../core/application/presentation-workflow.js";
import { requestErrorMessage } from "../../core/application/request-error.js";
import { materializeStartingEquipmentInventory } from "./starting-equipment-api.js";

export interface InventoryWorkflow {
    openChooser(): void;
    closeChooser(): void;
    search(query: string): Promise<void>;
    add(characterId: string, conceptKey: string): Promise<void>;
    addCustom(characterId: string, name: string, quantity: number): Promise<void>;
    update(
        characterId: string,
        occurrenceId: string,
        input: CharacterInventoryItemOccurrenceStateInput
    ): Promise<void>;
    remove(characterId: string, occurrenceId: string): Promise<void>;
    setCurrency(characterId: string, currencyKey: string, amount: number): Promise<void>;
    removeCurrency(characterId: string, currencyKey: string): Promise<void>;
    materializeStartingEquipment(characterId: string): Promise<void>;
}

export function createInventoryWorkflow(
    application: CharacterSheetApplication,
    routine: RoutineStateWorkflow,
    presentation: PresentationWorkflow,
    environment: HostEnvironment
): InventoryWorkflow {
    // Keep a second equip out until the confirmed mechanics refresh finishes.
    const equipmentUpdates = new Set<string>();
    const sameCharacter = (characterId: string) => {
        const screen = application.getState().screen;
        return screen.kind === "rich-character" && screen.character.characterId === characterId;
    };

    async function search(query: string): Promise<void> {
        const normalizedQuery = query.trim();
        application.dispatch({
            type: "inventory-chooser-load-started",
            query: normalizedQuery
        });
        try {
            const metadata = await loadNativeRuleset(environment);
            const catalog = await searchNativeOptions(environment, metadata, "item", normalizedQuery, 100);
            application.dispatch({
                type: "inventory-chooser-loaded",
                query: normalizedQuery,
                results: catalog.options
            });
        } catch (error) {
            application.dispatch({
                type: "inventory-chooser-load-failed",
                query: normalizedQuery,
                message: requestErrorMessage(error)
            });
        }
    }

    return {
        openChooser(): void {
            application.dispatch({ type: "inventory-chooser-opened" });
            void search("");
        },

        closeChooser(): void {
            application.dispatch({ type: "inventory-chooser-closed" });
        },

        search,

        async setCurrency(
            characterId: string,
            currencyKey: string,
            amount: number
        ): Promise<void> {
            await routine.mutate(
                "currency-update",
                () => setCharacterCurrencyBalance(
                    environment,
                    characterId,
                    currencyKey,
                    amount),
                currencyKey);
        },

        async removeCurrency(
            characterId: string,
            currencyKey: string
        ): Promise<void> {
            await routine.mutate(
                "currency-delete",
                () => removeCharacterCurrencyBalance(
                    environment,
                    characterId,
                    currencyKey),
                currencyKey);
        },

        async add(characterId: string, conceptKey: string): Promise<void> {
            const changed = await routine.mutate(
                "inventory-add",
                () => addInventoryItemOccurrence(
                    environment,
                    characterId,
                    conceptKey));
            if (changed) await presentation.load(characterId);
        },

        async addCustom(characterId: string, name: string, quantity: number): Promise<void> {
            const changed = await routine.mutate(
                "inventory-add",
                () => addCustomInventoryItemOccurrence(
                    environment, characterId, name, quantity));
            if (changed) await presentation.load(characterId);
        },

        async update(
            characterId: string,
            occurrenceId: string,
            input: CharacterInventoryItemOccurrenceStateInput
        ): Promise<void> {
            const current = routine.current();
            const entry = current.state?.inventoryItemOccurrences.find(item => item.id === occurrenceId);
            const layoutIsOrdinary = application.getState().sheetMode === "view" && !application.getState().guidedBuilder.open;
            const equipment = sameCharacter(characterId) && layoutIsOrdinary && entry !== undefined &&
                entry.isEquipped !== input.isEquipped;
            if (!equipment) {
                const changed = await routine.mutate("inventory-update",
                    () => updateInventoryItemOccurrence(environment, characterId, occurrenceId, input), occurrenceId);
                if (changed) await presentation.load(characterId);
                return;
            }
            if (equipmentUpdates.has(characterId) || current.mutation !== null) return;
            equipmentUpdates.add(characterId);
            const render = (phase: EquipmentRenderHint["phase"]) => {
                if (sameCharacter(characterId))
                    application.render({ kind: "equipment", characterId, occurrenceId, phase });
            };
            try {
                const pending = routine.mutate("inventory-update",
                    () => updateInventoryItemOccurrence(environment, characterId, occurrenceId, input), occurrenceId,
                    { render: false, resolveReferences: false, preserveInventoryView: true });
                render("saving");
                const changed = await pending;
                if (changed && sameCharacter(characterId))
                    await presentation.load(characterId, { render: false });
            } finally {
                equipmentUpdates.delete(characterId);
                render("settled");
            }
        },

        async remove(characterId: string, occurrenceId: string): Promise<void> {
            const changed = await routine.mutate(
                "inventory-delete",
                () => removeInventoryItemOccurrence(
                    environment,
                    characterId,
                    occurrenceId),
                occurrenceId);
            if (changed) await presentation.load(characterId);
        },

        async materializeStartingEquipment(characterId: string): Promise<void> {
            const changed = await routine.mutate(
                "inventory-transaction",
                () => materializeStartingEquipmentInventory(
                    environment,
                    characterId),
                "starting-equipment");
            if (changed) await presentation.load(characterId);
        }
    };
}
