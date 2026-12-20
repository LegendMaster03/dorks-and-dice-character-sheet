/**
 * Wires routing, host lifecycle, application workflows, and rendering into the embedded
 * Character Sheet. Character data is loaded through authenticated same-origin APIs.
 */
import { renderInnateLedger } from "./features/spells/innate-ledger.js";
import { resolveNativeOrdinaryCheckMode } from "./rules-core-native-api.js";
import { loadCharacterPresentation } from "./character-presentation-api.js";
import { ordinaryCheckTargets } from "./features/checks/ordinary-checks.js";
import { ENCUMBRANCE_OPTION_KEY, inventorySnapshotMatches } from "./ui/character-mechanics.js";
import "./styles.css";
import { createInitialState } from "./app-state.js";
import {
    buildCharacterRouteUrl,
    createNewCharacterAndSheet,
    initializeCharacterSheet,
    loadCharacterSheet,
    RichSheetInitializationError,
    type CharacterSheetBootstrapResponse
} from "./character-api.js";
import { recordNativeHitDiceSetup, inspectNativeLongRest, recordNativeLongRest, inspectNativeShortRest, recordNativeShortRest, setCharacterAdvancementProgress, loadVerifiedMagicAccess, acquireVerifiedSpell, recordTableSpellPayment, recordTableOrdinaryRest, submitVerifiedCast, resolveMagicRollContribution, loadVoluntaryMagicEnds, endVoluntaryMagic, type NativeCastingResponse } from "./character-state-api.js";
import { resolveHostEnvironment } from "./host-environment.js";
import { createApplication, type EquipmentRenderHint } from "./render-lifecycle.js";
import { commitEquipmentRegions, equipmentFocusSelector, markEquipmentSaving } from "./features/inventory/equipment-render.js";
import { parseCharacterSheetRoute } from "./routes.js";
import { createButton, createElement, createInlineState, createStateCard } from "./ui/components.js";
import { closeFloatingCards, restoreFloatingCard } from "./ui/floating-card.js";
import { renderCharacterHeader, renderCharacterWorkspace } from "./ui/sheet.js";
import { buildEditorNavigation, pendingEditorChoices, editorPagePendingCount } from "./ui/character-editor-model.js";
import { GUIDED_BUILDER_SECTIONS, type SheetSection, type GuidedBuilderSection } from "./ui/sheet-model.js";
import { createGuidedAbilityDrafts } from "./features/abilities/ability-stats.js";
import { createEstablishmentReviewReader } from "./features/guided/establishment-review.js";
import { createPresentationWorkflow } from "./core/application/presentation-workflow.js";
import { createRoutineStateWorkflow } from "./core/application/routine-state-workflow.js";
import { createRulesInputWorkflow } from "./core/application/rules-input-workflow.js";
import { createBuildStateWorkflow } from "./core/application/build-state-workflow.js";
import { requestErrorMessage } from "./core/application/request-error.js";
import { createAdvancementWorkflow } from "./features/advancement/advancement-workflow.js";
import { createAbilityWorkflow } from "./features/abilities/ability-workflow.js";
import { createFeatWorkflow } from "./features/features/feat-workflow.js";
import { createHealthWorkflow } from "./features/health/health-workflow.js";
import { createProfileWorkflow } from "./features/profile/profile-workflow.js";
import { createCharacterArtWorkflow } from "./features/profile/character-art-workflow.js";
import { buildCharacterArtContentUrl } from "./features/profile/character-art-api.js";
import { createRecoveryWorkflow } from "./features/health/recovery-workflow.js";
import { createInventoryWorkflow } from "./features/inventory/inventory-workflow.js";
import { createNotesWorkflow } from "./features/notes/notes-workflow.js";
import { createConditionsWorkflow } from "./features/conditions/conditions-workflow.js";
import { createHarvestingCraftingWorkflow } from "./features/harvesting/harvesting-workflow.js";
import { createExperienceWorkflow } from "./features/life-experiences/workflow.js";
import { createExperienceSourcePicker } from "./features/life-experiences/source-picker.js";
import { createConventionalWorkspace } from "./features/origin/conventional/workspace.js";
import { createOriginWorkflow } from "./features/origin/origin-workflow.js";
import { createCustomOriginHost, type CustomOriginContext } from "./features/origin/custom-workspace.js";

const root = document.getElementById("tool-root");
if (!(root instanceof HTMLElement)) {
    throw new Error("Character Sheet could not find the Dorks & Dice tool root.");
}

const appRoot: HTMLElement = root;
const environment = resolveHostEnvironment(appRoot, window.location.pathname);
const route = parseCharacterSheetRoute(environment.toolRoute);
const initialState = createInitialState(route);
ensureCharacterSheetStylesheet();

function ensureCharacterSheetStylesheet(): void {
    const href = new URL("./app.css", import.meta.url).href;
    const existing = document.querySelector<HTMLLinkElement>("link[data-character-sheet-stylesheet]");
    if (existing?.href === href) return;

    existing?.remove();
    const stylesheet = document.createElement("link");
    stylesheet.rel = "stylesheet";
    stylesheet.href = href;
    stylesheet.dataset.characterSheetStylesheet = "true";
    document.head.append(stylesheet);
}

// Ephemeral viewport state belongs to the rendered character, not to a
// projection request. Capture the old DOM synchronously before replacement.
let tabViewCharacter: string | undefined;
const tabViews = new Map<string, { top: number; left: number; query?: string; filter?: string }>();
const tabViewSelectors: Record<string, { search: string; filter: string; option: string }> = {
    inventory: { search: "[data-inventory-search]", filter: "data-inventory-filter", option: "data-inventory-filter-option" },
    spells: { search: ".dd-spell-search", filter: "data-spell-selected-filter", option: "data-spell-filter" },
    features: { search: ".dd-feature-search", filter: "data-feature-selected-filter", option: "data-feature-filter" }
};

