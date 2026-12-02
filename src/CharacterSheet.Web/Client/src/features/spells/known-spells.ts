/**
 * Displays known spells and their source information without calculating casting rules or
 * spell-slot expenditure.
 */
import type { CharacterRoutineUiState } from "../../app-state.js";
import {
    createButton,
    createElement,
    createInlineState
} from "../../ui/components.js";
import { toRuleReferenceDisplay } from "../../ui/sheet-model.js";
import { bindFloatingCard, closeFloatingCards, prepareFloatingCard } from "../../ui/floating-card.js";
import type { NativeSpellPresentation } from "../../rules-core-native-api.js";
import type { SpellcastingProfileView } from "../../ui/character-mechanics.js";
import { renderSourceAttributions } from "../../ui/source-attribution.js";
import type { KnownSpellCharacterHandlers } from "../../ui/sheet-contracts.js";
import { renderVerifiedMagicAccess } from "./verified-magic-access.js";

interface SpellEntry {
    key: string;
    name: string;
    source: string;
    status: string;
    facts?: NativeSpellPresentation;
    innate?: SpellcastingProfileView;
    remove?: () => void;
    pending?: boolean;
    scopedSelections?: readonly string[];
    acquisitionEvidence?: readonly string[];
}

function levelLabel(level: number): string {
    return level === 0 ? "Cantrips" : "Level " + level;
}

function spellGroup(entry: SpellEntry): string {
    const level = entry.facts?.level;
    return typeof level === "number" && Number.isInteger(level) && level >= 0 && level <= 100
        ? String(level) : "unclassified";
}

function groupLabel(group: string): string {
    return group === "unclassified" ? "Level unavailable" : levelLabel(Number(group));
}

function textCell(value: string | undefined, className?: string): HTMLTableCellElement {
    return createElement("td", className, value || "—");
}

function metadata(entry: SpellEntry): string[] {
    const facts = entry.facts;
    return [facts?.components, facts?.ritual === true ? "Ritual" : undefined,
        facts?.concentration === true ? "Concentration" : undefined].filter((value): value is string => !!value);
}

function referenceAttack(facts: NativeSpellPresentation | undefined, compact = true): string {
    return [
        ...(facts?.attackKinds ?? []).map(kind => compact ? (kind === "melee" ? "Melee attack" : "Ranged attack") :
            (kind === "melee" ? "Melee spell attack" : "Ranged spell attack")),
        ...(facts?.savingThrowAbilities ?? []).map(ability => compact ?
            ability.slice(0, 3).toUpperCase() + " save" : ability[0].toUpperCase() + ability.slice(1) + " saving throw")
    ].join(" · ");
}

function referenceDamage(facts: NativeSpellPresentation | undefined): string {
    return (facts?.damageTypes ?? []).map(type => type[0].toUpperCase() + type.slice(1)).join(" / ");
}

function matchesSpell(entry: SpellEntry, query: string): boolean {
    const facts = entry.facts;
    const fields = [
        entry.name, entry.source, entry.key, entry.status,
        facts?.level == null ? undefined : levelLabel(facts.level),
        facts?.school, facts?.castingTime, facts?.range, facts?.duration,
        ...metadata(entry), referenceAttack(facts), referenceAttack(facts, false), referenceDamage(facts),
        entry.innate?.castingAbility,
        ...(entry.innate?.metadata ?? []).flatMap(field => [field.label, field.value])
    ].filter(Boolean).join(" ").toLowerCase();
    return query.split(/\s+/).every(term => fields.includes(term));
}

