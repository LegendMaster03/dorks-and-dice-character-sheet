/**
 * Renders Rules Core-provided check procedures and their source references without reimplementing
 * the procedure's rules.
 */
import type {
    CharacterCheckView,
    CharacterProcedureView,
    DisplayFieldView,
    InventoryMechanicsView,
    ItemOccurrenceMechanicsView,
    SpellcastingProfileView
} from "./character-mechanics.js";
import { createButton, createElement, createInlineState } from "./components.js";
import { bindFloatingCard, prepareFloatingCard } from "./floating-card.js";
import { formatMechanicalValue } from "./character-mechanics.js";
import { renderDisplayFields, renderFacts, renderMechanicalValue } from "./mechanics-components.js";
import { renderSourceAttributions } from "./source-attribution.js";

interface CheckProcedureRenderOptions {
    compact?: boolean;
    showSources?: boolean;
}

export function renderCheck(
    check: CharacterCheckView,
    options: CheckProcedureRenderOptions = {}
): HTMLElement {
    const root = createElement(
        "article",
        options.compact ? "dd-check-card dd-check-card--compact" : "dd-check-card");
    root.setAttribute("data-check-key", check.key);
    root.append(createElement("h4", "dd-check-card__name", check.name));
    const facts = renderFacts([fieldTuple(check.ability), fieldTuple(check.competencyOrTool), fieldTuple(check.target)]);
    if (facts !== null) root.append(facts);
    if (check.effectiveModifierOrResult) root.append(renderMechanicalValue(check.effectiveModifierOrResult, true));
    if (options.showSources !== false) appendSources(root, check.sourceAttributions);
    return root;
}

export function renderProcedure(
    procedure: CharacterProcedureView,
    options: CheckProcedureRenderOptions = {}
): HTMLElement {
    const root = createElement(
        "article",
        options.compact ? "dd-procedure-card dd-procedure-card--compact" : "dd-procedure-card");
    root.setAttribute("data-procedure-key", procedure.key);
    root.append(createElement("h3", "dd-procedure-card__name", procedure.name));
    const checks = createElement("div", "dd-procedure-card__checks");
    checks.append(...procedure.components.map(component => renderCheck(component, options)));
    root.append(checks);
    const facts = renderFacts([fieldTuple(procedure.state), fieldTuple(procedure.result)]);
    if (facts !== null) root.append(facts);
    if (options.showSources !== false) appendSources(root, procedure.sourceAttributions);
    return root;
}

export function renderChecksAndProceduresPresentation(
    checks: readonly CharacterCheckView[] | undefined,
    procedures: readonly CharacterProcedureView[] | undefined
): HTMLElement {
    const root = createElement("section", "dd-check-procedure-presentation");
    root.append(createElement("h3", "dd-check-procedure-presentation__title", "Checks & Procedures"));
    root.setAttribute(
        "data-check-procedure-state",
        checks === undefined && procedures === undefined ? "unavailable" : "resolved");

    if (checks === undefined && procedures === undefined) {
        root.append(createInlineState("-", "neutral"));
        return root;
    }

    // Supplemental/public-rule procedures remain available in the backend projection,
    // but they are intentionally not rendered inside the Character Sheet. Complex
    // systems such as Harvesting & Crafting need a dedicated workflow rather than
    // generic check cards embedded in Actions.
    const primaryChecks = (checks ?? []).filter(value => value.supplemental !== true);
    const primaryProcedures = (procedures ?? []).filter(value => value.supplemental !== true);

    appendCheckProcedureGroups(root, primaryChecks, primaryProcedures);

    if (primaryChecks.length === 0 && primaryProcedures.length === 0) {
        root.append(createInlineState("-", "neutral"));
    }
    return root;
}

function appendCheckProcedureGroups(
    target: HTMLElement,
    checks: readonly CharacterCheckView[],
    procedures: readonly CharacterProcedureView[],
    options: CheckProcedureRenderOptions = {}
): void {
    if (checks.length > 0) {
        const group = createElement("div", "dd-check-procedure-presentation__checks");
        group.append(...checks.map(check => renderCheck(check, options)));
        target.append(group);
    }
    if (procedures.length > 0) {
        const group = createElement("div", "dd-check-procedure-presentation__procedures");
        group.append(...procedures.map(procedure => renderProcedure(procedure, options)));
        target.append(group);
    }
}