function render(_state?: unknown, hint?: EquipmentRenderHint): void {
    const state = application.getState();
    const mounted = appRoot.querySelector<HTMLElement>("[data-character-sheet-shell]");
    if (hint?.phase === "saving" && mounted &&
        mounted.querySelector<HTMLElement>("[data-sheet-scroll]")?.dataset.sheetScrollCharacter === hint.characterId) {
        markEquipmentSaving(mounted);
        return;
    }
    let content: HTMLElement;

    switch (state.screen.kind) {
        case "new-character":
            content = renderNewCharacter(
                state.screen.status === "error" ? state.screen.message : undefined,
                state.screen.recoveryCharacterId);
            break;
        case "loading":
            content = renderStateScreen("Loading Character Sheet", "Loading Character and sheet state…", "loading");
            break;
        case "submitting":
            content = renderStateScreen(
                state.screen.operation === "new-character" ? "Creating Character" : "Setting up Character Sheet",
                state.screen.operation === "new-character"
                    ? "Creating your Character and setting up its Character Sheet…"
                    : "Setting up the Character Sheet…",
                "loading");
            break;
        case "basic-character":
            content = renderBasicCharacter(state.screen.character);
            break;
        case "rich-character":
            content = renderWorkspace(state.screen.character, false, state.activeSheetSection);
            break;
        case "archived":
            content = renderWorkspace(state.screen.character, true, state.activeSheetSection);
            break;
        case "not-found":
            content = renderStateScreen("Character unavailable", "This Character could not be found or is not available to this account.", "warning");
            break;
        case "error":
            content = renderStateScreen("Character Sheet unavailable", state.screen.message, "error");
            break;
        case "invalid":
            content = renderStateScreen("Unsupported Character Sheet route", state.screen.route, "warning");
            break;
    }

    content.setAttribute("data-character-sheet-state", state.screen.kind);
    // A successful mutation replaces the workspace DOM. Preserve the active
    // editor's scroll and open level disclosures, but never carry them to
    // another page or another character.
    const previousEditor = appRoot.querySelector<HTMLElement>("[data-character-editor-overlay]");
    const nextEditor = content.querySelector<HTMLElement>("[data-character-editor-overlay]");
    const previousPage = previousEditor?.querySelector<HTMLElement>("[data-character-editor-section]");
    const nextPage = nextEditor?.querySelector<HTMLElement>("[data-character-editor-section]");
    const samePage = previousPage && nextPage &&
        previousPage.dataset.characterEditorSection === nextPage.dataset.characterEditorSection;
    const previousBody = previousEditor?.querySelector<HTMLElement>(".dd-character-editor-surface__body");
    const scrollTop = samePage ? previousBody?.scrollTop : undefined;
    if (samePage) {
        for (const details of Array.from(previousPage.querySelectorAll<HTMLDetailsElement>(
            "details[data-competency-level-adjustment][open]"))) {
            const key = details.dataset.competencyLevelAdjustment;
            if (key) {
                const replacement = nextPage.querySelector<HTMLDetailsElement>(
                    '[data-competency-level-adjustment="' + CSS.escape(key) + '"]');
                if (replacement) replacement.open = true;
            }
        }
    }
    const previousInventory = appRoot.querySelector<HTMLElement>("[data-inventory-character]");
    let nextInventory = content.querySelector<HTMLElement>("[data-inventory-character]");
    const sameInventory = previousInventory && nextInventory &&
        previousInventory.dataset.inventoryCharacter === nextInventory.dataset.inventoryCharacter && !nextEditor;
    const previousSearch = sameInventory ? previousInventory.querySelector<HTMLInputElement>("[data-inventory-search]") : null;
    const inventoryPopover = sameInventory
        ? previousInventory.querySelector<HTMLElement>("[data-inventory-popover]:popover-open")?.dataset.inventoryPopover : undefined;
    const inventoryFilter = sameInventory ? previousInventory.dataset.inventoryFilter : undefined;
    const closedGroups = sameInventory ? Array.from(previousInventory.querySelectorAll<HTMLDetailsElement>(
        "details[data-inventory-group]:not([open])")).map(group => group.dataset.inventoryGroup) : [];
    const previousSpells = appRoot.querySelector<HTMLElement>("[data-spells-character]");
    let nextSpells = content.querySelector<HTMLElement>("[data-spells-character]");
    const sameSpells = previousSpells && nextSpells && !nextEditor && !previousEditor &&
        previousSpells.getAttribute("data-spells-character") === nextSpells.getAttribute("data-spells-character");
    const previousSpellSearch = sameSpells ? previousSpells.querySelector<HTMLInputElement>(".dd-spell-search") : null;
    const spellFilter = sameSpells ? previousSpells.querySelector("[data-spell-selected-filter]")
        ?.getAttribute("data-spell-selected-filter") : null;
    const spellPopover = sameSpells ? previousSpells.querySelector("[data-spell-card]:popover-open")
        ?.getAttribute("data-spell-card") : null;
    const previousFeatures = appRoot.querySelector<HTMLElement>("[data-features-character]");
    let nextFeatures = content.querySelector<HTMLElement>("[data-features-character]");
    const sameFeatures = previousFeatures && nextFeatures && !nextEditor && !previousEditor &&
        previousFeatures.getAttribute("data-features-character") === nextFeatures.getAttribute("data-features-character");
    const previousFeatureSearch = sameFeatures ? previousFeatures.querySelector<HTMLInputElement>(".dd-feature-search") : null;
    const featureFilter = sameFeatures ? previousFeatures.getAttribute("data-feature-selected-filter") : null;
    const focused = document.activeElement;
    const restoreSpellSearchFocus = focused === previousSpellSearch && previousSpellSearch !== null;
    const restoreInventorySearchFocus = focused === previousSearch && previousSearch !== null;
    const wasEditorFocused = focused instanceof HTMLElement && previousEditor?.contains(focused);
    const returningFromAdvancement = !!previousEditor &&
        !!appRoot.querySelector("[data-player-advancement]") &&
        !content.querySelector("[data-player-advancement]");
    const navKey = wasEditorFocused && focused instanceof HTMLElement
        ? focused.dataset.characterEditorNavigation : undefined;
    const navScroll = previousEditor?.querySelector<HTMLElement>(".dd-character-editor-nav");
    const navPosition = navScroll ? { top: navScroll.scrollTop, left: navScroll.scrollLeft } : undefined;
    const oldScroll = appRoot.querySelector<HTMLElement>("[data-sheet-scroll]");
    let newScroll = content.querySelector<HTMLElement>("[data-sheet-scroll]");
    const characterId = state.screen.kind === "rich-character" || state.screen.kind === "archived"
        ? state.screen.character.characterId : undefined;
    if (tabViewCharacter !== characterId) {
        tabViews.clear();
        tabViewCharacter = characterId;
    }
    const oldTab = oldScroll?.getAttribute("data-sheet-scroll");
    if (characterId && oldScroll && oldTab && oldScroll.getAttribute("data-sheet-scroll-character") === characterId &&
        oldScroll.getAttribute("data-sheet-scroll-ready") === "true") {
        const oldPanel = oldScroll.parentElement;
        const selectors = tabViewSelectors[oldTab];
        const search = selectors && oldPanel?.querySelector<HTMLInputElement>(selectors.search);
        const filterNode = selectors && (oldPanel?.hasAttribute(selectors.filter) ? oldPanel :
            oldPanel?.querySelector("[" + selectors.filter + "]"));
        tabViews.set(oldTab, { top: oldScroll.scrollTop, left: oldScroll.scrollLeft,
            query: search?.value, filter: filterNode?.getAttribute(selectors.filter) ?? undefined });
    }
    const equipmentFocus = hint && mounted ? equipmentFocusSelector(mounted, focused) : undefined;
    const patchedEquipment = hint?.phase === "settled" && mounted &&
        commitEquipmentRegions(mounted, content, hint.characterId);
    if (patchedEquipment) {
        nextInventory = mounted.querySelector<HTMLElement>("[data-inventory-character]");
        nextSpells = mounted.querySelector<HTMLElement>("[data-spells-character]");
        nextFeatures = mounted.querySelector<HTMLElement>("[data-features-character]");
        newScroll = mounted.querySelector<HTMLElement>("[data-sheet-scroll]");
    } else {
        closeFloatingCards(appRoot);
        appRoot.replaceChildren(content);
    }
    if (sameInventory && nextInventory) {
        const search = nextInventory.querySelector<HTMLInputElement>("[data-inventory-search]");
        if (search && previousSearch) {
            search.value = previousSearch.value;
            search.dispatchEvent(new Event("input"));
            if (restoreInventorySearchFocus) search.focus({ preventScroll: true });
        }
        if (inventoryFilter) nextInventory.querySelector<HTMLButtonElement>(
            '[data-inventory-filter-option="' + CSS.escape(inventoryFilter) + '"]')?.click();
        for (const group of closedGroups) {
            if (group) {
                const replacement = nextInventory.querySelector<HTMLDetailsElement>(
                    '[data-inventory-group="' + CSS.escape(group) + '"]');
                if (replacement) replacement.open = false;
            }
        }
        if (inventoryPopover) {
            const replacement = nextInventory.querySelector<HTMLElement>(
                '[data-inventory-popover="' + CSS.escape(inventoryPopover) + '"]');
            if (replacement) restoreFloatingCard(replacement);
        }
    }
    if (sameSpells && nextSpells) {
        // Restore view state before reopening a still-present and visible card.
        // A removed spell or a different character must never reopen stale content.
        const search = nextSpells.querySelector<HTMLInputElement>(".dd-spell-search");
        if (search && previousSpellSearch) {
            search.value = previousSpellSearch.value;
            search.dispatchEvent(new Event("input"));
            if (restoreSpellSearchFocus) search.focus({ preventScroll: true });
        }
        if (spellFilter) nextSpells.querySelector<HTMLButtonElement>(
            '[data-spell-filter="' + CSS.escape(spellFilter) + '"]')?.click();
        if (spellPopover) {
            const replacement = nextSpells.querySelector<HTMLElement>(
                '[data-spell-card="' + CSS.escape(spellPopover) + '"]');
            if (replacement) restoreFloatingCard(replacement);
        }
    }
    if (sameFeatures && nextFeatures) {
        const search = nextFeatures.querySelector<HTMLInputElement>(".dd-feature-search");
        if (search && previousFeatureSearch) {
            search.value = previousFeatureSearch.value;
            search.dispatchEvent(new Event("input"));
            if (focused === previousFeatureSearch) search.focus({ preventScroll: true });
        }
        if (featureFilter) nextFeatures.querySelector<HTMLButtonElement>(
            '[data-feature-filter="' + CSS.escape(featureFilter) + '"]')?.click();
    }
    // Restore after ordinary search/filter and disclosure restoration so
    // the scroll extent reflects the visible rows. Never save a clamped
    // loading placeholder in place of the last ready view.
    const nextTab = newScroll?.getAttribute("data-sheet-scroll");
    const savedTab = nextTab ? tabViews.get(nextTab) : undefined;
    if (newScroll && nextTab && savedTab && characterId &&
        newScroll.getAttribute("data-sheet-scroll-character") === characterId &&
        newScroll.getAttribute("data-sheet-scroll-ready") === "true") {
        const panel = newScroll.parentElement;
        const selectors = tabViewSelectors[nextTab];
        if (selectors && panel) {
            const search = panel.querySelector<HTMLInputElement>(selectors.search);
            if (search && savedTab.query !== undefined && search.value !== savedTab.query) {
                search.value = savedTab.query;
                search.dispatchEvent(new Event("input"));
            }
            const filterNode = panel.hasAttribute(selectors.filter) ? panel : panel.querySelector("[" + selectors.filter + "]");
            if (savedTab.filter && filterNode?.getAttribute(selectors.filter) !== savedTab.filter)
                panel.querySelector<HTMLButtonElement>("[" + selectors.option + '="' + CSS.escape(savedTab.filter) + '"]')?.click();
        }
        newScroll.scrollTop = savedTab.top;
        newScroll.scrollLeft = savedTab.left;
    }
    if (patchedEquipment && equipmentFocus)
        mounted?.querySelector<HTMLElement>(equipmentFocus)?.focus({ preventScroll: true });
    if (scrollTop !== undefined) {
        const body = nextEditor?.querySelector<HTMLElement>(".dd-character-editor-surface__body");
        if (body) body.scrollTop = scrollTop;
    }
    const nextNav = nextEditor?.querySelector<HTMLElement>(".dd-character-editor-nav");
    if (nextNav && navPosition) {
        nextNav.scrollTop = navPosition.top;
        nextNav.scrollLeft = navPosition.left;
    }
    if ((wasEditorFocused || returningFromAdvancement) && nextEditor &&
        !nextEditor.hasAttribute("inert") && !nextEditor.querySelector('[role="dialog"] [role="dialog"]')) {
        const replacement = returningFromAdvancement
            ? nextEditor.querySelector<HTMLElement>('[data-advancement-entry-point="edit-character"]')
                ?? nextEditor.querySelector<HTMLElement>("[data-editor-configure-class]")
                ?? nextEditor.querySelector<HTMLElement>('[data-character-editor-navigation][aria-current="page"]')
            : navKey
                ? nextEditor.querySelector<HTMLElement>('[data-character-editor-navigation="' + CSS.escape(navKey) + '"]')
                : nextEditor.querySelector<HTMLElement>('[data-character-editor-navigation][aria-current="page"]');
        replacement?.focus({ preventScroll: true });
    }
}

