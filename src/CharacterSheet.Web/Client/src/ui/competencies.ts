import { attachFloatingDisclosure, closeFloatingDisclosures } from "./floating-card.js";
/**
 * Adapts competency collections, families, and relationships from authoritative projections into
 * the sheet's display structure.
 */
import {
    formatMechanicalValue,
    type CompetencyPresentationItem,
    type CompetencyView
} from "./character-mechanics.js";
import { createButton, createElement, createSectionCard } from "./components.js";
import type { CompetencyRankControlOptions } from "./skills.js";
import { renderSourceAttributionDisclosure } from "./source-attribution.js";

export function renderCompetenciesCard(
    items: readonly CompetencyPresentationItem[] | null,
    control: CompetencyRankControlOptions = {},
    showSearch = false
): HTMLElement {
    const card = createSectionCard(
        "Competencies",
        "dd-support-card dd-competencies-card");
    card.setAttribute("data-competency-card", "competencies");

    if (items === null) {
        card.setAttribute("data-competencies-state", "unavailable");
        card.append(renderPlaceholder());
        return card;
    }

    card.setAttribute("data-competencies-state", "resolved");
    if (items.length === 0) {
        card.append(renderPlaceholder());
        return card;
    }

    const list = createElement("div", "dd-competency-list");
    const orderedItems = [...items].sort(comparePresentationItems);
    const rendered = orderedItems.map((item, index) => {
        const wrapper = createElement("div", "dd-competency-list-item");
        wrapper.setAttribute("data-competency-list-item", presentationItemKey(item));
        const presentation = renderPresentationItem(item, index, control);
        if (presentation.tagName === "DETAILS") {
            presentation.setAttribute("name", "dd-training-detail");
            attachFloatingDisclosure(presentation, item.kind === "standalone" ? item.competency.label : item.parent.label);
        }
        wrapper.append(presentation);
        list.append(wrapper);
        return {
            element: wrapper,
            searchText: competencySearchText(item)
        };
    });

    // Keep filtering available to future callers without taking up
    // space or adding a focusable search input to the ordinary sheet.
    if (!showSearch) {
        card.append(list);
        return card;
    }

    const controls = createElement("div", "dd-competency-controls");
    const search = createElement("input", "dd-competency-search");
    search.type = "search";
    search.placeholder = "Search competencies";
    search.setAttribute("aria-label", "Search competencies");
    controls.append(search);

    const noMatches = createElement(
        "p",
        "dd-competency-no-matches",
        "No competencies match this search.");
    noMatches.hidden = true;

    search.addEventListener("input", () => {
        const query = search.value.trim().toLowerCase();
        let visible = 0;
        for (const item of rendered) {
            const matches = query.length === 0 || item.searchText.includes(query);
            if (!matches) closeFloatingDisclosures(item.element);
            item.element.hidden = !matches;
            if (matches) visible++;
        }
        noMatches.hidden = visible !== 0;
    });

    card.append(controls, list, noMatches);
    return card;
}

function comparePresentationItems(
    left: CompetencyPresentationItem,
    right: CompetencyPresentationItem
): number {
    const leftLabel = presentationItemLabel(left).trim().toLocaleLowerCase("en-US");
    const rightLabel = presentationItemLabel(right).trim().toLocaleLowerCase("en-US");
    if (leftLabel < rightLabel) return -1;
    if (leftLabel > rightLabel) return 1;

    const leftKey = presentationItemKey(left);
    const rightKey = presentationItemKey(right);
    return leftKey < rightKey ? -1 : leftKey > rightKey ? 1 : 0;
}

function presentationItemLabel(item: CompetencyPresentationItem): string {
    return item.kind === "standalone"
        ? item.competency.label
        : item.parent.label;
}

function presentationItemKey(item: CompetencyPresentationItem): string {
    return item.kind === "standalone"
        ? item.competency.key
        : item.parent.key;
}

