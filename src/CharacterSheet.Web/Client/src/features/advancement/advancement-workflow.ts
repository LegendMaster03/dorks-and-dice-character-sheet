/**
 * Coordinates advancement preview and application while refreshing builder state and mechanics
 * when saved progression changes.
 */
import {
    clearCharacterBuildChoice,
    setCharacterAdvancementLevel,
    setCharacterBuildChoice,
    type CharacterBuilderChoice
} from "../../builder-api.js";
import {
    getStartingClassEntry,
    getStoredChoiceConceptKey
} from "../../builder-rules.js";
import {
    loadCharacterState,
    setCharacterRulesInput,
    type CharacterStateResponse
} from "../../character-state-api.js";
import type { HostEnvironment } from "../../host-environment.js";
import type { CharacterSheetApplication } from "../../render-lifecycle.js";
import { loadNativeRuleset, searchNativeOptions, type NativeOptionSummary } from "../../rules-core-native-api.js";
import type { BuildStateWorkflow } from "../../core/application/build-state-workflow.js";
import type { PresentationWorkflow } from "../../core/application/presentation-workflow.js";
import { requestErrorMessage } from "../../core/application/request-error.js";
import {
    applyCharacterAdvancement,
    previewCharacterAdvancement,
    type CharacterAdvancementPlan,
    type CharacterClassAdvancementRequest
} from "./advancement-api.js";

export type AdvancementCandidateTarget = "class" | "prestigeClass" | "subclass";

export type AdvancementCandidateChooserState =
    | { kind: "closed" }
    | {
        kind: "open";
        target: AdvancementCandidateTarget;
        query: string;
        status: "idle" | "loading" | "ready" | "error";
        results: NativeOptionSummary[];
        message?: string;
    };

export interface AdvancementWorkflowState {
    open: boolean;
    status: "idle" | "previewing" | "ready" | "applying" | "error";
    request: CharacterClassAdvancementRequest | null;
    plan: CharacterAdvancementPlan | null;
    chooser: AdvancementCandidateChooserState;
    message?: string;
}

export interface AdvancementWorkflow {
    openChooser(target: CharacterBuilderChoice): void;
    closeChooser(): void;
    search(target: CharacterBuilderChoice, query: string): Promise<void>;
    save(
        characterId: string,
        target: CharacterBuilderChoice,
        conceptKey: string
    ): Promise<void>;
    clear(characterId: string, target: CharacterBuilderChoice): Promise<void>;
    setLevel(characterId: string, occurrenceId: string, level: number): Promise<void>;

    current(): Readonly<AdvancementWorkflowState>;
    openAdvancement(): void;
    closeAdvancement(): void;
    backToSelection(): void;
    previewExisting(characterId: string, occurrenceId: string): Promise<void>;
    configureCurrent(characterId: string, occurrenceId: string): Promise<void>;
    openCandidateChooser(target: AdvancementCandidateTarget): void;
    closeCandidateChooser(): void;
    searchCandidates(target: AdvancementCandidateTarget, query: string): Promise<void>;
    selectCandidate(
        characterId: string,
        target: AdvancementCandidateTarget,
        conceptKey: string
    ): Promise<void>;
    reviewHitPointGain(characterId: string, hitDieValue: number): Promise<void>;
    resolveChoice(characterId: string, choiceKey: string, value: string): Promise<void>;
    apply(characterId: string): Promise<void>;
    cancel(): void;
}

let activeAdvancementWorkflow: AdvancementWorkflow | null = null;

export function getActiveAdvancementWorkflow(): AdvancementWorkflow | null {
    return activeAdvancementWorkflow;
}