function renderNewCharacter(message?: string, recoveryCharacterId?: string): HTMLElement {
    const screen = createElement("section", "dd-sheet-screen");
    const panel = createElement("section", "dd-sheet-screen__panel");
    panel.append(
        createElement("h1", "dd-sheet-screen__title", "Build a Character"),
        createElement(
            "p",
            "dd-sheet-screen__copy",
            "Create a Character in Dorks & Dice, then set up the Character Sheet that is saved with it."));

    if (!environment.embedded) {
        panel.append(createInlineState(
            "Character creation is available through the Dorks & Dice Site. Open this page there to create and save a Character.",
            "warning"));
        screen.append(panel);
        return screen;
    }

    if (message !== undefined) {
        panel.append(createInlineState(message, "error"));
    }

    if (recoveryCharacterId !== undefined) {
        panel.append(createButton("Open Character", "dd-button dd-button--primary", () => {
            window.location.assign(buildCharacterRouteUrl(environment, recoveryCharacterId));
        }));
        screen.append(panel);
        return screen;
    }

    const form = createElement("form", "dd-sheet-screen__form");
    const label = createElement("label", "dd-sheet-screen__label", "Character name");
    const input = createElement("input", "dd-sheet-screen__input");
    input.name = "characterName";
    input.required = true;
    input.autocomplete = "off";
    label.append(input);
    const submit = createElement("button", "dd-button dd-button--primary", "Build Character");
    submit.type = "submit";
    form.append(label, submit);
    form.addEventListener("submit", event => {
        event.preventDefault();
        if (application.getState().screen.kind === "submitting") return;
        void submitNewCharacter(input.value);
    });
    panel.append(form);
    screen.append(panel);
    return screen;
}

