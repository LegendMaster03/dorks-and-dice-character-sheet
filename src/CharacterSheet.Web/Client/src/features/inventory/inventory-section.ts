import { bindFloatingCard, closeFloatingCards, createFloatingCardClose, prepareFloatingCard } from "../../ui/floating-card.js";
/**
 * Renders persisted item occurrences, including materialized starting equipment and manually
 * acquired items, as a single editable inventory.
 */
import type { CharacterRoutineUiState } from "../../app-state.js";
import type {
    CharacterInventoryItemOccurrenceResponse,
    CharacterInventoryItemOccurrenceStateInput
} from "../../character-state-api.js";
import {
    findItemOccurrenceMechanics,
    ENCUMBRANCE_OPTION_KEY,
    type InventoryMechanicsView,
    type MechanicalScalar
} from "../../ui/character-mechanics.js";
import {
    renderInventoryMechanics,
    renderItemOccurrenceMechanics
} from "../../ui/procedure-components.js";
import {
    createButton,
    createElement,
    createInlineState
} from "../../ui/components.js";
import { toRuleReferenceDisplay } from "../../ui/sheet-model.js";
import type { RoutineCharacterHandlers } from "../../ui/sheet-contracts.js";

export function renderInventorySection(
    routine: CharacterRoutineUiState,
    readOnly: boolean,
    handlers: RoutineCharacterHandlers,
    mechanics: InventoryMechanicsView | undefined,
    toolbarHost?: HTMLElement,
    wearerSize?: MechanicalScalar
): HTMLElement {
    const content = createElement("div", "dd-routine-section dd-inventory");
    if (routine.status === "idle" || routine.status === "loading") {
        content.append(createInlineState("Loading Character inventory…", "loading"));
        appendInventoryMechanicsPresentation(content, mechanics);
        return content;
    }
    if (routine.status === "error" || routine.state === null) {
        content.append(createInlineState(
            routine.message ?? "Character inventory is unavailable.",
            "error"));
        appendInventoryMechanicsPresentation(content, mechanics);
        return content;
    }

    const pending = routine.mutation !== null;
    const editable = !readOnly && !routine.state.readOnly;
    if (routine.mutationError !== undefined &&
        (routine.mutationErrorKind?.startsWith("inventory-") === true ||
            routine.mutationErrorKind?.startsWith("currency-") === true ||
            routine.mutationErrorKind === "rules-input-update")) {
        content.append(createInlineState(routine.mutationError, "error"));
    }

    const occurrences = routine.state.inventoryItemOccurrences;
    const encumbranceEnabled = routine.state.rulesInputs?.some(input =>
        input.kind === "booleanFact" && input.key === ENCUMBRANCE_OPTION_KEY && input.booleanValue === true) === true;
    if (mechanics?.carrying?.encumbranceEnabled !== undefined &&
        mechanics.carrying.encumbranceEnabled !== encumbranceEnabled) mechanics = undefined;
    const wearerSizeIndex = sizeIndex(wearerSize);
    // The presentation request may still be refreshing after a successful
    // inventory mutation. Do not attach its previous total to new quantities.
    if (mechanics?.snapshot !== undefined) {
        const previous = new Map(mechanics.snapshot.map(item => [item.id, item]));
        if (previous.size !== occurrences.length || occurrences.some(item => {
            const saved = previous.get(item.id);
            return saved === undefined || saved.ruleConceptKey !== item.ruleConceptKey ||
                saved.quantity !== item.quantity || saved.isCarried !== item.isCarried ||
                saved.isEquipped !== item.isEquipped || saved.isAttuned !== item.isAttuned ||
                (saved.containerOccurrenceId ?? null) !== (item.containerOccurrenceId ?? null) ||
                (saved.armorManufacturedSizeIndex ?? null) !== (item.armorManufacturedSizeIndex ?? null) ||
                (saved.shieldUsableOrdinaryUnmodified ?? null) !== (item.shieldUsableOrdinaryUnmodified ?? null);
        })) mechanics = undefined;
    }
    const workspace = toolbarHost?.parentElement ?? content;
    workspace.setAttribute("data-inventory-character", routine.state.characterId);
    const overview = createElement("div", "dd-inventory-overview");
    const load = createElement("div", "dd-inventory-overview__load");
    load.append(createElement("span", "dd-inventory-caption", "Weight carried"),
        createElement("strong", "dd-inventory-overview__weight", mechanics?.carrying?.carried?.value ?? "Unavailable"),
        createElement("span", "dd-inventory-caption", mechanics?.carrying?.load?.value ?? "Load not resolved"),
        ...(mechanics?.snapshot !== undefined ? [createElement("span", "dd-inventory-caption", "Currency weight excluded")] : []));
    const carrying = mechanics?.carrying;
    if (carrying?.capacity)
        load.append(createElement("span", "dd-inventory-caption", "Capacity: " + carrying.capacity.value));
    if (encumbranceEnabled && (carrying?.speedReductionFeet ?? 0) > 0)
        load.append(createElement("span", "dd-inventory-caption", "Speed −" + carrying!.speedReductionFeet + " ft"));
    if (encumbranceEnabled && carrying?.disadvantagedAbilityIds?.length)
        load.append(createElement("span", "dd-inventory-caption", "Disadvantage on applicable physical rolls"));
    const option = createElement("label", "dd-inventory-caption");
    const checkbox = createElement("input");
    checkbox.type = "checkbox";
    checkbox.checked = encumbranceEnabled;
    checkbox.disabled = !editable || pending || handlers.setEncumbranceEnabled === undefined;
    checkbox.setAttribute("data-encumbrance-toggle", "true");
    checkbox.addEventListener("change", () => {
        const next = checkbox.checked;
        checkbox.disabled = true;
        void handlers.setEncumbranceEnabled?.(next).then(saved => {
            if (!saved) checkbox.checked = encumbranceEnabled;
            checkbox.disabled = !editable;
        });
    });
    option.append(checkbox, createElement("span", "", "Use optional encumbrance"));
    load.append(option);
    const balances = routine.state.currencyBalances ?? [];
    const currency = renderCurrencyBalances(routine, editable, pending, handlers);
    const currencyButton = inventoryDisclosureButton("inventory-currency", "Currency", currency);
    currencyButton.className += " dd-inventory-overview__currency";
    currencyButton.append(createElement("span", "dd-inventory-overview__balance",
        balances.length ? balances.map(balance => `${balance.amount} ${balance.currencyKey}`).join(" · ") : "No balances"));
    overview.append(load, currencyButton, currency);
    content.append(overview);

    const search = createElement("input", "dd-sheet-screen__input dd-inventory-search");
    search.type = "search";
    search.placeholder = "Search inventory";
    search.setAttribute("aria-label", "Search inventory");
    search.setAttribute("data-inventory-search", "true");
    (toolbarHost ?? content).append(search);

    const actions = createElement("div", "dd-inventory-toolbar");
    const filters = createElement("div", "dd-inventory-filters");
    filters.setAttribute("role", "group");
    filters.setAttribute("aria-label", "Inventory filters");
    actions.append(filters);
    if (editable) {
        const manage = createButton(
            routine.inventoryChooser.kind === "open" ? "Close management" : "Manage Inventory",
            "dd-button dd-button--secondary dd-inventory-manage",
            routine.inventoryChooser.kind === "open" ? handlers.closeInventoryChooser : handlers.openInventoryChooser,
            pending);
        manage.setAttribute("data-inventory-manage", "true");
        actions.append(manage);
    }
    (toolbarHost ?? content).append(actions);

    if (routine.inventoryChooser.kind === "open" && editable) {
        const management = createElement("section", "dd-inventory-management");
        management.append(renderCustomInventoryForm(handlers, pending),
            renderInventoryChooser(routine, handlers));
        content.append(management);
    }

    const list = createElement("div", "dd-inventory-list dd-inventory-list--compact");
    const groups = new Map<string, { label: string; items: CharacterInventoryItemOccurrenceResponse[] }>();
    const rows: { node: HTMLElement; group: HTMLElement; equipment: boolean; attunement: boolean; label: string }[] = [];
    for (const occurrence of occurrences) {
        const metadata = findItemOccurrenceMechanics(mechanics, occurrence.id);
        const equipment = isEquipment(occurrence, metadata);
        const containerId = occurrence.containerOccurrenceId;
        const validContainer = containerId != null && containerId !== occurrence.id &&
            occurrences.some(candidate => candidate.id === containerId);
        const key = validContainer ? "container:" + containerId
            : occurrence.isCarried === false ? "stored" : equipment ? "equipment" : "possessions";
        const group = groups.get(key) ?? { label: validContainer
            ? "In " + inventoryOccurrenceLabel(routine, containerId!)
            : key === "stored" ? "Not carried" : key === "equipment" ? "Equipment" : "Other possessions",
            items: [] };
        group.items.push(occurrence);
        groups.set(key, group);
    }

    for (const key of ["equipment", "possessions", "stored", ...[...groups.keys()].filter(key => key.startsWith("container:"))]) {
        const data = groups.get(key);
        if (!data) continue;
        const group = createElement("details", "dd-inventory-group");
        group.open = true;
        group.setAttribute("data-inventory-group", key);
        const heading = createElement("summary", "dd-inventory-group__heading");
        heading.append(createElement("strong", undefined, data.label),
            createElement("span", "dd-inventory-caption", `${data.items.length} ${data.items.length === 1 ? "entry" : "entries"}`));
        group.append(heading);
        group.addEventListener("toggle", () => {
            if (!group.open) closeFloatingCards(group);
        });
        const body = createElement("div", "dd-inventory-group__body");
        const columns = createElement("div", "dd-inventory-row dd-inventory-row--columns");
        columns.append(createElement("span", undefined, "Equip"), createElement("span", undefined, "Item"),
            createElement("span", undefined, "Qty"), createElement("span", undefined, "Wt./ea."));
        body.append(columns);
        for (const occurrence of data.items) {
            const metadata = findItemOccurrenceMechanics(mechanics, occurrence.id);
            const equipment = isEquipment(occurrence, metadata);
            const attunement = occurrence.isAttuned === true || itemFact(metadata, "requires-attunement")?.toLowerCase() === "yes";
            const label = inventoryOccurrenceLabel(routine, occurrence.id);
            const item = createElement("article", "dd-inventory-item dd-inventory-item--compact");
            item.setAttribute("data-inventory-occurrence-id", occurrence.id);
            const row = createElement("div", "dd-inventory-row");
            if (equipment && editable) {
                const toggle = createElement("input", "dd-inventory-equip-toggle");
                toggle.type = "checkbox";
                toggle.checked = occurrence.isEquipped;
                const armor = isArmorItem(occurrence, metadata);
                const shield = isShieldItem(occurrence, metadata);
                const equipError = equipmentStateError(occurrence, mechanics, wearerSizeIndex, armor, shield);
                toggle.disabled = pending || (!occurrence.isEquipped &&
                    (occurrence.isCarried === false || occurrence.quantity !== 1 ||
                        occurrence.containerOccurrenceId != null || Boolean(equipError)));
                if (equipError && !occurrence.isEquipped) toggle.title = equipError;
                if (occurrence.quantity !== 1 && !occurrence.isEquipped)
                    toggle.title = "Equip individual item occurrences, not stacks.";
                else if (occurrence.containerOccurrenceId != null && !occurrence.isEquipped)
                    toggle.title = "Move the item out of its container before equipping.";
                toggle.setAttribute("aria-label", `Equipped: ${label}`);
                toggle.addEventListener("change", () => {
                    if (pending || toggle.disabled) return;
                    handlers.updateInventoryItem(occurrence.id, {
                        quantity: occurrence.quantity, isCarried: occurrence.isCarried,
                        isEquipped: toggle.checked, isAttuned: occurrence.isAttuned,
                        containerOccurrenceId: occurrence.containerOccurrenceId,
                        ...(armor ? {
                            armorManufacturedSizeIndex: armorSizeIndex(occurrence, metadata)
                        } : {}),
                        ...(shield ? { shieldUsableOrdinaryUnmodified: occurrence.shieldUsableOrdinaryUnmodified } : {})
                    });
                });
                row.append(toggle);
            } else {
                row.append(createElement("span", "dd-inventory-row__equip-state",
                    equipment ? occurrence.isEquipped ? "Yes" : "No" : "—"));
            }
            const detail = createElement("section", "dd-inventory-item-card");
            const trigger = inventoryDisclosureButton("inventory-item-" + occurrence.id, label, detail);
            trigger.className += " dd-inventory-row__name";
            const category = itemFact(metadata, "equipment-category") ?? itemFact(metadata, "item-type");
            if (category) trigger.append(createElement("span", "dd-inventory-caption", category));
            row.append(trigger, createElement("span", "dd-inventory-row__number", String(occurrence.quantity ?? "—")),
                createElement("span", "dd-inventory-row__number", itemFact(metadata, "weight") ?? "—"));
            detail.append(createElement("h3", "dd-inventory-item__name", label),
                renderOccurrenceStateSummary(occurrence, routine));
            if (occurrence.ruleConceptKey === null)
                detail.append(createElement("p", "dd-inventory-caption", "Custom item; mechanics require adjudication."));
            else {
                const reference = routine.references[occurrence.id];
                if (reference?.status !== "resolved") {
                    const display = reference ? toRuleReferenceDisplay(reference) : undefined;
                    detail.append(createElement("p", "dd-inventory-caption",
                        display ? display.value + (display.detail ? " — " + display.detail : "") : "Item reference is not resolved."));
                }
            }
            const occurrenceMechanics = renderItemOccurrenceMechanics(metadata);
            if (occurrenceMechanics !== null) detail.append(occurrenceMechanics);
            if (editable) {
                const stateEditor = renderOccurrenceStateEditor(occurrence, routine, pending, handlers, metadata,
                    mechanics, wearerSizeIndex);
                stateEditor.setAttribute("open", "");
                detail.append(stateEditor, createButton(
                    "Remove item", "dd-button dd-button--ghost",
                    () => {
                        if (window.confirm("Remove this item from the Character?"))
                            handlers.removeInventoryItem(occurrence.id);
                    }, pending));
            }
            item.append(row, detail);
            body.append(item);
            rows.push({ node: item, group, equipment, attunement, label });
        }
        group.append(body);
        list.append(group);
    }
    content.append(list);
    const empty = createElement("p", "dd-routine-empty",
        occurrences.length === 0 ? editable ? "No items yet. Add one from Manage Inventory."
            : "No items have been added." : "No items match these filters.");
    content.append(empty);

    type Filter = "all" | "equipment" | "attunement";
    let selected: Filter = "all";
    const filterButtons = new Map<Filter, HTMLButtonElement>();
    function applyFilter(): void {
        workspace.setAttribute("data-inventory-filter", selected);
        const query = search.value.trim().toLowerCase();
        const shownGroups = new Set<HTMLElement>();
        let shown = 0;
        for (const row of rows) {
            const matches = (selected === "all" || (selected === "equipment" && row.equipment) ||
                (selected === "attunement" && row.attunement)) && row.label.toLowerCase().includes(query);
            if (!matches) closeFloatingCards(row.node);
            row.node.hidden = !matches;
            if (matches) { shown++; shownGroups.add(row.group); }
        }
        for (const group of Array.from(list.children)) (group as HTMLElement).hidden = !shownGroups.has(group as HTMLElement);
        empty.hidden = shown !== 0;
        for (const [key, button] of filterButtons) button.setAttribute("aria-pressed", String(key === selected));
    }
    for (const [key, label] of [["all", "All"], ["equipment", "Equipment"], ["attunement", "Attunement"]] as const) {
        const button = createButton(label, "dd-inventory-filter", () => { selected = key; applyFilter(); });
        button.setAttribute("data-inventory-filter-option", key);
        filterButtons.set(key, button);
        filters.append(button);
    }
    search.addEventListener("input", applyFilter);
    applyFilter();

    appendInventoryMechanicsPresentation(content, mechanics);
    return content;
}