export function createAdvancementWorkflow(
    application: CharacterSheetApplication,
    buildState: BuildStateWorkflow,
    presentation: PresentationWorkflow,
    environment: HostEnvironment
): AdvancementWorkflow {
    let workflowState: AdvancementWorkflowState = createInitialWorkflowState();
    let previewSequence = 0;
    let candidateSearchSequence = 0;

    function setWorkflowState(next: AdvancementWorkflowState): void {
        workflowState = next;
        application.dispatch({ type: "rerender" });
    }

    async function search(
        target: CharacterBuilderChoice,
        query: string
    ): Promise<void> {
        const normalizedQuery = query.trim();
        application.dispatch({
            type: "chooser-load-started",
            target,
            query: normalizedQuery
        });
        try {
            if (target !== "startingClass") {
                throw new Error(
                    "This selection is not available through the native Rules Core catalog yet.");
            }
            const metadata = await loadNativeRuleset(environment);
            const catalog = await searchNativeOptions(
                environment, metadata, "class", normalizedQuery, 100);
            const results = catalog.options;
            application.dispatch({
                type: "chooser-loaded",
                target,
                query: normalizedQuery,
                results
            });
        } catch (error) {
            application.dispatch({
                type: "chooser-load-failed",
                target,
                query: normalizedQuery,
                message: requestErrorMessage(error)
            });
        }
    }

    async function mutate(
        characterId: string,
        target: CharacterBuilderChoice,
        operation: () => ReturnType<typeof setCharacterBuildChoice>
    ): Promise<void> {
        application.dispatch({ type: "selection-save-started", target });
        try {
            const build = await operation();
            application.dispatch({ type: "selection-saved", build });
            await buildState.resolveReferences(build);
            await presentation.load(characterId);
        } catch (error) {
            application.dispatch({
                type: "selection-save-failed",
                message: requestErrorMessage(error)
            });
        }
    }

    async function preview(
        characterId: string,
        request: CharacterClassAdvancementRequest
    ): Promise<void> {
        const requestSequence = ++previewSequence;
        // A candidate search started before this preview can no longer
        // replace the selection currently being reviewed.
        candidateSearchSequence++;
        setWorkflowState({
            ...workflowState,
            open: true,
            status: "previewing",
            // The preceding plan is tied to a different request and must not authorize Apply.
            plan: null,
            request,
            chooser: { kind: "closed" },
            message: undefined
        });
        try {
            const plan = await previewCharacterAdvancement(
                environment,
                characterId,
                request);
            if (requestSequence !== previewSequence) return;
            setWorkflowState({
                open: true,
                status: "ready",
                request,
                plan,
                chooser: { kind: "closed" }
            });
        } catch (error) {
            if (requestSequence !== previewSequence) return;
            setWorkflowState({
                ...workflowState,
                open: true,
                status: "error",
                request,
                plan: null,
                chooser: { kind: "closed" },
                message: requestErrorMessage(error)
            });
        }
    }

    function classConceptKeyForCurrentRequest(): string | null {
        if (workflowState.plan?.advancementKind !== "prestigeClass"
            && workflowState.plan?.classConceptKey) {
            return workflowState.plan.classConceptKey;
        }
        if (workflowState.request?.classConceptKey) {
            return workflowState.request.classConceptKey;
        }
        const occurrenceId = workflowState.request?.classAdvancementEntryId;
        const build = buildState.current().build;
        if (occurrenceId === undefined || occurrenceId === null || build === null) {
            return null;
        }
        return build.progressionEntries.find(value => value.id === occurrenceId)?.ruleConceptKey ?? null;
    }

    async function searchCandidates(
        target: AdvancementCandidateTarget,
        query: string
    ): Promise<void> {
        const normalizedQuery = query.trim();
        const sequence = ++candidateSearchSequence;
        setWorkflowState({
            ...workflowState,
            open: true,
            chooser: {
                kind: "open",
                target,
                query: normalizedQuery,
                status: "loading",
                results: []
            },
            message: undefined
        });
        try {
            if (target !== "class") {
                throw new Error(
                    "Native eligibility for this advancement category is not implemented yet.");
            }
            const metadata = await loadNativeRuleset(environment);
            const catalog = await searchNativeOptions(
                environment, metadata, "class", normalizedQuery, 100);
            const owned = new Set(
                (buildState.current().build?.progressionEntries ?? [])
                    .filter(value => value.kind === "class")
                    .map(value => value.ruleConceptKey));
            const results = catalog.options.filter(rule => !owned.has(rule.id));
            if (sequence !== candidateSearchSequence ||
                workflowState.chooser.kind !== "open" ||
                workflowState.chooser.target !== target ||
                workflowState.chooser.query !== normalizedQuery) return;
            setWorkflowState({
                ...workflowState,
                chooser: {
                    kind: "open",
                    target,
                    query: normalizedQuery,
                    status: "ready",
                    results
                }
            });
        } catch (error) {
            if (sequence !== candidateSearchSequence ||
                workflowState.chooser.kind !== "open" ||
                workflowState.chooser.target !== target ||
                workflowState.chooser.query !== normalizedQuery) return;
            setWorkflowState({
                ...workflowState,
                chooser: {
                    kind: "open",
                    target,
                    query: normalizedQuery,
                    status: "error",
                    results: [],
                    message: requestErrorMessage(error)
                }
            });
        }
    }

    async function resolveRoutineReferences(state: CharacterStateResponse): Promise<void> {
        const targets = [
            ...state.inventoryItemOccurrences
                .filter(value => value.ruleConceptKey !== null)
                .map(value => ({ id: value.id, conceptKey: value.ruleConceptKey! })),
            ...Array.from(new Set((state.magicDisplay?.acquisitions ?? []).map(value => value.spellId)))
                .map(conceptKey => ({ id: "acquired-spell:" + conceptKey, conceptKey })),
            ...(state.conditions ?? [])
                .filter(value => value.ruleConceptKey !== null)
                .map(value => ({ id: value.id, conceptKey: value.ruleConceptKey! }))
        ];

        // Routine option identities are not yet in the native summary catalog.
        // Do not resurrect the removed concept-detail API as a display fallback.
        for (const target of targets) {
            application.dispatch({
                type: "routine-reference-resolved",
                occurrenceId: target.id,
                conceptKey: target.conceptKey,
                reference: { status: "unavailable", conceptKey: target.conceptKey }
            });
        }
    }

    async function refreshRoutine(characterId: string): Promise<void> {
        application.dispatch({ type: "routine-load-started" });
        try {
            const state = await loadCharacterState(environment, characterId);
            application.dispatch({ type: "routine-loaded", state });
            await resolveRoutineReferences(state);
        } catch (error) {
            application.dispatch({
                type: "routine-load-failed",
                message: requestErrorMessage(error)
            });
        }
    }

    const workflow: AdvancementWorkflow = {
        openChooser(target: CharacterBuilderChoice): void {
            application.dispatch({ type: "chooser-opened", target });
            void search(target, "");
        },

        closeChooser(): void {
            application.dispatch({ type: "chooser-closed" });
        },

        search,

        async save(characterId, target, conceptKey): Promise<void> {
            const classId = target === "subclass"
                ? buildState.currentStartingClassId()
                : undefined;
            await mutate(
                characterId,
                target,
                () => setCharacterBuildChoice(
                    environment,
                    characterId,
                    target,
                    conceptKey,
                    classId));
        },

        async clear(characterId, target): Promise<void> {
            const classId = target === "subclass"
                ? buildState.currentStartingClassId()
                : undefined;
            await mutate(
                characterId,
                target,
                () => clearCharacterBuildChoice(
                    environment,
                    characterId,
                    target,
                    classId));
        },

        async setLevel(characterId, occurrenceId, level): Promise<void> {
            application.dispatch({
                type: "advancement-level-save-started",
                occurrenceId
            });
            try {
                const build = await setCharacterAdvancementLevel(
                    environment,
                    characterId,
                    occurrenceId,
                    level);
                application.dispatch({ type: "advancement-level-saved", build });
                await buildState.resolveReferences(build);
                await presentation.load(characterId);
            } catch (error) {
                application.dispatch({
                    type: "advancement-level-save-failed",
                    occurrenceId,
                    message: requestErrorMessage(error)
                });
            }
        },

        current(): Readonly<AdvancementWorkflowState> {
            return workflowState;
        },

        openAdvancement(): void {
            previewSequence++;
            candidateSearchSequence++;
            setWorkflowState({
                ...createInitialWorkflowState(),
                open: true
            });
        },

        closeAdvancement(): void {
            previewSequence++;
            candidateSearchSequence++;
            setWorkflowState(createInitialWorkflowState());
        },

        backToSelection(): void {
            previewSequence++;
            candidateSearchSequence++;
            setWorkflowState({
                ...createInitialWorkflowState(),
                open: true
            });
        },

        async configureCurrent(characterId, occurrenceId): Promise<void> {
            const entry = buildState.current().build?.progressionEntries.find(value => value.id === occurrenceId);
            if (entry?.kind !== "class") return;
            await preview(characterId, { classAdvancementEntryId: occurrenceId,
                configureCurrentLevel: true, expectedClassLevel: entry.level ?? 0 });
        },

        async previewExisting(characterId, occurrenceId): Promise<void> {
            const entry = buildState.current().build?.progressionEntries.find(
                value => value.id === occurrenceId);
            if (entry?.kind === "prestigeClass") {
                await preview(characterId, {
                    prestigeClassAdvancementEntryId: occurrenceId
                });
                return;
            }
            await preview(characterId, {
                classAdvancementEntryId: occurrenceId,
                expectedClassLevel: entry?.level ?? 0
            });
        },

        openCandidateChooser(target): void {
            previewSequence++;
            candidateSearchSequence++;
            setWorkflowState({
                ...workflowState,
                open: true,
                plan: target === "subclass" ? workflowState.plan : null,
                request: target === "subclass" ? workflowState.request : null,
                chooser: {
                    kind: "open",
                    target,
                    query: "",
                    status: "idle",
                    results: []
                },
                message: undefined
            });
            void searchCandidates(target, "");
        },

        closeCandidateChooser(): void {
            candidateSearchSequence++;
            setWorkflowState({
                ...workflowState,
                chooser: { kind: "closed" }
            });
        },

        searchCandidates,

        async selectCandidate(characterId, target, conceptKey): Promise<void> {
            if (target === "class") {
                await preview(characterId, { classConceptKey: conceptKey });
                return;
            }
            if (target === "prestigeClass") {
                await preview(characterId, { prestigeClassConceptKey: conceptKey });
                return;
            }
            if (workflowState.request === null) {
                setWorkflowState({
                    ...workflowState,
                    status: "error",
                    chooser: { kind: "closed" },
                    message: "Preview a Class advancement before choosing a Subclass."
                });
                return;
            }
            await preview(characterId, {
                ...workflowState.request,
                subclassConceptKey: conceptKey
            });
        },

        async reviewHitPointGain(characterId, hitDieValue): Promise<void> {
            if (workflowState.request === null) return;
            await preview(characterId, {
                ...workflowState.request,
                hitDieValue
            });
        },

        async resolveChoice(characterId, choiceKey, value): Promise<void> {
            if (workflowState.request === null) return;
            await preview(characterId, {
                ...workflowState.request,
                selectedOptions: { ...workflowState.request.selectedOptions, [choiceKey]: value }
            });
        },

        async apply(characterId): Promise<void> {
            if (workflowState.request === null
                || workflowState.status !== "ready"
                || workflowState.plan === null
                || !workflowState.plan.canApply) {
                return;
            }
            previewSequence++;
            candidateSearchSequence++;
            const request = workflowState.request;
            setWorkflowState({
                ...workflowState,
                status: "applying",
                chooser: { kind: "closed" },
                message: undefined
            });
            try {
                const result = await applyCharacterAdvancement(
                    environment,
                    characterId,
                    request);
                workflowState = {
                    open: true,
                    status: "ready",
                    request: null,
                    plan: result.plan,
                    chooser: { kind: "closed" }
                };
                application.dispatch({ type: "builder-loaded", build: result.build });
                await Promise.all([
                    buildState.resolveReferences(result.build),
                    refreshRoutine(characterId),
                    presentation.load(characterId)
                ]);
                application.dispatch({ type: "rerender" });
            } catch (error) {
                setWorkflowState({
                    ...workflowState,
                    status: "error",
                    request,
                    message: requestErrorMessage(error)
                });
            }
        },

        cancel(): void {
            workflow.backToSelection();
        }
    };

    activeAdvancementWorkflow = workflow;
    return workflow;
}

function createInitialWorkflowState(): AdvancementWorkflowState {
    return {
        open: false,
        status: "idle",
        request: null,
        plan: null,
        chooser: { kind: "closed" }
    };
}
