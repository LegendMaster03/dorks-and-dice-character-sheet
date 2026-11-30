/**
 * Composes the character workspace from separate builder, routine, and mechanics states while
 * enforcing archived and read-only UI policy.
 */
import {
    createInitialHarvestingCraftingState,
    type CharacterBuilderUiState,
    type CharacterRoutineUiState,
    type GuidedBuilderUiState,
    type HarvestingCraftingUiState,
    type SheetMode
} from "../app-state.js";
import type { CharacterSheetBootstrapResponse } from "../character-api.js";
import { renderCharacterBuilder } from "./builder.js";
import { renderOriginBuilder, type OriginBuilderHandlers } from "../features/origin/origin-builder.js";
import { canMountGuidedOriginWorkspace } from "../features/origin/custom-workspace.js";
import type { OriginUiState } from "../features/origin/origin-workflow.js";
import {
    canActivateDirectNativeOrigin,
    hasLegacySpeciesSelections,
    savedUnderlyingOriginIdentity
} from "../features/origin/origin-builder-model.js";
import {
    createCompactAdvancementSummary,
    formatAdvancementOccurrence,
    type CharacterAdvancementView
} from "./character-advancement.js";
import { renderAdvancementDetails } from "./advancement.js";
import { getActiveAdvancementWorkflow } from "../features/advancement/advancement-workflow.js";
import { buildEditorNavigation, actionableEditorChoice, pendingEditorChoices, selectedElsewhereForChoice, editorPagePendingCount, editorPendingCount, type EditorPage } from "./character-editor-model.js";
import {
    buildCompetencyPresentation,
    formatMechanicalValue,
    partitionCompetencyCollection,
    type CharacterMechanicsView,
    type CharacterRuleChoiceView
} from "./character-mechanics.js";
import {
    renderGuidedStartingEquipment,
    projectNativeStartingEquipment
} from "./guided-equipment.js";
import type { NativeStartingEquipmentPreview } from "../features/inventory/starting-equipment-api.js";
import { renderGuidedSourceFeatures } from "./guided-source-features.js";
import { renderDraftStatus, renderFacts } from "../features/guided/components.js";
import type { DisplayFact } from "../features/guided/contracts.js";
import { renderRecoveryContinuation, renderRecoveryControls } from "../features/health/health.js";
import { renderHitPointGainEditors } from "../features/health/hit-point-gains.js";
import { renderSavingThrowsCard } from "../features/saving-throws/saving-throws.js";
import {
    createButton,
    createElement,
    createInlineState,
    createSectionCard
} from "./components.js";
import { renderSkillsCard } from "./skills.js";
import { installTrainingDisclosureDismissal } from "./training-disclosures.js";
import { renderCompetenciesCard, renderCompetencyLevelAdjustments } from "./competencies.js";
import {
    renderSensesSummaryCard,
    renderTrainingCard
} from "../features/support/support-values.js";
import {
    ABILITY_SCORE_DEFINITIONS,
    builderReferenceDisplay,
    createCharacterHeaderModel,
    getGuidedBuilderChoiceSourceKeys,
    getGuidedBuilderOwnedChoiceSourceKeys,
    getGuidedBuilderSectionStates,
    humanizeBuilderStatus,
    type SheetSection
} from "./sheet-model.js";
import {
    findAbilitySavingThrow,
    renderAbilityScoreCard
} from "../features/abilities/ability-stats.js";
import { renderCharacterMechanicsSources } from "../core/mechanics/mechanics-sources.js";
import { renderCoreStats } from "./core-stats.js";
import { CHARACTER_INSPIRATION_STATE_KEY } from "../features/inspiration/inspiration.js";
import { renderPrimaryContent } from "./primary-content.js";
import { renderCombatSummaryBand } from "../features/combat/combat-summary.js";
import { renderConditionsCard } from "../features/conditions/conditions.js";
import type { CharacterSheetHandlers } from "./sheet-contracts.js";
import { renderEstablishmentReview } from "../features/guided/establishment-review.js";
import { attachContextualChecks } from "../features/checks/ordinary-checks.js";
import { renderHarvestingCraftingOverlay } from "../features/harvesting/harvesting-workspace.js";

