/**
 * Coordinates edits to character-owned base ability inputs and requests a refreshed mechanics
 * projection after mutation.
 */
import {
    clearCharacterBaseAbilityScore,
    setCharacterBaseAbilityScore,
    type CharacterAbilityKey
} from "../../builder-api.js";
import type { HostEnvironment } from "../../host-environment.js";
import type { CharacterSheetApplication } from "../../render-lifecycle.js";
import type { BuildStateWorkflow } from "../../core/application/build-state-workflow.js";
import type { PresentationWorkflow } from "../../core/application/presentation-workflow.js";
import { requestErrorMessage } from "../../core/application/request-error.js";

export interface AbilityWorkflow {
    save(
        characterId: string,
        abilityKey: CharacterAbilityKey,
        score: number
    ): Promise<void>;
    clear(characterId: string, abilityKey: CharacterAbilityKey): Promise<void>;
}

export function createAbilityWorkflow(
    application: CharacterSheetApplication,
    buildState: BuildStateWorkflow,
    presentation: PresentationWorkflow,
    environment: HostEnvironment
): AbilityWorkflow {
    async function persist(
        characterId: string,
        abilityKey: CharacterAbilityKey,
        operation: () => ReturnType<typeof setCharacterBaseAbilityScore>
    ): Promise<void> {
        // Keep the existing structural mutation gate held until the
        // acknowledged build's dependent refreshes finish. Otherwise a new
        // edit can be interrupted by the preceding save's DOM replacements.
        const current = buildState.current();
        if (current.status !== "ready" || !current.build || current.build.readOnly ||
            current.build.characterId !== characterId || current.saving !== null ||
            current.savingAbility !== null || current.savingAdvancementLevel !== null ||
            current.savingFeat !== null) return;
        application.dispatch({ type: "ability-save-started", abilityKey });
        let build;
        try {
            build = await operation();
        } catch (error) {
            application.dispatch({
                type: "ability-save-failed",
                abilityKey,
                message: requestErrorMessage(error)
            });
            return;
        }
        application.dispatch({ type: "ability-saved", build, refreshPending: true });
        try {
            await buildState.resolveReferences(build);
        } finally {
            try {
                await presentation.load(characterId);
            } finally {
                application.dispatch({ type: "ability-refresh-finished", abilityKey });
            }
        }
    }

    return {
        save(characterId, abilityKey, score): Promise<void> {
            return persist(
                characterId,
                abilityKey,
                () => setCharacterBaseAbilityScore(
                    environment,
                    characterId,
                    abilityKey,
                    score));
        },

        clear(characterId, abilityKey): Promise<void> {
            return persist(
                characterId,
                abilityKey,
                () => clearCharacterBaseAbilityScore(
                    environment,
                    characterId,
                    abilityKey));
        }
    };
}