export function renderItemOccurrenceMechanics(mechanics: ItemOccurrenceMechanicsView | undefined): HTMLElement | null {
    if (mechanics === undefined || !(mechanics.values?.length || mechanics.facts?.length || mechanics.sourceAttributions?.length)) return null;
    const details = createElement("details", "dd-item-mechanics");
    details.append(createElement("summary", "dd-item-mechanics__toggle", "Mechanical details"));
    const body = createElement("div", "dd-item-mechanics__body");
    body.append(...(mechanics.values ?? []).map(value => renderMechanicalValue(value, true)));
    const facts = renderDisplayFields(mechanics.facts);
    if (facts !== null) body.append(facts);
    appendSources(body, mechanics.sourceAttributions);
    details.append(body);
    return details;
}

export function renderInventoryMechanics(mechanics: InventoryMechanicsView | undefined): HTMLElement | null {
    if (mechanics === undefined) return null;
    const root = createElement("div", "dd-inventory-mechanics");
    if (mechanics.carrying) {
        const section = subsection("Carrying & Load");
        const fields = [mechanics.carrying.carried, mechanics.carrying.load, ...(mechanics.carrying.thresholds ?? [])].filter((value): value is DisplayFieldView => value !== undefined);
        const facts = renderDisplayFields(fields);
        if (facts !== null) section.append(facts);
        appendSources(section, mechanics.carrying.sourceAttributions);
        root.append(section);
    }
    if (mechanics.components?.length) {
        const section = subsection("Components");
        for (const component of mechanics.components) {
            const item = createElement("article", "dd-component-card");
            item.setAttribute("data-component-key", component.key);
            item.append(createElement("h4", "dd-component-card__name", component.label));
            if (component.quantity) item.append(createElement("span", "dd-component-card__quantity", component.quantity));
            const facts = renderDisplayFields(component.fields);
            if (facts !== null) item.append(facts);
            appendSources(item, component.sourceAttributions);
            section.append(item);
        }
        root.append(section);
    }
    if (mechanics.procedures?.length) {
        const section = subsection("Procedures");
        section.append(...mechanics.procedures.map(procedure => renderProcedure(procedure)));
        root.append(section);
    }
    if (mechanics.crafting?.length) {
        const section = subsection("Crafting");
        for (const crafting of mechanics.crafting) {
            const item = createElement("article", "dd-crafting-card");
            item.setAttribute("data-crafting-key", crafting.key);
            item.append(createElement("h4", "dd-crafting-card__name", crafting.name));
            const facts = renderFacts([fieldTuple(crafting.targetOutput), fieldTuple(crafting.progress), fieldTuple(crafting.result)]);
            if (facts !== null) item.append(facts);
            for (const [label, fields] of [["Required inputs", crafting.requiredInputs], ["Competencies & tools", crafting.competenciesOrTools]] as const) {
                const rendered = renderDisplayFields(fields, label);
                if (rendered !== null) item.append(rendered);
            }
            if (crafting.procedure) item.append(renderProcedure(crafting.procedure));
            appendSources(item, crafting.sourceAttributions);
            section.append(item);
        }
        root.append(section);
    }
    return root.children.length === 0 ? null : root;
}

export interface SpellcastingResourceControlOptions {
    readOnly?: boolean;
    savingResourceKey?: string | null;
    mutationPending?: boolean;
    onSetResource?: (resourceKey: string, currentValue: number) => void;
    onSpendResource?: (resourceKey: string, amount: number) => void;
    onRecoverResource?: (resourceKey: string, rest: "short-rest" | "long-rest") => void;
    /** Optional destinations for explicitly projected ordinary leveled spell slots. */
    levelResources?: Map<number, HTMLElement[]>;
}