export function renderCharacterWorkspace(
    character: CharacterSheetBootstrapResponse,
    builder: CharacterBuilderUiState,
    routine: CharacterRoutineUiState,
    activeSection: SheetSection,
    forceReadOnly: boolean,
    sheetMode: SheetMode,
    guidedBuilder: GuidedBuilderUiState,
    advancement: CharacterAdvancementView | null,
    mechanics: CharacterMechanicsView | null,
    handlers: CharacterSheetHandlers,
    harvestingCrafting: HarvestingCraftingUiState = createInitialHarvestingCraftingState(),
    mechanicsAvailability?: { status: "resolved" | "partial" | "unconfigured" | "unavailable" | "loading"; message?: string | null },
    equipmentPreview: NativeStartingEquipmentPreview | null = null,
    equipmentPreviewMessage?: string,
    equipmentPreviewStatus?: "loading" | "ready" | "error",
    origin?: OriginUiState,
    originHandlers?: OriginBuilderHandlers,
    renderGuidedOrigins?: () => HTMLElement
): HTMLElement {
    installTrainingDisclosureDismissal(document);
    const shell = createElement("article", "dd-sheet");
    shell.setAttribute("data-character-sheet-shell", "true");
    // Treat every read-only source as authoritative before enabling any editor.
    const readOnly = forceReadOnly
        || builder.build?.readOnly === true
        || routine.state?.readOnly === true
        || character.lifecycle === "Archived";
    const editable = !readOnly && builder.status === "ready" && builder.build !== null;
    const structuralEditing = editable && sheetMode === "edit";
    shell.setAttribute("data-read-only", readOnly ? "true" : "false");
    shell.setAttribute("data-sheet-mode", sheetMode);
    shell.setAttribute("data-guided-builder-open", guidedBuilder.open ? "true" : "false");

    const portraitAsset = routine.status === "ready"
        ? (routine.state?.artAssets ?? []).find(asset => asset.isPortrait)
        : undefined;
    const header = renderCharacterHeader(
        character,
        builder,
        forceReadOnly,
        advancement,
        portraitAsset === undefined ? null : handlers.routine.artContentUrl(portraitAsset.id),
        origin);
    shell.append(header);
    const headerAdvancement = structuralEditing ? handlers.editorRefresh?.advancement ?? advancement : advancement;
    let advancementOverlay: HTMLElement | null = null;
    if (headerAdvancement !== null && headerAdvancement.occurrences.length > 0 &&
        (!guidedBuilder.open || guidedBuilder.activeSection === "class")) {
        const advancementEditing = guidedBuilder.open
            && editable
            && guidedBuilder.activeSection === "class";
        const advancementDetails = renderAdvancementDetails(
            headerAdvancement,
            builder,
            advancementEditing,
            handlers.structural,
            {
                value: routine.status === "ready"
                    ? routine.state?.advancementProgress
                    : undefined,
                readOnly: readOnly || routine.status !== "ready" || routine.state === null,
                saving: routine.mutation?.kind === "progression-update",
                onSet: handlers.routine.setAdvancementProgress
            }, { compact: true, readOnly });
        // The advancement dialog must not inherit the inert gameplay
        // header when launched by a class page in Edit Character.
        if (structuralEditing && getActiveAdvancementWorkflow()?.current().open) {
            advancementOverlay = advancementDetails.querySelector<HTMLElement>("[data-player-advancement]");
            advancementOverlay?.remove();
        }
        header.append(advancementDetails);
    }
    if (editable) {
        shell.append(renderModeControls(
            sheetMode,
            guidedBuilder,
            mechanics,
            routine,
            handlers,
            builder,
            advancement));
    }
    if (readOnly) {
        shell.append(renderReadOnlyBanner(character.lifecycle === "Archived"));
    }
    if (!guidedBuilder.open && mechanicsAvailability && mechanicsAvailability.status !== "resolved" &&
        mechanicsAvailability.status !== "loading") {
        const descriptions = {
            partial: "Some character mechanics are unresolved. Displayed calculations cover only supported native rules.",
            unconfigured: "Set base ability scores and choose a starting class to calculate character mechanics.",
            unavailable: "Character mechanics could not be calculated. Saved character data is unchanged."
        } as const;
        const banner = createInlineState(
            mechanicsAvailability.message || descriptions[mechanicsAvailability.status],
            mechanicsAvailability.status === "unavailable" ? "warning" : "neutral");
        banner.setAttribute("data-mechanics-projection-status", mechanicsAvailability.status);
        shell.append(banner);
    }

    if (guidedBuilder.open && editable) {
        shell.append(renderGuidedBuilder(
            character.characterId,
            builder,
            routine,
            guidedBuilder,
            advancement,
            mechanics,
            handlers,
            equipmentPreview,
            equipmentPreviewMessage,
            equipmentPreviewStatus,
            origin,
            originHandlers,
            renderGuidedOrigins));
        if (harvestingCrafting.open && handlers.harvestingCrafting !== undefined) {
            shell.append(renderHarvestingCraftingOverlay(
                character,
                harvestingCrafting,
                handlers.harvestingCrafting,
                readOnly,
                mechanics,
                routine));
        }
        return shell;
    }

    const mechanicsSources = renderCharacterMechanicsSources(mechanics);
    if (mechanicsSources !== null) shell.append(mechanicsSources);

    const competencyCollections = mechanics?.competencies === undefined
        ? null
        : partitionCompetencyCollection(mechanics.competencies);
    const skillPresentation = competencyCollections === null
        ? null
        : buildCompetencyPresentation(competencyCollections.skills);
    const broaderCompetencyPresentation = competencyCollections === null
        ? null
        : buildCompetencyPresentation(competencyCollections.competencies);

    if (routine.mutationError !== undefined &&
        (routine.mutationErrorKind === "health-update" || routine.mutationErrorKind === "death-saves-update" ||
            routine.mutationErrorKind === "native-resource-action"))
        shell.append(createInlineState(routine.mutationError, "error"));

    const topRow = createElement("div", "dd-sheet__top-row");
    topRow.append(renderCoreStats(
        builder,
        false,
        readOnly,
        mechanics,
        {
            currentHitPoints: routine.status === "ready"
                && routine.state?.currentHitPoints !== null
                ? routine.state?.currentHitPoints
                : undefined,
            deathSaves: routine.status === "ready"
                ? routine.state?.deathSaves
                : undefined,
            readOnly: readOnly || routine.status !== "ready" || routine.state === null,
            saving: routine.mutation?.kind === "health-update"
                || routine.mutation?.kind === "death-saves-update",
            onSetCurrentHitPoints: handlers.routine.setCurrentHitPoints,
            onSetDeathSaves: handlers.routine.setDeathSaves
        },
        {
            current: routine.status === "ready" && routine.state !== null
                ? (routine.state.rulesInputs ?? []).find(input =>
                    input.kind === "booleanFact"
                    && input.key === CHARACTER_INSPIRATION_STATE_KEY)?.booleanValue === true
                : undefined,
            readOnly: readOnly || routine.status !== "ready" || routine.state === null,
            saving: routine.mutation?.kind === "rules-input-update"
                && routine.mutation.entryId === `booleanFact:${CHARACTER_INSPIRATION_STATE_KEY}`,
            onSet: handlers.routine.setInspiration
        },
        handlers.structural));

    const dashboard = createElement("div", "dd-sheet__dashboard");

    const detachedSavingThrows = mechanics?.savingThrows === undefined
        ? undefined
        : mechanics.savingThrows.filter(save =>
            !ABILITY_SCORE_DEFINITIONS.some(definition =>
                findAbilitySavingThrow([save], definition) === save));

    const competencyRankControls = {
        readOnly: readOnly || routine.status !== "ready" || routine.state === null,
        savingKey: routine.mutation?.kind === "rules-input-update"
            && routine.mutation.entryId?.startsWith("competencyRank:")
            ? routine.mutation.entryId.slice("competencyRank:".length)
            : routine.mutation?.kind === "rules-input-delete"
                && routine.mutation.entryId?.startsWith("competencyRank:")
                ? routine.mutation.entryId.slice("competencyRank:".length)
                : null,
        onSetRank: handlers.rules.setCompetencyRank,
        onClearRank: handlers.rules.clearCompetencyRank
    };

    const referenceRail = createElement("aside", "dd-sheet__reference-rail");
    referenceRail.setAttribute("aria-label", "Saving throws, senses, and training");
    referenceRail.append(
        renderSavingThrowsCard(detachedSavingThrows, true),
        renderSensesSummaryCard(mechanics),
        renderTrainingCard(mechanics)
    );

    const skillsColumn = createElement("aside", "dd-sheet__skills");
    skillsColumn.setAttribute("aria-label", "Skills");
    skillsColumn.append(renderSkillsCard(skillPresentation, competencyRankControls));

    const competenciesColumn = createElement("aside", "dd-sheet__competencies");
    competenciesColumn.setAttribute("aria-label", "Competencies");
    competenciesColumn.append(renderCompetenciesCard(
        broaderCompetencyPresentation,
        competencyRankControls));

    const stage = createElement("div", "dd-sheet__stage");
    stage.append(renderCombatSummaryBand(
        mechanics,
        renderConditionsCard(routine, readOnly, handlers.routine)));

    const primary = createElement("section", "dd-sheet__main");
    primary.setAttribute("aria-label", "Character details and controls");
    primary.append(renderPrimaryContent(
        activeSection,
        builder,
        routine,
        structuralEditing,
        readOnly,
        mechanics,
        handlers));
    const innateProfiles = mechanics?.spellcastingProfiles?.filter(profile => profile.key.startsWith("innate.")) ?? [];
    if (innateProfiles.length > 0 && handlers.renderInnateLedger && !structuralEditing)
        primary.append(handlers.renderInnateLedger(innateProfiles, readOnly));
    stage.append(primary);

    dashboard.append(skillsColumn, competenciesColumn, referenceRail, stage);

    const body = createElement("div", "dd-sheet__body");
    body.append(topRow);
    if (mechanics?.competencies?.entries.some(entry => entry.formattedValue?.endsWith(" (baseline)"))) {
        body.append(createInlineState(
            "Values marked baseline exclude a specific unresolved contribution. Inspect the affected value for its dependency.",
            "warning"));
    }
    // Manual occurrences have no automatic contribution. The displayed
    // native values are a baseline for adjudicating their effects at the table.
    const manualEquipment = routine.state?.inventoryItemOccurrences.some(item =>
        item.isEquipped || item.isAttuned);
    const manualConditions = routine.state?.conditions.some(condition =>
        !condition.ruleConceptKey?.startsWith("condition."));
    if (manualEquipment || manualConditions) {
        body.append(createInlineState(
            "Calculated values exclude unautomated equipment and condition effects. Apply those effects manually, including any required roll mode or defense contribution.",
            "warning"));
    }
    if (!readOnly && !structuralEditing && routine.status === "ready" && routine.state !== null &&
        handlers.rules.setDefenseContribution && handlers.rules.clearDefenseContribution) {
        body.append(renderManualDefenseContributions(routine, handlers));
    }
    body.append(dashboard);
    shell.append(body);
    if (!readOnly && !structuralEditing && routine.status === "ready" &&
        routine.state !== null && handlers.resolveOrdinaryCheckMode) {
        attachContextualChecks(shell, mechanics, handlers.resolveOrdinaryCheckMode, handlers.resolveTaskCheck,
            routine.state.conditions.some(condition => condition.ruleConceptKey === "condition.frightened"));
    }
    if (structuralEditing) {
        // The visible gameplay sheet is a modal backdrop, not another set
        // of operable controls or a second keyboard navigation scope.
        for (const child of Array.from(shell.children)) child.setAttribute("inert", "");
        const editorOverlay = renderCharacterEditorOverlay(
            character.characterId,
            builder,
            routine,
            handlers.editorRefresh?.mechanics ?? mechanics,
            handlers,
            origin,
            originHandlers,
            competencyRankControls,
            handlers.editorRefresh?.advancement ?? advancement,
            mechanicsAvailability?.status);
        shell.append(editorOverlay);
        if (advancementOverlay) {
            editorOverlay.setAttribute("inert", "");
            shell.append(advancementOverlay);
        }
    }
    if (harvestingCrafting.open && handlers.harvestingCrafting !== undefined) {
        shell.append(renderHarvestingCraftingOverlay(
            character,
            harvestingCrafting,
            handlers.harvestingCrafting,
            readOnly,
            mechanics,
            routine));
    }
    return shell;
}