function renderBasicCharacter(character: CharacterSheetBootstrapResponse): HTMLElement {
    const shell = createElement("article", "dd-sheet");
    shell.append(renderCharacterHeader(character, application.getState().builder, false));
    const body = createElement("div", "dd-sheet-screen");
    const panel = createElement("section", "dd-character-init");
    panel.append(
        createElement("h2", "dd-character-init__name", "Character Sheet not set up"),
        createElement(
            "p",
            "dd-character-init__copy",
            "This Character is saved, but its Character Sheet has not been set up yet."),
        createButton("Set Up Character Sheet", "dd-button dd-button--primary", () => void initializeExistingCharacter(character)));
    body.append(panel);
    shell.append(body);
    return shell;
}

// Only navigation is retained across reload. Typed ability drafts are in-memory
// and never serialized as character state or shared with another character.
let abilityDraftScope: { characterId: string; drafts: ReturnType<typeof createGuidedAbilityDrafts> } | undefined;
function guidedDrafts(characterId: string) {
    if (abilityDraftScope?.characterId !== characterId)
        abilityDraftScope = { characterId, drafts: createGuidedAbilityDrafts() };
    return abilityDraftScope.drafts;
}
function guidedSectionKey(characterId: string): string {
    return "dd-character-sheet:guided-section:" + characterId;
}
function readGuidedSection(characterId: string): GuidedBuilderSection | undefined {
    try {
        const saved = window.sessionStorage.getItem(guidedSectionKey(characterId));
        return GUIDED_BUILDER_SECTIONS.find(section => section.id === saved)?.id;
    } catch { return undefined; }
}
function rememberGuidedSection(characterId: string, section: GuidedBuilderSection): void {
    try { window.sessionStorage.setItem(guidedSectionKey(characterId), section); }
    catch { /* Storage may be disabled; navigation still works. */ }
}

