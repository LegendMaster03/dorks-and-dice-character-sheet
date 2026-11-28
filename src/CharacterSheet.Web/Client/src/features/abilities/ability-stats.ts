/**
 * Renders ability inputs alongside projected effective scores and modifiers; missing effective
 * values remain unknown rather than falling back to authored scores.
 */
import type { CharacterBuilderUiState } from "../../app-state.js";
import {
    formatMechanicalValue,
    type CalculatedMechanicalValueView,
    type SavingThrowView
} from "../../ui/character-mechanics.js";
import { createButton, createElement } from "../../ui/components.js";
import { renderSplitStat } from "../../ui/split-stat.js";
import { renderSourceAttributions } from "../../ui/source-attribution.js";
import {
    getAbilityScoreActionPolicy,
    getBaseAbilityScoreDisplay,
    parseBaseAbilityScoreInput,
    type AbilityScoreDefinition
} from "../../ui/sheet-model.js";
import type { StructuralCharacterHandlers } from "../../ui/sheet-contracts.js";
import {
    renderFacts,
    renderMechanicalValue
} from "../../core/mechanics/mechanic-value.js";

/** Character-scoped, nonauthoritative text edits. A matching saved score
 * retires the draft; a changed saved score never silently replaces typed text. */
export function createGuidedAbilityDrafts() {
    const entries = new Map<string, { baseline: string; value: string }>();
    return {
        read(key: string, saved: string) {
            const entry = entries.get(key);
            if (!entry) return { value: saved, dirty: false, changed: false };
            if (entry.value === saved) {
                entries.delete(key);
                return { value: saved, dirty: false, changed: false };
            }
            return { value: entry.value, dirty: true, changed: entry.baseline !== saved };
        },
        write(key: string, saved: string, value: string) {
            if (value === saved) entries.delete(key);
            else entries.set(key, { baseline: entries.get(key)?.baseline ?? saved, value });
        },
        discard(key: string) { entries.delete(key); }
    };
}
export type GuidedAbilityDrafts = ReturnType<typeof createGuidedAbilityDrafts>;

export function renderAbilityScoreCard(
    definition: AbilityScoreDefinition,
    builder: CharacterBuilderUiState,
    structuralEditing: boolean,
    readOnly: boolean,
    handlers: StructuralCharacterHandlers,
    effectiveValue?: CalculatedMechanicalValueView,
    savingThrow?: SavingThrowView
): HTMLElement {
    const display = getBaseAbilityScoreDisplay(builder, definition.key);
    const configured = display.status === "configured";
    const policy = getAbilityScoreActionPolicy(builder, readOnly, configured);
    const card = createElement("article", "dd-stat dd-stat--ability");
    card.setAttribute("data-ability-key", definition.key);
    card.setAttribute("data-ability-score-state", display.status);
    card.setAttribute("data-effective-ability-state", effectiveValue === undefined ? "unavailable" : "resolved");

    const modifier = findAbilityModifier(effectiveValue);
    if (effectiveValue !== undefined) {
        card.setAttribute("data-effective-ability-key", effectiveValue.key);
    }

    const saveAttributes: Record<string, string> = {
        "data-ability-save": definition.key
    };
    if (savingThrow !== undefined) {
        saveAttributes["data-saving-throw-key"] = savingThrow.key;
        saveAttributes["data-mechanic-key"] = savingThrow.key;
    }

    card.append(renderSplitStat({
        label: definition.label,
        primaryValue: effectiveValue === undefined
            ? display.value
            : formatMechanicalValue(effectiveValue),
        primaryDetail: effectiveValue === undefined
            ? display.detail
            : "Effective value",
        primaryContext: effectiveValue === undefined
            ? undefined
            : `Base input: ${display.value}`,
        className: "dd-ability-stat__presentation",
        secondary: [
            {
                label: "Modifier",
                value: modifier === undefined ? "-" : formatMechanicalValue(modifier),
                className: "dd-ability-stat__modifier",
                attributes: { "data-ability-modifier": definition.key }
            },
            {
                label: abilitySaveLabel(savingThrow, definition),
                value: savingThrow === undefined ? "-" : formatMechanicalValue(savingThrow),
                className: "dd-ability-stat__save",
                attributes: saveAttributes
            }
        ]
    }));

    if (effectiveValue !== undefined) {
        const details = renderAbilityMechanicalDetails(effectiveValue);
        if (details !== null) card.append(details);
    }

    if (structuralEditing && !readOnly && (display.status === "configured" || display.status === "unconfigured")) {
        const editor = createElement("div", "dd-stat__editor");
        const input = createElement("input", "dd-stat__input");
        input.type = "number";
        input.step = "1";
        input.inputMode = "numeric";
        input.autocomplete = "off";
        const saved = display.score === null ? "" : String(display.score);
        const drafts = handlers.guidedAbilityDrafts;
        const draft = drafts?.read(definition.key, saved);
        input.value = draft?.value ?? saved;
        input.setAttribute("aria-label", `${definition.label} Base Score`);
        input.disabled = !policy.canSave;
        const draftNotice = createElement("p", "dd-stat__detail");
        const updateNotice = () => {
            const current = drafts?.read(definition.key, saved);
            draftNotice.textContent = current?.changed
                ? "Saved score changed. Review this unsaved input before replacing it."
                : current?.dirty ? "Unsaved input" : "";
        };
        updateNotice();
        input.addEventListener("input", () => {
            input.setCustomValidity("");
            drafts?.write(definition.key, saved, input.value);
            updateNotice();
        });

        const actions = createElement("div", "dd-stat__actions");
        actions.append(createButton(
            policy.saveLabel,
            "dd-stat__button",
            () => {
                const parsed = parseBaseAbilityScoreInput(input.value);
                if (!parsed.ok) {
                    input.setCustomValidity(parsed.message);
                    input.reportValidity();
                    return;
                }
                input.setCustomValidity("");
                // Normalize equivalent integer text before the server acknowledgement.
                drafts?.write(definition.key, saved, String(parsed.score));
                handlers.setBaseAbilityScore(definition.key, parsed.score);
            },
            !policy.canSave));

        if (configured) {
            actions.append(createButton(
                "Clear",
                "dd-stat__button dd-stat__button--secondary",
                () => {
                    drafts?.discard(definition.key);
                    input.value = saved;
                    handlers.clearBaseAbilityScore(definition.key);
                },
                !policy.canClear));
        }

        editor.append(input, actions);
        if (drafts) {
            draftNotice.setAttribute("role", "status");
            editor.append(draftNotice);
        }
        card.append(editor);
    }

    if (builder.abilitySaveError?.abilityKey === definition.key) {
        const error = createElement("p", "dd-stat__error", builder.abilitySaveError.message);
        error.setAttribute("role", "alert");
        card.append(error);
    }

    return card;
}