function renderModeControls(
    sheetMode: SheetMode,
    guidedBuilder: GuidedBuilderUiState,
    mechanics: CharacterMechanicsView | null,
    routine: CharacterRoutineUiState,
    handlers: CharacterSheetHandlers,
    builder: CharacterBuilderUiState,
    advancement: CharacterAdvancementView | null
): HTMLElement {
    const controls = createElement("div", "dd-sheet-mode-bar");
    controls.setAttribute("role", "group");
    controls.setAttribute("aria-label", "Character configuration mode");

    if (guidedBuilder.open) {
        const closeBuilder = createButton(
            "Back to Character Sheet",
            "dd-button dd-button--ghost",
            handlers.closeGuidedBuilder);
        closeBuilder.setAttribute("data-sheet-mode-control", "guided-close");
        controls.append(closeBuilder);
        return controls;
    }

    const recoveryState = routine.recovery ?? { kind: "closed" as const };
    const recoveryControls = renderRecoveryControls(
        mechanics?.recoveryProcedures,
        false,
        recoveryState.kind === "resolving",
        handlers.routine.recover);
    if (recoveryControls !== null) controls.append(recoveryControls);

    const recoveryContinuation = renderRecoveryContinuation(
        recoveryState,
        mechanics?.recoveryProcedures,
        handlers.routine.continueRecovery,
        handlers.routine.cancelRecovery);
    if (recoveryContinuation !== null) controls.append(recoveryContinuation);

    const configuration = createElement("div", "dd-sheet-mode-bar__configuration");
    const editing = sheetMode === "edit";
    const editToggle = createButton(
        editing ? "Done Editing" : "Edit Character",
        editing ? "dd-button dd-button--primary" : "dd-button dd-button--secondary",
        editing ? handlers.leaveEditMode : handlers.enterEditMode);
    editToggle.setAttribute("aria-pressed", editing ? "true" : "false");
    editToggle.setAttribute("data-sheet-mode-control", editing ? "view" : "edit");

    const guided = createButton(
        "Guided Setup",
        "dd-button dd-button--ghost",
        () => handlers.openGuidedBuilder());
    guided.setAttribute("data-sheet-mode-control", "guided");
    configuration.append(editToggle, guided);
    const outstanding = routine.status === "ready" && routine.state !== null
        ? editorPendingCount(buildEditorNavigation(builder, advancement, mechanics), mechanics) : 0;
    if (outstanding > 0) {
        editToggle.append(renderEditorNotification(outstanding));
        editToggle.setAttribute("aria-label", `${editing ? "Done Editing" : "Edit Character"} · ${outstanding} outstanding selections`);
    }
    controls.append(configuration);
    return controls;
}

function outstandingCharacterSelections(mechanics: CharacterMechanicsView | null) {
    return (mechanics?.ruleChoices ?? []).filter(choice =>
        choice.state !== "resolved" &&
        (choice.kind === "class-skill-proficiency" ||
            choice.kind === "skill-duplicate-replacement" ||
            (choice.kind === "ability-score" && choice.choiceKey.startsWith("native-asi."))));
}

function renderEditorNotification(count: number): HTMLElement {
    const badge = createElement("span", "dd-editor-notification", String(count));
    badge.setAttribute("data-editor-notification-count", String(count));
    badge.setAttribute("aria-label", `${count} outstanding ${count === 1 ? "selection" : "selections"}`);
    return badge;
}