function renderWorkspace(
    character: CharacterSheetBootstrapResponse,
    forceReadOnly: boolean,
    activeSection: SheetSection
): HTMLElement {
    const state = application.getState();
    const workspace = renderCharacterWorkspace(
        character,
        state.builder,
        state.routine,
        activeSection,
        forceReadOnly,
        state.sheetMode,
        state.guidedBuilder,
        state.presentation.status === "ready" ? state.presentation.advancement : null,
        state.presentation.status === "ready" ? state.presentation.mechanics : null,
        {
            renderInnateLedger: (profiles, readOnly, usageTargets) => renderInnateLedger(environment, character.characterId, profiles, readOnly, usageTargets),
            resolveOrdinaryCheckMode: (target, fearVisibility) => {
                const current = application.getState();
                if (current.routine.status !== "ready" || current.routine.state === null)
                    return Promise.reject(new Error("Character conditions are unavailable. Reload the sheet."));
                const saved = current.routine.state;
                const enabled = saved.rulesInputs?.some(input =>
                    input.kind === "booleanFact" && input.key === ENCUMBRANCE_OPTION_KEY && input.booleanValue === true) === true;
                if (enabled !== (target.encumbranceEnabled === true) || enabled &&
                    (current.routine.mutation !== null || saved !== state.routine.state ||
                     current.presentation.status !== "ready" ||
                     current.presentation.mechanics !== state.presentation.mechanics ||
                     !inventorySnapshotMatches(current.presentation.mechanics?.inventory, saved.inventoryItemOccurrences)))
                    return Promise.reject(new Error("Encumbrance is refreshing. Reload the character projection before rolling."));
                return resolveNativeOrdinaryCheckMode(environment,
                    saved.conditions.map(condition => condition.ruleConceptKey), target, fearVisibility);
            },
            resolveMagicRoll: target => resolveMagicRollContribution(environment, character.characterId, target.key),
            resolveTaskCheck: async (trainingKey, ability) => {
                const projection = await loadCharacterPresentation(environment, character.characterId,
                    undefined, { trainingKey, ability });
                const entry = ordinaryCheckTargets(projection.mechanics)
                    .find(target => target.key === "training:" + trainingKey && target.ability === ability);
                if (!entry)
                    throw new Error(projection.mechanics?.unavailableChecks?.find(check =>
                        check.key === "training:" + trainingKey)?.reason ??
                        "This task modifier is unavailable for the selected ability.");
                return entry;
            },
            renderLifeExperiences: mode => guidedExperiences(character.characterId).render(
                forceReadOnly || character.lifecycle === "Archived" || state.builder.build?.readOnly !== false,
                () => application.dispatch({ type: "guided-builder-section-selected", section: "equipment" }), mode,
                state.presentation.status === "ready" ? state.presentation.mechanics?.competencies : undefined),
            renderExperiencePicker: kind => experiencePickers[kind].render(character.characterId, state.builder, {
                save: id => void advancementWorkflow.save(character.characterId, kind, id),
                clear: () => void advancementWorkflow.clear(character.characterId, kind)
            }),
            upbringingLabel: experiencePickers.upbringing.label,
            establishmentReview: establishmentReader.current(character.characterId),
            refreshEstablishmentReview: () => void establishmentReader.load(character.characterId),
            structural: {
                guidedAbilityDrafts: state.guidedBuilder.open ? guidedDrafts(character.characterId) : undefined,
                openChooser: target => advancementWorkflow.openChooser(target),
                clearChoice: target => void advancementWorkflow.clear(character.characterId, target),
                submitChooserSearch: (target, query) => void advancementWorkflow.search(target, query),
                closeChooser: () => advancementWorkflow.closeChooser(),
                saveChoice: (target, conceptKey) => void advancementWorkflow.save(character.characterId, target, conceptKey),
                setAdvancementLevel: (occurrenceId, level) =>
                    void advancementWorkflow.setLevel(character.characterId, occurrenceId, level),
                setBaseAbilityScore: (abilityKey, score) =>
                    void abilityWorkflow.save(character.characterId, abilityKey, score),
                clearBaseAbilityScore: abilityKey =>
                    void abilityWorkflow.clear(character.characterId, abilityKey)
            },
            feats: {
                earned: featWorkflow.earned(character.characterId),
                openChooser: () => featWorkflow.openChooser("earned"),
                closeChooser: () => featWorkflow.closeChooser(),
                search: query => void featWorkflow.search(query),
                add: conceptKey => void featWorkflow.add(character.characterId, conceptKey),
                remove: occurrenceId => void featWorkflow.remove(character.characterId, occurrenceId)
            },
            spells: {
                castingCharacterId: character.characterId,
                loadVoluntaryMagicEnds: () => loadVoluntaryMagicEnds(environment, character.characterId),
                endVoluntaryMagic: async intent => {
                    const ok = await routineStateWorkflow.mutate("native-resource-action",
                        () => endVoluntaryMagic(environment, character.characterId, intent), intent.requestId);
                    if (ok) await presentationWorkflow.load(character.characterId);
                    return ok;
                },
                loadVerifiedAccess: () => loadVerifiedMagicAccess(environment, character.characterId),
                castVerified: async intent => {
                    if (intent.phase === 0) return submitVerifiedCast(environment, character.characterId, intent);
                    let response: NativeCastingResponse | null = null;
                    const ok = await routineStateWorkflow.mutate("native-resource-action", async () => {
                        response = await submitVerifiedCast(environment, character.characterId, intent);
                        if (response.status !== "committed" || !response.state)
                            throw new Error("Casting did not commit.");
                        return response.state;
                    }, intent.castId);
                    if (!ok) return null;
                    await presentationWorkflow.load(character.characterId);
                    return response;
                },
                recordTableSpellPayment: async intent => {
                    const ok = await routineStateWorkflow.mutate("native-resource-action",
                        () => recordTableSpellPayment(environment, character.characterId, intent), intent.eventId,
                        { reloadOnConflict: true });
                    if (ok && routineStateWorkflow.current().state?.characterId === character.characterId)
                        await presentationWorkflow.load(character.characterId);
                    return ok;
                },
                recordTableOrdinaryRest: async intent => {
                    const ok = await routineStateWorkflow.mutate("native-resource-action",
                        () => recordTableOrdinaryRest(environment, character.characterId, intent), intent.eventId,
                        { reloadOnConflict: true });
                    if (ok && routineStateWorkflow.current().state?.characterId === character.characterId)
                        await presentationWorkflow.load(character.characterId);
                    return ok;
                },
                acquireVerified: async intent => {
                    const ok = await routineStateWorkflow.mutate("rules-input-update",
                        () => acquireVerifiedSpell(environment, character.characterId, intent), intent.eventId,
                        { reloadOnConflict: true });
                    if (ok && routineStateWorkflow.current().state?.characterId === character.characterId)
                        await presentationWorkflow.load(character.characterId);
                    return ok;
                }
            },
            rules: {
                setChoice: (choiceKey, value) =>
                    void rulesInputWorkflow.setChoice(character.characterId, choiceKey, value),
                clearChoice: choiceKey =>
                    void rulesInputWorkflow.clearChoice(character.characterId, choiceKey),
                setDefenseContribution: (key, value) =>
                    void rulesInputWorkflow.set(character.characterId, {
                        kind: "integerFact", key: "native-defense." + key, integerValue: value
                    }),
                clearDefenseContribution: key =>
                    void rulesInputWorkflow.remove(character.characterId, "integerFact", "native-defense." + key),
                setResource: (resourceKey, currentValue) =>
                    void rulesInputWorkflow.setResource(character.characterId, resourceKey, currentValue),
                spendResource: (resourceKey, amount) =>
                    void rulesInputWorkflow.spendResource(character.characterId, resourceKey, amount),
                recoverResource: (resourceKey, rest) =>
                    void rulesInputWorkflow.recoverResource(character.characterId, resourceKey, rest),
                setCompetencyRank: (competencyKey, ranks) =>
                    void rulesInputWorkflow.set(character.characterId, {
                        kind: "competencyRank",
                        key: competencyKey,
                        integerValue: ranks
                    }),
                clearCompetencyRank: competencyKey =>
                    void rulesInputWorkflow.remove(
                        character.characterId,
                        "competencyRank",
                        competencyKey),
                setHitPointGain: (advancementOccurrenceId, classLevel, hitDieValue) =>
                    void rulesInputWorkflow.setHitPointGain(
                        character.characterId,
                        advancementOccurrenceId,
                        classLevel,
                        hitDieValue),
                clearHitPointGain: (advancementOccurrenceId, classLevel) =>
                    void rulesInputWorkflow.clearHitPointGain(
                        character.characterId,
                        advancementOccurrenceId,
                        classLevel)
            },
            routine: {
                setEncumbranceEnabled: enabled =>
                    rulesInputWorkflow.setBooleanFact(character.characterId, ENCUMBRANCE_OPTION_KEY, enabled,
                        { resolveReferences: false }),
                setInspiration: inspired =>
                    rulesInputWorkflow.setBooleanFact(
                        character.characterId,
                        "inspiration",
                        inspired,
                        {
                            refreshPresentation: false,
                            render: false,
                            resolveReferences: false
                        }),
                setCurrencyBalance: (currencyKey, amount) =>
                    void inventoryWorkflow.setCurrency(character.characterId, currencyKey, amount),
                removeCurrencyBalance: currencyKey =>
                    void inventoryWorkflow.removeCurrency(character.characterId, currencyKey),
                setProfile: input =>
                    void profileWorkflow.save(character.characterId, input),
                setAdvancementProgress: value =>
                    void routineStateWorkflow.mutate(
                        "progression-update",
                        () => setCharacterAdvancementProgress(
                            environment,
                            character.characterId,
                            value),
                        undefined,
                        { resolveReferences: false }),
                uploadArt: file =>
                    void characterArtWorkflow.upload(character.characterId, file),
                setPortrait: assetId =>
                    void characterArtWorkflow.setPortrait(character.characterId, assetId),
                clearPortrait: () =>
                    void characterArtWorkflow.clearPortrait(character.characterId),
                deleteArt: assetId =>
                    void characterArtWorkflow.remove(character.characterId, assetId),
                artContentUrl: assetId =>
                    buildCharacterArtContentUrl(environment, character.characterId, assetId),
                adjustNativeHealth: input => healthWorkflow.adjustNative(character.characterId, input),
                setCurrentHitPoints: currentHitPoints =>
                    void healthWorkflow.setCurrentHitPoints(character.characterId, currentHitPoints),
                setDeathSaves: (successes, failures) =>
                    void healthWorkflow.setDeathSaves(character.characterId, successes, failures),
                recordNativeHitDiceSetup: async declaration => {
                    const ok = await routineStateWorkflow.mutate("native-resource-action",
                        () => recordNativeHitDiceSetup(environment, character.characterId, declaration),
                        declaration.eventId, { reloadOnConflict: true, resolveReferences: false });
                    if (ok && routineStateWorkflow.current().state?.characterId === character.characterId)
                        await presentationWorkflow.load(character.characterId);
                    return ok;
                },
                inspectNativeLongRest: () => inspectNativeLongRest(environment, character.characterId),
                recordNativeLongRest: async declaration => {
                    const ok = await routineStateWorkflow.mutate("native-resource-action",
                        () => recordNativeLongRest(environment, character.characterId, declaration),
                        declaration.eventId, { reloadOnConflict: true, resolveReferences: false });
                    if (ok && routineStateWorkflow.current().state?.characterId === character.characterId)
                        await presentationWorkflow.load(character.characterId);
                    return ok;
                },
                inspectNativeShortRest: () => inspectNativeShortRest(environment, character.characterId),
                recordNativeShortRest: async declaration => {
                    const ok = await routineStateWorkflow.mutate("native-resource-action",
                        () => recordNativeShortRest(environment, character.characterId, declaration),
                        declaration.eventId, { reloadOnConflict: true, resolveReferences: false });
                    if (ok && routineStateWorkflow.current().state?.characterId === character.characterId)
                        await presentationWorkflow.load(character.characterId);
                    return ok;
                },
                recover: procedureKey =>
                    void recoveryWorkflow.begin(character.characterId, procedureKey),
                continueRecovery: input =>
                    void recoveryWorkflow.continue(character.characterId, input),
                cancelRecovery: () => recoveryWorkflow.cancel(),
                addNote: content => void notesWorkflow.add(character.characterId, content),
                updateNote: (noteId, content) => void notesWorkflow.update(character.characterId, noteId, content),
                deleteNote: noteId => void notesWorkflow.remove(character.characterId, noteId),
                openInventoryChooser: () => inventoryWorkflow.openChooser(),
                closeInventoryChooser: () => inventoryWorkflow.closeChooser(),
                searchInventory: query => void inventoryWorkflow.search(query),
                addInventoryItem: conceptKey => void inventoryWorkflow.add(character.characterId, conceptKey),
                addCustomInventoryItem: (name, quantity) =>
                    void inventoryWorkflow.addCustom(character.characterId, name, quantity),
                updateInventoryItem: (occurrenceId, input) =>
                    void inventoryWorkflow.update(character.characterId, occurrenceId, input),
                removeInventoryItem: occurrenceId => void inventoryWorkflow.remove(character.characterId, occurrenceId),
                materializeStartingEquipment: () =>
                    void inventoryWorkflow.materializeStartingEquipment(character.characterId),
                openConditionChooser: () => conditionsWorkflow.openChooser(),
                closeConditionChooser: () => conditionsWorkflow.closeChooser(),
                searchConditions: query => void conditionsWorkflow.search(query),
                addRuleCondition: (conceptKey, input) =>
                    void conditionsWorkflow.addRule(character.characterId, conceptKey, input),
                addCustomCondition: (customName, input) =>
                    void conditionsWorkflow.addCustom(character.characterId, customName, input),
                updateCondition: (conditionId, input) =>
                    void conditionsWorkflow.update(character.characterId, conditionId, input),
                removeCondition: conditionId =>
                    void conditionsWorkflow.remove(character.characterId, conditionId)
            },
            harvestingCrafting: harvestingCraftingWorkflow,
            selectSection: section => dispatchAndFocus(
                { type: "sheet-section-selected", section },
                `[data-sheet-section-tab="${section}"]`),
            editorSection: state.editorSection,
            // Retain only the editor's prior configuration view while the
            // authoritative projection reloads. The gameplay sheet still
            // follows the ordinary current-projection availability policy.
            editorRefresh: state.presentation.status === "loading" ? {
                mechanics: state.presentation.mechanics,
                advancement: state.presentation.advancement
            } : undefined,
            selectEditorSection: section => dispatchAndFocus(
                { type: "character-editor-section-selected", section },
                '[data-character-editor-navigation="' + CSS.escape(section) + '"]'),
            enterEditMode: () => {
                const current = application.getState();
                const mechanics = current.presentation.status === "ready" ? current.presentation.mechanics : null;
                const advancement = current.presentation.status === "ready" ? current.presentation.advancement : null;
                const pages = buildEditorNavigation(current.builder, advancement, mechanics);
                const pending = new Set((current.routine.status === "ready" && current.routine.state !== null
                    ? pendingEditorChoices(mechanics) : []).map(choice => choice.choiceKey));
                const section = pages.find(page => editorPagePendingCount(page, pending) > 0)?.id ?? pages[0]?.id;
                dispatchAndFocus({ type: "sheet-edit-entered", section }, '[data-character-editor-overlay] button');
            },
            leaveEditMode: () => dispatchAndFocus(
                { type: "sheet-edit-exited" },
                '[data-sheet-mode-control="edit"]'),
            openGuidedBuilder: target => {
                dispatchAndFocus(
                    { type: "guided-builder-opened" },
                    '[data-sheet-mode-control="guided-close"]');
                const section = target ?? readGuidedSection(character.characterId);
                if (section) {
                    if (target) rememberGuidedSection(character.characterId, section);
                    application.dispatch({ type: "guided-builder-section-selected", section });
                }
                if (application.getState().guidedBuilder.activeSection === "review")
                    void establishmentReader.load(character.characterId);
                void presentationWorkflow.load(character.characterId);
            },
            closeGuidedBuilder: () => dispatchAndFocus(
                { type: "guided-builder-closed" },
                "[data-sheet-mode-control]"),
            selectGuidedBuilderSection: section => {
                rememberGuidedSection(character.characterId, section);
                dispatchAndFocus({ type: "guided-builder-section-selected", section },
                    `[data-guided-builder-section="${section}"]`);
                if (section === "review") void establishmentReader.load(character.characterId);
            }
        },
        state.harvestingCrafting,
        state.presentation.status === "ready"
            ? {
                status: state.presentation.mechanicsStatus ?? (
                    state.presentation.mechanics === null ? "unavailable" : "resolved"),
                message: state.presentation.mechanicsMessage
              }
            : state.presentation.status === "error"
                ? { status: "unavailable", message: state.presentation.message }
                : { status: "loading" },
        state.presentation.equipmentPreview ?? null,
        state.presentation.equipmentPreviewMessage,
        state.presentation.equipmentPreviewStatus,
        originWorkflow.current(),
        {
            openChooser: (category, candidateId, requirementId, parentSlot) =>
                void originWorkflow.openChooser(category, candidateId, requirementId, parentSlot),
            searchChooser: query => void originWorkflow.searchChooser(query),
            closeChooser: () => originWorkflow.closeChooser(),
            chooseOption: id => void originWorkflow.chooseOption(character.characterId, id),
            clearAncestry: () => void originWorkflow.clearAncestry(character.characterId),
            setMode: mode => void originWorkflow.setMode(character.characterId, mode),
            clearMixedParent: slot =>
                void originWorkflow.clearMixedParent(character.characterId, slot),
            setFiniteChoice: (candidateId, requirementId, id) =>
                void originWorkflow.setFiniteChoice(character.characterId,
                    candidateId, requirementId, id),
            toggleMixedCandidate: (candidateId, selected) =>
                void originWorkflow.toggleMixedCandidate(character.characterId,
                    candidateId, selected),
            activate: () => void originWorkflow.activate(character.characterId),
            refreshDraft: () => void originWorkflow.refreshDraft(character.characterId),
            reload: () => void originWorkflow.load(character.characterId),
            loadParentOptions: () => void originWorkflow.loadParentOptions(character.characterId),
            selectParentSource: (contributorId, parentCharacterId) =>
                originWorkflow.selectParentSource(character.characterId,
                    contributorId, parentCharacterId),
            reviewParentSources: () =>
                void originWorkflow.reviewParentSources(character.characterId)
        },
        state.guidedBuilder.open && state.guidedBuilder.activeSection === "species"
            ? () => guidedOrigins(character.characterId).render() : undefined);
    return workspace;
}

