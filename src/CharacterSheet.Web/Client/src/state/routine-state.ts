/**
 * Tracks routine-state loading, mutation, and error transitions while leaving authoritative
 * persistence to the server.
 */
import type {
    CharacterRoutineUiState,
    CharacterSheetAction
} from "../app-state.js";
import type { RuleReferenceState } from "../builder-rules.js";
import type { CharacterStateResponse } from "../character-state-api.js";

export function reduceRoutineState(
    current: CharacterRoutineUiState,
    action: CharacterSheetAction
): CharacterRoutineUiState {
    let routine = current;
    switch (action.type) {
        case "routine-load-started":
            routine = {
                ...createInitialRoutineState(),
                status: "loading"
            };
            break;
        case "routine-loaded":
            routine = routineStateFromResponse(action.state);
            break;
        case "routine-load-failed":
            routine = {
                ...createInitialRoutineState(),
                status: "error",
                message: action.message
            };
            break;
        case "routine-reference-resolved": {
            const occurrence = routine.state?.inventoryItemOccurrences.find(value => value.id === action.occurrenceId);
            const acquiredSpell = routine.state?.magicDisplay?.acquisitions.find(value =>
                "acquired-spell:" + value.spellId === action.occurrenceId);
            const condition = routine.state?.conditions?.find(value => value.id === action.occurrenceId);
            const conceptKey = occurrence?.ruleConceptKey
                ?? acquiredSpell?.spellId
                ?? condition?.ruleConceptKey;
            const currentReference = routine.references[action.occurrenceId];
            if (conceptKey === action.conceptKey
                && currentReference !== undefined
                && "conceptKey" in currentReference
                && currentReference.conceptKey === action.conceptKey) {
                routine = {
                    ...routine,
                    references: {
                        ...routine.references,
                        [action.occurrenceId]: action.reference
                    }
                };
            }
            break;
        }
        case "inventory-chooser-opened":
            if (routine.status === "ready" && routine.state !== null && !routine.state.readOnly) {
                routine = {
                    ...routine,
                    inventoryChooser: {
                        kind: "open",
                        query: "",
                        status: "idle",
                        results: []
                    },
                    mutationErrorKind: undefined,
                    mutationError: undefined
                };
            }
            break;
        case "inventory-chooser-query-changed":
            if (routine.inventoryChooser.kind === "open") {
                routine = {
                    ...routine,
                    inventoryChooser: {
                        ...routine.inventoryChooser,
                        query: action.query
                    }
                };
            }
            break;
        case "inventory-chooser-load-started":
            if (routine.inventoryChooser.kind === "open") {
                routine = {
                    ...routine,
                    inventoryChooser: {
                        ...routine.inventoryChooser,
                        query: action.query,
                        status: "loading",
                        results: [],
                        message: undefined
                    }
                };
            }
            break;
        case "inventory-chooser-loaded":
            if (routine.inventoryChooser.kind === "open"
                && routine.inventoryChooser.query === action.query) {
                routine = {
                    ...routine,
                    inventoryChooser: {
                        ...routine.inventoryChooser,
                        status: "ready",
                        results: action.results,
                        message: undefined
                    }
                };
            }
            break;
        case "inventory-chooser-load-failed":
            if (routine.inventoryChooser.kind === "open"
                && routine.inventoryChooser.query === action.query) {
                routine = {
                    ...routine,
                    inventoryChooser: {
                        ...routine.inventoryChooser,
                        status: "error",
                        results: [],
                        message: action.message
                    }
                };
            }
            break;
        case "inventory-chooser-closed":
            routine = { ...routine, inventoryChooser: { kind: "closed" } };
            break;
        case "condition-chooser-opened":
            if (routine.status === "ready" && routine.state !== null && !routine.state.readOnly) {
                routine = {
                    ...routine,
                    conditionChooser: {
                        kind: "open",
                        query: "",
                        status: "idle",
                        results: []
                    },
                    mutationErrorKind: undefined,
                    mutationError: undefined
                };
            }
            break;
        case "condition-chooser-query-changed":
            if (routine.conditionChooser.kind === "open") {
                routine = {
                    ...routine,
                    conditionChooser: {
                        ...routine.conditionChooser,
                        query: action.query
                    }
                };
            }
            break;
        case "condition-chooser-load-started":
            if (routine.conditionChooser.kind === "open") {
                routine = {
                    ...routine,
                    conditionChooser: {
                        ...routine.conditionChooser,
                        query: action.query,
                        status: "loading",
                        results: [],
                        message: undefined
                    }
                };
            }
            break;
        case "condition-chooser-loaded":
            if (routine.conditionChooser.kind === "open"
                && routine.conditionChooser.query === action.query) {
                routine = {
                    ...routine,
                    conditionChooser: {
                        ...routine.conditionChooser,
                        status: "ready",
                        results: action.results,
                        message: undefined
                    }
                };
            }
            break;
        case "condition-chooser-load-failed":
            if (routine.conditionChooser.kind === "open"
                && routine.conditionChooser.query === action.query) {
                routine = {
                    ...routine,
                    conditionChooser: {
                        ...routine.conditionChooser,
                        status: "error",
                        results: [],
                        message: action.message
                    }
                };
            }
            break;
        case "condition-chooser-closed":
            routine = { ...routine, conditionChooser: { kind: "closed" } };
            break;
        case "recovery-started":
            if (routine.status === "ready"
                && routine.state !== null
                && !routine.state.readOnly
                && routine.recovery.kind !== "resolving") {
                routine = {
                    ...routine,
                    recovery: {
                        kind: "resolving",
                        procedureKey: action.procedureKey,
                        request: action.request
                    }
                };
            }
            break;
        case "recovery-continuation":
            routine = {
                ...routine,
                recovery: {
                    kind: "continuation",
                    procedureKey: action.procedureKey,
                    request: action.request,
                    resolution: action.resolution
                }
            };
            break;
        case "recovery-succeeded":
            routine = routineStateFromResponse(action.state);
            break;
        case "recovery-failed":
            routine = {
                ...routine,
                recovery: {
                    kind: "error",
                    procedureKey: action.procedureKey,
                    request: action.request,
                    message: action.message
                }
            };
            break;
        case "recovery-cancelled":
            routine = { ...routine, recovery: { kind: "closed" } };
            break;
        case "routine-mutation-started":
            if (routine.status === "ready" && routine.state !== null && !routine.state.readOnly && routine.mutation === null) {
                routine = {
                    ...routine,
                    mutation: { kind: action.kind, entryId: action.entryId },
                    mutationErrorKind: undefined,
                    mutationError: undefined
                };
            }
            break;
        case "routine-mutation-succeeded": {
            const next = routineStateFromResponse(action.state);
            if (action.preserveInventoryView && routine.state?.characterId === action.state.characterId) {
                // Reuse references only for the same persisted occurrence and
                // concept; never retain a reference after its identity changes.
                for (const [id, reference] of Object.entries(next.references)) {
                    const saved = routine.references[id];
                    if (saved && "conceptKey" in saved && "conceptKey" in reference &&
                        saved.conceptKey === reference.conceptKey) next.references[id] = saved;
                }
                next.inventoryChooser = routine.inventoryChooser;
                next.conditionChooser = routine.conditionChooser;
                next.recovery = routine.recovery;
            }
            routine = next;
            break;
        }
        case "routine-mutation-failed":
            routine = {
                ...routine,
                mutationErrorKind: routine.mutation?.kind,
                mutation: null,
                mutationError: action.message
            };
            break;

    }
    return routine;
}