export function renderSpellcastingPresentation(
    profiles: readonly SpellcastingProfileView[] | null | undefined,
    control: SpellcastingResourceControlOptions = {}
): HTMLElement {
    const root = createElement("div", "dd-spellcasting-profiles");
    root.setAttribute("data-spellcasting-state", profiles == null ? "unavailable" : "resolved");
    if (!Array.isArray(profiles) || profiles.length === 0) {
        root.append(createInlineState(profiles == null ? "Casting profiles unavailable." : "No casting resource profiles projected.", "neutral"));
        return root;
    }
    for (const profile of profiles) {
        const rendered = renderSpellcastingProfile(profile, control);
        // Do not repeat a resource-only native slot profile when all its
        // resources are already in the level headers.
        const slotsOnly = profile.key === "native.spell-slots" &&
            profile.resourceSystem?.value === "spell-slots" &&
            control.levelResources !== undefined && (profile.resources?.length ?? 0) > 0 &&
            profile.resources!.every(isLeveledSlot) &&
            !profile.castingAbility && !profile.spellAttack && !profile.saveDc &&
            !profile.castingSource && !profile.domains?.length && !profile.specialtySchool &&
            !profile.prohibitedSchools?.length && !profile.arcaneSpellFailure &&
            !profile.bonusSpells?.length && !profile.metadata?.length && !profile.sourceAttributions?.length;
        if (!slotsOnly) root.append(rendered);
    }
    return root;
}

function renderSpellcastingProfile(
    profile: SpellcastingProfileView,
    control: SpellcastingResourceControlOptions
): HTMLElement {
    const root = createElement("article", "dd-spellcasting-profile");
    root.setAttribute("data-spellcasting-profile-key", profile.key);
    const header = createElement("div", "dd-spell-profile__heading");
    const trigger = createButton(profile.label, "dd-action-name__button dd-spellcasting-profile__name", () => {});
    const detail = createElement("section", "dd-spell-profile__detail");
    prepareFloatingCard(detail, profile.label + " casting details");
    detail.setAttribute("data-spell-card", "profile:" + profile.key);
    bindFloatingCard(trigger, detail);
    detail.append(createElement("h4", undefined, profile.label));
    header.append(trigger, detail);
    root.append(header);
    const stats = createElement("div", "dd-spell-profile__stats");
    for (const [label, value] of [
        ["Casting ability", profile.castingAbility],
        ["Spell attack", profile.spellAttack ? formatMechanicalValue(profile.spellAttack) : undefined],
        ["Save DC", profile.saveDc ? formatMechanicalValue(profile.saveDc) : undefined]
    ] as const) {
        const item = createElement("div", "dd-spell-profile__stat");
        item.append(createElement("strong", undefined, value ?? "—"), createElement("span", undefined, label));
        stats.append(item);
    }
    // A resource-only profile is not a confirmed casting calculation.
    if (profile.castingAbility || profile.spellAttack || profile.saveDc) root.append(stats);
    const facts = renderFacts([
        ["Source", profile.castingSource], ["Casting ability", profile.castingAbility], fieldTuple(profile.resourceSystem),
        ["Domains", profile.domains?.join(", ")], ["Specialty school", profile.specialtySchool],
        ["Prohibited schools", profile.prohibitedSchools?.join(", ")], fieldTuple(profile.arcaneSpellFailure)
    ]);
    if (facts !== null) detail.append(facts);
    if (Array.isArray(profile.resources) && profile.resources.length > 0) {
        const resources = renderSpellcastingResources(profile.resources, control,
            profile.key === "native.spell-slots" && profile.resourceSystem?.value === "spell-slots");
        if (resources !== null) root.append(resources);
    }
    if (profile.saveDc) detail.append(renderMechanicalValue(profile.saveDc, true));
    if (profile.spellAttack) detail.append(renderMechanicalValue(profile.spellAttack, true));
    for (const [label, fields] of [["Bonus spells", profile.bonusSpells], [undefined, profile.metadata]] as const) {
        const rendered = renderDisplayFields(fields, label);
        if (rendered !== null) detail.append(rendered);
    }
    appendSources(detail, profile.sourceAttributions);
    return root;
}

function isLeveledSlot(resource: NonNullable<SpellcastingProfileView["resources"]>[number]): boolean {
    return resource.spellLevel != null && Number.isInteger(resource.spellLevel) &&
        resource.spellLevel > 0 && resource.spellLevel <= 100 &&
        resource.key.startsWith("resource.spell-slot.");
}