/** Use explicit projected equipment facts; never infer mechanics from a name.
 * Existing manually equipped occurrences stay accessible even without metadata.
 */
function isEquipment(occurrence: CharacterInventoryItemOccurrenceResponse,
    metadata: ReturnType<typeof findItemOccurrenceMechanics>): boolean {
    if (occurrence.isEquipped || itemFact(metadata, "armor-role")) return true;
    const type = (itemFact(metadata, "item-type") ?? "").toLowerCase();
    const category = (itemFact(metadata, "equipment-category") ?? "").toLowerCase();
    return ["armor", "shield", "weapon"].some(key => type === key || category === key);
}

function isShieldItem(occurrence: Pick<CharacterInventoryItemOccurrenceResponse, "shieldUsableOrdinaryUnmodified">,
    metadata: ReturnType<typeof findItemOccurrenceMechanics>): boolean {
    return itemFact(metadata, "equipment-category") === "shield" ||
        itemFact(metadata, "item-type") === "shield" || occurrence.shieldUsableOrdinaryUnmodified != null;
}

function isArmorItem(occurrence: Pick<CharacterInventoryItemOccurrenceResponse, "armorManufacturedSizeIndex">,
    metadata: ReturnType<typeof findItemOccurrenceMechanics>): boolean {
    return itemFact(metadata, "equipment-category") === "armor" ||
        itemFact(metadata, "item-type") === "armor" || occurrence.armorManufacturedSizeIndex != null;
}