function renderCharacterEditorOverlay(
    characterId: string,
    builder: CharacterBuilderUiState,
    routine: CharacterRoutineUiState,
    mechanics: CharacterMechanicsView | null,
    handlers: CharacterSheetHandlers,
    origin: OriginUiState | undefined,
    originHandlers: OriginBuilderHandlers | undefined,
    competencyRankControls: import("./skills.js").CompetencyRankControlOptions,
    advancement: CharacterAdvancementView | null,
    availability?: "resolved" | "partial" | "unconfigured" | "unavailable" | "loading"
): HTMLElement {
    const overlay = createElement("div", "dd-character-editor-overlay");
    overlay.setAttribute("data-character-editor-overlay", "true");

    const surface = createElement("section", "dd-character-editor-surface");
    surface.setAttribute("role", "dialog");
    surface.setAttribute("aria-modal", "true");
    surface.setAttribute("aria-labelledby", "dd-character-editor-title");
    surface.addEventListener("keydown", event => {
        if (event.defaultPrevented) return;
        if (event.key === "Escape") {
            event.preventDefault();
            handlers.leaveEditMode();
        } else if (event.key === "Tab") {
            const focusable = Array.from(surface.querySelectorAll<HTMLElement>(
                'button:not([disabled]), input:not([disabled]), select:not([disabled]), textarea:not([disabled]), summary, a[href], [tabindex="0"]'))
                .filter(element => element.getClientRects().length > 0 && !element.closest("[inert]"));
            const first = focusable[0], last = focusable[focusable.length - 1];
            if (event.shiftKey && document.activeElement === first && last) {
                event.preventDefault();
                last.focus();
            } else if (!event.shiftKey && document.activeElement === last && first) {
                event.preventDefault();
                first.focus();
            }
        }
    });

    const header = createElement("div", "dd-character-editor-surface__header");
    const title = createElement("h2", "dd-character-editor-surface__title", "Edit Character");
    title.id = "dd-character-editor-title";
    const headingGroup = createElement("div", "dd-character-editor-surface__heading");
    headingGroup.append(title);
    const done = createButton("Done", "dd-button dd-button--ghost", handlers.leaveEditMode);
    done.setAttribute("data-character-editor-done", "true");
    header.append(headingGroup, done);

    const layout = createElement("div", "dd-character-editor-surface__layout");
    const nav = createElement("nav", "dd-character-editor-nav");
    nav.setAttribute("aria-label", "Character editor sections");
    const body = createElement("div", "dd-character-editor-surface__body");
    if (routine.mutationError && (routine.mutationErrorKind === "rules-input-update" ||
        routine.mutationErrorKind === "rules-input-delete"))
        body.append(createInlineState(routine.mutationError, "error"));
    const canResolve = routine.status === "ready" && routine.state !== null;
    const pendingKeys = new Set(canResolve ? pendingEditorChoices(mechanics).map(choice => choice.choiceKey) : []);
    const pages = buildEditorNavigation(builder, advancement, mechanics);
    const count = (page: EditorPage) => canResolve ? editorPagePendingCount(page, pendingKeys) : 0;
    const pendingCount = pages.reduce((sum, page) => sum + count(page), 0);
    const refreshing = availability === "loading";
    if (refreshing || availability === "unavailable" || pendingCount > 0) {
        const status = createElement("p", "dd-character-editor-surface__status",
            refreshing ? "Refreshing character choices…" : availability === "unavailable"
                ? "Current rules projection is unavailable."
                : `${pendingCount} outstanding ${pendingCount === 1 ? "selection" : "selections"}`);
        status.setAttribute("role", "status");
        headingGroup.append(status);
    }

    // Navigation groups carry the same choice identities as their children;
    // they never create additional pending obligations.
    const preferred = pages.find(page => count(page) > 0)?.id ?? pages[0]?.id;
    const activeId = pages.some(page => page.id === handlers.editorSection)
        ? handlers.editorSection : preferred;
    const active = pages.find(page => page.id === activeId);
    let group: string | undefined;
    for (const page of pages) {
        if (page.group !== group) {
            group = page.group;
            nav.append(createElement("h3", "dd-character-editor-nav__group", group));
        }
        const link = createButton(page.label,
            "dd-character-editor-nav__link" + (page.parentId ? " dd-character-editor-nav__link--child" : ""),
            () => handlers.selectEditorSection?.(page.id));
        link.setAttribute("data-character-editor-navigation", page.id);
        link.setAttribute("aria-current", page.id === activeId ? "page" : "false");
        const total = count(page) + pages.filter(child => child.parentId === page.id)
            .reduce((sum, child) => sum + count(child), 0);
        if (total) link.append(renderEditorNotification(total));
        link.setAttribute("aria-controls", "dd-character-editor-active");
        nav.append(link);
    }

    if (active) {
        const target = createElement("section", "dd-character-editor-section");
        target.id = "dd-character-editor-active";
        target.setAttribute("data-character-editor-section", active.id);
        if (refreshing) {
            target.setAttribute("aria-busy", "true");
            target.setAttribute("inert", "");
        }
        const heading = createElement("h3", "dd-character-editor-section__heading", active.label);
        if (count(active)) heading.append(renderEditorNotification(count(active)));
        target.append(heading);
        // Instantiate only the selected page. Hidden editors cannot start
        // workflows, duplicate choices or retain stale form controls.
        const content: HTMLElement[] = [];
        switch (active.kind) {
            case "classes":
                content.push(renderCharacterBuilder(characterId, builder, false, handlers.structural,
                    { title: "Class Configuration", choices: ["startingClass", "subclass"] }));
                break;
            case "class-instance": {
                const occurrence = advancement?.occurrences.find(value => value.occurrenceId === active.occurrenceId);
                if (occurrence) {
                    content.push(createElement("p", "dd-character-editor-section__summary",
                        formatAdvancementOccurrence(occurrence)));
                    const workflow = getActiveAdvancementWorkflow();
                    if (workflow && occurrence.kind === "class") {
                        const configuration = createElement("section", "dd-character-editor-class-configuration");
                        for (const requirement of active.classRequirements) {
                            const row = createElement("div", "dd-build-choice");
                            row.setAttribute("data-editor-class-requirement", requirement.key);
                            const label = createElement("h4", "dd-build-choice__label", requirement.label);
                            if (canResolve) label.append(renderEditorNotification(1));
                            row.append(label, createElement("p", "dd-build-choice__value",
                                requirement.detail ?? "Selection required"));
                            configuration.append(row);
                        }
                        const configure = createButton("Configure Class Choices", "dd-button dd-button--secondary",
                            () => void workflow.configureCurrent(characterId, occurrence.occurrenceId));
                        configure.setAttribute("data-editor-configure-class", occurrence.occurrenceId);
                        configuration.append(configure);
                        content.push(configuration);
                    }
                    const hitPoints = renderHitPointGainEditors([occurrence], routine, false, handlers.rules,
                        { context: "editor" });
                    if (hitPoints) content.push(hitPoints);
                }
                break;
            }
            case "abilities": {
                const grid = createElement("div", "dd-core-stats__abilities dd-guided-builder__ability-grid");
                for (const definition of ABILITY_SCORE_DEFINITIONS)
                    grid.append(renderAbilityScoreCard(definition, builder, true, false, handlers.structural,
                        mechanics?.abilityValues?.find(value => value.key === definition.key),
                        findAbilitySavingThrow(mechanics?.savingThrows, definition)));
                content.push(grid);
                break;
            }
            case "origin":
                content.push(origin !== undefined && originHandlers !== undefined
                    ? renderOriginBuilder(characterId, origin, builder.build, builder.build?.readOnly === true, originHandlers)
                    : createInlineState("Origin editor is not loaded.", "warning"));
                break;
            case "life-experiences":
                if (handlers.renderLifeExperiences) content.push(handlers.renderLifeExperiences("editor"));
                else if (handlers.renderExperiencePicker) content.push(
                    handlers.renderExperiencePicker("upbringing"), handlers.renderExperiencePicker("background"));
                break;
            case "deity":
                content.push(renderCharacterBuilder(characterId, builder, false, handlers.structural,
                    { title: "Deity", choices: ["deity"] }));
                break;
            case "competencies": {
                const levels = renderCompetencyLevelAdjustments(mechanics?.competencies?.entries, competencyRankControls);
                if (levels) content.push(levels);
                break;
            }
        }
        target.append(...content);
        const choiceControls = active.choiceKeys.length ? renderRulesChoices(mechanics, routine, handlers, {
            choiceKeys: active.choiceKeys, includeConflicts: false, heading: "Selections", editorNotifications: canResolve
        }) : null;
        if (choiceControls) target.append(choiceControls);
        if (content.length === 0 && !choiceControls)
            target.append(createElement("p", "dd-character-editor-section__empty", "No selections are available."));
        body.append(target);
    }
    layout.append(nav, body);
    surface.append(header, layout);
    overlay.append(surface);
    return overlay;
}

