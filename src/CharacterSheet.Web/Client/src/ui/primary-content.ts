/**
 * Composes the selected sheet section from focused feature components, keeping read-only policy
 * and editing callbacks explicit.
 */
import type {
    CharacterBuilderUiState,
    CharacterRoutineUiState
} from "../app-state.js";
import type { CharacterMechanicsView } from "./character-mechanics.js";
import { createButton, createElement } from "./components.js";
import {
    builderReferenceDisplay,
    SHEET_SECTIONS,
    type SheetSection
} from "./sheet-model.js";
import type { CharacterSheetHandlers } from "./sheet-contracts.js";
import { getRulesCoreContext } from "../rules-core-context.js";
import { renderActionsPresentation } from "../features/actions/actions.js";
import {
    renderChecksAndProceduresPresentation,
    renderSpellcastingPresentation
} from "./procedure-components.js";
import { renderFeaturesSection, resolveWeaponMasteries } from "../features/features/features-section.js";
import { renderInventorySection } from "../features/inventory/inventory-section.js";
import { renderNotesSection } from "../features/notes/notes-section.js";
import { renderKnownSpellsSection } from "../features/spells/known-spells.js";
import { renderMagicOccurrences } from "../features/spells/magic-occurrences.js";
import { renderProfileSection } from "../features/profile/profile-section.js";
import { renderHarvestingLauncher } from "../features/harvesting/harvesting-workspace.js";