function renderPresentationItem(
    item: CompetencyPresentationItem,
    index: number,
    control: CompetencyRankControlOptions
): HTMLElement {
    if (item.kind === "standalone") {
        return renderCompetencyDisclosure(item.competency, control);
    }

    if (item.kind === "family") {
        const disclosure = createElement(
            "details",
            "dd-competency-disclosure dd-competency-disclosure--family");
        disclosure.setAttribute("data-competency-family", item.parent.key);

        const summary = createElement("summary", "dd-competency-disclosure__summary");
        summary.append(renderSummaryRow(
            item.parent,
            `${item.members.length} ${item.members.length === 1 ? "member" : "members"}`));
        disclosure.append(summary);

        const body = createElement("div", "dd-competency-disclosure__body");
        body.append(createElement(
            "h4",
            "dd-competency-detail-section__title",
            "Competency members"));
        const members = createElement("div", "dd-competency-members");
        for (const member of item.members) {
            members.append(renderCompetencyDisclosure(member, control));
        }
        if (item.members.length === 0) {
            members.append(createElement(
                "p",
                "dd-competency-empty",
                "No members are available from the current rules projection."));
        }
        body.append(members);
        disclosure.append(body);
        return disclosure;
    }

    // Composite grouping is a view of projected relationships, not a new
    // competency record or a locally calculated combined check.
    const disclosure = createElement(
        "details",
        "dd-competency-disclosure dd-competency-disclosure--composite");
    disclosure.setAttribute("data-composite-competency", item.parent.key);
    disclosure.setAttribute("data-composite-index", String(index));

    const summary = createElement("summary", "dd-competency-disclosure__summary");
    summary.append(renderSummaryRow(
        item.parent,
        item.parent.key.startsWith("skill.") ? summaryState(item.parent) :
            `${item.components.length} ${item.components.length === 1 ? "component" : "components"}`));
    disclosure.append(summary);

    const body = createElement("div", "dd-competency-disclosure__body");
    const components = createElement("section", "dd-competency-detail-section");
    components.append(createElement(
        "h4",
        "dd-competency-detail-section__title",
        "Components"));
    const componentList = createElement("div", "dd-competency-components");
    for (const component of item.components) {
        componentList.append(renderSummaryRow(component));
    }
    components.append(componentList);
    body.append(components);

    appendRelationshipFacts(body, item.relationship);
    appendCompetencyDetails(body, item.parent, control);

    disclosure.append(body);
    return disclosure;
}

function renderCompetencyDisclosure(
    competency: CompetencyView,
    control: CompetencyRankControlOptions
): HTMLElement {
    if (!hasCompetencyBreakout(competency) && !canEditRank(competency, control)) {
        const row = renderSummaryRow(competency);
        row.className += " dd-competency-row--standalone";
        return row;
    }

    const disclosure = createElement(
        "details",
        "dd-competency-disclosure dd-competency-disclosure--standalone");
    disclosure.setAttribute("data-competency-disclosure", competency.key);

    const summary = createElement("summary", "dd-competency-disclosure__summary");
    summary.append(renderSummaryRow(competency));
    disclosure.append(summary);

    const body = createElement("div", "dd-competency-disclosure__body");
    body.append(createElement(
        "h4",
        "dd-competency-breakout-title",
        "Competency details"));
    appendCompetencyDetails(body, competency, control);
    disclosure.append(body);
    return disclosure;
}

function renderSummaryRow(
    competency: CompetencyView,
    trailingText?: string
): HTMLElement {
    const native = competency.key.startsWith("competency.");
    const row = createElement("span", native ? "dd-competency-row dd-competency-row--level-only" : "dd-competency-row");
    row.setAttribute("data-competency-row", "true");
    row.setAttribute("data-competency-id", competency.key);
    if (competency.kind !== undefined) {
        row.setAttribute("data-competency-kind", competency.kind);
    }

    if (!native) row.append(renderTrainingMarker(competency));
    row.append(createElement("span", "dd-competency-row__name", competency.label));

    const state = trailingText ?? summaryState(competency);
    const value = createElement("span", "dd-competency-row__state", state);
    if (competency.trainingDependency) {
        value.title = competency.trainingDependency;
        value.setAttribute("aria-label", state + ". " + competency.trainingDependency);
    }
    row.append(value);
    return row;
}

