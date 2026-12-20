/**
 * Coordinates owner-scoped Origin drafts and native-only option discovery.
 * No mutation uses browser-provided grants or an evaluated preview as authority.
 */
import type { HostEnvironment } from "../../host-environment.js";
import { loadNativeRuleset, searchNativeOptions,
    type NativeOptionSummary, type NativeRulesetMetadata } from "../../rules-core-native-api.js";
import { CharacterSheetApiError } from "../../character-api.js";
import { requestErrorMessage } from "../../core/application/request-error.js";
import { editableConventional } from "./conventional/model.js";
import { supportsBiologicalDraft } from "./biological/model.js";
import { packConstructDraft, unpackConstructDraft, type ConstructPreview } from "./construct/model.js";
import { decodeSavedConstructPreview, evaluateConstructDraft, loadConstructAllowance } from "./construct/native.js";
import type { NativePreviewEnvelope } from "../guided/contracts.js";
import {
    activateNativeOrigin,
    loadOriginDraft,
    loadOriginState,
    previewOriginProposal,
    saveOriginDraft,
    type NativeOriginDraftView,
    type NativeOriginPreview,
    type NativeOriginSavedState
} from "./origin-api.js";
import {
    createOriginParentSourceInspectionWorkflow,
    type OriginParentSourceInspectionState
} from "./origin-parent-source-workflow.js";
import {
    changeDirectOriginChoice,
    changeDirectOriginIdentity,
    changeMixedNativeParent,
    changeMixedNativeCandidate,
    changeMixedNativeFiniteChoice,
    changeNativeOriginMode,
    createInitialOriginProposal,
    canActivateDirectNativeOrigin,
    isEditableDirectNativeOrigin,
    isEditableMixedNativeOrigin,
    mixedNativeParentSources,
    mixedNativePreviewMatchesDraft,
    originPreviewCandidates,
    requiredDraftOriginChoices,
    type MixedNativeParentSlot
} from "./origin-builder-model.js";

export type OriginChooser =
    | { kind: "closed" }
    | { kind: "open"; category: "species" | "ancestry" | "skill";
        candidateId?: string; requirementId?: string;
        parentSlot?: MixedNativeParentSlot;
        query: string; status: "loading" | "ready" | "error";
        options: readonly NativeOptionSummary[]; error?: string };

export interface OriginUiState {
    status: "idle" | "loading" | "ready" | "error";
    draft: NativeOriginDraftView | null;
    savedState: NativeOriginSavedState | null;
    preview: NativeOriginPreview | null;
    constructPreview?: NativePreviewEnvelope<ConstructPreview> | null;
    /** Draft revision from which this preview was obtained; not an authority token. */
    previewDraftRevision: number | null;
    catalog: NativeRulesetMetadata | null;
    readOnly: boolean;
    chooser: OriginChooser;
    parentSources: OriginParentSourceInspectionState;
    busy: boolean;
    message?: string;
}

export interface OriginWorkflow {
    current(): Readonly<OriginUiState>;
    load(characterId: string): Promise<void>;
    saveConventionalDraft(characterId: string, proposal: NonNullable<OriginUiState["draft"]>["proposal"],
        expectedRevision: number): Promise<void>;
    saveCustomDraft(characterId: string, proposal: NonNullable<OriginUiState["draft"]>["proposal"],
        expectedRevision: number): Promise<void>;
    renewCustomDraft(characterId: string, expectedRevision: number, expectedFingerprint: string | null): Promise<void>;
    openChooser(category: "species" | "ancestry" | "skill",
        candidateId?: string, requirementId?: string,
        parentSlot?: MixedNativeParentSlot): Promise<void>;
    searchChooser(query: string): Promise<void>;
    closeChooser(): void;
    chooseOption(characterId: string, id: string): Promise<void>;
    clearAncestry(characterId: string): Promise<void>;
    setMode(characterId: string, mode: "direct" | "mixed"): Promise<void>;
    clearMixedParent(characterId: string, slot: MixedNativeParentSlot): Promise<void>;
    setFiniteChoice(characterId: string, candidateId: string,
        requirementId: string, ids: string | null | readonly string[]): Promise<void>;
    toggleMixedCandidate(characterId: string, candidateId: string,
        selected: boolean): Promise<void>;
    activate(characterId: string): Promise<void>;
    refreshDraft(characterId: string): Promise<void>;
    loadParentOptions(characterId: string): Promise<void>;
    selectParentSource(characterId: string, contributorId: string,
        parentCharacterId: string): void;
    reviewParentSources(characterId: string): Promise<void>;
}