function renderSpellRow(entry: SpellEntry, innateUsageTargets?: Map<string, HTMLElement>): HTMLTableRowElement {
    const row = createElement("tr", "dd-spell-row");
    row.setAttribute(entry.innate ? "data-innate-spell-key" : "data-known-spell-key", entry.key);
    const nameCell = createElement("th", "dd-spell-row__name");
    nameCell.scope = "row";
    const trigger = createButton(entry.name, "dd-action-name__button dd-spell-name__button", () => {});
    const detail = createElement("section", "dd-spell-detail");
    prepareFloatingCard(detail, entry.name + " details");
    detail.setAttribute("data-spell-card", (entry.innate ? "innate:" : "recorded:") + entry.key);
    bindFloatingCard(trigger, detail);
    detail.append(createElement("h4", "dd-spell-detail__title", entry.name),
        createElement("p", "dd-routine-meta", entry.status));
    const facts = entry.facts;
    const list = createElement("dl", "dd-spell-detail__facts");
    const addFact = (label: string, value: string | undefined): void => {
        if (!value) return;
        const pair = createElement("div", "dd-definition-row");
        pair.append(createElement("dt", undefined, label), createElement("dd", undefined, value));
        list.append(pair);
    };
    addFact("Source", entry.source);
    for (const occurrence of entry.scopedSelections ?? []) addFact("Source occurrence", occurrence);
    for (const evidence of entry.acquisitionEvidence ?? []) addFact("Recorded acquisition", evidence);
    addFact("Level", facts?.level == null ? undefined : levelLabel(facts.level));
    addFact("School", facts?.school);
    addFact("Casting time", facts?.castingTime);
    addFact("Range", facts?.range);
    addFact("Components", facts?.components);
    addFact("Duration", facts?.duration);
    addFact("Attack / save (reference)", referenceAttack(facts, false));
    addFact("Damage types (reference)", referenceDamage(facts));
    addFact("Ritual", facts?.ritual == null ? undefined : facts.ritual ? "Yes" : "No");
    addFact("Concentration", facts?.concentration == null ? undefined : facts.concentration ? "Yes" : "No");
    if (entry.innate) {
        addFact("Casting ability", entry.innate.castingAbility);
        for (const field of entry.innate.metadata ?? []) addFact(field.label, field.value);
    }
    detail.append(list);
    const sources = renderSourceAttributions([
        ...(entry.innate?.sourceAttributions ?? []),
        ...(facts?.sourceAttribution || facts?.sourceUrl || facts?.sourceLicense ? [{
            key: "spell-reference:" + entry.key, label: facts.sourceRelease ?? "Spell source",
            detail: [facts.sourceAttribution, facts.sourceLicense].filter(Boolean).join(" · "),
            officialUrl: facts.sourceUrl
        }] : [])
    ]);
    if (sources) detail.append(sources);
    if (entry.remove) detail.append(createButton("Remove",
        "dd-button dd-button--ghost", entry.remove, entry.pending));
    nameCell.append(trigger, createElement("span", "dd-spell-row__source", entry.source), detail);
    const accessCell = createElement("td", "dd-spell-row__access");
    if (entry.innate) {
        const fields = entry.innate.metadata ?? [];
        const availability = fields.find(field => field.key === "availability")?.value;
        const atWill = fields.some(field => field.key === "at-will" && field.value === "At will");
        const limited = fields.some(field => field.key === "free-uses");
        // The authored availability and usage modes are independent of the
        // persisted balance. Never infer an at-will grant from a missing pool.
        const locked = availability !== undefined && availability !== "Available";
        const label = createElement("span", "dd-spell-access-label",
            locked ? "Locked" : atWill ? "At will" : limited ? "Limited" : "Entitlement");
        if (locked) label.setAttribute("title", availability);
        accessCell.append(label);
        if (innateUsageTargets && !locked && !atWill) {
            const usage = createElement("span", "dd-innate-row-usage");
            usage.setAttribute("data-innate-usage-key", entry.key);
            accessCell.append(usage);
            innateUsageTargets.set(entry.key, usage);
        }
    } else {
        accessCell.append(createElement("span", "dd-spell-access-label",
            entry.acquisitionEvidence?.length ? "Acquisition recorded" :
                entry.scopedSelections?.length ? "Scoped selection" : "Recorded"));
    }
    const hit = textCell(referenceAttack(facts), "dd-spell-row__hit");
    const effect = textCell(referenceDamage(facts), "dd-spell-row__effect");
    hit.setAttribute("title", "Authored attack/save type; character-specific hit modifier and DC are unresolved.");
    effect.setAttribute("title", "Authored damage types only; executable effects and damage values are unresolved.");
    row.append(accessCell, nameCell,
        textCell(facts?.castingTime), textCell(facts?.range),
        hit, effect, textCell(metadata(entry).join(" · "), "dd-spell-row__notes"));
    return row;
}