function dispatchAndFocus(
    action: Parameters<typeof application.dispatch>[0],
    selector: string
): void {
    application.dispatch(action);
    queueMicrotask(() => {
        const target = appRoot.querySelector<HTMLElement>(selector);
        target?.focus();
    });
}

function renderStateScreen(
    title: string,
    message: string,
    tone: "neutral" | "loading" | "warning" | "error" | "readonly"
): HTMLElement {
    const screen = createElement("section", "dd-sheet-screen");
    screen.append(createStateCard(title, message, tone));
    return screen;
}

// Load independent builder, routine, and presentation state concurrently;
// failure in one projection must not be mistaken for a missing Site Character.
async function bootstrapCharacter(): Promise<void> {
    if (route.kind !== "character") return;
    try {
        const character = await loadCharacterSheet(environment, route.characterId);
        application.dispatch({ type: "character-loaded", character });
        if (character?.hasRichSheet) {
            await Promise.all([
                buildStateWorkflow.load(character.characterId),
                routineStateWorkflow.load(character.characterId),
                presentationWorkflow.load(character.characterId),
                originWorkflow.load(character.characterId)
            ]);
        }
    } catch (error) {
        application.dispatch({ type: "load-failed", message: requestErrorMessage(error) });
    }
}

// Preserve the Site Character ID when rich-sheet initialization fails so
// the existing Character can be recovered instead of created twice.
async function submitNewCharacter(name: string): Promise<void> {
    application.dispatch({ type: "new-submit-started" });
    try {
        const characterId = await createNewCharacterAndSheet(environment, name);
        window.location.assign(buildCharacterRouteUrl(environment, characterId));
    } catch (error) {
        if (error instanceof RichSheetInitializationError) {
            application.dispatch({
                type: "new-submit-failed",
                message: error.message,
                recoveryCharacterId: error.characterId
            });
            return;
        }
        application.dispatch({ type: "new-submit-failed", message: requestErrorMessage(error) });
    }
}