export function createOriginWorkflow(
    environment: HostEnvironment, notify: () => void
): OriginWorkflow {
    const parentSources = createOriginParentSourceInspectionWorkflow(
        environment, () => update({ parentSources: parentSources.current() }));
    let state: OriginUiState = {
        status: "idle", draft: null, savedState: null, preview: null,
        previewDraftRevision: null, catalog: null,
        readOnly: false, chooser: { kind: "closed" },
        parentSources: parentSources.current(), busy: false
    };
    let currentCharacterId: string | null = null;
    let sequence = 0;
    let searchSequence = 0;

    function update(partial: Partial<OriginUiState>): void {
        state = { ...state, ...partial };
        notify();
    }

    async function load(characterId: string): Promise<void> {
        parentSources.reset();
        const token = ++sequence;
        currentCharacterId = characterId;
        update({
            status: "loading", draft: null, savedState: null, preview: null, constructPreview: null,
            previewDraftRevision: null, catalog: null, chooser: { kind: "closed" }, message: undefined
        });
        try {
            const [draft, authorized, catalog] = await Promise.all([
                loadOriginDraft(environment, characterId),
                loadOriginState(environment, characterId),
                loadNativeRuleset(environment)
            ]);
            if (token !== sequence) return;
            let preview = draft.preview ?? null;
            let previewError: string | undefined;
            let constructPreview: NativePreviewEnvelope<ConstructPreview> | null = null;
            if (draft.draft !== null && authorized.savedState === null && preview === null) {
                try {
                    const construct = unpackConstructDraft(draft.draft.proposal);
                    if (construct) {
                        if (draft.draft.fingerprint !== catalog.fingerprint || draft.draft.rulesetId !== catalog.rulesetId)
                            throw new Error("The saved Construct draft requires review against updated native rules.");
                        constructPreview = await evaluateConstructDraft(environment, catalog, construct);
                    } else {
                        const savedParents = draft.draft.proposal.contributors.some(c => c !== null &&
                            typeof c === "object" && "source" in c && c.source !== null &&
                            typeof c.source === "object" && "kind" in c.source &&
                            (c.source.kind === 1 || c.source.kind === "ManifestedProfile"));
                        if (savedParents)
                            throw new Error("The saved parent could not be reverified. Remove that parent or reload after checking its Origin.");
                        preview = await previewOriginProposal(environment,
                            draft.draft.rulesetId, draft.draft.fingerprint,
                            draft.draft.proposal);
                    }
                } catch (error) {
                    previewError = requestErrorMessage(error);
                }
            }
            if (token !== sequence) return;
            update({
                status: "ready", draft: draft.draft,
                savedState: authorized.savedState, readOnly: authorized.readOnly,
                catalog, preview, constructPreview,
                previewDraftRevision: preview === null && constructPreview === null ? null : draft.draft?.revision ?? null,
                message: previewError,
                chooser: { kind: "closed" }, busy: false
            });
            if (draft.draft !== null && authorized.savedState === null &&
                isEditableMixedNativeOrigin(draft.draft.proposal)) {
                parentSources.prepare(characterId, draft.draft.revision,
                    mixedNativeParentSources(draft.draft.proposal)
                        .filter(source => source.sourceId !== null)
                        .map(source => ({
                            contributorId: source.slot, sourceId: source.sourceId!
                        })));
            }
        } catch (error) {
            if (token !== sequence) return;
            update({
                status: "error", draft: null, savedState: null,
                preview: null, constructPreview: null, previewDraftRevision: null,
                catalog: null, message: requestErrorMessage(error),
                chooser: { kind: "closed" }, busy: false
            });
        }
    }

    /** An older draft or stale native response must not be used as an offer list. */
    function currentPreviewReady(): boolean {
        return state.draft !== null && state.catalog !== null &&
            state.preview?.previewOnly === true &&
            state.preview.contentChangedSinceRequest !== true &&
            state.preview.rulesetId === state.catalog.rulesetId &&
            state.preview.fingerprint === state.catalog.fingerprint &&
            state.draft.rulesetId === state.catalog.rulesetId &&
            state.draft.fingerprint === state.catalog.fingerprint &&
            state.previewDraftRevision === state.draft.revision &&
            state.preview.result.evaluatedProposal !== null &&
            typeof state.preview.result.evaluatedProposal === "object" &&
            !Array.isArray(state.preview.result.evaluatedProposal) &&
            (state.preview.result.evaluatedProposal as { id?: unknown }).id ===
                state.draft.proposal.id &&
            (!isEditableMixedNativeOrigin(state.draft.proposal) ||
                mixedNativePreviewMatchesDraft(state.preview, state.draft.proposal));
    }

    async function searchChooser(query: string): Promise<void> {
        const chooser = state.chooser;
        if (chooser.kind !== "open" || state.catalog === null) return;
        const token = ++searchSequence;
        const key = `${chooser.category}:${chooser.candidateId ?? ""}:${chooser.requirementId ?? ""}:${chooser.parentSlot ?? ""}`;
        update({
            chooser: { ...chooser, query, status: "loading", options: [], error: undefined }
        });
        try {
            const page = await searchNativeOptions(environment, state.catalog,
                chooser.category, query, 100);
            const current = state.chooser;
            if (token !== searchSequence || current.kind !== "open" ||
                `${current.category}:${current.candidateId ?? ""}:${current.requirementId ?? ""}:${current.parentSlot ?? ""}` !== key) return;
            update({ chooser: { ...current, query, status: "ready",
                options: page.options, error: undefined } });
        } catch (error) {
            const current = state.chooser;
            if (token !== searchSequence || current.kind !== "open") return;
            update({ chooser: { ...current, query, status: "error",
                options: [], error: requestErrorMessage(error) } });
        }
    }

    async function openChooser(category: "species" | "ancestry" | "skill",
        candidateId?: string, requirementId?: string,
        parentSlot?: MixedNativeParentSlot): Promise<void> {
        const proposal = state.draft?.proposal ?? createInitialOriginProposal(
            currentCharacterId ?? "");
        const editableDirect = isEditableDirectNativeOrigin(proposal);
        const editableMixed = isEditableMixedNativeOrigin(proposal);
        if (state.status !== "ready" || state.busy || state.readOnly ||
            state.savedState !== null || state.catalog === null ||
            (!editableDirect && !editableMixed) ||
            (editableMixed && (category === "skill" || parentSlot === undefined)) ||
            (editableDirect && parentSlot !== undefined) ||
            (category === "skill" && (!currentPreviewReady() ||
                !requiredDraftOriginChoices(state.preview, proposal).some(c =>
                    c.candidateId === candidateId && c.requirementId === requirementId &&
                    c.optionCatalogId === "any-native-skill")))) return;
        ++searchSequence;
        update({ chooser: { kind: "open", category, candidateId, requirementId,
            parentSlot, query: "", status: "loading", options: [] },
            message: undefined });
        await searchChooser("");
    }

    function closeChooser(): void {
        ++searchSequence;
        update({ chooser: { kind: "closed" } });
    }

    async function saveProposal(characterId: string,
        proposal: NonNullable<OriginUiState["draft"]>["proposal"]): Promise<boolean> {
        if (currentCharacterId !== characterId || state.status !== "ready" ||
            state.busy || state.readOnly || state.savedState !== null ||
            state.catalog === null) return false;
        const token = ++sequence;
        const expectedRevision = state.draft?.revision ?? 0;
        // Editing a draft invalidates every previous proposed parent binding,
        // including responses to native requests already in flight.
        parentSources.reset();
        update({ busy: true, message: undefined });
        try {
            const response = await saveOriginDraft(environment, characterId,
                state.catalog.rulesetId, state.catalog.fingerprint,
                proposal, expectedRevision);
            if (token !== sequence) return false;
            if (!response.draft || response.draft.characterId !== characterId ||
                response.draft.revision !== expectedRevision + 1 ||
                response.draft.proposal.id !== proposal.id ||
                response.draft.proposal.method.ruleId !== proposal.method.ruleId ||
                response.draft.proposal.method.methodId !== proposal.method.methodId)
                throw new Error("The server did not confirm the requested Origin draft revision.");
            const previewDrifted = response.preview?.contentChangedSinceRequest === true ||
                (response.preview !== null && response.preview !== undefined &&
                 response.preview.fingerprint !== state.catalog?.fingerprint);
            let constructPreview: NativePreviewEnvelope<ConstructPreview> | null = null;
            let constructPreviewError: string | undefined;
            if (unpackConstructDraft(proposal)) {
                try {
                    if (!state.catalog) throw new Error("Native catalog is unavailable.");
                    constructPreview = decodeSavedConstructPreview(response.constructPreview, state.catalog);
                } catch (error) {
                    constructPreviewError = requestErrorMessage(error);
                }
            }
            update({ busy: false, draft: response.draft,
                preview: response.preview ?? null, constructPreview,
                previewDraftRevision: response.preview == null && constructPreview === null ? null :
                    response.draft?.revision ?? null,
                chooser: { kind: "closed" },
                message: previewDrifted
                    ? "Native content changed during this save. Reload the Origin before approving or activating."
                    : constructPreviewError ?? (response.preview == null && constructPreview === null
                        ? "Origin saved, but the native evaluation is not available."
                        : undefined) });
            if (response.draft !== null &&
                isEditableMixedNativeOrigin(response.draft.proposal)) {
                parentSources.prepare(characterId, response.draft.revision,
                    mixedNativeParentSources(response.draft.proposal)
                        .filter(source => source.sourceId !== null)
                        .map(source => ({
                            contributorId: source.slot, sourceId: source.sourceId!
                        })));
            }
            return true;
        } catch (error) {
            if (token !== sequence) return false;
            // A 409 is an optimistic-concurrency conflict, not an instruction
            // to automatically overwrite a newer independently edited draft.
            update({ busy: false, message: error instanceof CharacterSheetApiError
                && error.status === 409
                    ? "Origin changed in another session. Reload before editing."
                    : requestErrorMessage(error) });
            return false;
        }
    }

    async function chooseOption(characterId: string, id: string): Promise<void> {
        if (state.status !== "ready" || state.chooser.kind !== "open" ||
            state.catalog === null || state.savedState !== null ||
            !state.chooser.options.some(option => option.id === id)) return;
        const chooser = state.chooser;
        const draft = state.draft?.proposal ??
            createInitialOriginProposal(characterId);
        if (isEditableMixedNativeOrigin(draft)) {
            if (!chooser.parentSlot || chooser.category === "skill" ||
                !id.startsWith(chooser.category + ".")) return;
            await saveProposal(characterId, changeMixedNativeParent(
                draft, chooser.parentSlot, id));
            return;
        }
        if (!isEditableDirectNativeOrigin(draft)) return;
        if (chooser.category === "skill") {
            if (!chooser.candidateId || !chooser.requirementId ||
                !currentPreviewReady() ||
                !requiredDraftOriginChoices(state.preview, draft).some(choice =>
                    choice.candidateId === chooser.candidateId &&
                    choice.requirementId === chooser.requirementId &&
                    choice.optionCatalogId === "any-native-skill" &&
                    choice.minimum === 1 && choice.maximum === 1)) return;
            await saveProposal(characterId, changeDirectOriginChoice(draft,
                chooser.candidateId, chooser.requirementId, [id]));
        } else {
            if (chooser.category === "ancestry" && !draft.selectedSpeciesId) return;
            await saveProposal(characterId, changeDirectOriginIdentity(draft,
                chooser.category, id));
        }
    }

    async function clearAncestry(characterId: string): Promise<void> {
        const proposal = state.draft?.proposal;
        if (!proposal || !isEditableDirectNativeOrigin(proposal)) return;
        await saveProposal(characterId, changeDirectOriginIdentity(
            proposal, "ancestry", null));
    }

    async function setMode(characterId: string, mode: "direct" | "mixed"): Promise<void> {
        if (state.status !== "ready" || state.busy || state.savedState !== null ||
            state.readOnly) return;
        const proposal = state.draft?.proposal ??
            createInitialOriginProposal(characterId);
        if (!isEditableDirectNativeOrigin(proposal) &&
            !isEditableMixedNativeOrigin(proposal)) return;
        await saveProposal(characterId, changeNativeOriginMode(proposal, mode));
    }

    async function clearMixedParent(characterId: string,
        slot: MixedNativeParentSlot): Promise<void> {
        const proposal = state.draft?.proposal;
        if (proposal === undefined || !isEditableMixedNativeOrigin(proposal)) return;
        await saveProposal(characterId, changeMixedNativeParent(
            proposal, slot, null));
    }

    async function setFiniteChoice(characterId: string, candidateId: string,
        requirementId: string, ids: string | null | readonly string[]): Promise<void> {
        const proposal = state.draft?.proposal;
        if (!proposal || !currentPreviewReady()) return;
        const chosen = ids === null ? [] : typeof ids === "string" ? [ids] : [...ids];
        const choice = requiredDraftOriginChoices(state.preview, proposal).find(c =>
            c.candidateId === candidateId && c.requirementId === requirementId);
        if (!choice || choice.finiteOptions === null || choice.optionCatalogId !== null ||
            chosen.length > choice.maximum || new Set(chosen).size !== chosen.length ||
            !chosen.every(id => choice.finiteOptions?.includes(id))) return;
        if (isEditableDirectNativeOrigin(proposal)) {
            await saveProposal(characterId, changeDirectOriginChoice(
                proposal, candidateId, requirementId, chosen));
        } else if (isEditableMixedNativeOrigin(proposal) && state.preview !== null) {
            await saveProposal(characterId, changeMixedNativeFiniteChoice(
                proposal, state.preview, candidateId, requirementId, chosen));
        }
    }

    async function toggleMixedCandidate(characterId: string, candidateId: string,
        selected: boolean): Promise<void> {
        const proposal = state.draft?.proposal;
        if (!proposal || !isEditableMixedNativeOrigin(proposal) ||
            !currentPreviewReady() || state.preview === null) return;
        const offered = originPreviewCandidates(state.preview, proposal).find(c =>
            c.id === candidateId);
        const inDraft = proposal.manifestations.some(m => m.candidateId === candidateId);
        if (selected ? !offered || inDraft : !inDraft) return;
        try {
            await saveProposal(characterId, changeMixedNativeCandidate(
                proposal, state.preview, candidateId, selected));
        } catch (error) {
            update({ message: requestErrorMessage(error) });
        }
    }

    async function activate(characterId: string): Promise<void> {
        if (state.status !== "ready" || state.savedState !== null || state.readOnly ||
            state.busy || state.draft === null ||
            !canActivateDirectNativeOrigin(state.draft.proposal, state.preview) ||
            !currentPreviewReady() || currentCharacterId !== characterId) return;
        const token = ++sequence;
        update({ busy: true, message: undefined });
        try {
            await activateNativeOrigin(environment, characterId, state.draft.revision);
            if (token !== sequence) return;
            await load(characterId);
        } catch (error) {
            if (token !== sequence) return;
            update({ busy: false, message: requestErrorMessage(error) });
        }
    }

    /**
     * A content fingerprint is a review snapshot, never an access capability.
     * Re-read both the draft and active catalog before explicitly renewing an
     * outdated proposal. The server checks ownership, editability, preview,
     * and the exact draft revision again. This never approves the proposal.
     */
    async function refreshDraft(characterId: string): Promise<void> {
        if (currentCharacterId !== characterId || state.status !== "ready" ||
            state.busy || state.readOnly || state.savedState !== null ||
            state.draft === null || state.catalog === null ||
            (!isEditableDirectNativeOrigin(state.draft.proposal) &&
             !isEditableMixedNativeOrigin(state.draft.proposal))) return;

        // Refresh current Site access, current draft revision and current
        // native catalog. Do not write the earlier in-memory draft.
        await load(characterId);
        if (currentCharacterId !== characterId || state.status !== "ready" ||
            state.busy || state.readOnly || state.savedState !== null ||
            state.draft === null || state.catalog === null ||
            (!isEditableDirectNativeOrigin(state.draft.proposal) &&
             !isEditableMixedNativeOrigin(state.draft.proposal))) return;

        if (state.draft.rulesetId === state.catalog.rulesetId &&
            state.draft.fingerprint === state.catalog.fingerprint &&
            state.preview?.contentChangedSinceRequest !== true)
            return;

        // Revision changes invalidate the DM's previous candidate review
        // even if the owner left every proposed choice unchanged.
        await saveProposal(characterId, state.draft.proposal);
    }

    async function loadParentOptions(characterId: string): Promise<void> {
        if (currentCharacterId !== characterId || state.status !== "ready" ||
            state.busy || state.savedState !== null ||
            !state.draft || !isEditableMixedNativeOrigin(state.draft.proposal)) return;
        await parentSources.loadOptions();
    }

    function selectParentSource(characterId: string, contributorId: string,
        parentCharacterId: string): void {
        if (currentCharacterId !== characterId || state.status !== "ready" ||
            state.busy || state.savedState !== null ||
            !state.draft || !isEditableMixedNativeOrigin(state.draft.proposal)) return;
        parentSources.select(contributorId, parentCharacterId);
    }

    async function reviewParentSources(characterId: string): Promise<void> {
        if (currentCharacterId !== characterId || state.status !== "ready" ||
            state.busy || state.savedState !== null ||
            !state.draft || !isEditableMixedNativeOrigin(state.draft.proposal)) return;
        await parentSources.review();
    }

    return {
        current: () => state, load,
        async saveConventionalDraft(characterId, proposal, expectedRevision) {
            if (currentCharacterId !== characterId || state.status !== "ready" || state.busy ||
                state.readOnly || state.savedState || !state.catalog ||
                (state.draft?.revision ?? 0) !== expectedRevision || !editableConventional(proposal) ||
                (state.draft && (!editableConventional(state.draft.proposal) ||
                    state.draft.rulesetId !== state.catalog.rulesetId || state.draft.fingerprint !== state.catalog.fingerprint)))
                throw new Error("The Origin draft changed. Reload before saving.");
            if (!await saveProposal(characterId, proposal))
                throw new Error(state.message ?? "The Origin draft save was not confirmed.");
        },
        async saveCustomDraft(characterId, proposal, expectedRevision) {
            const isSupported = (p: NonNullable<OriginUiState["draft"]>["proposal"]) =>
                editableConventional(p) || supportsBiologicalDraft(p) || unpackConstructDraft(p) !== null;
            if (currentCharacterId !== characterId || state.status !== "ready" || state.busy ||
                state.readOnly || state.savedState || !state.catalog ||
                (state.draft?.revision ?? 0) !== expectedRevision || !isSupported(proposal) ||
                (state.draft && (!isSupported(state.draft.proposal) ||
                    state.draft.rulesetId !== state.catalog.rulesetId || state.draft.fingerprint !== state.catalog.fingerprint)))
                throw new Error("The Origin draft changed or is not editable. Reload before saving.");
            // Never treat a concurrent load or failed save as a successful
            // write merely because the new revision is visible.
            if (!await saveProposal(characterId, proposal))
                throw new Error(state.message ?? "The Origin draft save was not confirmed.");
        },
        async renewCustomDraft(characterId, expectedRevision, expectedFingerprint) {
            // Explicit review only. Re-read authorization, the draft and current
            // rules. Never overwrite a concurrent edit or migrate ruleset identity.
            await load(characterId);
            const draft = state.draft, metadata = state.catalog;
            if (currentCharacterId !== characterId || state.status !== "ready" || state.busy ||
                state.readOnly || state.savedState || !draft || !metadata ||
                draft.revision !== expectedRevision || draft.fingerprint !== expectedFingerprint ||
                draft.rulesetId !== metadata.rulesetId)
                throw new Error("The saved Origin changed or requires ruleset migration. Reload before editing.");
            const construct = unpackConstructDraft(draft.proposal);
            if (!construct && !supportsBiologicalDraft(draft.proposal))
                throw new Error("This saved Origin requires a separate review.");
            let proposal = draft.proposal;
            if (construct) {
                const allowance = await loadConstructAllowance(environment, metadata);
                proposal = packConstructDraft({ ...construct, assembly: { ...construct.assembly, initialAllowance: allowance } });
            }
            if (currentCharacterId !== characterId || state.draft !== draft || state.catalog !== metadata ||
                state.busy || state.readOnly || state.savedState)
                throw new Error("The saved Origin changed during review.");
            if (!await saveProposal(characterId, proposal))
                throw new Error(state.message ?? "The Origin review could not be saved.");
        },
        openChooser, searchChooser, closeChooser,
        chooseOption, clearAncestry, setMode, clearMixedParent,
        setFiniteChoice, toggleMixedCandidate, activate, refreshDraft,
        loadParentOptions, selectParentSource,
        reviewParentSources
    };
}