// The native size contract orders the named categories from Fine through Colossal,
// centered on Medium. Extended sizes use the canonical size.index.<integer> ID.
const namedSizes = ["Fine", "Diminutive", "Tiny", "Small", "Medium", "Large", "Huge", "Gargantuan", "Colossal"];

function sizeIndex(size: MechanicalScalar | undefined): number | undefined {
    if (typeof size !== "string") return undefined;
    const name = size.replace(/^size\./, "");
    const named = namedSizes.findIndex(value => value.toLowerCase() === name);
    if (named >= 0) return named - 4;
    const extended = Number(name.slice(6));
    return name === "index." + String(extended) &&
        Number.isInteger(extended) && extended >= -2147483648 && extended <= 2147483647
        ? extended : undefined;
}

function sizeLabel(index: number): string {
    return namedSizes[index + 4] ?? "Extended size (" + index + ")";
}

// The instance override takes precedence over the native catalog's default.
function armorSizeIndex(occurrence: Pick<CharacterInventoryItemOccurrenceResponse, "armorManufacturedSizeIndex">,
    metadata: ReturnType<typeof findItemOccurrenceMechanics>): number | null {
    if (occurrence.armorManufacturedSizeIndex != null) return occurrence.armorManufacturedSizeIndex;
    const fact = itemFact(metadata, "armor-manufactured-size-index");
    if (fact === undefined) return null;
    const value = Number(fact);
    return Number.isInteger(value) && value >= -2147483648 && value <= 2147483647 && String(value) === fact
        ? value : null;
}