export function renderPrimaryContent(
    activeSection: SheetSection,
    builder: CharacterBuilderUiState,
    routine: CharacterRoutineUiState,
    structuralEditing: boolean,
    readOnly: boolean,
    mechanics: CharacterMechanicsView | null,
    handlers: CharacterSheetHandlers,
    characterId?: string
): HTMLElement {
    const card = createElement("section", "dd-primary-content");
    const nav = createElement("nav", "dd-primary-nav");
    nav.setAttribute("aria-label", "Character sheet sections");
    nav.setAttribute("role", "tablist");
    nav.setAttribute("aria-orientation", "horizontal");
    const tabs: Array<{ section: SheetSection; button: HTMLButtonElement }> = [];
    // Only hide casting controls when the native projection expressly reports
    // no casting profiles and the Character has no recorded spells. An absent
    // projection means unknown, not an affirmative noncaster determination.
    const magic = routine.state?.magicDisplay;
    const hasRecordedSpells = (magic?.acquisitions.length ?? 0) > 0 ||
        routine.state?.rulesInputs?.some(input => input.kind === "knownSpell" &&
            input.key.startsWith("native-spell.learned.")) === true;
    const magicUnavailable = magic?.status === "unavailable";
    const castingExplicitlyAbsent =
        Array.isArray(mechanics?.spellcastingProfiles) &&
        mechanics.spellcastingProfiles.length === 0 && !hasRecordedSpells && !magicUnavailable &&
        !(magic?.occurrences.length);
    const visibleSections = SHEET_SECTIONS.filter(section =>
        section.id !== "spells" || !castingExplicitlyAbsent);
    const displayedSection = visibleSections.some(section =>
        section.id === activeSection) ? activeSection : visibleSections[0].id;

    for (const section of visibleSections) {
        const active = section.id === displayedSection;
        const button = createButton(
            section.label,
            active
                ? "dd-primary-nav__button dd-primary-nav__button--active"
                : "dd-primary-nav__button",
            () => handlers.selectSection(section.id));
        button.id = `dd-sheet-tab-${section.id}`;
        button.tabIndex = active ? 0 : -1;
        button.setAttribute("role", "tab");
        button.setAttribute("aria-selected", active ? "true" : "false");
        button.setAttribute("aria-controls", `dd-sheet-panel-${section.id}`);
        button.setAttribute("data-sheet-section-tab", section.id);
        if (active) button.setAttribute("aria-current", "page");

        const summary = createElement(
            "span",
            "dd-primary-nav__summary",
            sectionOverviewSummary(section.id, builder, routine, mechanics));
        summary.setAttribute("data-sheet-section-summary", section.id);
        button.append(summary);

        tabs.push({ section: section.id, button });
        nav.append(button);
    }
    nav.addEventListener("keydown", event => {
        if (!["ArrowLeft", "ArrowRight", "Home", "End"].includes(event.key)) return;
        const currentIndex = tabs.findIndex(tab => tab.button === event.target);
        if (currentIndex < 0) return;

        event.preventDefault();
        let nextIndex: number;
        if (event.key === "Home") {
            nextIndex = 0;
        } else if (event.key === "End") {
            nextIndex = tabs.length - 1;
        } else {
            const direction = event.key === "ArrowRight" ? 1 : -1;
            nextIndex = (currentIndex + direction + tabs.length) % tabs.length;
        }
        handlers.selectSection(tabs[nextIndex].section);
    });

    const definition = visibleSections.find(value => value.id === displayedSection)
        ?? visibleSections[0];
    const panel = createElement("div", "dd-primary-content__panel");
    panel.id = `dd-sheet-panel-${definition.id}`;
    panel.setAttribute("role", "tabpanel");
    panel.setAttribute("aria-labelledby", `dd-sheet-tab-${definition.id}`);
    panel.setAttribute("data-sheet-section", definition.id);
    const header = createElement("div", "dd-primary-content__header");
    header.append(createElement("h2", "dd-primary-content__title", definition.label));
    const body = createElement("div", "dd-primary-content__scroll");
    body.setAttribute("data-sheet-scroll", definition.id);
    body.setAttribute("role", "region");
    body.setAttribute("aria-label", definition.label + " content");
    body.tabIndex = 0;
    const character = characterId ?? routine.state?.characterId ?? builder.build?.characterId;
    if (character) body.setAttribute("data-sheet-scroll-character", character);
    // A temporary loading/error placeholder is not the character's scroll
    // destination. The application restores saved view state on ready renders.
    const ready = definition.id === "features" ? mechanics !== null && builder.status === "ready"
        : definition.id === "actions" ? mechanics !== null
        : definition.id === "spells" ? mechanics !== null && routine.status === "ready"
        : routine.status === "ready";
    body.setAttribute("data-sheet-scroll-ready", String(ready));
    panel.append(header, body);

    switch (definition.id) {
        case "details":
            body.append(
                renderBackgroundIdentity(builder),
                renderProfileSection(
                    routine,
                    readOnly,
                    handlers.routine,
                    mechanics?.characterMetadata));
            break;
        case "notes":
            body.append(renderNotesSection(routine, readOnly, handlers.routine));
            break;
        case "inventory":
            body.append(renderInventorySection(
                routine,
                readOnly,
                handlers.routine,
                mechanics?.inventory,
                header,
                mechanics?.characterMetadata?.find(value => value.key === "origin.base-size")?.effectiveValue));
            break;
        case "features":
            body.append(renderFeaturesSection(
                builder,
                structuralEditing,
                readOnly,
                mechanics?.features,
                mechanics?.ruleChoices,
                handlers.feats,
                header));
            break;
        case "actions": {
            const presentation = createElement("div", "dd-action-workflows");
            presentation.append(
                renderActionsPresentation(mechanics?.actions, {
                    projection: getRulesCoreContext(mechanics),
                    coverageStatus: mechanics?.actionProjectionStatus,
                    armorRolls: mechanics?.armorRolls,
                    itemConceptByOccurrence: new Map((routine.state?.inventoryItemOccurrences ?? [])
                        .flatMap(item => item.ruleConceptKey ? [[item.id, item.ruleConceptKey] as const] : [])),
                    masteries: resolveWeaponMasteries(mechanics?.ruleChoices),
                    readOnly: readOnly || structuralEditing || routine.status !== "ready" || routine.state === null,
                    resourceMutationPending: routine.mutation !== undefined && routine.mutation !== null,
                    onSpendResource: handlers.rules.spendResource,
                    loadVerifiedSpellAccess: handlers.spells.loadVerifiedAccess,
                    toolbarHost: header
                }),
                renderChecksAndProceduresPresentation(
                    mechanics?.checks,
                    mechanics?.procedures));
            if (handlers.harvestingCrafting !== undefined) {
                presentation.append(renderHarvestingLauncher(
                    handlers.harvestingCrafting,
                    readOnly));
            }
            body.append(presentation);
            break;
        }
        case "spells": {
            const presentation = createElement("div", "dd-spell-workflows");
            if (routine.state) panel.setAttribute("data-spells-character", routine.state.characterId);
            const profiles = mechanics?.spellcastingProfiles;
            const innate = profiles?.filter(profile => profile.key.startsWith("innate.")) ?? [];
            const levelResources = routine.status === "ready" && routine.state !== null
                ? new Map<number, HTMLElement[]>() : undefined;
            const showInnateManagement = innate.length > 0 && handlers.renderInnateLedger &&
                !structuralEditing && routine.status === "ready" && routine.state !== null;
            const innateUsageTargets = showInnateManagement ? new Map<string, HTMLElement>() : undefined;
            const innateManagement = showInnateManagement ? createElement("div", "dd-spell-utility") : undefined;
            presentation.append(
                renderSpellcastingPresentation(
                    profiles?.filter(profile => !profile.key.startsWith("innate.")),
                    {
                        readOnly: readOnly || structuralEditing || routine.status !== "ready" || routine.state === null || routine.state.readOnly,
                        savingResourceKey: (routine.mutation?.kind === "rules-input-update" ||
                            routine.mutation?.kind === "native-resource-action")
                            && routine.mutation.entryId?.startsWith("resource:")
                            ? routine.mutation.entryId.slice("resource:".length)
                            : null,
                        mutationPending: routine.mutation != null,
                        onSetResource: handlers.rules.setResource,
                        onSpendResource: handlers.rules.spendResource,
                        onRecoverResource: handlers.rules.recoverResource,
                        levelResources
                    }),
                renderKnownSpellsSection(
                    routine,
                    readOnly || structuralEditing,
                    handlers.spells,
                    innate,
                    levelResources,
                    innateUsageTargets,
                    innateManagement,
                    header));
            if (innateManagement && handlers.renderInnateLedger)
                innateManagement.append(handlers.renderInnateLedger(innate, readOnly || routine.state?.readOnly !== false, innateUsageTargets));
            const ongoing = renderMagicOccurrences(routine.state?.magicDisplay,
                !readOnly && !structuralEditing && routine.state?.readOnly === false ? handlers.spells : undefined);
            if (ongoing) presentation.append(ongoing);
            body.append(presentation);
            break;
        }
        default:
            body.append(
                createElement(
                    "h3",
                    "dd-primary-content__empty-title",
                    definition.emptyTitle),
                createElement(
                    "p",
                    "dd-primary-content__empty-message",
                    definition.emptyMessage));
            break;
    }

    card.append(nav, panel);
    return card;
}


