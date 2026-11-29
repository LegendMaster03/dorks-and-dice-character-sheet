/**
 * Fetches the server-projected character presentation. A missing mechanics projection is
 * represented as unavailable, not calculated in the browser.
 */
import type { HostEnvironment } from "./host-environment.js";
import {
    buildCharacterSheetApiUrl,
    CharacterSheetApiError,
    readApiError,
    type FetchLike
} from "./character-api.js";
import type { CharacterAdvancementView } from "./ui/character-advancement.js";
import type { CharacterMechanicsView } from "./ui/character-mechanics.js";
import {
    attachRulesCoreContext,
    type RulesCoreCharacterProjectionContextView
} from "./rules-core-context.js";

export type MechanicsProjectionStatus = "resolved" | "partial" | "unconfigured" | "unavailable";

export interface CharacterPresentationResponse {
    advancement: CharacterAdvancementView;
    mechanics: CharacterMechanicsView | null;
    mechanicsStatus?: MechanicsProjectionStatus;
    mechanicsMessage?: string | null;
}

interface CharacterPresentationPayload extends CharacterPresentationResponse {
    ruleProjection?: RulesCoreCharacterProjectionContextView | null;
}

export function buildCharacterPresentationUrl(
    environment: HostEnvironment,
    characterId: string
): string {
    return buildCharacterSheetApiUrl(
        environment,
        `/api/characters/${encodeURIComponent(characterId)}/presentation`);
}

export async function loadCharacterPresentation(
    environment: HostEnvironment,
    characterId: string,
    fetcher: FetchLike = window.fetch.bind(window),
    task?: { trainingKey: string; ability: string }
): Promise<CharacterPresentationResponse> {
    const url = buildCharacterPresentationUrl(environment, characterId);
    const query = task ? "?" + new URLSearchParams({ taskTrainingKey: task.trainingKey, taskAbility: task.ability }) : "";
    const response = await fetcher(url + query, {
        method: "GET",
        headers: { Accept: "application/json" }
    });
    if (!response.ok) {
        throw new CharacterSheetApiError(
            await readApiError(response, "Character mechanics presentation is unavailable."),
            response.status);
    }

    const presentation = await response.json() as CharacterPresentationPayload;
    return {
        advancement: presentation.advancement,
        mechanics: attachRulesCoreContext(
            presentation.mechanics,
            presentation.ruleProjection),
        mechanicsStatus: presentation.mechanicsStatus,
        mechanicsMessage: presentation.mechanicsMessage
    };
}
