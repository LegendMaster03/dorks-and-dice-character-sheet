/**
 * Renders standalone skills, skill families and composite competencies from their projected
 * identities. Rank editing is offered only for supported mutation keys.
 */
import {
    formatMechanicalValue,
    type CompetencyPresentationItem,
    type CompetencyView
} from "./character-mechanics.js";
import { createButton, createElement, createSectionCard } from "./components.js";
import { renderSourceAttributionDisclosure } from "./source-attribution.js";
import { attachFloatingDisclosure, closeFloatingDisclosures } from "./floating-card.js";

export interface CompetencyRankControlOptions {
    readOnly?: boolean;
    savingKey?: string | null;
    onSetRank?: (competencyKey: string, ranks: number) => void;
    onClearRank?: (competencyKey: string) => void;
}

export function renderSkillsCard(
    items: readonly CompetencyPresentationItem[] | null,
    control: CompetencyRankControlOptions = {},
    showSearch = false
): HTMLElement {
    const card = createSectionCard("Skills", "dd-support-card dd-skills-card");
    card.setAttribute("data-competency-card", "skills");
    appendCompetencyContent(card, "skills", items, control, showSearch);
    return card;
}

function appendCompetencyContent(
    container: HTMLElement,
    searchNoun: string,
    items: readonly CompetencyPresentationItem[] | null,
    control: CompetencyRankControlOptions,
    showSearch: boolean
): void {
    if (items === null) {
        container.setAttribute("data-skills-state", "unavailable");
        container.append(renderUnavailableSkillValue());
        return;
    }

    container.setAttribute("data-skills-state", "resolved");
    if (items.length === 0) {
        container.append(renderUnavailableSkillValue());
        return;
    }

    const list = createElement("div", "dd-skill-list");
    const renderedItems = items.map((item, index) => {
        const element = item.kind === "standalone"
            ? renderStandaloneCompetency(item.competency, control)
            : item.kind === "family"
                ? renderCompetencyFamily(item, control)
                : renderCompositeCompetency(item, index, control);
        if (element.tagName === "DETAILS") {
            element.setAttribute("name", "dd-training-detail");
            attachFloatingDisclosure(element, item.kind === "standalone" ? item.competency.label : item.parent.label);
        }
        list.append(element);
        return {
            element,
            searchText: competencySearchText(item)
        };
    });

    // Keep the optional search implementation for larger future catalogs,
    // but do not render a control or reserve layout space by default.
    if (!showSearch) {
        container.append(list);
        return;
    }

    const controls = createElement("div", "dd-skills-controls");
    const search = createElement("input", "dd-skills-search");
    search.type = "search";
    search.placeholder = `Search ${searchNoun}`;
    search.setAttribute("aria-label", `Search ${searchNoun}`);
    controls.append(search);

    const noMatches = createElement(
        "p",
        "dd-skills-no-matches",
        `No ${searchNoun} match this search.`);
    noMatches.hidden = true;

    search.addEventListener("input", () => {
        const query = search.value.trim().toLowerCase();
        let visible = 0;
        for (const item of renderedItems) {
            const matches = query.length === 0 || item.searchText.includes(query);
            if (!matches) closeFloatingDisclosures(item.element);
            item.element.hidden = !matches;
            if (matches) visible++;
        }
        noMatches.hidden = visible !== 0;
    });

    container.append(controls, list, noMatches);
}

function renderUnavailableSkillValue(): HTMLElement {
    const list = createElement("div", "dd-skill-list");
    const row = createElement("div", "dd-skill-row dd-skill-row--placeholder");
    row.append(createElement("span", "dd-skill-row__value", "-"));
    list.append(row);
    return list;
}

function renderStandaloneCompetency(
    competency: CompetencyView,
    control: CompetencyRankControlOptions
): HTMLElement {
    if (!hasCompetencyDetails(competency)
        && !canEditRank(competency, control)) {
        return renderCompetencyRow(competency, "standalone");
    }

    const disclosure = createElement("details", "dd-skill-disclosure dd-skill-disclosure--standalone");
    disclosure.setAttribute("data-skill-disclosure", competency.key);
    const summary = createElement("summary", "dd-skill-disclosure__summary");
    summary.append(renderCompetencyRow(competency, "standalone", undefined, "span"));
    disclosure.append(summary, renderCompetencyDetailsBody(competency, control));
    return disclosure;
}