function equipmentStateError(
    item: CharacterInventoryItemOccurrenceResponse,
    mechanics: InventoryMechanicsView | undefined,
    wearer: number | undefined,
    armor: boolean,
    shield: boolean
): string {
    if (!armor && !shield) return "";
    const kind = armor ? "armor" : "shield";
    const metadata = findItemOccurrenceMechanics(mechanics, item.id);
    if (itemFact(metadata, "equipment-category") !== kind)
        return "This item's ordinary " + kind + " rules must be resolved before equipping.";
    if (mechanics?.snapshot?.some(other => other.id !== item.id && other.isEquipped &&
        (armor ? isArmorItem(other, findItemOccurrenceMechanics(mechanics, other.id)) :
            isShieldItem(other, findItemOccurrenceMechanics(mechanics, other.id)))))
        return armor ? "Remove the equipped armor before equipping another suit." :
            "Remove the equipped shield before equipping another shield.";
    if (shield) return item.shieldUsableOrdinaryUnmodified === true && !item.isAttuned ? "" :
        "Confirm the ordinary shield is usable before equipping.";
    const manufactured = armorSizeIndex(item, metadata);
    if (manufactured === null) return "Select the manufactured size before equipping.";
    if (wearer === undefined) return "Resolve the character's size before equipping armor.";
    if (Math.abs(manufactured - wearer) > 1)
        return "Armor must be within one size category of " + sizeLabel(wearer) + ".";
    return "";
}