// A basic Site Character is upgraded in place rather than receiving a
// second canonical identity when rich sheet state is initialized.
async function initializeExistingCharacter(character: CharacterSheetBootstrapResponse): Promise<void> {
    application.dispatch({ type: "sheet-submit-started", character });
    try {
        const initialized = await initializeCharacterSheet(environment, character.characterId);
        application.dispatch({ type: "character-loaded", character: initialized });
        await Promise.all([
            buildStateWorkflow.load(initialized.characterId),
            routineStateWorkflow.load(initialized.characterId),
            presentationWorkflow.load(initialized.characterId),
            originWorkflow.load(initialized.characterId)
        ]);
    } catch (error) {
        application.dispatch({ type: "load-failed", message: requestErrorMessage(error) });
    }
}

const application = createApplication(initialState, render);
const establishmentReader = createEstablishmentReviewReader(environment, () => application.render());
const originWorkflow = createOriginWorkflow(environment, () => application.render());
const experiencePickers = {
    upbringing: createExperienceSourcePicker(environment, () => application.render(), "upbringing"),
    background: createExperienceSourcePicker(environment, () => application.render(), "background")
};
let experienceWorkspace: { characterId: string; workspace: ReturnType<typeof createExperienceWorkflow> } | undefined;
function guidedExperiences(characterId: string) {
    if (experienceWorkspace?.characterId === characterId) return experienceWorkspace.workspace;
    const workspace = createExperienceWorkflow(environment, characterId, () => application.render(),
        async () => { await Promise.all([buildStateWorkflow.load(characterId), presentationWorkflow.load(characterId)]); });
    experienceWorkspace = { characterId, workspace };
    return workspace;
}
let originWorkspace: { characterId: string; workspace: ReturnType<typeof createConventionalWorkspace<CustomOriginContext>> } | undefined;
function guidedOrigins(characterId: string) {
    if (originWorkspace?.characterId === characterId) return originWorkspace.workspace;
    const customHost = createCustomOriginHost(environment, characterId, originWorkflow, () => application.render(),
        async () => {
            await Promise.all([buildStateWorkflow.load(characterId), presentationWorkflow.load(characterId),
                routineStateWorkflow.load(characterId)]);
        });
    const workspace = createConventionalWorkspace<CustomOriginContext>(environment, characterId, {
        current: originWorkflow.current,
        canEditDraft: () => !originWorkflow.current().readOnly,
        save: (proposal, revision) => originWorkflow.saveConventionalDraft(characterId, proposal, revision),
        retry: () => originWorkflow.load(characterId),
        notify: () => application.render(),
        ...customHost
    });
    originWorkspace = { characterId, workspace };
    return workspace;
}
const presentationWorkflow = createPresentationWorkflow(application, environment);
const routineStateWorkflow = createRoutineStateWorkflow(application, environment);
const harvestingCraftingWorkflow = createHarvestingCraftingWorkflow(
    application,
    routineStateWorkflow,
    presentationWorkflow,
    environment);