// Family membership is projected data. Render each member independently so
// its own rank controls, sources, and detail disclosure remain available.
function renderCompetencyFamily(
    item: Extract<CompetencyPresentationItem, { kind: "family" }>,
    control: CompetencyRankControlOptions
): HTMLElement {
    const disclosure = createElement("details", "dd-skill-disclosure dd-skill-disclosure--family");
    disclosure.setAttribute("data-skill-family", item.parent.key);

    const summary = createElement("summary", "dd-skill-disclosure__summary");
    const category = createElement("span", "dd-skill-family-summary");
    category.setAttribute("data-skill-family-summary", item.parent.key);
    const indicator = createElement("span", "dd-skill-family-summary__indicator", "▸");
    indicator.setAttribute("aria-hidden", "true");
    category.append(
        indicator,
        createElement("span", "dd-skill-family-summary__name", item.parent.label),
        createElement(
            "span",
            "dd-skill-family-summary__count",
            item.members.length === 0
                ? "No specialties"
                : `${item.members.length} ${item.members.length === 1 ? "specialty" : "specialties"}`));
    summary.append(category);

    const body = createElement("div", "dd-skill-disclosure__body dd-skill-family-details");
    appendTrainingDescription(body, item.parent);
    const members = createElement("div", "dd-skill-family-members");
    if (item.members.length === 0) {
        members.append(createElement(
            "p",
            "dd-skill-family-members__empty",
            "No specialties are available from the current rules projection."));
    } else {
        for (const member of item.members) {
            members.append(renderStandaloneCompetency(member, control));
        }
    }
    body.append(members);
    disclosure.append(summary, body);
    return disclosure;
}

// A composite displays the parent and its contributing components together,
// but retains their individual identities for diagnostics and rank editing.
function renderCompositeCompetency(
    item: Extract<CompetencyPresentationItem, { kind: "composite" }>,
    index: number,
    control: CompetencyRankControlOptions
): HTMLElement {
    const disclosure = createElement("details", "dd-skill-disclosure dd-skill-disclosure--composite");
    disclosure.setAttribute("data-composite-skill", item.parent.key);

    const summary = createElement("summary", "dd-skill-disclosure__summary");
    const group = createElement("span", "dd-skill-group dd-skill-group--composite");
    group.setAttribute("role", "group");
    group.setAttribute("data-component-count", String(item.components.length));
    group.style.setProperty("--dd-skill-component-count", String(item.components.length));
    const parentLabelId = `dd-skill-group-${index}-parent-label`;
    group.setAttribute("aria-labelledby", parentLabelId);
    group.append(renderCompetencyRow(item.parent, "parent", parentLabelId, "span"));
    for (const component of item.components) {
        group.append(renderCompetencyRow(component, "component", undefined, "span"));
    }
    summary.append(group);

    disclosure.append(summary, renderCompositeDetails(item, control));
    return disclosure;
}

function competencySearchText(item: CompetencyPresentationItem): string {
    const competencies = item.kind === "standalone"
        ? [item.competency]
        : item.kind === "family"
            ? [item.parent, ...item.members]
            : [item.parent, ...item.components];
    return competencies
        .flatMap(value => [
            value.label,
            value.governingAbility,
            value.training,
            value.family,
            value.specialty
        ])
        .filter((value): value is string => value !== undefined && value.trim().length > 0)
        .join(" ")
        .toLowerCase();
}

type CompetencyRelationshipRole = "standalone" | "parent" | "component";
type CompetencyRowTag = "div" | "span";