function itemFact(metadata: ReturnType<typeof findItemOccurrenceMechanics>, key: string): string | undefined {
    return metadata?.facts?.find(fact => fact.key === key)?.value;
}

function inventoryDisclosureButton(id: string, label: string, panel: HTMLElement): HTMLButtonElement {
    panel.className += " dd-inventory-popover";
    prepareFloatingCard(panel, label, id);
    panel.setAttribute("data-inventory-popover", id);
    panel.append(createFloatingCardClose(panel));
    const button = createElement("button", "dd-inventory-disclosure-button", label);
    button.type = "button";
    bindFloatingCard(button, panel);
    return button;
}

function renderCustomInventoryForm(
    handlers: RoutineCharacterHandlers,
    pending: boolean
): HTMLElement {
    const details = createElement("details", "dd-inventory-custom");
    const summary = createElement("summary", "dd-inventory-custom__toggle", "Add Custom Item");
    const form = createElement("form", "dd-inventory-custom__form");
    form.setAttribute("data-custom-inventory-form", "true");

    const nameLabel = createElement("label", "dd-sheet-screen__label", "Item name");
    const name = createElement("input", "dd-sheet-screen__input") as HTMLInputElement;
    name.type = "text";
    name.maxLength = 200;
    name.required = true;
    name.placeholder = "Item or material name";
    name.setAttribute("aria-label", "Custom item name");
    name.addEventListener("input", () => name.setCustomValidity(""));
    nameLabel.append(name);

    const quantityLabel = createElement("label", "dd-sheet-screen__label", "Quantity");
    const quantity = createElement("input", "dd-sheet-screen__input") as HTMLInputElement;
    quantity.type = "number";
    quantity.min = "1";
    quantity.step = "1";
    quantity.value = "1";
    quantity.required = true;
    quantity.setAttribute("aria-label", "Custom item quantity");
    quantity.addEventListener("input", () => quantity.setCustomValidity(""));
    quantityLabel.append(quantity);

    const submit = createElement("button", "dd-button dd-button--secondary", "Add to Inventory") as HTMLButtonElement;
    submit.type = "submit";
    submit.disabled = pending;
    form.append(nameLabel, quantityLabel, submit);
    form.addEventListener("submit", event => {
        event.preventDefault();
        const title = name.value.trim();
        const count = Number(quantity.value);
        name.setCustomValidity(title.length === 0 || title.length > 200
            ? "Enter an item name of at most 200 characters." : "");
        quantity.setCustomValidity(!Number.isSafeInteger(count) ||
            count < 1 || count > 2147483647
            ? "Enter a quantity from 1 to 2147483647." : "");
        if (pending || !name.reportValidity() || !quantity.reportValidity() ||
            title.length === 0 || !Number.isSafeInteger(count) ||
            count < 1 || count > 2147483647)
            return;
        handlers.addCustomInventoryItem(title, count);
    });
    details.append(summary, form);
    return details;
}

function renderCurrencyBalances(
    routine: CharacterRoutineUiState,
    editable: boolean,
    pending: boolean,
    handlers: RoutineCharacterHandlers
): HTMLElement {
    const section = createElement("section", "dd-inventory-currency");
    section.append(createElement("h3", "dd-inventory-currency__title", "Currency"));
    const balances = routine.state?.currencyBalances ?? [];

    if (editable) {
        const form = createElement("form", "dd-inventory-currency__form");
        const keyLabel = createElement("label", "dd-sheet-screen__label", "Currency key");
        const key = createElement("input", "dd-sheet-screen__input");
        key.type = "text";
        key.maxLength = 160;
        key.placeholder = "Currency denomination";
        key.addEventListener("input", () => key.setCustomValidity(""));
        keyLabel.append(key);

        const amountLabel = createElement("label", "dd-sheet-screen__label", "Amount");
        const amount = createElement("input", "dd-sheet-screen__input");
        amount.type = "number";
        amount.step = "1";
        amount.min = String(Number.MIN_SAFE_INTEGER);
        amount.max = String(Number.MAX_SAFE_INTEGER);
        amount.inputMode = "numeric";
        amount.value = "0";
        key.required = true;
        amount.required = true;
        amount.addEventListener("input", () => amount.setCustomValidity(""));
        amountLabel.append(amount);

        const save = createElement("button", "dd-button dd-button--secondary", "Set Currency");
        save.type = "submit";
        save.disabled = pending;
        form.append(keyLabel, amountLabel, save);
        form.addEventListener("submit", event => {
            event.preventDefault();
            if (pending) return;
            const normalizedKey = key.value.trim();
            const parsed = parseCurrencyAmount(amount.value);
            if (normalizedKey.length === 0) {
                key.setCustomValidity("Currency key is required.");
                key.reportValidity();
                return;
            }
            key.setCustomValidity("");
            if (parsed === null) {
                amount.setCustomValidity("Amount must be a safe whole number.");
                amount.reportValidity();
                return;
            }
            amount.setCustomValidity("");
            handlers.setCurrencyBalance(normalizedKey, parsed);
        });
        section.append(form);
    }

    if (balances.length === 0) {
        section.append(createElement("p", "dd-routine-empty", "No currency balances recorded."));
        return section;
    }

    const list = createElement("div", "dd-inventory-currency__list");
    for (const balance of balances) {
        const row = createElement("div", "dd-inventory-currency__row");
        row.setAttribute("data-currency-key", balance.currencyKey);
        row.append(
            createElement("strong", "dd-inventory-currency__key", balance.currencyKey),
            createElement("span", "dd-inventory-currency__amount", String(balance.amount)));

        if (editable) {
            const input = createElement("input", "dd-sheet-screen__input");
            input.type = "number";
            input.step = "1";
            input.min = String(Number.MIN_SAFE_INTEGER);
            input.max = String(Number.MAX_SAFE_INTEGER);
            input.value = String(balance.amount);
            input.disabled = pending;
            input.setAttribute("aria-label", `${balance.currencyKey} amount`);
            input.addEventListener("input", () => input.setCustomValidity(""));
            const save = createButton(
                routine.mutation?.kind === "currency-update"
                    && routine.mutation.entryId === balance.currencyKey
                    ? "Saving…"
                    : "Save",
                "dd-button dd-button--secondary",
                () => {
                    const parsed = parseCurrencyAmount(input.value);
                    if (parsed === null) {
                        input.setCustomValidity("Amount must be a safe whole number.");
                        input.reportValidity();
                        return;
                    }
                    input.setCustomValidity("");
                    handlers.setCurrencyBalance(balance.currencyKey, parsed);
                },
                pending);
            const remove = createButton(
                routine.mutation?.kind === "currency-delete"
                    && routine.mutation.entryId === balance.currencyKey
                    ? "Removing…"
                    : "Remove",
                "dd-button dd-button--ghost",
                () => handlers.removeCurrencyBalance(balance.currencyKey),
                pending);
            row.append(input, save, remove);
        }
        list.append(row);
    }
    section.append(list);
    return section;
}