function renderGuidedBuilder(
    characterId: string,
    builder: CharacterBuilderUiState,
    routine: CharacterRoutineUiState,
    guidedBuilder: GuidedBuilderUiState,
    advancement: CharacterAdvancementView | null,
    mechanics: CharacterMechanicsView | null,
    handlers: CharacterSheetHandlers,
    nativeEquipment: NativeStartingEquipmentPreview | null,
    equipmentError?: string,
    equipmentStatus?: "loading" | "ready" | "error",
    origin?: OriginUiState,
    originHandlers?: OriginBuilderHandlers,
    renderGuidedOrigins?: () => HTMLElement
): HTMLElement {
    const container = createElement("section", "dd-guided-builder");
    container.setAttribute("aria-labelledby", "dd-guided-builder-heading");
    container.setAttribute("data-guided-builder", "true");

    const heading = createElement("h2", "dd-guided-builder__title", "Guided Character Setup");
    heading.id = "dd-guided-builder-heading";
    container.append(heading);

    const equipmentReceived = routine.state?.rulesInputs?.some(input =>
        input.kind === "booleanFact" &&
        input.key === "starting-equipment.received" &&
        input.booleanValue === true) === true;
    const startingEquipment = nativeEquipment === null
        ? null
        : projectNativeStartingEquipment(nativeEquipment, routine.state?.rulesInputs ?? []);
    const sectionStates = getGuidedBuilderSectionStates(
        builder, mechanics, nativeEquipment, equipmentReceived, origin);
    const nav = createElement("nav", "dd-guided-builder__nav");
    nav.setAttribute("aria-label", "Guided builder sections");
    for (const [index, section] of sectionStates.entries()) {
        const active = section.id === guidedBuilder.activeSection;
        const unavailable = section.status === "unavailable";
        const button = createButton(
            `${index + 1}. ${section.label}`,
            active
                ? "dd-guided-builder__nav-button dd-guided-builder__nav-button--active"
                : "dd-guided-builder__nav-button",
            () => handlers.selectGuidedBuilderSection(section.id),
            unavailable);
        button.setAttribute("aria-label", `${index + 1}. ${section.label} · ${guidedStatusLabel(section.status)}`);
        button.setAttribute("data-guided-builder-section", section.id);
        button.setAttribute("data-guided-builder-step", String(index + 1));
        button.setAttribute("data-guided-builder-status", section.status);
        if (unavailable) button.setAttribute("aria-disabled", "true");
        if (active) button.setAttribute("aria-current", "page");
        nav.append(button);
    }
    container.append(nav);
    const panel = createElement("div", "dd-guided-builder__panel");
    panel.setAttribute("data-guided-builder-active-section", guidedBuilder.activeSection);

    switch (guidedBuilder.activeSection) {
        case "class": {
            const classSection = sectionStates.find(section => section.id === "class");
            if (classSection) panel.append(createInlineState(classSection.detail, "neutral"));
            panel.append(renderCharacterBuilder(
                characterId,
                builder,
                false,
                handlers.structural,
                { title: "Class", choices: ["startingClass", "subclass"] }));
            const classFeatures = renderGuidedSourceFeatures(
                mechanics,
                getGuidedBuilderChoiceSourceKeys(builder, "class"),
                "Class Features");
            if (classFeatures !== null) panel.append(classFeatures);
            const classChoices = renderRulesChoices(
                mechanics,
                routine,
                handlers,
                {
                    sourceConceptKeys: getGuidedBuilderChoiceSourceKeys(builder, "class"),
                    excludedChoiceKinds: ["subclass", "starting-equipment"],
                    includeConflicts: false,
                    heading: "Class Choices"
                });
            if (classChoices !== null) panel.append(classChoices);
            const hitPointGains = renderHitPointGainEditors(
                advancement?.occurrences ?? [],
                routine,
                false,
                handlers.rules);
            if (hitPointGains !== null) panel.append(hitPointGains);
            break;
        }
        case "background": {
            if (handlers.renderLifeExperiences) { panel.append(handlers.renderLifeExperiences()); break; }
            if (handlers.renderExperiencePicker) {
                panel.append(handlers.renderExperiencePicker("upbringing"), handlers.renderExperiencePicker("background"));
                if (builder.saveError) panel.append(createInlineState(builder.saveError, "error"));
            }
            const backgroundFeatures = renderGuidedSourceFeatures(
                mechanics,
                getGuidedBuilderChoiceSourceKeys(builder, "background"),
                "Background Features");
            if (backgroundFeatures !== null) panel.append(backgroundFeatures);
            const backgroundChoices = renderRulesChoices(
                mechanics,
                routine,
                handlers,
                {
                    sourceConceptKeys: getGuidedBuilderChoiceSourceKeys(builder, "background"),
                    excludedChoiceKinds: ["starting-equipment"],
                    includeConflicts: false,
                    heading: "Background Choices"
                });
            if (backgroundChoices !== null) panel.append(backgroundChoices);
            break;
        }
        case "species": {
            // The route ID is retained for saved navigation state, but the
            // editor is the canonical Origin draft. Never duplicate legacy
            // Species/Subspecies mutations in this guided section.
            const draft = origin?.draft;
            if (renderGuidedOrigins && canMountGuidedOriginWorkspace(origin)) {
                panel.append(renderGuidedOrigins());
                if (draft && originHandlers && origin.preview && origin.previewDraftRevision === draft.revision &&
                    !hasLegacySpeciesSelections(builder.build?.foundationalSelections ?? []) &&
                    canActivateDirectNativeOrigin(draft.proposal, origin.preview)) {
                    const activation = createSectionCard("Activate saved Origin", "dd-guided-activation");
                    activation.append(
                        createElement("p", undefined, "Activation commits this Origin to the character."),
                        createButton("Activate Native Origin", "dd-button dd-button--primary",
                            originHandlers.activate, origin.readOnly || origin.busy));
                    panel.append(activation);
                }
            } else if (origin !== undefined && originHandlers !== undefined) {
                panel.append(renderOriginBuilder(characterId, origin, builder.build,
                    builder.build?.readOnly === true, originHandlers));
            } else {
                panel.append(createInlineState(
                    "Origin is unavailable. No legacy Species/Subspecies fallback is permitted.",
                    "warning"));
            }
            break;
        }
        case "abilities": {
            const abilities = createSectionCard("Base Ability Scores", "dd-guided-builder__abilities");
            abilities.append(createElement(
                "p",
                "dd-guided-builder__section-copy",
                "Enter the base Ability Scores used for this Character. Ability choices granted by your Class, Background, or Species appear in those sections."));
            const grid = createElement("div", "dd-core-stats__abilities dd-guided-builder__ability-grid");
            for (const definition of ABILITY_SCORE_DEFINITIONS) {
                grid.append(renderAbilityScoreCard(
                    definition,
                    builder,
                    true,
                    false,
                    handlers.structural));
            }
            abilities.append(grid);
            panel.append(abilities);
            const abilityChoices = renderRulesChoices(
                mechanics,
                routine,
                handlers,
                {
                    choiceKinds: ["ability-score", "ability-score-set"],
                    excludedSourceConceptKeys: getGuidedBuilderOwnedChoiceSourceKeys(builder),
                    includeConflicts: false,
                    heading: "Required Ability Choices"
                });
            if (abilityChoices !== null) panel.append(abilityChoices);
            break;
        }
        case "other": {
            panel.append(renderCharacterBuilder(characterId, builder, false, handlers.structural,
                { title: "Deity", choices: ["deity"] }));
            const deityFeatures = renderGuidedSourceFeatures(mechanics,
                getGuidedBuilderChoiceSourceKeys(builder, "other"), "Deity Features");
            if (deityFeatures !== null) panel.append(deityFeatures);
            const deityChoices = renderRulesChoices(mechanics, routine, handlers, {
                sourceConceptKeys: getGuidedBuilderChoiceSourceKeys(builder, "other"),
                excludedChoiceKinds: ["starting-equipment"], includeConflicts: false, heading: "Deity Choices"
            });
            if (deityChoices !== null) panel.append(deityChoices);
            const otherChoices = renderRulesChoices(mechanics, routine, handlers, {
                excludedSourceConceptKeys: getGuidedBuilderOwnedChoiceSourceKeys(builder),
                excludedChoiceKinds: ["starting-class", "subclass", "starting-equipment", "ability-score", "ability-score-set"],
                heading: "Additional Rules Choices"
            });
            if (otherChoices !== null) panel.append(otherChoices);
            break;
        }
        case "equipment": {
            if (handlers.renderLifeExperiences) panel.append(handlers.renderLifeExperiences("equipment"));
            if (equipmentReceived) {
                const equipment = createSectionCard("Starting Equipment", "dd-guided-builder__equipment");
                equipment.append(createInlineState(
                    "Starting equipment has already been added to Inventory. These items and currency are now ordinary Character possessions. Manage, equip, craft with, or remove them in Inventory; later rule changes do not replace them.",
                    "neutral"));
                panel.append(equipment);
            } else if (equipmentStatus === "loading") {
                const equipment = createSectionCard("Starting Equipment", "dd-guided-builder__equipment");
                equipment.append(createInlineState(
                    "Loading current native starting-equipment options…", "loading"));
                panel.append(equipment);
            } else if (startingEquipment !== null) {
                const pending = routine.mutation?.kind === "rules-input-update"
                    || routine.mutation?.kind === "rules-input-delete"
                    || routine.mutation?.kind === "inventory-transaction";
                panel.append(renderGuidedStartingEquipment(
                    startingEquipment,
                    {
                        selectChoice: handlers.rules.setChoice,
                        materializeItems: handlers.routine.materializeStartingEquipment
                    },
                    pending));
            } else {
                const equipment = createSectionCard("Starting Equipment", "dd-guided-builder__equipment");
                equipment.append(
                    createElement(
                        "p",
                        "dd-guided-builder__section-copy",
                        "This step is staged for rule-guided starting equipment. It becomes available when Rules Core projects starting-equipment grants or choices for this Character."),
                    createInlineState(
                        equipmentError ?? "Starting equipment is not yet available from the native Rules Core contract. General inventory remains available.",
                        "warning"));
                panel.append(equipment);
            }
            // Incomplete native equipment rules never block manual playtest
            // inventory entry. Guided Setup is not a separate item store.
            panel.append(createButton(
                "Open Inventory",
                "dd-button dd-button--secondary",
                () => {
                    handlers.closeGuidedBuilder();
                    handlers.selectSection("inventory");
                }));
            break;
        }
        case "review": {
            const review = createSectionCard("Review & What's Next", "dd-guided-builder__review");
            review.append(createElement(
                "p",
                "dd-guided-builder__section-copy",
                "Review saved setup and outstanding requirements. Return to the sheet to use supported mechanics; incomplete choices can be revisited later. This does not certify rules compliance."));
            const list = createElement("ul", "dd-guided-builder__review-list");
            for (const section of sectionStates.filter(value => value.id !== "review")) {
                const item = createElement("li", "dd-guided-builder__review-item");
                item.setAttribute("data-guided-builder-status", section.status);
                item.append(
                    createElement("strong", "dd-guided-builder__review-label", section.label),
                    createElement("span", "dd-guided-builder__review-status", guidedStatusLabel(section.status)),
                    createElement("span", "dd-guided-builder__review-detail", section.detail));
                item.append(createButton("Review " + section.label, "dd-button dd-button--ghost",
                    () => handlers.selectGuidedBuilderSection(section.id), section.status === "unavailable"));
                list.append(item);
            }
            review.append(list, renderEstablishmentReview(handlers.establishmentReview ?? { kind: "idle" },
                handlers.refreshEstablishmentReview));
            // Put outstanding configuration first in the review workflow.
            // Keep resolved selections editable below without duplicating cards.
            const outstanding = outstandingCharacterSelections(mechanics);
            const outstandingKeys = new Set(outstanding.map(choice => choice.choiceKey));
            if (outstanding.length > 0 && mechanics !== null) {
                const pending = renderRulesChoices(mechanics, routine, handlers, {
                    choiceKeys: [...outstandingKeys],
                    includeConflicts: false,
                    heading: "Outstanding Character Selections"
                });
                if (pending !== null) review.append(pending);
            }
            const rulesChoices = renderRulesChoices(
                mechanics,
                routine,
                handlers,
                {
                    excludedChoiceKeys: [...outstandingKeys],
                    excludedChoiceKinds: ["starting-class", "subclass", "starting-equipment"]
                });
            if (rulesChoices !== null) review.append(rulesChoices);
            const nextSteps = createElement("div", "dd-build-choice__actions");
            const viewSheet = createButton(
                "View Character Sheet",
                "dd-button dd-button--primary",
                handlers.closeGuidedBuilder);
            viewSheet.setAttribute("data-guided-builder-navigation-action", "sheet");
            nextSteps.append(viewSheet);
            review.append(nextSteps);
            panel.append(review);
            break;
        }
    }

    const activeIndex = sectionStates.findIndex(section => section.id === guidedBuilder.activeSection);
    const previousSection = activeIndex > 0
        ? sectionStates.slice(0, activeIndex).reverse().find(section => section.status !== "unavailable")
        : undefined;
    const nextSection = activeIndex >= 0
        ? sectionStates.slice(activeIndex + 1).find(section => section.status !== "unavailable")
        : undefined;
    if (previousSection !== undefined || nextSection !== undefined) {
        const navigation = createElement("div", "dd-build-choice__actions");
        navigation.setAttribute("data-guided-builder-navigation", "true");
        navigation.setAttribute("aria-label", "Guided setup navigation");
        if (previousSection !== undefined) {
            const previous = createButton(
                `Previous: ${previousSection.label}`,
                "dd-button dd-button--ghost",
                () => handlers.selectGuidedBuilderSection(previousSection.id));
            previous.setAttribute("data-guided-builder-navigation-action", "previous");
            navigation.append(previous);
        }
        if (nextSection !== undefined) {
            const next = createButton(
                nextSection.id === "review" ? "Review Character" : `Next: ${nextSection.label}`,
                "dd-button dd-button--primary",
                () => handlers.selectGuidedBuilderSection(nextSection.id));
            next.setAttribute("data-guided-builder-navigation-action", "next");
            navigation.append(next);
        }
        panel.append(navigation);
    }

    const preview = createElement("details", "dd-guided-character-summary");
    preview.append(createElement("summary", undefined, "Character summary"),
        renderGuidedCharacterPreview(builder, routine, mechanics, origin, handlers.upbringingLabel));
    container.append(panel, preview);
    return container;
}