const buildStateWorkflow = createBuildStateWorkflow(application, environment);
const advancementWorkflow = createAdvancementWorkflow(
    application,
    buildStateWorkflow,
    presentationWorkflow,
    environment);
const abilityWorkflow = createAbilityWorkflow(
    application,
    buildStateWorkflow,
    presentationWorkflow,
    environment);
const featWorkflow = createFeatWorkflow(
    application,
    buildStateWorkflow,
    presentationWorkflow,
    environment);
const healthWorkflow = createHealthWorkflow(routineStateWorkflow, environment);
const profileWorkflow = createProfileWorkflow(routineStateWorkflow, environment);
const characterArtWorkflow = createCharacterArtWorkflow(routineStateWorkflow, environment);
const recoveryWorkflow = createRecoveryWorkflow(
    application,
    presentationWorkflow,
    environment);
const rulesInputWorkflow = createRulesInputWorkflow(
    routineStateWorkflow,
    presentationWorkflow,
    environment);
const inventoryWorkflow = createInventoryWorkflow(
    application,
    routineStateWorkflow,
    presentationWorkflow,
    environment);
const notesWorkflow = createNotesWorkflow(routineStateWorkflow, environment);
const conditionsWorkflow = createConditionsWorkflow(
    application,
    routineStateWorkflow,
    environment,
    presentationWorkflow);

application.render();
void bootstrapCharacter();