function sectionOverviewSummary(
    section: SheetSection,
    builder: CharacterBuilderUiState,
    routine: CharacterRoutineUiState,
    mechanics: CharacterMechanicsView | null
): string {
    switch (section) {
        case "actions": {
            const actions = mechanics?.actions;
            const checks = mechanics?.checks;
            const procedures = mechanics?.procedures;
            const workflows = checks === undefined && procedures === undefined
                ? "Workflows unavailable" : formatOverviewCount((checks?.length ?? 0) + (procedures?.length ?? 0), "workflow");
            const actionSummary = actions === undefined ? "Actions unavailable" :
                mechanics?.actionProjectionStatus === "partial" ? "Partial action coverage" : formatOverviewCount(actions.length, "action");
            return `${actionSummary} · ${workflows}`;
        }
        case "spells": {
            const magic = routine.state?.magicDisplay;
            const knownSpells = !magic || magic.status === "unavailable" ? undefined :
                new Set(magic.acquisitions.map(value => value.spellId)).size;
            const profiles = mechanics?.spellcastingProfiles?.length;
            return `${knownSpells === undefined ? "Acquired spells unavailable" : formatOverviewCount(knownSpells, "acquired spell")} · ${profiles === undefined ? "Casting profiles unavailable" : formatOverviewCount(profiles, "casting profile")}`;
        }
        case "inventory": {
            const entries = routine.state?.inventoryItemOccurrences.length ?? 0;
            const equipped = routine.state?.inventoryItemOccurrences
                .filter(item => item.isEquipped).length ?? 0;
            return `${formatOverviewCount(entries, "entry", "entries")} · ${equipped} equipped`;
        }
        case "features":
            return formatOverviewCount(mechanics?.features?.length ?? 0, "feature");
        case "details": {
            const background = builderReferenceDisplay(builder, "background");
            return background.value === "Not selected"
                ? "No background selected"
                : background.value;
        }
        case "notes":
            return formatOverviewCount(routine.state?.notes.length ?? 0, "note");
    }
}

function formatOverviewCount(
    count: number,
    singular: string,
    plural: string = `${singular}s`
): string {
    return `${count} ${count === 1 ? singular : plural}`;
}


function renderBackgroundIdentity(builder: CharacterBuilderUiState): HTMLElement {
    const identity = createElement("section", "dd-background-identity");
    identity.setAttribute("aria-label", "Background identity");
    identity.setAttribute("data-background-identity", "true");

    const grid = createElement("dl", "dd-background-identity__grid");
    grid.append(
        backgroundIdentityItem(
            "Background",
            builderReferenceDisplay(builder, "background")),
        backgroundIdentityItem(
            "Deity",
            builderReferenceDisplay(builder, "deity")));
    identity.append(grid);
    return identity;
}

function backgroundIdentityItem(
    label: string,
    display: ReturnType<typeof builderReferenceDisplay>
): HTMLElement {
    const item = createElement("div", "dd-background-identity__item");
    item.append(
        createElement("dt", "dd-background-identity__label", label),
        createElement("dd", "dd-background-identity__value", display.value));
    if (display.detail !== undefined) {
        item.append(createElement(
            "dd",
            "dd-background-identity__detail",
            display.detail));
    }
    return item;
}