function renderSpellcastingResources(
    resources: NonNullable<SpellcastingProfileView["resources"]>,
    control: SpellcastingResourceControlOptions,
    ordinarySlots: boolean
): HTMLElement | null {
    const section = createElement("section", "dd-spellcasting-profile__resources");
    section.append(createElement("h4", "dd-spellcasting-profile__resources-title", "Resources"));

    for (const resource of resources) {
        const row = createElement("div", "dd-definition-row");
        row.setAttribute("data-spellcasting-resource-key", resource.key);
        const label = createElement("span", "dd-definition-row__term", resource.label);
        const configured = resource.current !== undefined && resource.current !== null;
        const value = configured && resource.maximum !== undefined
            ? `${resource.current} / ${resource.maximum}`
            : configured
                ? String(resource.current)
                : resource.maximum !== undefined
                    ? `Max ${resource.maximum}`
                    : "-";
        const valueElement = createElement("span", "dd-definition-row__value", value);
        row.className += " dd-spell-resource";
        if (resource.spellLevel != null) row.setAttribute("data-spell-resource-level", String(resource.spellLevel));
        const inlineLevel = ordinarySlots && control.levelResources !== undefined && isLeveledSlot(resource);
        // Keep the exact balance accessible and show a compact visual tracker
        // only for small, initialized, valid pools. No empty squares for unknown balances.
        row.append(label);
        if (inlineLevel && configured && Number.isInteger(resource.current) && Number.isInteger(resource.maximum) &&
            resource.maximum! > 0 && resource.maximum! <= 12 && resource.current! >= 0 && resource.current! <= resource.maximum!) {
            const pips = createElement("span", "dd-slot-pips");
            pips.setAttribute("aria-hidden", "true");
            for (let index = 0; index < resource.maximum!; index++) {
                const pip = createElement("span", "dd-slot-pip");
                pip.setAttribute("data-available", String(index < resource.current!));
                pips.append(pip);
            }
            row.append(pips);
        }
        row.append(valueElement);
        if (resource.spellLevel != null && !inlineLevel)
            row.append(createElement("span", "dd-routine-meta", "Spell level " + resource.spellLevel));
        const detail = createElement("section", "dd-spell-resource__detail");
        const trigger = createButton("Manage", "dd-action-name__button", () => {});
        trigger.setAttribute("aria-label", "Manage " + resource.label);
        prepareFloatingCard(detail, resource.label + " resource details");
        detail.setAttribute("data-spell-card", "resource:" + resource.key);
        bindFloatingCard(trigger, detail);
        detail.append(createElement("h4", undefined, resource.label));
        if (!configured && resource.maximum !== undefined) {
            detail.append(createElement("span", "dd-routine-meta",
                resource.readOnlyPreview
                    ? "Balance not initialized. Verified resource initialization is unavailable."
                    : "Balance not initialized. Set a starting balance or initialize to the displayed capacity."));
        }

        if (resource.recoveryProcedureKey !== undefined) {
            detail.append(createElement(
                "span",
                "dd-routine-meta",
                `Recovery: ${resource.recoveryProcedureKey}`));
        }

        if (resource.readOnlyPreview) {
            detail.append(createElement("span", "dd-routine-meta",
                "Read-only Rules Core preview. Verified expenditure and recovery are not available."));
        }
        if (!resource.readOnlyPreview && control.readOnly !== true && control.onSetResource !== undefined) {
            const editor = createElement("div", "dd-spellcasting-profile__resource-editor");
            const input = createElement("input", "dd-sheet-screen__input");
            input.type = "number";
            input.step = "1";
            input.inputMode = "numeric";
            input.value = !configured ? "" : String(resource.current);
            input.min = "0";
            if (resource.maximum !== undefined) input.max = String(resource.maximum);
            input.setAttribute("aria-label", `${resource.label} current value`);
            const feedback = createElement("span", "dd-routine-meta");
            feedback.setAttribute("role", "alert");
            input.addEventListener("input", () => {
                input.setCustomValidity("");
                feedback.textContent = "";
            });

            const saving = control.savingResourceKey === resource.key;
            const save = createElement(
                "button",
                "dd-button dd-button--secondary",
                saving ? "Saving…" : "Set") as HTMLButtonElement;
            save.type = "button";
            save.disabled = control.mutationPending === true ||
                (control.savingResourceKey !== null && control.savingResourceKey !== undefined);
            save.addEventListener("click", () => {
                const parsed = parseResourceValue(input.value);
                if (parsed === null || parsed < 0 ||
                    (resource.maximum !== undefined && parsed > resource.maximum)) {
                    // Reject the draft without leaving a value that looks persisted.
                    input.value = configured ? String(resource.current) : "";
                    input.setCustomValidity("");
                    feedback.textContent = resource.maximum !== undefined
                        ? `Enter a whole number between 0 and ${resource.maximum}. Value was not changed.`
                        : "Enter a nonnegative whole number within the Character Sheet API range. Value was not changed.";
                    return;
                }
                input.setCustomValidity("");
                feedback.textContent = "";
                control.onSetResource!(resource.key, parsed);
            });
            editor.append(input, save);
            // A saved zero represents expenditure, never an uninitialized pool.
            if (!configured && resource.maximum !== undefined &&
                Number.isSafeInteger(resource.maximum) && resource.maximum >= 0) {
                const maximum = resource.maximum;
                const initialize = createElement("button", "dd-button dd-button--secondary",
                    "Initialize to Maximum") as HTMLButtonElement;
                initialize.type = "button";
                initialize.disabled = save.disabled;
                initialize.addEventListener("click", () => control.onSetResource!(resource.key, maximum));
                editor.append(initialize);
            }
            if (configured && resource.maximum !== undefined) {
                if (control.onSpendResource !== undefined) {
                    const spend = createElement(
                        "button", "dd-button dd-button--secondary",
                        "Spend 1") as HTMLButtonElement;
                    spend.type = "button";
                    spend.disabled = save.disabled || resource.current! < 1;
                    spend.addEventListener("click", () =>
                        control.onSpendResource!(resource.key, 1));
                    editor.append(spend);
                }
                const rests: ("short-rest" | "long-rest")[] =
                    resource.recoveryProcedureKey === "short-or-long-rest" ? ["short-rest", "long-rest"] :
                    resource.recoveryProcedureKey === "short-rest" ? ["short-rest"] :
                    resource.recoveryProcedureKey === "long-rest" ? ["long-rest"] : [];
                for (const rest of control.onRecoverResource !== undefined ? rests : []) {
                    const recover = createElement(
                        "button", "dd-button dd-button--secondary",
                        rest === "short-rest" ? "Recover Resource (Short Rest)" :
                            "Recover Resource (Long Rest)") as HTMLButtonElement;
                    recover.type = "button";
                    recover.disabled = save.disabled || resource.current! >= resource.maximum;
                    recover.addEventListener("click", () =>
                        control.onRecoverResource!(resource.key, rest));
                    editor.append(recover);
                }
            }
            detail.append(editor, feedback);
        } else {
            trigger.textContent = "Details";
            trigger.setAttribute("aria-label", resource.label + " details");
        }
        appendSources(detail, resource.sourceAttributions);
        row.append(trigger, detail);
        if (ordinarySlots && control.levelResources && isLeveledSlot(resource)) {
            const level = resource.spellLevel!;
            const rows = control.levelResources.get(level) ?? [];
            rows.push(row);
            control.levelResources.set(level, rows);
        } else {
            section.append(row);
        }
    }
    return section.children.length > 1 ? section : null;
}

function parseResourceValue(value: string): number | null {
    const normalized = value.trim();
    if (!/^-?\d+$/.test(normalized)) return null;
    const parsed = Number(normalized);
    return Number.isSafeInteger(parsed)
        && parsed >= -2147483648
        && parsed <= 2147483647
        ? parsed
        : null;
}

function fieldTuple(field: DisplayFieldView | undefined): readonly [string, string] | undefined {
    return field === undefined ? undefined : [field.label, field.value];
}

function appendSources(target: HTMLElement, sources: Parameters<typeof renderSourceAttributions>[0]): void {
    const rendered = renderSourceAttributions(sources, true);
    if (rendered !== null) target.append(rendered);
}

function subsection(title: string): HTMLElement {
    const section = createElement("section", "dd-inventory-mechanics__section");
    section.append(createElement("h3", "dd-inventory-mechanics__title", title));
    return section;
}