function parseCurrencyAmount(value: string): number | null {
    const normalized = value.trim();
    if (!/^-?\d+$/.test(normalized)) return null;
    const parsed = Number(normalized);
    return Number.isSafeInteger(parsed) ? parsed : null;
}

function renderOccurrenceStateSummary(
    occurrence: CharacterInventoryItemOccurrenceResponse,
    routine: CharacterRoutineUiState
): HTMLElement {
    const summary = createElement("p", "dd-routine-meta");
    summary.setAttribute("data-inventory-state-summary", occurrence.id);
    const parts = [
        `Qty ${occurrence.quantity}`,
        occurrence.isCarried ? "Carried" : "Not carried",
        occurrence.isEquipped ? "Equipped" : null,
        occurrence.isAttuned ? "Attuned" : null
    ].filter((value): value is string => value !== null);
    if (occurrence.containerOccurrenceId !== null) {
        parts.push(`In ${inventoryOccurrenceLabel(routine, occurrence.containerOccurrenceId)}`);
    }
    summary.textContent = parts.join(" • ");
    return summary;
}

function renderOccurrenceStateEditor(
    occurrence: CharacterInventoryItemOccurrenceResponse,
    routine: CharacterRoutineUiState,
    pending: boolean,
    handlers: RoutineCharacterHandlers,
    metadata: ReturnType<typeof findItemOccurrenceMechanics>,
    mechanics: InventoryMechanicsView | undefined,
    wearerSizeIndex: number | undefined
): HTMLElement {
    const details = createElement("details", "dd-inventory-item__state-details");
    details.setAttribute("data-inventory-state-editor", occurrence.id);
    details.append(createElement("summary", "dd-inventory-item__state-toggle", "Item state"));

    const editor = createElement("div", "dd-inventory-item__state-editor");
    const quantityLabel = createElement("label", "dd-sheet-screen__label", "Quantity");
    const quantity = createElement("input", "dd-sheet-screen__input");
    quantity.type = "number";
    quantity.step = "1";
    quantity.min = "1";
    quantity.max = "2147483647";
    quantity.inputMode = "numeric";
    quantity.value = String(occurrence.quantity);
    quantity.addEventListener("input", () => quantity.setCustomValidity(""));
    quantityLabel.append(quantity);
    editor.append(quantityLabel);

    const carried = stateCheckbox("Carried", occurrence.isCarried);
    const equipped = stateCheckbox("Equipped", occurrence.isEquipped);
    const attuned = stateCheckbox("Attuned", occurrence.isAttuned);
    // Pending mutation controls remain visible but cannot submit competing changes.
    quantity.disabled = pending;
    for (const check of [carried, equipped, attuned]) check.input.disabled = pending;
    editor.append(carried.label, equipped.label, attuned.label);
    for (const check of [carried, equipped, attuned])
        check.input.addEventListener("change", () => quantity.setCustomValidity(""));

    const armor = isArmorItem(occurrence, metadata);
    const shield = isShieldItem(occurrence, metadata);
    const shieldUsable = stateCheckbox("Ordinary, unmodified shield usable by this character", occurrence.shieldUsableOrdinaryUnmodified === true);
    shieldUsable.input.disabled = pending;
    if (shield) editor.append(shieldUsable.label);
    const manufacturedSize = createElement("select", "dd-sheet-screen__input");
    manufacturedSize.disabled = pending;
    const currentArmorSize = armorSizeIndex(occurrence, metadata);
    if (armor) {
        const label = createElement("label", "dd-sheet-screen__label", "Manufactured size");
        const sizes = new Set(namedSizes.map((_, index) => index - 4));
        if (wearerSizeIndex !== undefined) {
            for (const size of [wearerSizeIndex - 1, wearerSizeIndex, wearerSizeIndex + 1])
                if (size >= -2147483648 && size <= 2147483647) sizes.add(size);
        }
        if (currentArmorSize !== null) sizes.add(currentArmorSize);
        const placeholder = createElement("option", undefined, "Select size");
        placeholder.value = "";
        manufacturedSize.append(placeholder);
        for (const size of [...sizes].sort((a, b) => a - b)) {
            const option = createElement("option", undefined, sizeLabel(size));
            option.value = String(size);
            manufacturedSize.append(option);
        }
        manufacturedSize.value = String(currentArmorSize ?? "");
        manufacturedSize.addEventListener("change", () => manufacturedSize.setCustomValidity(""));
        label.append(manufacturedSize);
        editor.append(label, createElement("p", "dd-inventory-caption",
            wearerSizeIndex === undefined ? "Resolve the character's size before equipping armor." :
                "Wearer size is " + sizeLabel(wearerSizeIndex) + ". Armor may be one category smaller or larger."));
    }

    const containerLabel = createElement("label", "dd-sheet-screen__label", "Container");
    const container = createElement("select", "dd-sheet-screen__input");
    const none = createElement("option");
    none.value = "";
    none.textContent = "None";
    container.append(none);
    const occurrences = routine.state?.inventoryItemOccurrences ?? [];
    for (const candidate of occurrences) {
        if (candidate.id === occurrence.id || isDescendant(candidate, occurrence.id, occurrences)) continue;
        const option = createElement("option");
        option.value = candidate.id;
        option.textContent = inventoryOccurrenceLabel(routine, candidate.id);
        if (candidate.id === occurrence.containerOccurrenceId) {
            option.selected = true;
        }
        container.append(option);
    }
    container.value = occurrence.containerOccurrenceId ?? "";
    container.disabled = pending;
    containerLabel.append(container);
    editor.append(containerLabel);
    const validatedControls = [quantity, carried.input, equipped.input, attuned.input,
        manufacturedSize, shieldUsable.input, container];
    const clearValidation = () => validatedControls.forEach(control => control.setCustomValidity(""));
    for (const control of validatedControls) {
        control.addEventListener("input", clearValidation);
        control.addEventListener("change", clearValidation);
    }

    const save = createButton(
        routine.mutation?.kind === "inventory-update"
            && routine.mutation.entryId === occurrence.id
            ? "Saving…"
            : "Save item state",
        "dd-button dd-button--secondary",
        () => {
            clearValidation();
            const parsed = parseInventoryQuantity(quantity.value);
            if (parsed === null) {
                quantity.setCustomValidity("Quantity must be a whole number from 1 through 2147483647.");
                quantity.reportValidity();
                return;
            }
            // Existing unresolved/manual entries remain editable and can be
            // repaired; never create an ambiguous equipped or attuned stack.
            const equippedNow = equipped.input.checked;
            const attunedNow = attuned.input.checked;
            const armorSize = armor && manufacturedSize.value.trim().length > 0 ? Number(manufacturedSize.value) : null;
            const equipError = equippedNow ? equipmentStateError({
                ...occurrence, isAttuned: attunedNow,
                armorManufacturedSizeIndex: armorSize,
                shieldUsableOrdinaryUnmodified: shieldUsable.input.checked
            }, mechanics, wearerSizeIndex, armor, shield) : "";
            let invalid = "";
            let invalidControl: HTMLInputElement | HTMLSelectElement = quantity;
            if (armorSize !== null && parsed !== 1) {
                invalid = "Declare manufactured size on an individual armor occurrence.";
            } else if (equippedNow && armor && armorSize === null) {
                invalid = "Select the manufactured size before equipping.";
                invalidControl = manufacturedSize;
            } else if (equipError) {
                invalid = equipError;
                invalidControl = armor && equipError.startsWith("Armor must be within") ? manufacturedSize
                    : shield && shieldUsable.input.checked === false ? shieldUsable.input : equipped.input;
            } else if ((equippedNow || attunedNow) && parsed !== 1) {
                invalid = "Equipped or attuned items must be individual occurrences.";
            } else if (equippedNow && (!carried.input.checked || container.value.length !== 0)) {
                invalid = "Equipped items must be carried outside a container.";
                invalidControl = !carried.input.checked ? carried.input : container;
            } else if (attunedNow && !occurrence.isAttuned &&
                itemFact(metadata, "requires-attunement")?.toLowerCase() === "no") {
                invalid = "This item does not require attunement.";
                invalidControl = attuned.input;
            }
            if (invalid) {
                invalidControl.setCustomValidity(invalid);
                invalidControl.reportValidity();
                return;
            }
            const input: CharacterInventoryItemOccurrenceStateInput = {
                quantity: parsed,
                isCarried: carried.input.checked,
                isEquipped: equipped.input.checked,
                isAttuned: attuned.input.checked,
                containerOccurrenceId: container.value.length === 0 ? null : container.value,
                armorManufacturedSizeIndex: armorSize,
                ...(shield && parsed === 1 ? { shieldUsableOrdinaryUnmodified: shieldUsable.input.checked } : {})
            };
            handlers.updateInventoryItem(occurrence.id, input);
        },
        pending);
    editor.append(save);
    details.append(editor);
    return details;
}