/** Read from the existing application stores; no preview value is promoted
 * into the active character or used to infer eligibility. */
function renderGuidedCharacterPreview(builder: CharacterBuilderUiState, routine: CharacterRoutineUiState,
    mechanics: CharacterMechanicsView | null, origin?: OriginUiState,
    upbringingLabel?: (id: string) => string | undefined): HTMLElement {
    const section = createElement("div", "dd-guided-character-summary__content");
    const facts: DisplayFact[] = [
        { label: "Class", value: builderReferenceDisplay(builder, "startingClass").value },
        { label: "Origin", value: origin?.savedState ? "Committed native Origin"
            : origin?.draft ? "Uncommitted draft" : "Not configured" },
        { label: "Upbringing", value: builder.build?.upbringingId
            ? upbringingLabel?.(builder.build.upbringingId) ?? "Selected" : "Not selected" },
        { label: "Background", value: builderReferenceDisplay(builder, "background").value }
    ];
    if (origin?.readOnly) section.append(renderDraftStatus("read-only"));
    else if (origin?.busy) section.append(createInlineState("Origin operation in progress.", "loading"));
    else if (origin?.status === "error") section.append(renderDraftStatus("unavailable"));
    else if (origin?.draft) {
        if (origin.preview?.contentChangedSinceRequest || (origin.catalog && origin.draft.fingerprint !== origin.catalog.fingerprint))
            section.append(renderDraftStatus("stale"));
        else if (origin.message) section.append(createInlineState("Origin needs attention. Review the Origin section.", "warning"));
        else section.append(renderDraftStatus("saved"));
    }
    section.append(createElement("p", undefined, "Current sheet presentation; uncommitted Origin and Life Experiences candidates are not active mechanics."));
    for (const value of [...(mechanics?.abilityValues ?? []), ...(mechanics?.combatFundamentals ?? []),
        ...(mechanics?.defenses?.values ?? []), ...(mechanics?.movement ?? []), ...(mechanics?.training ?? [])])
        facts.push({ label: value.label, value: formatMechanicalValue(value) });
    const hp = mechanics?.healthTracks?.find(track => track.role === "hit-points");
    facts.push({ label: "Hit points", value: hp?.formattedValue ?? (hp?.maximum === undefined ? "Unavailable" : String(hp.maximum)) });
    facts.push({ label: "Inventory", value: routine.status === "ready" && routine.state
        ? (routine.state.inventoryItemOccurrences ?? []).length + " item entries" : "Unavailable" });
    if (mechanics === null) section.append(createInlineState("Current mechanical presentation unavailable.", "warning"));
    section.append(renderFacts(facts));
    return section;
}