export function createInitialRoutineState(): CharacterRoutineUiState {
    return {
        status: "idle",
        state: null,
        references: {},
        inventoryChooser: { kind: "closed" },
        conditionChooser: { kind: "closed" },
        recovery: { kind: "closed" },
        mutation: null
    };
}

function routineStateFromResponse(state: CharacterStateResponse): CharacterRoutineUiState {
    const normalizedState: CharacterStateResponse = {
        ...state,
        conditions: state.conditions ?? [],
        rulesInputs: state.rulesInputs ?? [],
        hitPointGains: state.hitPointGains ?? [],
        currencyBalances: state.currencyBalances ?? []
    };
    const references: Record<string, RuleReferenceState> = {};
    for (const occurrence of normalizedState.inventoryItemOccurrences) {
        if (occurrence.ruleConceptKey === null) continue;
        references[occurrence.id] = {
            status: "loading",
            conceptKey: occurrence.ruleConceptKey
        };
    }
    for (const acquisition of normalizedState.magicDisplay?.acquisitions ?? []) {
        references["acquired-spell:" + acquisition.spellId] = {
            status: "loading",
            conceptKey: acquisition.spellId
        };
    }
    for (const condition of normalizedState.conditions) {
        if (condition.ruleConceptKey === null) continue;
        references[condition.id] = {
            status: "loading",
            conceptKey: condition.ruleConceptKey
        };
    }
    return {
        status: "ready",
        state: normalizedState,
        references,
        inventoryChooser: { kind: "closed" },
        conditionChooser: { kind: "closed" },
        recovery: { kind: "closed" },
        mutation: null
    };
}