function summaryState(competency: CompetencyView): string {
    // Native Competencies display only their Core-owned level name.
    if (competency.key.startsWith("competency.")) {
        return competency.trainingDependency ? "Unresolved" : competency.levelName?.trim() || "Unresolved";
    }
    if (competency.key.startsWith("skill.")) {
        const value = formatMechanicalValue(competency);
        if (value !== "-") return value;
    }
    const training = competency.training?.trim();
    if (training !== undefined && training.length > 0) {
        return training;
    }
    if (competency.supportsTrainingState === true) {
        return "Training -";
    }

    const value = formatMechanicalValue(competency);
    return value === "-" ? "" : value;
}

function renderTrainingMarker(competency: CompetencyView): HTMLElement {
    const training = competency.training?.trim();
    if (training === undefined || training.length === 0) {
        const marker = createElement(
            "span",
            "dd-competency-row__training dd-competency-row__training--unresolved",
            "");
        marker.setAttribute("aria-label", `${competency.label} training unresolved`);
        marker.title = "Training state is not resolved.";
        return marker;
    }

    const state = classifyTraining(training);
    const marker = createElement(
        "span",
        `dd-competency-row__training dd-competency-row__training--${state}`,
        state === "other" ? abbreviateTraining(training) : "");
    marker.setAttribute("aria-label", `${competency.label} training: ${training}`);
    marker.title = training;
    return marker;
}

type TrainingState = "none" | "proficient" | "expertise" | "other";

function classifyTraining(training: string): TrainingState {
    const normalized = training
        .trim()
        .toLowerCase()
        .replace(/[^a-z0-9]+/g, " ")
        .replace(/\s+/g, " ")
        .trim();

    if (/\b(?:expertise|expert|mastery|master)\b/.test(normalized)
        || normalized.includes("double proficiency")
        || normalized.includes("enhanced proficiency")) {
        return "expertise";
    }
    if (normalized === "none"
        || normalized.includes("not proficient")
        || normalized.includes("no proficiency")
        || /\buntrained\b/.test(normalized)) {
        return "none";
    }
    if (/\bproficient\b/.test(normalized)
        || /\btrained\b/.test(normalized)) {
        return "proficient";
    }
    return "other";
}

function abbreviateTraining(training: string): string {
    const words = training.trim().split(/\s+/).filter(Boolean);
    return words.length > 1
        ? words.map(word => word[0] ?? "").join("").slice(0, 2).toUpperCase()
        : training.slice(0, 2).toUpperCase();
}