// Exclude descendants from the container picker; the domain remains the
// authority for cycle rejection and all other persistence constraints.
function isDescendant(candidate: CharacterInventoryItemOccurrenceResponse, ancestor: string,
    occurrences: readonly CharacterInventoryItemOccurrenceResponse[]): boolean {
    const seen = new Set<string>();
    let current = candidate.containerOccurrenceId;
    while (current != null && !seen.has(current)) {
        if (current === ancestor) return true;
        seen.add(current);
        current = occurrences.find(item => item.id === current)?.containerOccurrenceId ?? null;
    }
    return false;
}

function stateCheckbox(
    labelText: string,
    checked: boolean
): { label: HTMLLabelElement; input: HTMLInputElement } {
    const label = createElement("label", "dd-inventory-item__state-check");
    const input = createElement("input");
    input.type = "checkbox";
    input.checked = checked;
    label.append(input, createElement("span", undefined, labelText));
    return { label, input };
}

function inventoryOccurrenceLabel(
    routine: CharacterRoutineUiState,
    occurrenceId: string
): string {
    const occurrences = routine.state?.inventoryItemOccurrences ?? [];
    const occurrence = occurrences.find(value => value.id === occurrenceId);
    if (occurrence === undefined) return "Unavailable container";
    const reference = routine.references[occurrenceId];
    const base = occurrence.ruleConceptKey === null
        ? (occurrence.customName ?? "Unnamed custom item")
        : reference?.status === "resolved"
            ? toRuleReferenceDisplay(reference).value
            : occurrence.ruleConceptKey;
    const matching = occurrences.filter(value =>
        occurrence.ruleConceptKey === null
            ? value.ruleConceptKey === null && value.customName === occurrence.customName
            : value.ruleConceptKey === occurrence.ruleConceptKey);
    if (matching.length <= 1) return base;
    const index = matching.findIndex(value => value.id === occurrenceId);
    return index < 0 ? base : `${base} #${index + 1}`;
}

