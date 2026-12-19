/**
 * Refreshes mechanics and, only during unfinished guided setup, starting-equipment previews.
 * Request sequencing allows stale results to be ignored.
 */
import type { CharacterSheetApplication } from "../../render-lifecycle.js";
import type { HostEnvironment } from "../../host-environment.js";
import { loadCharacterPresentation } from "../../character-presentation-api.js";
import { loadNativeStartingEquipmentPreview } from "../../starting-equipment-api.js";
import { requestErrorMessage } from "./request-error.js";

export interface PresentationWorkflow {
    load(characterId: string, options?: { render?: boolean }): Promise<void>;
}

export function createPresentationWorkflow(
    application: CharacterSheetApplication,
    environment: HostEnvironment
): PresentationWorkflow {
    let requestSequence = 0;

    return {
        async load(characterId: string, options?: { render?: boolean }): Promise<void> {
            // Reducer request IDs distinguish overlapping refreshes so late completions
            // cannot overwrite a newer character presentation.
            const requestId = ++requestSequence;
            const current = application.getState();
            const alreadyReceived = current.routine.state?.rulesInputs?.some(input =>
                input.kind === "booleanFact" &&
                input.key === "starting-equipment.received" &&
                input.booleanValue === true) === true;
            // Preview is a Guided Setup operation, not part of every routine
            // mechanics refresh. After equipment is acquired it remains ordinary
            // inventory, and the native source may be edited or removed.
            const withEquipment = current.guidedBuilder.open && !alreadyReceived;
            application.dispatch({
                type: "presentation-load-started", requestId, withEquipment
            }, options);
            const activeCharacter = () => {
                const screen = application.getState().screen;
                return (screen.kind === "rich-character" || screen.kind === "archived") &&
                    screen.character.characterId === characterId;
            };
            const mechanicsRequest = (async () => {
            try {
                const presentation = await loadCharacterPresentation(
                    environment,
                    characterId);
                if (options?.render === false && !activeCharacter()) return;
                application.dispatch({
                    type: "presentation-loaded",
                    requestId,
                    presentation
                }, options);
            } catch (error) {
                if (options?.render === false && !activeCharacter()) return;
                application.dispatch({
                    type: "presentation-load-failed",
                    requestId,
                    message: requestErrorMessage(error)
                }, options);
            }
            })();
            const equipmentRequest = withEquipment ? (async () => {
                try {
                    const preview = await loadNativeStartingEquipmentPreview(
                        environment, characterId);
                    application.dispatch({
                        type: "starting-equipment-preview-loaded", requestId, preview
                    });
                } catch (error) {
                    application.dispatch({
                        type: "starting-equipment-preview-failed",
                        requestId, message: requestErrorMessage(error)
                    });
                }
            })() : Promise.resolve();
            await Promise.all([mechanicsRequest, equipmentRequest]);
        }
    };
}