function appendCompetencyDetails(
    body: HTMLElement,
    competency: CompetencyView,
    control: CompetencyRankControlOptions
): void {
    const description = competency.description?.filter(text => text.trim().length > 0) ?? [];
    if (description.length > 0) {
        const use = createElement("section", "dd-training-use-description");
        for (const paragraph of description)
            use.append(createElement("p", "dd-training-use-description__text", paragraph));
        body.append(use);
    }
    const stateFacts = createElement("dl", "dd-competency-facts");
    const native = competency.key.startsWith("competency.");
    if (!native) appendFact(stateFacts, "Training / Proficiency",
        competency.training ?? (competency.supportsTrainingState === true ? "-" : undefined));
    const effective = native
        ? typeof competency.effectiveValue === "number" && Number.isSafeInteger(competency.effectiveValue)
            ? competency.effectiveValue : undefined
        : competency.ranks;
    const level = effective === undefined
        ? competency.supportsRanks === true ? "-" : undefined
        : String(effective) + (native && competency.trainingDependency ? " (provisional)" : "");
    const resolvedLevel = native && level !== undefined && !competency.trainingDependency
        ? [competency.levelName?.trim(), competency.maximumLevel !== undefined
            ? `${level} / ${competency.maximumLevel}` : level].filter(Boolean).join(" · ")
        : level;
    appendFact(stateFacts, native ? "Level" : "Ranks", resolvedLevel);
    if (native) {
        appendFact(stateFacts, "Resolution", competency.trainingDependency);
    }
    appendFact(stateFacts, "Ability", competency.governingAbility);
    appendFact(stateFacts, "Associated abilities", competency.associatedAbilities?.length
        ? competency.associatedAbilities.map(name => name[0].toUpperCase() + name.slice(1)).join(", ") : undefined);
    appendFact(stateFacts, "Associated equipment", competency.associatedTools?.length
        ? competency.associatedTools.join(", ") : undefined);
    appendFact(stateFacts, "Activity check ability", competency.activityCheckAbility);
    appendFact(stateFacts, "Activity check modifier", competency.activityCheckModifier === undefined
        ? undefined : String(competency.activityCheckModifier));
    if (competency.classSkill !== undefined) {
        appendFact(stateFacts, "Class skill", competency.classSkill ? "Yes" : "No");
    } else if (competency.supportsClassSkillState === true) {
        appendFact(stateFacts, "Class skill", "-");
    }
    if (competency.trainedOnly !== undefined) {
        appendFact(stateFacts, "Trained only", competency.trainedOnly ? "Yes" : "No");
    }
    if (competency.armorCheckPenalty !== undefined) {
        appendFact(
            stateFacts,
            "Armor Check Penalty",
            competency.armorCheckPenalty.applies
                ? competency.armorCheckPenalty.formattedEffect ?? "Applies"
                : "Does not apply");
    }
    for (const contribution of competency.breakdown ?? []) {
        appendFact(stateFacts, contribution.label, formatMechanicalValue(contribution));
    }
    for (const related of competency.relatedValues ?? []) {
        appendFact(stateFacts, related.label, formatMechanicalValue(related));
    }
    appendDetailSection(body, "State", stateFacts);

    if ((competency.relatedCompetencies?.length ?? 0) > 0) {
        const relations = createElement("div", "dd-competency-relations");
        for (const relation of competency.relatedCompetencies ?? []) {
            const row = createElement("div", "dd-competency-relation");
            row.append(
                createElement("strong", "dd-competency-relation__name", relation.targetName),
                createElement(
                    "span",
                    "dd-competency-relation__kind",
                    relation.scope === undefined
                        ? humanizeToken(relation.kind)
                        : `${humanizeToken(relation.kind)} · ${humanizeToken(relation.scope)}`));
            if (relation.sharesTrainingState === true) {
                row.append(createElement(
                    "span",
                    "dd-competency-relation__training",
                    "Shares training state"));
            }
            relations.append(row);
        }
        appendSection(body, "Related competencies", relations);
    }

    const sources = native ? renderSourceAttributionDisclosure(competency.sourceAttributions) : null;
    if (sources !== null) body.append(sources);
    if (!native) appendLevelAdjustment(body, competency, control);
}

// Character editing is separate from the gameplay disclosure and Guided Setup.
// Keep each adjustment collapsed in normal document flow inside the editor.
export function renderCompetencyLevelAdjustments(
    entries: readonly CompetencyView[] | undefined,
    control: CompetencyRankControlOptions
): HTMLElement | null {
    if (control.readOnly === true || control.onSetRank === undefined) return null;
    const candidates = (entries ?? []).filter(entry =>
        entry.key.startsWith("competency.") && !entry.isFamily &&
        entry.supportsRanks === true && !!entry.rankInputKey)
        .sort((left, right) => left.label.localeCompare(right.label));
    if (candidates.length === 0) return null;
    const card = createSectionCard("Competency Levels", "dd-support-card dd-competency-level-adjustments");
    card.setAttribute("data-competency-level-adjustments", "true");
    card.append(createElement("p", "dd-competency-empty",
        "Manual adjustments add levels to the benefits supplied by character mechanics."));
    for (const competency of candidates) {
        const disclosure = createElement("details", "dd-competency-level-adjustment");
        disclosure.setAttribute("data-competency-level-adjustment", competency.key);
        const summary = createElement("summary", "dd-competency-level-adjustment__summary");
        summary.append(renderSummaryRow(competency));
        const body = createElement("div", "dd-competency-level-adjustment__body");
        appendLevelAdjustment(body, competency, control);
        disclosure.append(summary, body);
        card.append(disclosure);
    }
    return card;
}