function parseInventoryQuantity(value: string): number | null {
    const normalized = value.trim();
    if (!/^\d+$/.test(normalized)) return null;
    const parsed = Number(normalized);
    return Number.isSafeInteger(parsed) && parsed >= 1 && parsed <= 2147483647
        ? parsed
        : null;
}

function appendInventoryMechanicsPresentation(
    target: HTMLElement,
    mechanics: InventoryMechanicsView | undefined
): void {
    const rendered = renderInventoryMechanics(mechanics);
    if (rendered !== null) {
        const details = createElement("details", "dd-inventory-supplemental");
        details.append(createElement("summary", undefined, "Inventory mechanics"), rendered);
        target.append(details);
    }
}

function renderInventoryChooser(
    routine: CharacterRoutineUiState,
    handlers: RoutineCharacterHandlers
): HTMLElement {
    const chooser = routine.inventoryChooser;
    const section = createElement("section", "dd-rule-chooser dd-inventory-chooser");
    if (chooser.kind !== "open") return section;

    const heading = createElement("h3", "dd-rule-chooser__title", "Add Inventory Item");
    const search = createElement("form", "dd-rule-chooser__search");
    const input = createElement("input", "dd-rule-chooser__input");
    input.type = "search";
    input.value = chooser.query;
    input.placeholder = "Search available items";
    input.setAttribute("aria-label", "Search available items");
    const submit = createElement("button", "dd-button dd-button--secondary", "Search");
    submit.type = "submit";
    const close = createButton("Close", "dd-button dd-button--ghost", handlers.closeInventoryChooser);
    search.append(input, submit, close);
    search.addEventListener("submit", event => {
        event.preventDefault();
        handlers.searchInventory(input.value);
    });
    section.append(heading, search);

    if (chooser.status === "idle" || chooser.status === "loading") {
        section.append(createInlineState("Loading available items…", "loading"));
        return section;
    }
    if (chooser.status === "error") {
        section.append(createInlineState(chooser.message ?? "Item search failed.", "error"));
        return section;
    }
    if (chooser.results.length === 0) {
        section.append(createElement("p", "dd-routine-empty", "No items match this search."));
        return section;
    }

    const results = createElement("div", "dd-rule-chooser__results");
    for (const rule of chooser.results) {
        const result = createElement("article", "dd-rule-result");
        const add = createButton("Add", "dd-button dd-button--primary",
            () => handlers.addInventoryItem(rule.id), routine.mutation !== null);
        add.setAttribute("aria-label", "Add " + rule.name);
        result.append(createElement("strong", undefined, rule.name), add);
        results.append(result);
    }
    section.append(results);
    return section;
}

