/**
 * Presents projected features and their source details independently of authored character notes.
 */
import type { CharacterBuilderUiState } from "../../app-state.js";
import type {
    CharacterFeatureView,
    CharacterRuleChoiceView
} from "../../ui/character-mechanics.js";
import { renderSourceAttributions } from "../../ui/source-attribution.js";
import {
    createButton,
    createElement,
    createInlineState
} from "../../ui/components.js";
import {
    hasPendingBuildMutation,
    toRuleReferenceDisplay
} from "../../ui/sheet-model.js";
import { renderEarnedFeatChooser } from "./earned-feats.js";
import type { FeatCharacterHandlers } from "../../ui/sheet-contracts.js";
import { bindFloatingCard, closeFloatingCards, createFloatingCardClose, prepareFloatingCard } from "../../ui/floating-card.js";

type Category = "class" | "origin" | "life" | "feat" | "other";

const categories: readonly { key: Category; label: string; filter: string }[] = [
    { key: "class", label: "Class Features", filter: "Class" },
    { key: "origin", label: "Origin Traits", filter: "Origin" },
    { key: "life", label: "Life Experiences", filter: "Life Experiences" },
    { key: "feat", label: "Feats", filter: "Feats" },
    { key: "other", label: "Other Features & Traits", filter: "Other" }
];

export function featureCategory(feature: CharacterFeatureView): Category {
    // Explicit granting-source provenance takes priority over an open-ended
    // native classification. A class can author a feature of any kind.
    const source = feature.grantingSourceKind?.toLowerCase().replace(/[-_ ]/g, "");
    if (source === "class" || source === "subclass" || source === "classprogression") return "class";
    const kind = feature.kind.toLowerCase().replace(/[-_ ]/g, "");
    switch (kind) {
        case "classfeature":
        case "subclassfeature": return "class";
        case "origintrait": return "origin";
        case "lifefeature": return "life";
        case "feat": return "feat";
    }
    // Older resolved projection shapes use a generic feature kind with an
    // explicit granting-source category. Do not infer it from feature names.
    switch (feature.grantingSourceKind?.toLowerCase().replace(/[-_ ]/g, "")) {
        case "class":
        case "subclass":
        case "classprogression": return "class";
        case "origin":
        case "species":
        case "subspecies": return "origin";
        case "lifeexperiences":
        case "upbringing":
        case "background": return "life";
        case "feat": return "feat";
        default: return "other";
    }
}

function sourceLabel(key: string | undefined): string {
    if (!key) return "Source unspecified";
    return (key.split(/[.:]/).filter(Boolean).slice(-1)[0] ?? key)
        .replace(/[-_]+/g, " ").replace(/\b\w/g, char => char.toUpperCase());
}

function sourceKind(key: string | undefined): string {
    return key?.split(/[.:]/)[0] ?? "";
}

function sourceGroup(feature: CharacterFeatureView, builder: CharacterBuilderUiState): string {
    const key = feature.sourceConceptKey;
    if (featureCategory(feature) === "class") {
        const entry = builder.build?.progressionEntries.find(value => value.ruleConceptKey === key);
        const parent = entry?.kind === "subclass" ? builder.build?.progressionEntries.find(value =>
            value.id === entry.parentAdvancementEntryId && value.kind === "class") : entry;
        // Use stored parent identity, not a guessed subclass/class association.
        return parent ? sourceLabel(parent.ruleConceptKey) : key ? sourceLabel(key) : "Class progression";
    }
    if (featureCategory(feature) === "life") {
        const kind = sourceKind(key);
        return kind === "upbringing" ? "Upbringing" : kind === "background" ? "Background" : "Life Experiences";
    }
    if (featureCategory(feature) === "origin") return "Established Origin";
    return feature.grantingSourceKind ?? "Additional features";
}

interface FeatureRow {
    category: Category;
    group: string;
    element: HTMLElement;
    searchable: string;
}

function featureRow(label: string, meta: string, description: string | undefined,
    detail: HTMLElement): HTMLElement {
    const row = createElement("article", "dd-feature-row");
    const trigger = createElement("button", "dd-action-name__button dd-feature-row__name", label);
    trigger.type = "button";
    prepareFloatingCard(detail, label);
    bindFloatingCard(trigger, detail);
    row.append(trigger);
    if (meta) row.append(createElement("span", "dd-routine-meta", meta));
    if (description) row.append(createElement("p", "dd-feature-row__summary", description));
    row.append(detail);
    return row;
}

function featureDetail(label: string, meta: string): HTMLElement {
    const panel = createElement("section", "dd-feature-detail");
    panel.append(createElement("h4", undefined, label));
    if (meta) panel.append(createElement("p", "dd-routine-meta", meta));
    return panel;
}