function appendLevelAdjustment(
    body: HTMLElement,
    competency: CompetencyView,
    control: CompetencyRankControlOptions
): void {
    const rankEditor = renderRankEditor(competency, control);
    if (rankEditor !== null) {
        appendSection(body, competency.key.startsWith("competency.") ? "Manual level adjustment" : "Ranks", rankEditor);
    } else if (competency.key.startsWith("competency.") &&
        competency.supportsRanks === true && control.readOnly !== true &&
        competency.rankInputKey && control.onSetRank !== undefined) {
        const unavailable = createElement("div", "dd-competency-rank-editor");
        unavailable.append(createElement("p", "dd-competency-empty",
            "Level adjustment is unavailable until Rules Core resolves the current limit."));
        const key = competency.rankInputKey;
        if (competency.allocatedRanks !== undefined && competency.allocatedRanks > 0 && control.onClearRank) {
            unavailable.append(createButton("Clear allocation", "dd-button dd-button--ghost",
                () => control.onClearRank!(key), control.savingKey != null));
        }
        appendSection(body, "Manual level adjustment", unavailable);
    }
}

function appendRelationshipFacts(
    body: HTMLElement,
    relationship: Extract<CompetencyPresentationItem, { kind: "composite" }>["relationship"]
): void {
    const facts = createElement("dl", "dd-competency-facts");
    appendFact(
        facts,
        "Method",
        relationship.composition === undefined
            ? undefined
            : humanizeToken(relationship.composition));
    appendFact(
        facts,
        "Resolution",
        relationship.resolutionKind === undefined
            ? undefined
            : humanizeToken(relationship.resolutionKind));
    appendDetailSection(body, "Relationship", facts);
}

function appendDetailSection(
    body: HTMLElement,
    title: string,
    facts: HTMLElement
): void {
    if (facts.children.length === 0) return;
    appendSection(body, title, facts);
}

function appendSection(body: HTMLElement, title: string, content: HTMLElement): void {
    const section = createElement("section", "dd-competency-detail-section");
    section.append(
        createElement("h4", "dd-competency-detail-section__title", title),
        content);
    body.append(section);
}

function appendFact(list: HTMLElement, label: string, value: string | undefined): void {
    if (value === undefined || value.trim().length === 0) return;
    const row = createElement("div", "dd-competency-fact");
    row.append(
        createElement("dt", "dd-competency-fact__term", label),
        createElement("dd", "dd-competency-fact__value", value));
    list.append(row);
}

function renderRankEditor(
    competency: CompetencyView,
    control: CompetencyRankControlOptions
): HTMLElement | null {
    if (!canEditRank(competency, control)) return null;
    const mutationKey = competency.rankInputKey?.trim();
    if (mutationKey === undefined || mutationKey.length === 0) return null;

    const editor = createElement("div", "dd-competency-rank-editor");
    editor.setAttribute("data-competency-rank-editor", competency.key);
    editor.setAttribute("data-competency-rank-input", mutationKey);

    const input = createElement("input", "dd-sheet-screen__input");
    input.type = "number";
    input.step = "1";
    input.min = "0";
    const maximum = competency.key.startsWith("competency.")
        ? competency.maximumAllocatedRanks! : 2147483647;
    input.max = String(maximum);
    input.inputMode = "numeric";
    const editableRanks = competency.key.startsWith("competency.")
        ? competency.allocatedRanks : competency.allocatedRanks ?? competency.ranks;
    input.value = typeof editableRanks === "number"
        && Number.isSafeInteger(editableRanks)
        ? String(editableRanks)
        : "";
    input.setAttribute("aria-label", competency.key.startsWith("competency.")
        ? `${competency.label} manual level adjustment` : `${competency.label} ranks`);
    input.addEventListener("input", () => input.setCustomValidity(""));

    const pending = control.savingKey !== null && control.savingKey !== undefined;
    const saving = control.savingKey === mutationKey;
    const actions = createElement("div", "dd-competency-rank-editor__actions");
    actions.append(createButton(
        saving ? "Saving…" : "Save",
        "dd-button dd-button--secondary",
        () => {
            const parsed = parseRank(input.value, maximum);
            if (parsed === null) {
                input.setCustomValidity(
                    `${competency.key.startsWith("competency.") ? "Additional levels" : "Ranks"} must be a whole number from 0 through ${maximum}.`);
                input.reportValidity();
                return;
            }
            input.setCustomValidity("");
            control.onSetRank!(mutationKey, parsed);
        },
        pending));

    if (typeof editableRanks === "number"
        && Number.isSafeInteger(editableRanks)
        && control.onClearRank !== undefined) {
        actions.append(createButton(
            "Clear",
            "dd-button dd-button--ghost",
            () => control.onClearRank!(mutationKey),
            pending));
    }

    if (competency.key.startsWith("competency.")) {
        const limit = createElement("span", "dd-competency-rank-limit",
            `Additional levels: 0–${maximum}`);
        editor.append(limit);
    }
    editor.append(input, actions);
    return editor;
}