// Contributions are player-declared component totals, not equipment grants.
// The native projector handles all defense formulas and condition effects.
function renderManualDefenseContributions(routine: CharacterRoutineUiState,
    handlers: CharacterSheetHandlers): HTMLElement {
    const details = createElement("details", "dd-support-card");
    details.setAttribute("data-manual-defense-contributions", "true");
    details.append(createElement("summary", "dd-stat__label", "Defense Contributions"));
    details.append(createElement("p", "dd-stat__detail",
        "Native baseline defenses use the applicable Dexterity modifier and neutral Medium size. Enter component totals for manual equipment, armor caps, natural armor, size, or other applicable bonuses. Unspecified effects are not included. Clearing a component restores the supported baseline."));
    const fields = [
        ["armor", "Armor"], ["shield", "Shield"], ["natural-armor", "Natural Armor"],
        ["dexterity", "Effective Dexterity (override)"], ["dodge", "Dodge"],
        ["size", "Size"], ["deflection", "Deflection"]
    ] as const;
    const pending = routine.mutation?.kind === "rules-input-update" ||
        routine.mutation?.kind === "rules-input-delete";
    for (const [key, label] of fields) {
        const saved = routine.state?.rulesInputs?.find(value =>
            value.kind === "integerFact" && value.key === "native-defense." + key)?.integerValue;
        const row = createElement("div", "dd-stat__editor");
        const input = createElement("input", "dd-rule-chooser__input");
        input.type = "number";
        input.step = "1";
        input.min = "-1000000";
        input.max = "1000000";
        input.value = saved == null ? "" : String(saved);
        input.placeholder = "Not declared";
        input.setAttribute("aria-label", label + " contribution");
        input.disabled = pending;
        const message = createElement("span", "dd-stat__detail");
        message.setAttribute("role", "status");
        row.append(createElement("span", "dd-stat__label", label), input,
            createButton("Set", "dd-button dd-button--secondary", () => {
                const value = Number(input.value);
                if (!input.value.trim() || !Number.isSafeInteger(value) || Math.abs(value) > 1_000_000) {
                    message.textContent = "Enter a bounded whole number.";
                    return;
                }
                handlers.rules.setDefenseContribution!(key, value);
            }, pending),
            createButton("Clear", "dd-button dd-button--ghost",
                () => handlers.rules.clearDefenseContribution!(key), pending || saved == null), message);
        details.append(row);
    }
    if (routine.mutationError && (routine.mutationErrorKind === "rules-input-update" ||
        routine.mutationErrorKind === "rules-input-delete"))
        details.append(createInlineState(routine.mutationError, "error"));
    return details;
}

interface RulesChoiceRenderOptions {
    choiceKeys?: readonly string[];
    excludedChoiceKeys?: readonly string[];
    choiceKinds?: readonly string[];
    excludedChoiceKinds?: readonly string[];
    sourceConceptKeys?: readonly string[];
    excludedSourceConceptKeys?: readonly string[];
    includeConflicts?: boolean;
    heading?: string;
    editorNotifications?: boolean;
}

function renderRulesChoices(
    mechanics: CharacterMechanicsView | null,
    routine: CharacterRoutineUiState,
    handlers: CharacterSheetHandlers,
    options: RulesChoiceRenderOptions = {}
): HTMLElement | null {
    if (mechanics === null) {
        return null;
    }

    const allChoices = [...new Map((mechanics.ruleChoices ?? [])
        .map(choice => [choice.choiceKey, choice])).values()];
    const sourceConceptKeys = options.sourceConceptKeys === undefined
        ? null
        : new Set(options.sourceConceptKeys);
    const excludedSourceConceptKeys = options.excludedSourceConceptKeys === undefined
        ? null
        : new Set(options.excludedSourceConceptKeys);
    const choices = allChoices
        .filter(choice => options.choiceKeys === undefined || options.choiceKeys.includes(choice.choiceKey))
        .filter(choice => options.excludedChoiceKeys === undefined || !options.excludedChoiceKeys.includes(choice.choiceKey))
        .filter(choice => options.choiceKinds === undefined || options.choiceKinds.includes(choice.kind))
        .filter(choice => options.excludedChoiceKinds === undefined || !options.excludedChoiceKinds.includes(choice.kind))
        .filter(choice => sourceConceptKeys === null
            || (choice.sourceConceptKey !== undefined && sourceConceptKeys.has(choice.sourceConceptKey)))
        .filter(choice => excludedSourceConceptKeys === null
            || choice.sourceConceptKey === undefined
            || !excludedSourceConceptKeys.has(choice.sourceConceptKey));
    const conflicts = options.includeConflicts === false
        ? []
        : mechanics.projectionConflicts ?? [];
    if (choices.length === 0 && conflicts.length === 0) {
        return null;
    }

    const section = createElement("section", "dd-guided-builder__rules");
    section.append(createElement(
        "h3",
        "dd-guided-builder__subheading",
        options.heading ?? "Rules Choices"));

    const pending = routine.mutation?.kind === "rules-input-update"
        || routine.mutation?.kind === "rules-input-delete";

    for (const choice of choices) {
        const card = createElement("article", "dd-build-choice");
        card.setAttribute("data-rule-choice-key", choice.choiceKey);
        card.setAttribute("data-rule-choice-state", choice.state);
        const choiceHeading = createElement("h4", "dd-build-choice__label", choice.displayName);
        if (options.editorNotifications && actionableEditorChoice(choice, allChoices)) {
            const marker = createElement("span", "dd-editor-notification dd-editor-notification--marker", "!");
            marker.setAttribute("aria-label", "Outstanding selection");
            marker.setAttribute("data-editor-choice-notification", choice.choiceKey);
            choiceHeading.append(marker);
        }
        card.append(choiceHeading);

        const selectedOption = choice.options.find(option =>
            option.value === choice.selectedValue);
        const selectedLabel = selectedOption?.displayName
            ?? choice.selectedValue
            ?? "Not selected";
        card.append(createElement(
            "p",
            "dd-build-choice__value",
            selectedLabel));

        const selectedElsewhere = selectedElsewhereForChoice(choice, allChoices);
        const availableOptions = choice.options.filter(option => option.value.trim() !== "" &&
            !selectedElsewhere.has(option.value.trim().toLowerCase()));
        const duplicateSelection = choice.selectedValue !== undefined
            && selectedElsewhere.has(choice.selectedValue.trim().toLowerCase());
        const sourceUnavailable = choice.state === "source-unavailable";

        if (sourceUnavailable) {
            card.append(createInlineState(
                "Rules Core can not fully represent the legal options for this choice.",
                "warning"));
        } else if (duplicateSelection) {
            card.append(createInlineState(
                "This option is already selected in another choice in the same group. Choose a different option.",
                "warning"));
        } else if (choice.selectedValue !== undefined && choice.state !== "resolved") {
            card.append(createInlineState(
                "The current selection does not satisfy this rules choice. Choose a different option or clear it.",
                "warning"));
        }

        if (choice.options.length > 0 && !sourceUnavailable) {
            const controls = createElement("div", "dd-build-choice__actions");
            const select = createElement("select", "dd-rule-chooser__input");
            select.setAttribute("aria-label", choice.displayName);

            const placeholder = createElement("option");
            placeholder.value = "";
            placeholder.textContent = "Choose…";
            select.append(placeholder);

            for (const option of availableOptions) {
                const element = createElement("option");
                element.value = option.value;
                element.textContent = option.displayName;
                if (option.value === choice.selectedValue) {
                    element.selected = true;
                }
                select.append(element);
            }
            select.value = duplicateSelection ? "" : choice.selectedValue ?? "";

            controls.append(
                select,
                createButton(
                    choice.selectedValue === undefined ? "Choose" : "Replace",
                    "dd-button dd-button--secondary",
                    () => {
                        if (select.value.length > 0) {
                            handlers.rules.setChoice(choice.choiceKey, select.value);
                        }
                    },
                    pending || availableOptions.length === 0));
            if (availableOptions.length === 0)
                card.append(createInlineState("No unused options are currently available.", "warning"));
            if (choice.selectedValue !== undefined) {
                controls.append(createButton(
                    "Clear",
                    "dd-button dd-button--ghost",
                    () => handlers.rules.clearChoice(choice.choiceKey),
                    pending));
            }
            card.append(controls);
        } else if (!sourceUnavailable && choice.selectedValue === undefined) {
            card.append(createInlineState(
                "Rules Core requires this choice but did not provide selectable options.",
                "warning"));
        }

        section.append(card);
    }

    if (conflicts.length > 0) {
        const conflictSection = createElement("section", "dd-guided-builder__conflicts");
        conflictSection.append(createElement(
            "h3",
            "dd-guided-builder__subheading",
            "Rules Conflicts"));
        for (const conflict of conflicts) {
            const item = createInlineState(conflict.message, "warning");
            item.setAttribute("data-rule-conflict-key", conflict.conflictKey);
            conflictSection.append(item);
        }
        section.append(conflictSection);
    }

    return section;
}

