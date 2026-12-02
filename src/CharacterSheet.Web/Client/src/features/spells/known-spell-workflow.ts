/**
 * Coordinates character-owned known-spell selections while relying on Rules Core for spell
 * definitions and availability.
 */
import type { CharacterSheetApplication } from "../../render-lifecycle.js";
import type { HostEnvironment } from "../../host-environment.js";
import { loadNativeRuleset, searchNativeOptions } from "../../rules-core-native-api.js";
import type { RulesInputWorkflow } from "../../core/application/rules-input-workflow.js";
import { requestErrorMessage } from "../../core/application/request-error.js";

export interface KnownSpellWorkflow {
    openChooser(): void;
    closeChooser(): void;
    search(query: string, offset?: number): Promise<void>;
    add(characterId: string, conceptKey: string): Promise<void>;
    remove(characterId: string, conceptKey: string): Promise<void>;
}

export function createKnownSpellWorkflow(
    application: CharacterSheetApplication,
    rulesInputs: RulesInputWorkflow,
    environment: HostEnvironment
): KnownSpellWorkflow {
    let requestSequence = 0;
    async function search(query: string, offset = 0): Promise<void> {
        const initial = application.getState().routine;
        if (initial.status !== "ready" || !initial.state || initial.state.readOnly ||
            initial.spellChooser.kind !== "open" || initial.mutation !== null) return;
        const characterId = initial.state.characterId;
        const requestId = ++requestSequence;
        const normalizedQuery = query.trim();
        const current = (): boolean => {
            const routine = application.getState().routine;
            return requestId === requestSequence && routine.state?.characterId === characterId &&
                routine.spellChooser.kind === "open" && routine.spellChooser.query === normalizedQuery &&
                routine.mutation === null;
        };
        application.dispatch({
            type: "spell-chooser-load-started",
            query: normalizedQuery,
            offset
        });
        try {
            const metadata = await loadNativeRuleset(environment);
            const catalog = await searchNativeOptions(environment, metadata, "spell", normalizedQuery, 100, offset);
            if (!current()) return;
            const known = new Set(
                (application.getState().routine.state?.rulesInputs ?? [])
                    .filter(input => input.kind === "knownSpell")
                    .map(input => input.key));
            application.dispatch({
                type: "spell-chooser-loaded",
                query: normalizedQuery,
                results: catalog.options.filter(rule => !known.has(rule.id)),
                total: catalog.total,
                offset
            });
        } catch (error) {
            if (!current()) return;
            application.dispatch({
                type: "spell-chooser-load-failed",
                query: normalizedQuery,
                message: requestErrorMessage(error)
            });
        }
    }

    return {
        openChooser(): void {
            application.dispatch({ type: "spell-chooser-opened" });
            void search("");
        },

        closeChooser(): void {
            ++requestSequence;
            application.dispatch({ type: "spell-chooser-closed" });
        },

        search,

        async add(characterId: string, conceptKey: string): Promise<void> {
            const routine = application.getState().routine;
            if (routine.state?.characterId !== characterId || routine.state.readOnly ||
                routine.mutation !== null || routine.spellChooser.kind !== "open" ||
                routine.spellChooser.status !== "ready" ||
                !routine.spellChooser.results.some(rule => rule.id === conceptKey && rule.kind === "spell")) return;
            ++requestSequence;
            // The successful routine-state mutation already closes its chooser.
            // A later reference/presentation refresh must not close a new chooser
            // that the player has opened in the meantime.
            await rulesInputs.set(characterId, {
                kind: "knownSpell",
                key: conceptKey
            });
        },

        async remove(characterId: string, conceptKey: string): Promise<void> {
            await rulesInputs.remove(
                characterId,
                "knownSpell",
                conceptKey);
        }
    };
}
