/**
 * Defines the application store/render interface so workflows dispatch state changes without
 * directly mutating UI components.
 */
import type { CharacterSheetAction, CharacterSheetAppState } from "./app-state.js";
import { reduceAppState } from "./app-state.js";
import { applyContextualRulesHelp } from "./ui/contextual-help.js";

export interface EquipmentRenderHint {
    kind: "equipment";
    characterId: string;
    occurrenceId: string;
    phase: "saving" | "settled";
}
export type RenderFunction = (state: Readonly<CharacterSheetAppState>, hint?: EquipmentRenderHint) => void;

export interface CharacterSheetApplication {
    getState(): Readonly<CharacterSheetAppState>;
    dispatch(action: CharacterSheetAction, options?: { render?: boolean }): void;
    render(hint?: EquipmentRenderHint): void;
}

export function createApplication(
    initialState: CharacterSheetAppState,
    renderFunction: RenderFunction
): CharacterSheetApplication {
    let state = initialState;
    let rendering = false;

    const render = (hint?: EquipmentRenderHint): void => {
        if (rendering) return;
        rendering = true;
        try {
            renderFunction(state, hint);
            applyContextualRulesHelp(
                state.presentation.status === "ready"
                    ? state.presentation.mechanics
                    : null);
        } finally {
            rendering = false;
        }
    };

    return {
        getState: () => state,
        dispatch(action: CharacterSheetAction, options?: { render?: boolean }): void {
            state = reduceAppState(state, action);
            if (options?.render !== false) render();
        },
        render
    };
}