function finishDetail(row: HTMLElement, detail: HTMLElement): HTMLElement {
    detail.append(createFloatingCardClose(detail));
    return row;
}

export function renderFeaturesSection(
    builder: CharacterBuilderUiState,
    structuralEditing: boolean,
    readOnly: boolean,
    projectedFeatures: readonly CharacterFeatureView[] | undefined,
    ruleChoices: readonly CharacterRuleChoiceView[] | undefined,
    handlers: FeatCharacterHandlers,
    toolbarHost?: HTMLElement
): HTMLElement {
    const content = createElement("div", "dd-feature-sections");
    const workspace = toolbarHost?.parentElement ?? content;
    if (builder.build) workspace.setAttribute("data-features-character", builder.build.characterId);
    const toolbar = createElement("div", "dd-feature-toolbar");
    const search = createElement("input", "dd-sheet-screen__input dd-feature-search");
    search.type = "search";
    search.placeholder = "Search features, traits, effects, or sources";
    search.setAttribute("aria-label", "Search features and traits");
    toolbar.append(search);
    const filters = createElement("div", "dd-action-filters");
    filters.setAttribute("role", "group");
    filters.setAttribute("aria-label", "Filter features and traits");
    (toolbarHost ?? content).append(toolbar, filters);
    const rows: FeatureRow[] = [];
    const add = (category: Category, group: string, element: HTMLElement, terms: readonly (string | undefined)[]): void => {
        rows.push({ category, group, element, searchable: terms.filter(Boolean).join(" ").toLowerCase() });
    };

    if (projectedFeatures === undefined) {
        content.append(createInlineState("Rules-derived features are unavailable for this Character.", "neutral"));
    }
    const featureById = new Map((projectedFeatures ?? []).map(feature => [feature.key, feature]));
    const ancestors = (feature: CharacterFeatureView): CharacterFeatureView[] => {
        const result: CharacterFeatureView[] = [];
        const seen = new Set([feature.key]);
        let parentId = feature.parentFeatureId;
        while (parentId && !seen.has(parentId)) {
            seen.add(parentId);
            const parent = featureById.get(parentId);
            if (!parent || parent.classOccurrenceId !== feature.classOccurrenceId) break;
            result.unshift(parent);
            parentId = parent.parentFeatureId;
        }
        return result;
    };
    // Stable hierarchy ordering without a fixed depth or class-specific labels.
    const orderedFeatures = [...(projectedFeatures ?? [])].sort((left, right) => {
        const path = (feature: CharacterFeatureView) =>
            [...ancestors(feature), feature].map(item => item.key);
        const a = path(left), b = path(right);
        for (let index = 0; index < Math.min(a.length, b.length); index++) {
            if (a[index] !== b[index])
                return (featureById.get(a[index]!)?.acquisitionLevel ?? 0) -
                    (featureById.get(b[index]!)?.acquisitionLevel ?? 0) ||
                    a[index]!.localeCompare(b[index]!);
        }
        return a.length - b.length;
    });
    for (const feature of orderedFeatures) {
        const category = featureCategory(feature);
        const ancestry = ancestors(feature);
        const group = sourceGroup(feature, builder);
        const meta = [feature.acquisitionLevel === undefined ? undefined : "Level " + feature.acquisitionLevel,
            ancestry.length ? ancestry.map(parent => parent.label).join(" / ") : undefined,
            feature.state === "established" ? undefined : feature.state].filter(Boolean).join(" · ");
        const description = feature.effects?.find(effect => effect.key === "description")?.value;
        const detail = featureDetail(feature.label, [group, meta, feature.state === "established" ? "Established" : undefined].filter(Boolean).join(" · "));
        for (const effect of feature.effects ?? [])
            detail.append(createElement("p", "dd-feature-detail__effect", effect.label + ": " + effect.value));
        if (feature.sourceConceptKey)
            detail.append(createElement("p", "dd-routine-meta", "Rule reference: " + feature.sourceConceptKey));
        const sources = renderSourceAttributions(feature.sourceAttributions, true);
        if (sources) detail.append(sources);
        const row = finishDetail(featureRow(feature.label, meta, description, detail), detail);
        row.setAttribute("data-feature-key", feature.key);
        row.setAttribute("data-feature-state", feature.state);
        if (ancestry.length) {
            row.setAttribute("data-feature-parent", feature.parentFeatureId!);
            row.style.marginInlineStart = Math.min(ancestry.length, 4) + "rem";
        }
        add(category, group, row, [feature.label, group, meta, feature.sourceConceptKey,
            ...(feature.effects ?? []).flatMap(effect => [effect.label, effect.value]),
            ...(feature.sourceAttributions ?? []).flatMap(source => [source.label, source.detail])]);
    }

    if (builder.status === "idle" || builder.status === "loading") {
        content.append(createInlineState("Loading Character Feats…", "loading"));
    } else if (builder.status === "error" || builder.build === null) {
        content.append(createInlineState(builder.message ?? "Character Feats are unavailable.", "error"));
    } else {
        const pending = hasPendingBuildMutation(builder);
        const editable = structuralEditing && !readOnly && !builder.build.readOnly;
        if (builder.featSaveError !== undefined) content.append(createInlineState(builder.featSaveError, "error"));
        if (editable) {
            toolbar.append(createButton(builder.featChooser.kind === "open" ? "Close management" : "Manage Feats",
                "dd-button dd-button--secondary",
                builder.featChooser.kind === "open" ? handlers.closeChooser : handlers.openChooser, pending));
        }
        if (builder.featChooser.kind === "open" && editable)
            content.append(handlers.earned ? renderEarnedFeatChooser(handlers.earned, true) : renderFeatChooser(builder, handlers));
        for (const occurrence of builder.build.progressionEntries.filter(value => value.kind === "feat")) {
            const reference = builder.featReferences[occurrence.id] ?? {
                status: "loading" as const, conceptKey: occurrence.ruleConceptKey
            };
            const display = toRuleReferenceDisplay(reference);
            const label = display.tone === "unavailable" ? "Unavailable Feat reference" : display.value;
            const detail = featureDetail(label, "Recorded feat · " + display.tone);
            detail.append(createElement("p", "dd-routine-meta", display.detail ?? occurrence.ruleConceptKey));
            if (editable) {
                detail.append(createButton(builder.savingFeat === occurrence.id ? "Removing…" : "Remove",
                    "dd-button dd-button--ghost", () => {
                        if (window.confirm("Remove this feat from the Character?")) handlers.remove(occurrence.id);
                    }, pending));
            }
            const row = finishDetail(featureRow(label, "Recorded feat", undefined, detail), detail);
            row.setAttribute("data-feat-occurrence-id", occurrence.id);
            add("feat", "Recorded Feats", row, [label, occurrence.ruleConceptKey, display.detail]);
        }
    }

    // A selected weapon has one row, even when multiple grants authorize it.
    // A mixed-source selection is shared rather than duplicated in two lists.
    for (const mastery of resolveWeaponMasteries(ruleChoices)) {
        const kinds = new Set(mastery.sourceConceptKeys.map(sourceKind));
        const category: Category = kinds.size === 1 && kinds.has("class") ? "class"
            : kinds.size === 1 && kinds.has("feat") ? "feat" : "other";
        const group = mastery.sourceConceptKeys.length === 1
            ? sourceLabel(mastery.sourceConceptKeys[0]) + " · Weapon Mastery" : "Shared Weapon Mastery";
        const detail = featureDetail(mastery.displayName, "Weapon Mastery");
        if (mastery.sourceConceptKeys.length)
            detail.append(createElement("p", "dd-routine-meta", mastery.sourceConceptKeys.join(" · ")));
        const sources = renderSourceAttributions(mastery.sourceAttributions, true);
        if (sources) detail.append(sources);
        const row = finishDetail(featureRow(mastery.displayName, "Weapon Mastery", undefined, detail), detail);
        row.setAttribute("data-weapon-mastery", mastery.value);
        add(category, group, row, [mastery.displayName, "Weapon Mastery", ...mastery.sourceConceptKeys]);
    }

    let selected: Category | "all" = "all";
    const buttons = new Map<string, HTMLButtonElement>();
    const groups: { category: Category; element: HTMLElement; members: FeatureRow[];
        subgroups: { element: HTMLElement; members: FeatureRow[] }[] }[] = [];
    const empty = createElement("p", "dd-routine-empty", "No features match these filters.");
    const apply = (): void => {
        closeFloatingCards(content);
        workspace.setAttribute("data-feature-selected-filter", selected);
        const query = search.value.trim().toLowerCase();
        for (const row of rows)
            row.element.hidden = (selected !== "all" && selected !== row.category) || !row.searchable.includes(query);
        for (const group of groups) {
            for (const subgroup of group.subgroups) subgroup.element.hidden = subgroup.members.every(row => row.element.hidden);
            group.element.hidden = group.members.every(row => row.element.hidden);
        }
        const complete = projectedFeatures !== undefined && builder.status === "ready" && builder.build !== null;
        empty.textContent = rows.length === 0 ? "No acquired features or feats." : "No features match these filters.";
        empty.hidden = rows.some(row => !row.element.hidden) || (rows.length === 0 && !complete);
        for (const [key, button] of buttons) button.setAttribute("aria-pressed", String(key === selected));
    };
    for (const option of [{ key: "all" as const, filter: "All" }, ...categories.filter(c => rows.some(r => r.category === c.key))]) {
        const button = createButton(option.filter, "dd-action-filter", () => { selected = option.key; apply(); });
        button.setAttribute("data-feature-filter", option.key);
        buttons.set(option.key, button);
        filters.append(button);
    }
    for (const category of categories) {
        const members = rows.filter(row => row.category === category.key);
        if (!members.length) continue;
        const section = createElement("section", "dd-feature-subsection");
        section.setAttribute("data-feature-group", category.key);
        section.append(createElement("h3", "dd-action-group__heading", category.label));
        const subgroups = [];
        for (const label of new Set(members.map(row => row.group))) {
            const group = createElement("div", "dd-feature-source-group");
            group.append(createElement("h4", "dd-feature-source-heading", label));
            const groupRows = members.filter(row => row.group === label);
            group.append(...groupRows.map(row => row.element));
            section.append(group);
            subgroups.push({ element: group, members: groupRows });
        }
        groups.push({ category: category.key, element: section, members, subgroups });
        content.append(section);
    }
    content.append(empty);
    search.addEventListener("input", apply);
    apply();
    return content;
}