function guidedStatusLabel(status: ReturnType<typeof getGuidedBuilderSectionStates>[number]["status"]): string {
    switch (status) {
        case "resolved":
            return "Resolved";
        case "incomplete":
            return "Incomplete";
        case "available":
            return "Available";
        case "unavailable":
            return "Unavailable";
    }
}

export function renderCharacterHeader(
    character: CharacterSheetBootstrapResponse,
    builder: CharacterBuilderUiState,
    forceReadOnly: boolean,
    advancement: CharacterAdvancementView | null = null,
    portraitUrl: string | null = null,
    origin?: OriginUiState
): HTMLElement {
    const model = createCharacterHeaderModel(character, builder, forceReadOnly);
    const underlying = origin?.savedState === null || origin === undefined
        ? null : savedUnderlyingOriginIdentity(origin.savedState.profile);
    const legacyOrigin = origin !== undefined &&
        hasLegacySpeciesSelections(builder.build?.foundationalSelections ?? []);
    const speciesLabel = underlying !== null
        ? "Underlying Species" : legacyOrigin ? "Legacy Species" : "Species";
    const ancestryLabel = underlying !== null
        ? "Underlying Ancestry" : legacyOrigin ? "Legacy Subspecies" : "Subspecies";
    const speciesValue = underlying !== null
        ? (underlying.speciesId ?? "None") : model.species.value;
    const ancestryValue = underlying !== null
        ? (underlying.ancestryId ?? "None") : model.subspecies.value;
    const header = createElement("header", "dd-sheet-header");

    const identity = createElement("div", "dd-sheet-header__identity");
    const portrait = createElement("div", "dd-sheet-header__portrait");
    if (portraitUrl === null) {
        portrait.textContent = characterInitials(character.name);
        portrait.setAttribute("aria-hidden", "true");
    } else {
        const image = document.createElement("img");
        image.className = "dd-sheet-header__portrait-image";
        image.src = portraitUrl;
        image.alt = `${character.name} portrait`;
        portrait.append(image);
    }

    const text = createElement("div", "dd-sheet-header__text");
    const name = createElement("h1", "dd-sheet-header__name", model.name);

    const advancementSummary = advancement === null
        ? legacyAdvancementHeaderSummary(model.startingClass.value, model.subclass.value)
        : createCompactAdvancementSummary(advancement);
    const headline = createElement("div", "dd-sheet-header__headline");
    const species = createElement(
        "span",
        "dd-sheet-header__headline-item",
        `${speciesLabel}: ${speciesValue}`);
    species.setAttribute("data-sheet-header-identity", "species");
    species.setAttribute("aria-label", `${speciesLabel}: ${speciesValue}`);
    if (underlying !== null) {
        species.setAttribute("title", "Committed underlying Origin, not the current transformed form or effective mechanics.");
    } else if (model.species.detail !== undefined) {
        species.setAttribute("title", model.species.detail);
    }

    const subspecies = createElement(
        "span",
        "dd-sheet-header__headline-item",
        `${ancestryLabel}: ${ancestryValue}`);
    subspecies.setAttribute("data-sheet-header-identity", "subspecies");
    subspecies.setAttribute("aria-label", `${ancestryLabel}: ${ancestryValue}`);
    if (underlying !== null) {
        subspecies.setAttribute("title", "Committed underlying Ancestry; current effective forms are resolved separately.");
    } else if (model.subspecies.detail !== undefined) {
        subspecies.setAttribute("title", model.subspecies.detail);
    }

    const advancementText = advancementSummary.detail === undefined
        ? advancementSummary.value
        : `${advancementSummary.value} • ${advancementSummary.detail}`;
    const advancementItem = createElement(
        "span",
        "dd-sheet-header__headline-item",
        advancementText);
    advancementItem.setAttribute("data-sheet-header-identity", "advancement");
    advancementItem.setAttribute("aria-label", `Advancement: ${advancementText}`);

    headline.append(
        species,
        createElement("span", "dd-sheet-header__headline-separator", "•"),
        subspecies,
        createElement("span", "dd-sheet-header__headline-separator", "•"),
        advancementItem);

    const statusLine = createElement("div", "dd-sheet-header__status");
    statusLine.append(createElement("span", "dd-sheet-header__lifecycle", model.lifecycleLabel));
    const builderStatus = humanizeBuilderStatus(model.builderStatus);
    if (builderStatus !== null) {
        statusLine.append(createElement("span", "dd-sheet-header__separator", "•"));
        statusLine.append(createElement("span", "dd-sheet-header__builder-status", builderStatus));
    }
    if (model.campaignContext !== null) {
        statusLine.append(createElement("span", "dd-sheet-header__separator", "•"));
        statusLine.append(createElement("span", "dd-sheet-header__campaign", model.campaignContext));
    }

    text.append(name, headline, statusLine);
    identity.append(portrait, text);
    header.append(identity);
    return header;
}

function renderReadOnlyBanner(archived: boolean): HTMLElement {
    const banner = createElement("section", "dd-readonly-banner");
    banner.setAttribute("role", "status");
    const title = createElement(
        "strong",
        "dd-readonly-banner__title",
        archived ? "Archived Character — read-only" : "Character Sheet — read-only");
    const message = createElement(
        "span",
        "dd-readonly-banner__message",
        archived
            ? "The digital Character Sheet is preserved. Restore the Character through the Dorks & Dice Site before making changes."
            : "Editing is unavailable for this Character Sheet state.");
    banner.append(title, message);
    return banner;
}

function legacyAdvancementHeaderSummary(
    startingClass: string,
    subclass: string
): { value: string; detail?: string } {
    const values = [...new Set([startingClass, subclass].map(value => value.trim()).filter(Boolean))];
    return {
        value: values[0] ?? "-",
        detail: values.length > 1 ? values.slice(1).join(" • ") : undefined
    };
}

function characterInitials(name: string): string {
    const parts = name.trim().split(/\s+/).filter(Boolean);
    if (parts.length === 0) return "?";
    return parts.slice(0, 2).map(part => part[0]?.toUpperCase() ?? "").join("");
}