export function renderKnownSpellsSection(
    routine: CharacterRoutineUiState,
    readOnly: boolean,
    handlers: KnownSpellCharacterHandlers,
    innateProfiles: readonly SpellcastingProfileView[] = [],
    levelResources: ReadonlyMap<number, readonly HTMLElement[]> = new Map(),
    innateUsageTargets?: Map<string, HTMLElement>,
    innateManagement?: HTMLElement,
    toolbarHost?: HTMLElement
): HTMLElement {
    const section = createElement("section", "dd-known-spells dd-spell-list");
    section.append(createElement("h3", "dd-known-spells__title", "Spells"));

    if (routine.status === "idle" || routine.status === "loading") {
        section.append(createInlineState("Loading recorded spells…", "loading"));
        return section;
    }
    if (routine.status === "error" || routine.state === null) {
        section.append(createInlineState(routine.message ?? "Recorded spells are unavailable.", "error"));
        return section;
    }
    const editable = !readOnly && !routine.state.readOnly;
    const pending = routine.mutation !== null;
    const known = (routine.state.rulesInputs ?? []).filter(input => input.kind === "knownSpell");
    if (routine.mutationError !== undefined &&
        (routine.mutationErrorKind === "rules-input-update" || routine.mutationErrorKind === "rules-input-delete")) {
        section.append(createInlineState(routine.mutationError, "error"));
    }

    const toolbar = createElement("div", "dd-spell-toolbar");
    if (editable) {
        const manage = createButton(routine.spellChooser.kind === "open" ? "Close management" : "Manage Spells",
            "dd-button dd-button--secondary", routine.spellChooser.kind === "open" ? handlers.closeChooser : handlers.openChooser,
            pending);
        manage.setAttribute("data-spell-manage", "true");
        toolbar.append(manage);
    }
    const verifiedAccess = renderVerifiedMagicAccess(handlers, editable && !pending);
    if (verifiedAccess) toolbar.append(verifiedAccess);
    if (innateManagement) toolbar.append(innateManagement);
    (toolbarHost ?? section).append(toolbar);
    if (routine.spellChooser.kind === "open" && editable) section.append(renderSpellChooser(routine, handlers));
    section.append(createElement("p", "dd-routine-meta",
        "Manual spell records are reference entries, not verified entitlements. Open Verified spell access to check current authority and earned acquisition opportunities."));
    if (routine.state.magicDisplay?.status === "unavailable")
        section.append(createInlineState("Saved magical provenance is unavailable.", "error"));
    const entries: SpellEntry[] = known.map(input => {
        const reference = routine.references[input.id] ?? { status: "loading" as const, conceptKey: input.key };
        const display = toRuleReferenceDisplay(reference);
        const resolved = reference.status === "resolved" && reference.rule.kind === "spell" &&
            reference.rule.id === input.key && reference.conceptKey === input.key;
        const facts = resolved ? reference.rule.spellPresentation : undefined;
        return {
            key: input.key, name: resolved ? display.value : input.key, source: facts?.sourceRelease ?? input.key,
            status: resolved ? "Recorded spell · casting not resolved" :
                "Recorded spell · reference " + (reference.status === "resolved" ? "identity mismatch" : reference.status),
            facts, remove: editable ? () => handlers.remove(input.key) : undefined, pending
        };
    });
    // The saved decision is not acquisition evidence. Group identical spell
    // identities while retaining every exact source occurrence in the card.
    const scoped = new Map<string, string[]>();
    for (const input of routine.state.rulesInputs ?? []) {
        if (input.kind !== "choice" || input.textValue !== "selected") continue;
        const match = /^native-spell\.learned\.([0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12})\.(spell\.[a-z0-9.-]+)$/.exec(input.key);
        if (!match) continue;
        const occurrences = scoped.get(match[2]) ?? [];
        occurrences.push(match[1]);
        scoped.set(match[2], occurrences);
    }
    for (const [spell, occurrences] of scoped) {
        // Reuse resolved reference facts only if the exact manual record is
        // also present. No new fetch-per-spell or local rules calculation.
        const reference = entries.find(entry => entry.key === spell);
        const evidence = (routine.state.magicDisplay?.acquisitions ?? []).filter(a =>
            a.spellId === spell && occurrences.includes(a.occurrenceId));
        entries.push({
            key: "scoped:" + spell, name: reference?.name ?? spell,
            source: occurrences.length === 1 ? "1 source-scoped selection" : occurrences.length + " source-scoped selections",
            status: evidence.length > 0 ?
                evidence.length + " recorded acquisition(s) · current entitlement and execution unresolved" :
                "Recorded source selections · verified entitlement and execution unavailable",
            facts: reference?.facts, scopedSelections: occurrences,
            acquisitionEvidence: evidence.map(a => a.classId + " · level " + a.classLevel +
                " · " + a.occurrenceId + " · " + a.eventId)
        });
    }
    for (const profile of innateProfiles) {
        const facts = profile.spellReference;
        entries.push({ key: profile.key, name: facts?.name ?? profile.label.replace(/^Innate — /, ""),
            source: profile.castingSource ?? "Innate grant",
            status: facts ? "Innate entitlement · executable casting unavailable" :
                "Innate entitlement · spell reference unavailable",
            facts, innate: profile });
    }
    if (!entries.length && levelResources.size === 0) {
        section.append(createElement("p", "dd-routine-empty",
            "No recorded spells or projected innate entitlements. Spell access and casting coverage may be incomplete."));
        return section;
    }
    const groups = Array.from(new Set([...entries.map(spellGroup), ...Array.from(levelResources.keys(), String)])).sort((a, b) =>
        (a === "unclassified" ? 101 : Number(a)) -
        (b === "unclassified" ? 101 : Number(b)));
    const filters = createElement("div", "dd-action-filters dd-spell-filters");
    filters.setAttribute("role", "group");
    filters.setAttribute("aria-label", "Filter spells by level");
    const search = createElement("input", "dd-sheet-screen__input dd-spell-search");
    search.type = "search";
    search.placeholder = "Search names, time, range, damage or notes";
    search.setAttribute("aria-label", "Search recorded spells");
    toolbar.prepend(search);
    const content = createElement("div", "dd-spell-groups");
    const views: { group: string; block: HTMLElement; hasResources: boolean; rows: { row: HTMLElement; entry: SpellEntry }[] }[] = [];
    const buttons = new Map<string, HTMLButtonElement>();
    let selected = "all";
    section.setAttribute("data-spell-selected-filter", selected);
    const empty = createElement("p", "dd-routine-empty", "No spells match these filters.");
    empty.hidden = true;
    function apply(): void {
        closeFloatingCards(content);
        section.setAttribute("data-spell-selected-filter", selected);
        const query = search.value.trim().toLowerCase();
        let shown = 0;
        for (const view of views) {
            let count = 0;
            for (const { row, entry } of view.rows) {
                const match = (selected === "all" || selected === view.group) &&
                    matchesSpell(entry, query);
                row.hidden = !match;
                if (match) count++;
            }
            const resourceOnlyVisible = view.hasResources && !query && (selected === "all" || selected === view.group);
            view.block.hidden = count === 0 && !resourceOnlyVisible;
            if (!view.block.hidden) shown++;
        }
        empty.hidden = shown !== 0;
        for (const [group, button] of buttons) button.setAttribute("aria-pressed", String(group === selected));
    }
    for (const group of ["all", ...groups]) {
        const button = createButton(group === "all" ? "All" : groupLabel(group), "dd-action-filter", () => { selected = group; apply(); });
        button.setAttribute("data-spell-filter", group);
        button.setAttribute("aria-pressed", String(group === "all"));
        buttons.set(group, button);
        filters.append(button);
    }
    search.addEventListener("input", apply);
    for (const group of groups) {
        const block = createElement("section", "dd-spell-group");
        block.setAttribute("data-spell-group", group);
        const heading = createElement("div", "dd-spell-group__header");
        heading.append(createElement("h4", "dd-action-group__heading", groupLabel(group)));
        const resources = levelResources.get(Number(group)) ?? [];
        if (resources.length > 0) {
            const trackers = createElement("div", "dd-spell-group__resources");
            trackers.append(...resources);
            heading.append(trackers);
        }
        block.append(heading);
        const scroll = createElement("div", "dd-action-table-scroll");
        const table = createElement("table", "dd-action-table dd-spell-table");
        table.setAttribute("aria-label", groupLabel(group));
        const head = createElement("thead");
        const headings = createElement("tr");
        for (const label of ["Access", "Name", "Time", "Range", "Hit / DC", "Effect", "Notes"]) {
            const cell = createElement("th", undefined, label);
            cell.scope = "col";
            headings.append(cell);
        }
        head.append(headings);
        const body = createElement("tbody");
        const rows = entries.filter(entry => spellGroup(entry) === group)
            .sort((a, b) => a.name.localeCompare(b.name) || a.key.localeCompare(b.key))
            .map(entry => { const row = renderSpellRow(entry, innateUsageTargets); body.append(row); return { row, entry }; });
        table.append(head, body);
        scroll.append(table);
        if (rows.length > 0) block.append(scroll);
        content.append(block);
        views.push({ group, block, hasResources: resources.length > 0, rows });
    }
    (toolbarHost ?? section).append(filters);
    section.append(content, empty,
        createElement("p", "dd-routine-meta", "Attack, save, and damage types are reference facts. Character-specific values and casting execution require resolved mechanics."));
    return section;
}