function renderCompetencyRow(
    competency: CompetencyView,
    relationship: CompetencyRelationshipRole,
    labelId?: string,
    tag: CompetencyRowTag = "div"
): HTMLElement {
    const row = createElement(
        tag,
        "dd-skill-row dd-skill-row--" + relationship + (
            relationship === "parent"
                ? " dd-skill-group__parent"
                : relationship === "component"
                    ? " dd-skill-group__component"
                    : ""
        )
    );
    row.setAttribute("data-skill-row", "true");
    row.setAttribute("data-skill-id", competency.key);
    row.setAttribute("data-skill-role", relationship);
    if (competency.kind !== undefined) row.setAttribute("data-competency-kind", competency.kind);

    const training = renderTrainingMarker(competency);
    const ability = createElement(
        "span",
        "dd-skill-row__ability",
        competency.governingAbility !== undefined
            && competency.governingAbility.trim().length > 0
            ? abbreviateAbility(competency.governingAbility)
            : "-");
    ability.setAttribute("data-skill-ability", competency.key);

    const name = createElement("span", "dd-skill-row__name", competency.label);
    if (labelId !== undefined) name.id = labelId;

    const value = createElement("span", "dd-skill-row__value", formatMechanicalValue(competency));
    if (competency.trainingDependency) {
        value.title = competency.trainingDependency;
        value.setAttribute("aria-label", formatMechanicalValue(competency) + ". " + competency.trainingDependency);
    }
    row.append(training, ability, name, value);
    return row;
}

type TrainingMarkerState = "unresolved" | "none" | "proficient" | "expertise" | "other";

function renderTrainingMarker(competency: CompetencyView): HTMLElement {
    const training = competency.training?.trim();
    if (training === undefined || training.length === 0) {
        const marker = createElement(
            "span",
            "dd-skill-row__training dd-skill-row__training--unresolved",
            "-");
        marker.setAttribute("aria-label", `${competency.label} training unresolved`);
        marker.title = "Training state is not resolved.";
        marker.setAttribute("data-skill-training", "unresolved");
        marker.setAttribute("data-skill-training-state", "unresolved");
        return marker;
    }

    const state = classifyTrainingMarker(training);
    const marker = createElement(
        "span",
        `dd-skill-row__training dd-skill-row__training--resolved dd-skill-row__training--${state}`,
        state === "other" ? abbreviateTrainingState(training) : "");
    marker.setAttribute("aria-label", `${competency.label} training: ${training}`);
    marker.title = training;
    marker.setAttribute("data-skill-training", training);
    marker.setAttribute("data-skill-training-state", state);
    return marker;
}