export interface ResolvedWeaponMasteryPresentation {
    value: string;
    displayName: string;
    sourceConceptKeys: readonly string[];
    sourceAttributions?: CharacterRuleChoiceView["sourceAttributions"];
}

export function resolveWeaponMasteries(
    ruleChoices: readonly CharacterRuleChoiceView[] | undefined
): ResolvedWeaponMasteryPresentation[] {
    const byValue = new Map<string, ResolvedWeaponMasteryPresentation>();

    for (const choice of ruleChoices ?? []) {
        if (choice.kind !== "weapon-mastery"
            || choice.state !== "resolved"
            || choice.selectedValue === undefined) {
            continue;
        }

        const value = choice.selectedValue.trim();
        if (!value) continue;
        const identity = value.toLowerCase();
        const option = choice.options.find(candidate => candidate.value === choice.selectedValue);
        const existing = byValue.get(identity);
        if (existing !== undefined) {
            const sourceConceptKeys = new Set(existing.sourceConceptKeys);
            if (choice.sourceConceptKey !== undefined) {
                sourceConceptKeys.add(choice.sourceConceptKey);
            }
            byValue.set(identity, {
                ...existing,
                sourceConceptKeys: [...sourceConceptKeys],
                sourceAttributions: [...new Map([...(existing.sourceAttributions ?? []), ...(choice.sourceAttributions ?? [])].map(source => [source.key, source])).values()]
            });
            continue;
        }

        byValue.set(identity, {
            value,
            displayName: option?.displayName ?? value,
            sourceConceptKeys: choice.sourceConceptKey === undefined
                ? []
                : [choice.sourceConceptKey],
            sourceAttributions: choice.sourceAttributions
        });
    }

    return [...byValue.values()].sort((left, right) =>
        left.displayName.localeCompare(right.displayName, undefined, { sensitivity: "base" }));
}