function renderSpellChooser(
    routine: CharacterRoutineUiState,
    handlers: KnownSpellCharacterHandlers
): HTMLElement {
    const chooser = routine.spellChooser;
    const section = createElement("section", "dd-rule-chooser dd-spell-chooser");
    if (chooser.kind !== "open") return section;

    const heading = createElement("h4", "dd-rule-chooser__title", "Add Known Spell");
    const search = createElement("form", "dd-rule-chooser__search");
    const input = createElement("input", "dd-rule-chooser__input");
    input.type = "search";
    input.value = chooser.query;
    input.placeholder = "Search available spells";
    input.setAttribute("aria-label", "Search available spells");
    input.setAttribute("data-spell-chooser-query", "true");
    input.addEventListener("input", () => input.setAttribute("data-spell-query-draft", "true"));
    const submit = createElement("button", "dd-button dd-button--secondary", "Search");
    submit.type = "submit";
    const close = createButton(
        "Close",
        "dd-button dd-button--ghost",
        handlers.closeChooser);
    search.append(input, submit, close);
    search.addEventListener("submit", event => {
        event.preventDefault();
        input.removeAttribute("data-spell-query-draft");
        handlers.search(input.value);
    });
    section.append(heading, search,
        createElement("p", "dd-routine-meta",
            "Recording a spell does not establish casting eligibility or grant additional casting resources."));

    if (chooser.status === "idle" || chooser.status === "loading") {
        section.append(createInlineState("Loading available spells…", "loading"));
        return section;
    }
    if (chooser.status === "error") {
        section.append(createInlineState(
            chooser.message ?? "Spell search failed.",
            "error"));
        return section;
    }
    const offset = chooser.offset ?? 0;
    const total = chooser.total ?? chooser.results.length;
    const pageSize = 100;
    if (total > pageSize || offset > 0) {
        const paging = createElement("div", "dd-spell-toolbar");
        paging.append(createButton("Previous", "dd-button dd-button--secondary",
            () => handlers.search(chooser.query, Math.max(0, offset - pageSize)), offset === 0 || routine.mutation !== null),
            createElement("span", "dd-routine-meta", "Catalog matches " + (offset + 1) + "–" +
                Math.min(offset + pageSize, total) + " of " + total),
            createButton("Next", "dd-button dd-button--secondary",
                () => handlers.search(chooser.query, offset + pageSize), offset + pageSize >= total || routine.mutation !== null));
        section.append(paging);
    }
    if (chooser.results.length === 0) {
        section.append(createElement("p", "dd-routine-empty", total > 0
            ? "All spells on this page are already recorded. Search or browse another page."
            : "No matching native spells. This search only includes the active rules catalog."));
        return section;
    }

    const results = createElement("div", "dd-rule-chooser__results");
    for (const rule of chooser.results) {
        const result = createElement("article", "dd-rule-chooser__result");
        result.append(
            createElement("strong", "dd-rule-chooser__result-name", rule.name),

            createElement("span", "dd-rule-chooser__result-key",
                [rule.spellPresentation?.level === undefined ? undefined : levelLabel(rule.spellPresentation.level),
                    rule.spellPresentation?.school, rule.spellPresentation?.sourceRelease ?? rule.id].filter(Boolean).join(" · ")),
            createButton(
                "Add",
                "dd-button dd-button--primary",
                () => handlers.add(rule.id),
                routine.mutation !== null));
        results.append(result);
    }
    section.append(results);
    return section;
}