function findAbilityModifier(
    value: CalculatedMechanicalValueView | undefined
): NonNullable<CalculatedMechanicalValueView["relatedValues"]>[number] | undefined {
    return value?.relatedValues?.find(related =>
        related.key.toLowerCase() === "modifier"
        || related.label.trim().toLowerCase() === "modifier");
}

export function findAbilitySavingThrow(
    saves: readonly SavingThrowView[] | undefined,
    definition: AbilityScoreDefinition
): SavingThrowView | undefined {
    const abilityKey = definition.key.toLowerCase();
    const abilityLabel = definition.label.trim().toLowerCase();
    return saves?.find(save => {
        const key = save.key.trim().toLowerCase();
        if (isThreeXSavingThrowKey(key)) return false;

        const governing = save.governingAbility?.trim().toLowerCase();
        if (governing === abilityKey || governing === abilityLabel) return true;

        return key === `save.${abilityKey}`
            || key === `saving-throw.${abilityKey}`;
    });
}

function abilitySaveLabel(
    savingThrow: SavingThrowView | undefined,
    definition: AbilityScoreDefinition
): string {
    if (savingThrow === undefined) return "Save";
    const key = savingThrow.key.trim().toLowerCase();
    if (key === `save.${definition.key}`
        || key === `saving-throw.${definition.key}`) {
        return "Save";
    }
    return savingThrow.label;
}

function isThreeXSavingThrowKey(key: string): boolean {
    const normalized = key.trim().toLowerCase();
    return normalized === "save.fortitude"
        || normalized === "saving-throw.fortitude"
        || normalized === "save.reflex"
        || normalized === "saving-throw.reflex"
        || normalized === "save.will"
        || normalized === "saving-throw.will";
}

function renderAbilityMechanicalDetails(value: CalculatedMechanicalValueView): HTMLElement | null {
    const related = (value.relatedValues ?? []).filter(entry => entry !== findAbilityModifier(value));
    if (!(related.length || value.breakdown?.length || value.sourceAttributions?.length)) return null;

    const details = createElement("details", "dd-stat__mechanics-details");
    details.append(createElement("summary", "dd-stat__mechanics-details-toggle", "Details"));
    const body = createElement("div", "dd-stat__mechanics-details-body");
    const relatedFacts = renderFacts(related.map(entry =>
        [entry.label, formatMechanicalValue(entry)] as const));
    if (relatedFacts !== null) body.append(relatedFacts);
    const breakdown = renderFacts((value.breakdown ?? []).map(entry =>
        [entry.label, formatMechanicalValue(entry)] as const));
    if (breakdown !== null) body.append(breakdown);
    const sources = renderSourceAttributions(value.sourceAttributions, true);
    if (sources !== null) body.append(sources);
    details.append(body);
    return details;
}

export function renderAdditionalAbilityValues(values: readonly CalculatedMechanicalValueView[]): HTMLElement {
    const section = createElement("section", "dd-core-stats__additional-abilities");
    section.setAttribute("aria-label", "Additional effective abilities");
    section.append(createElement("h3", "dd-core-stats__additional-title", "Additional Abilities"));
    const grid = createElement("div", "dd-core-stats__additional-grid");
    for (const value of values) {
        const card = createElement("article", "dd-additional-ability");
        card.setAttribute("data-additional-ability-key", value.key);
        card.append(renderMechanicalValue(value));
        grid.append(card);
    }
    section.append(grid);
    return section;
}