function renderFeatChooser(
    builder: CharacterBuilderUiState,
    handlers: FeatCharacterHandlers
): HTMLElement {
    const chooser = builder.featChooser;
    const section = createElement("section", "dd-rule-chooser dd-feat-chooser");
    if (chooser.kind !== "open") return section;

    const heading = createElement("h4", "dd-rule-chooser__title", "Add Feat");
    const search = createElement("form", "dd-rule-chooser__search");
    const input = createElement("input", "dd-rule-chooser__input");
    input.type = "search";
    input.value = chooser.query;
    input.placeholder = "Search available feats";
    input.setAttribute("aria-label", "Search available feats");
    const submit = createElement("button", "dd-button dd-button--secondary", "Search");
    submit.type = "submit";
    const close = createButton("Close", "dd-button dd-button--ghost", handlers.closeChooser);
    search.append(input, submit, close);
    search.addEventListener("submit", event => {
        event.preventDefault();
        handlers.search(input.value);
    });
    section.append(heading, search);

    if (chooser.status === "idle" || chooser.status === "loading") {
        section.append(createInlineState("Loading available feats…", "loading"));
        return section;
    }
    if (chooser.status === "error") {
        section.append(createInlineState(chooser.message ?? "Feat search failed.", "error"));
        return section;
    }
    if (chooser.results.length === 0) {
        section.append(createElement("p", "dd-routine-empty", "No matching feats."));
        return section;
    }

    const results = createElement("div", "dd-rule-chooser__results");
    for (const rule of chooser.results) {
        const result = createElement("article", "dd-rule-chooser__result");
        result.append(
            createElement("strong", "dd-rule-chooser__result-name", rule.name),

            createElement("span", "dd-rule-chooser__result-key", rule.id),
            createButton(
                builder.savingFeat === "add" ? "Adding…" : "Add",
                "dd-button dd-button--primary",
                () => handlers.add(rule.id),
                hasPendingBuildMutation(builder))
        );
        results.append(result);
    }
    section.append(results);
    return section;
}