function canEditRank(
    competency: CompetencyView,
    control: CompetencyRankControlOptions
): boolean {
    return competency.supportsRanks === true
        && (!competency.key.startsWith("competency.") ||
            (!competency.trainingDependency && typeof competency.maximumAllocatedRanks === "number" &&
             Number.isSafeInteger(competency.maximumAllocatedRanks) &&
             competency.maximumAllocatedRanks >= 0))
        && competency.rankInputKey !== undefined
        && competency.rankInputKey.trim().length > 0
        && control.readOnly !== true
        && control.onSetRank !== undefined;
}

function parseRank(value: string, maximum: number): number | null {
    const normalized = value.trim();
    if (!/^\d+$/.test(normalized)) return null;
    const parsed = Number(normalized);
    return Number.isSafeInteger(parsed)
        && parsed >= 0
        && parsed <= maximum
        ? parsed
        : null;
}

function hasCompetencyBreakout(competency: CompetencyView): boolean {
    return (competency.description?.some(text => text.trim().length > 0) ?? false)
        || competency.ranks !== undefined
        || competency.key.startsWith("competency.") && typeof competency.effectiveValue === "number"
        || competency.key.startsWith("competency.") && (competency.sourceAttributions?.length ?? 0) > 0
        || competency.governingAbility !== undefined
        || (competency.associatedAbilities?.length ?? 0) > 0
        || (competency.associatedTools?.length ?? 0) > 0
        || competency.classSkill !== undefined
        || competency.trainedOnly !== undefined
        || competency.armorCheckPenalty !== undefined
        || competency.supportsRanks === true
        || competency.supportsClassSkillState === true
        || (competency.relatedCompetencies?.length ?? 0) > 0
        || (competency.breakdown?.length ?? 0) > 0
        || (competency.relatedValues?.length ?? 0) > 0;
}

function competencySearchText(item: CompetencyPresentationItem): string {
    const values = item.kind === "standalone"
        ? [item.competency]
        : item.kind === "family"
            ? [item.parent, ...item.members]
            : [item.parent, ...item.components];

    return values
        .flatMap(value => [
            value.label,
            value.training,
            value.levelName,
            value.governingAbility,
            ...(value.relatedCompetencies ?? []).map(related => related.targetName)
        ])
        .filter((value): value is string => value !== undefined && value.trim().length > 0)
        .join(" ")
        .toLowerCase();
}

function humanizeToken(value: string): string {
    const normalized = value
        .trim()
        .replace(/[_-]+/g, " ")
        .replace(/\s+/g, " ");
    return normalized.length === 0
        ? value
        : normalized[0].toUpperCase() + normalized.slice(1);
}

function renderPlaceholder(): HTMLElement {
    const list = createElement("div", "dd-competency-list");
    const row = createElement("div", "dd-competency-row dd-competency-row--placeholder");
    row.append(createElement("span", "dd-competency-row__state", "-"));
    list.append(row);
    return list;
}