function classifyTrainingMarker(training: string): TrainingMarkerState {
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

function abbreviateTrainingState(training: string): string {
    const words = training.trim().split(/\s+/).filter(Boolean);
    if (words.length > 1) {
        return words.map(word => word[0] ?? "").join("").slice(0, 2).toUpperCase();
    }
    return training.slice(0, 2).toUpperCase();
}

function renderCompositeDetails(
    item: Extract<CompetencyPresentationItem, { kind: "composite" }>,
    control: CompetencyRankControlOptions
): HTMLElement {
    const body = createElement("div", "dd-skill-disclosure__body dd-skill-composite-details");
    appendTrainingDescription(body, item.parent);
    for (const component of item.components) appendTrainingDescription(body, component, component.label);

    const resolution = createElement("section", "dd-skill-detail-section dd-skill-detail-section--resolution");
    resolution.append(createElement("h4", "dd-skill-detail-section__title", "Calculation"));
    const resolutionFacts = createElement("dl", "dd-skill-details");
    for (const component of item.components) {
        appendOptionalFact(resolutionFacts, component.label, formatMechanicalValue(component));
    }
    appendOptionalFact(
        resolutionFacts,
        "Method",
        item.relationship.composition === undefined
            ? undefined
            : formatRelationshipToken(item.relationship.composition));
    appendOptionalFact(
        resolutionFacts,
        "Resolution",
        item.relationship.resolutionKind === undefined
            ? undefined
            : formatRelationshipToken(item.relationship.resolutionKind));
    appendOptionalFact(resolutionFacts, item.parent.label, formatMechanicalValue(item.parent));
    resolution.append(resolutionFacts);
    body.append(resolution);

    const competencies = [item.parent, ...item.components];
    const mechanical = competencies.filter(hasCompetencyMechanicalDetails);
    if (mechanical.length > 0) {
        const section = createElement("section", "dd-skill-detail-section");
        section.append(createElement("h4", "dd-skill-detail-section__title", "Skill mechanics"));
        const list = createElement("div", "dd-skill-mechanics-list");
        for (const competency of mechanical) {
            list.append(renderCompactCompetencyMechanics(competency));
        }
        section.append(list);
        body.append(section);
    }

    const rankEditors = renderRankEditors(competencies, control);
    if (rankEditors !== null) body.append(rankEditors);

    const sources = renderSourceAttributionDisclosure(collectCompetencySources(competencies));
    if (sources !== null) body.append(sources);
    return body;
}

function renderCompactCompetencyMechanics(competency: CompetencyView): HTMLElement {
    const item = createElement("article", "dd-skill-mechanics-item");
    const heading = createElement("div", "dd-skill-mechanics-item__heading");
    heading.append(
        createElement("strong", "dd-skill-mechanics-item__name", competency.label),
        createElement("span", "dd-skill-mechanics-item__value", formatMechanicalValue(competency))
    );
    item.append(heading);

    const facts = createElement("dl", "dd-skill-details dd-skill-details--compact");
    const rankless = isRanklessNativeSkill(competency);
    if (!rankless) appendOptionalFact(
        facts,
        "Ability",
        competency.governingAbility === undefined
            ? undefined
            : abbreviateAbility(competency.governingAbility));
    appendOptionalFact(
        facts,
        "Ranks",
        competency.supportsRanks === false ? undefined :
            competency.ranks === undefined
                ? competency.supportsRanks === true ? "-" : undefined
                : String(competency.ranks));
    if (!rankless) appendOptionalFact(
        facts,
        "Training",
        competency.training ?? (competency.supportsTrainingState === true ? "-" : undefined));
    appendOptionalFact(facts, "Resolution", competency.trainingDependency);
    if (competency.classSkill !== undefined) {
        appendOptionalFact(facts, "Class skill", competency.classSkill ? "Yes" : "No");
    } else if (competency.supportsClassSkillState === true) {
        appendOptionalFact(facts, "Class skill", "-");
    }
    if (competency.trainedOnly !== undefined) {
        appendOptionalFact(facts, "Trained only", competency.trainedOnly ? "Yes" : "No");
    }
    if (competency.armorCheckPenalty !== undefined) {
        appendOptionalFact(
            facts,
            "Armor Check Penalty",
            competency.armorCheckPenalty.applies
                ? competency.armorCheckPenalty.formattedEffect ?? "Applies"
                : "Does not apply");
    }
    for (const contribution of competency.breakdown ?? []) {
        appendOptionalFact(facts, contribution.label, formatMechanicalValue(contribution));
    }
    for (const related of competency.relatedValues ?? []) {
        appendOptionalFact(facts, related.label, formatMechanicalValue(related));
    }
    if (facts.children.length > 0) item.append(facts);
    return item;
}

function collectCompetencySources(
    competencies: readonly CompetencyView[]
): NonNullable<CompetencyView["sourceAttributions"]> {
    const byKey = new Map<string, NonNullable<CompetencyView["sourceAttributions"]>[number]>();
    for (const competency of competencies) {
        for (const source of competency.sourceAttributions ?? []) {
            if (!byKey.has(source.key)) byKey.set(source.key, source);
        }
    }
    return [...byKey.values()];
}

function renderCompetencyDetailsBody(
    competency: CompetencyView,
    control: CompetencyRankControlOptions
): HTMLElement {
    const body = createElement("div", "dd-skill-disclosure__body");
    body.append(renderCompetencyDetailContent(competency));
    const rankEditors = renderRankEditors([competency], control);
    if (rankEditors !== null) body.append(rankEditors);
    return body;
}

function renderCompetencyDetailContent(competency: CompetencyView): HTMLElement {
    const content = createElement("div", "dd-skill-detail-content");
    appendTrainingDescription(content, competency);

    const calculation = createElement("section", "dd-skill-detail-section");
    calculation.append(createElement("h4", "dd-skill-detail-section__title", "Calculation"));
    const calculationFacts = createElement("dl", "dd-skill-details");
    appendOptionalFact(
        calculationFacts,
        "Ranks",
        competency.supportsRanks === false ? undefined :
            competency.ranks === undefined
                ? competency.supportsRanks === true ? "-" : undefined
                : String(competency.ranks));
    for (const contribution of competency.breakdown ?? []) {
        appendOptionalFact(calculationFacts, contribution.label, formatMechanicalValue(contribution));
    }
    for (const related of competency.relatedValues ?? []) {
        appendOptionalFact(calculationFacts, related.label, formatMechanicalValue(related));
    }
    if (calculationFacts.children.length > 0) {
        calculation.append(calculationFacts);
        content.append(calculation);
    }

    const rules = createElement("section", "dd-skill-detail-section");
    rules.append(createElement("h4", "dd-skill-detail-section__title", "Skill rules"));
    const facts = createElement("dl", "dd-skill-details");
    if (!isRanklessNativeSkill(competency)) appendOptionalFact(
        facts,
        "Training",
        competency.training ?? (competency.supportsTrainingState === true ? "-" : undefined));
    appendOptionalFact(facts, "Resolution", competency.trainingDependency);
    if (competency.classSkill !== undefined) {
        appendOptionalFact(facts, "Class skill", competency.classSkill ? "Yes" : "No");
    } else if (competency.supportsClassSkillState === true) {
        appendOptionalFact(facts, "Class skill", "-");
    }
    if (competency.trainedOnly !== undefined) {
        appendOptionalFact(facts, "Trained only", competency.trainedOnly ? "Yes" : "No");
    }
    if (competency.armorCheckPenalty !== undefined) {
        appendOptionalFact(
            facts,
            "Armor Check Penalty",
            competency.armorCheckPenalty.applies
                ? competency.armorCheckPenalty.formattedEffect ?? "Applies"
                : "Does not apply");
    }
    if (facts.children.length > 0) {
        rules.append(facts);
        content.append(rules);
    }

    const sources = renderSourceAttributionDisclosure(competency.sourceAttributions);
    if (sources !== null) content.append(sources);
    return content;
}

function renderRankEditors(
    competencies: readonly CompetencyView[],
    control: CompetencyRankControlOptions
): HTMLElement | null {
    const editable = competencies.filter(competency =>
        canEditRank(competency, control));
    if (editable.length === 0) return null;

    const section = createElement("section", "dd-skill-detail-section dd-skill-rank-editors");
    section.append(createElement("h4", "dd-skill-detail-section__title", "Ranks"));

    for (const competency of editable) {
        const mutationKey = rankMutationKey(competency);
        if (mutationKey === undefined) continue;

        const row = createElement("div", "dd-skill-rank-editor");
        row.setAttribute("data-competency-rank-editor", competency.key);
        row.setAttribute("data-competency-rank-input", mutationKey);
        row.append(createElement("span", "dd-skill-rank-editor__label", competency.label));

        const input = createElement("input", "dd-sheet-screen__input");
        input.type = "number";
        input.step = "1";
        input.min = "0";
        input.max = "2147483647";
        input.inputMode = "numeric";
        const editableRanks = competency.allocatedRanks ?? competency.ranks;
        input.value = typeof editableRanks === "number"
            && Number.isSafeInteger(editableRanks)
            ? String(editableRanks)
            : "";
        input.setAttribute("aria-label", `${competency.label} ranks`);
        input.addEventListener("input", () => input.setCustomValidity(""));

        const pending = control.savingKey !== null
            && control.savingKey !== undefined;
        const saving = control.savingKey === mutationKey;
        const actions = createElement("div", "dd-skill-rank-editor__actions");
        actions.append(createButton(
            saving ? "Saving…" : "Save",
            "dd-button dd-button--secondary",
            () => {
                const parsed = parseRank(input.value);
                if (parsed === null) {
                    input.setCustomValidity(
                        "Ranks must be a whole number from 0 through 2147483647.");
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

        row.append(input, actions);
        section.append(row);
    }

    return section;
}

function canEditRank(
    competency: CompetencyView,
    control: CompetencyRankControlOptions
): boolean {
    return competency.supportsRanks === true
        && rankMutationKey(competency) !== undefined
        && control.readOnly !== true
        && control.onSetRank !== undefined;
}

// Native competencies require an explicit Rules Core mutation key. Falling
// back to a display concept key could persist an unrelated rank input.
function rankMutationKey(competency: CompetencyView): string | undefined {
    const explicit = competency.rankInputKey?.trim();
    if (explicit !== undefined && explicit.length > 0) return explicit;

    return competency.key.startsWith("competency.")
        ? undefined
        : competency.key;
}

function parseRank(value: string): number | null {
    const normalized = value.trim();
    if (!/^\d+$/.test(normalized)) return null;
    const parsed = Number(normalized);
    return Number.isSafeInteger(parsed)
        && parsed >= 0
        && parsed <= 2147483647
        ? parsed
        : null;
}

function isRanklessNativeSkill(competency: CompetencyView): boolean {
    return competency.key.startsWith("skill.") && competency.supportsRanks === false;
}

function hasCompetencyMechanicalDetails(competency: CompetencyView): boolean {
    if (isRanklessNativeSkill(competency)) {
        // Ability, proficiency and total already appear in the row. Only
        // additional mechanics or unresolved dependencies justify a disclosure.
        return !!competency.trainingDependency ||
            competency.classSkill !== undefined ||
            competency.trainedOnly !== undefined ||
            competency.armorCheckPenalty !== undefined ||
            (competency.breakdown?.length ?? 0) > 0 ||
            (competency.relatedValues?.length ?? 0) > 0;
    }
    return (competency.supportsRanks !== false && competency.ranks !== undefined)
        || competency.training !== undefined
        || competency.classSkill !== undefined
        || competency.trainedOnly !== undefined
        || competency.armorCheckPenalty !== undefined
        || competency.supportsRanks === true
        || competency.supportsClassSkillState === true
        || competency.supportsTrainingState === true
        || (competency.breakdown?.length ?? 0) > 0
        || (competency.relatedValues?.length ?? 0) > 0;
}

function hasCompetencyDetails(competency: CompetencyView): boolean {
    return hasCompetencyMechanicalDetails(competency)
        || (competency.description?.some(text => text.trim().length > 0) ?? false)
        || (competency.sourceAttributions?.length ?? 0) > 0;
}

function appendTrainingDescription(body: HTMLElement, competency: CompetencyView, heading?: string): void {
    const paragraphs = competency.description?.filter(text => text.trim().length > 0) ?? [];
    if (paragraphs.length === 0) return;
    const section = createElement("section", "dd-training-use-description");
    if (heading) section.append(createElement("strong", "dd-training-use-description__label", heading));
    for (const paragraph of paragraphs)
        section.append(createElement("p", "dd-training-use-description__text", paragraph));
    body.append(section);
}

function abbreviateAbility(ability: string): string {
    return ability
        .split(/\s*\/\s*/)
        .map(value => value.trim())
        .filter(value => value.length > 0)
        .map(value => value.slice(0, 3).toUpperCase())
        .join("/");
}

function formatRelationshipToken(value: string): string {
    const words = value
        .trim()
        .replace(/[_-]+/g, " ")
        .replace(/\s+/g, " ");
    return words.length === 0
        ? value
        : words[0].toUpperCase() + words.slice(1);
}

function appendOptionalFact(list: HTMLElement, label: string, value: string | undefined): void {
    if (value === undefined || value.trim().length === 0) return;
    const row = createElement("div", "dd-definition-row");
    row.append(
        createElement("dt", "dd-definition-row__term", label),
        createElement("dd", "dd-definition-row__value", value)
    );
    list.append(row);
}
