import type { HostEnvironment } from "../../host-environment.js";
import { loadNativeRuleset, type NativeRulesetMetadata } from "../../rules-core-native-api.js";
import { createButton, createElement, createSectionCard } from "../../ui/components.js";
import type { CompetencyCollectionView } from "../../ui/character-mechanics.js";
import type { DraftView, EvaluationView, RuleNode } from "../guided/contracts.js";
import { createStoredExperienceHost, evaluateExperienceDraft, ExperienceDraftConflict, loadExperienceTitleCatalog } from "./api.js";
import type { ExperienceCatalog, ExperienceDraft, ExperiencePreview, SourceChange } from "./model.js";
import { renderExperienceEquipment, renderExperienceWorkspace } from "./workspace.js";

/** One character-scoped editing session. The server owns all durable choices;
 * a failed request retains only the pending edit for an explicit retry. */
export function createExperienceWorkflow(environment: HostEnvironment, characterId: string,
    notify: () => void, refreshBuild: () => Promise<void>) {
    let metadata: NativeRulesetMetadata | null = null;
    let catalog: ExperienceCatalog | null = null;
    let draft: DraftView<ExperienceDraft> | null = null;
    let preview: EvaluationView<ExperiencePreview> | null = null;
    let pending: ExperienceDraft | null = null;
    let sourceChange: (SourceChange & { draftRevision: number }) | null = null;
    let decision = "upbringing", query = "", inspectedId: string | null = null;
    let busy = false, started = false, error: string | null = null;
    let generation = 0;
    const message = (e: unknown) => e instanceof Error ? e.message : "Life Experiences request failed.";

    async function evaluate(token: number) {
        if (!draft || !metadata || draft.saveStatus === "stale") return;
        const result = await evaluateExperienceDraft(environment, metadata, draft);
        if (token === generation) preview = result;
    }
    async function load() {
        if (busy) return;
        started = true; busy = true; error = null; preview = null; sourceChange = null;
        const token = ++generation;
        notify();
        try {
            const rules = await loadNativeRuleset(environment);
            const [options, saved] = await Promise.all([loadExperienceTitleCatalog(environment, rules),
                createStoredExperienceHost(environment, rules).load(characterId)]);
            if (token !== generation) return;
            metadata = rules; catalog = options; draft = saved; pending = null;
            await evaluate(token);
        } catch (e) { if (token === generation) error = message(e); }
        finally { if (token === generation) { busy = false; notify(); } }
    }
    async function save(proposal: ExperienceDraft) {
        if (busy || !draft || !metadata || draft.readOnly) return;
        const previous = draft, token = ++generation;
        pending = proposal; busy = true; preview = null; error = null; sourceChange = null;
        draft = { ...previous, saveStatus: "saving" };
        notify();
        try {
            const saved = await createStoredExperienceHost(environment, metadata).save(characterId, previous.revision, proposal);
            if (token !== generation) return;
            draft = saved; pending = null;
        } catch (e) {
            if (token === generation) {
                error = message(e);
                draft = { ...previous, saveStatus: e instanceof ExperienceDraftConflict ? "conflict" : "failed" };
            }
        }
        if (token === generation && pending === null) {
            try { await refreshBuild(); await evaluate(token); }
            catch (e) { error = message(e); }
        }
        if (token === generation) { busy = false; notify(); }
    }
    function render(readOnly: boolean, openEquipment: () => void, mode?: "equipment" | "editor", training?: CompetencyCollectionView): HTMLElement {
        if (!started) { started = true; queueMicrotask(() => void load()); }
        const disabled = readOnly || busy || !!draft?.readOnly;
        const shell = createElement("div", "dd-life-experiences");
        if (error) shell.append(createElement("p", undefined, error));
        if (!draft || !catalog || !metadata) {
            shell.append(createSectionCard("Life Experiences"));
            shell.append(createElement("p", undefined, busy || !error ? "Loading Life Experiences…" : "Life Experiences are unavailable."));
        } else if (mode === "equipment") {
            shell.append(preview ? renderExperienceEquipment({ evaluation: preview, catalog, draft, readOnly: true }) :
                createElement("p", undefined, "Life Experiences equipment intentions: select a source and review its current benefits."));
        } else {
            shell.append(renderExperienceWorkspace({ characterId, catalog, draft, preview, readOnly: disabled,
                decisionId: decision, navigate: id => { decision = id; query = ""; inspectedId = null; notify(); },
                save, retry: async () => { if (pending && !disabled) await save(pending); },
                query, inspectedId, onSearch: value => { query = value; notify(); },
                inspect: id => { inspectedId = id; notify(); },
                pendingSourceChange: sourceChange, reviewSourceChange: value => { sourceChange = value; notify(); },
                openEquipment, editorMode: mode === "editor", trainingNodes: training ? trainingHierarchy(training) : undefined }));
            if (draft.saveStatus === "stale") shell.append(createButton("Review saved choices against current rules", "dd-button dd-button--secondary",
                () => { if (draft && !disabled) void save(draft.proposal); }, disabled));
        }
        shell.append(createButton(pending ? "Reload saved state (discard unsaved edit)" : "Reload Life Experiences",
            "dd-button dd-button--secondary", () => void load(), busy));
        return shell;
    }
    return { render, load };
}

/** Use projected explicit child relationships only. Never infer a training
 * grant from a label, composite component, or family membership. */
function trainingHierarchy(collection: CompetencyCollectionView): readonly RuleNode[] {
    const ids = new Map(collection.entries.map(entry => [entry.key, entry.identityKey ?? entry.key]));
    const parents = new Map<string, string>();
    for (const entry of collection.entries) for (const child of entry.childCompetencyKeys ?? []) {
        const parentId = ids.get(entry.key), childId = ids.get(child);
        if (parentId && childId && parentId !== childId && !parents.has(childId)) parents.set(childId, parentId);
    }
    return collection.entries.map(entry => {
        const id = ids.get(entry.key)!;
        return { id, label: entry.label, parentId: parents.get(id) ?? null,
            selectable: entry.isFamily !== true && entry.supportsTrainingState !== false };
    });
}
