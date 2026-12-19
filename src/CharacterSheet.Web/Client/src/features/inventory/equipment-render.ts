import { closeFloatingCards } from "../../ui/floating-card.js";
import { createElement } from "../../ui/components.js";

const calculationRegions = [
    ".dd-sheet__top-row", ".dd-sheet__stage", ".dd-sheet__skills", ".dd-training-tabs"
];
const focusableEquipmentControl = ".dd-inventory-equip-toggle, .dd-inventory-row__name";
const statusSelector = "[data-equipment-save-status]";

export function markEquipmentSaving(shell: HTMLElement): void {
    shell.setAttribute("data-equipment-update", "saving");
    const panel = shell.querySelector<HTMLElement>('[data-sheet-section="inventory"]');
    if (panel) panel.setAttribute("aria-busy", "true");
    const stats = calculationRegions.flatMap(selector =>
        Array.from(shell.querySelectorAll<HTMLElement>(selector)));
    const activePanel = shell.querySelector<HTMLElement>('[data-sheet-section="actions"], [data-sheet-section="spells"]');
    if (activePanel) stats.push(activePanel);
    for (const element of stats) {
        if (element.inert) continue;
        element.inert = true;
        element.setAttribute("data-equipment-pending-inert", "");
    }
    if (!shell.querySelector(statusSelector)) {
        const status = createElement("span", "dd-equipment-save-status", "Updating equipment and stats…");
        status.setAttribute("data-equipment-save-status", "");
        status.setAttribute("role", "status");
        shell.querySelector(".dd-sheet-mode-bar")?.append(status);
    }
}

function replaceRegion(current: ParentNode, next: ParentNode, selector: string,
    host: HTMLElement, before: Element | null = null): void {
    const previous = current.querySelector<HTMLElement>(selector);
    const replacement = next.querySelector<HTMLElement>(selector);
    if (previous && replacement) {
        if (previous.matches(":popover-open")) previous.hidePopover();
        closeFloatingCards(previous);
        previous.replaceWith(replacement);
    } else if (previous) {
        previous.remove();
    } else if (replacement) {
        host.insertBefore(replacement, before);
    }
}

export function equipmentFocusSelector(current: HTMLElement, focused: Element | null): string | undefined {
    if (!focused || !current.contains(focused)) return undefined;
    const occurrence = focused.closest<HTMLElement>("[data-inventory-occurrence-id]")?.dataset.inventoryOccurrenceId;
    if (occurrence && focused.matches(focusableEquipmentControl))
        return '[data-inventory-occurrence-id="' + CSS.escape(occurrence) + '"] ' +
            (focused.matches(".dd-inventory-equip-toggle") ? ".dd-inventory-equip-toggle" : ".dd-inventory-row__name");
    if (focused.matches("[data-inventory-search]")) return "[data-inventory-search]";
    if (focused.matches("[data-inventory-manage]")) return "[data-inventory-manage]";
    const filter = focused.getAttribute("data-inventory-filter-option");
    const tab = focused.getAttribute("data-sheet-section-tab");
    if (filter) return '[data-inventory-filter-option="' + CSS.escape(filter) + '"]';
    if (tab) return '[data-sheet-section-tab="' + CSS.escape(tab) + '"]';
    if (focused.matches("[data-sheet-scroll]")) return "[data-sheet-scroll]";
    return undefined;
}

/** Patch the data-driven panels while retaining the mounted sheet, header,
 * navigation, active tab panel, and its scrolling element. Freshly rendered
 * controls move with their original listeners and scoped popovers. */
export function commitEquipmentRegions(current: HTMLElement, next: HTMLElement,
    characterId: string): boolean {
    const currentLayout = current.querySelector<HTMLElement>(".dd-playtest-layout");
    const nextLayout = next.querySelector<HTMLElement>(".dd-playtest-layout");
    const currentDashboard = currentLayout?.querySelector<HTMLElement>(".dd-sheet__dashboard");
    const nextDashboard = nextLayout?.querySelector<HTMLElement>(".dd-sheet__dashboard");
    const priorScroll = current.querySelector<HTMLElement>("[data-sheet-scroll]");
    const nextScroll = next.querySelector<HTMLElement>("[data-sheet-scroll]");
    if (!currentLayout || !nextLayout || !currentDashboard || !nextDashboard ||
        !priorScroll || !nextScroll ||
        priorScroll.dataset.sheetScrollCharacter !== characterId ||
        nextScroll.dataset.sheetScrollCharacter !== characterId ||
        priorScroll.dataset.sheetScroll !== nextScroll.dataset.sheetScroll ||
        current.dataset.sheetMode !== "view" || next.dataset.sheetMode !== "view" ||
        current.dataset.guidedBuilderOpen !== "false" || next.dataset.guidedBuilderOpen !== "false" ||
        current.querySelector("[data-harvesting-crafting-overlay]") || next.querySelector("[data-harvesting-crafting-overlay]"))
        return false;

    const panel = priorScroll.parentElement;
    const freshPanel = nextScroll.parentElement;
    if (!panel || !freshPanel) return false;
    const oldHeader = panel.querySelector(".dd-primary-content__header");
    const newHeader = freshPanel.querySelector(".dd-primary-content__header");
    const oldNav = panel.parentElement?.querySelector("nav.dd-primary-nav");
    const newNav = freshPanel.parentElement?.querySelector("nav.dd-primary-nav");
    const currentBody = currentLayout.parentElement;
    const nextBody = nextLayout.parentElement;
    if (!currentBody || !nextBody || !oldHeader || !newHeader || !oldNav || !newNav) return false;

    closeFloatingCards(panel);
    oldHeader.replaceWith(newHeader);
    priorScroll.replaceChildren(...nextScroll.childNodes);
    priorScroll.dataset.sheetScrollReady = nextScroll.dataset.sheetScrollReady;
    const oldTabs = Array.from(oldNav.querySelectorAll<HTMLElement>("[data-sheet-section-tab]"));
    const newTabs = Array.from(newNav.querySelectorAll<HTMLElement>("[data-sheet-section-tab]"));
    if (oldTabs.length === newTabs.length && oldTabs.every((tab, index) =>
        tab.dataset.sheetSectionTab === newTabs[index].dataset.sheetSectionTab)) {
        for (const [index, tab] of oldTabs.entries()) {
            const summary = tab.querySelector("[data-sheet-section-summary]");
            const text = newTabs[index].querySelector("[data-sheet-section-summary]")?.textContent;
            if (summary && summary.textContent !== text) summary.textContent = text ?? "";
        }
    } else {
        oldNav.replaceWith(newNav);
    }

    replaceRegion(currentLayout, nextLayout, ".dd-sheet__top-row", currentLayout, currentDashboard);
    for (const selector of calculationRegions.slice(1))
        replaceRegion(currentDashboard, nextDashboard, selector, currentDashboard);
    // Contextual checks and stat explanations each share a single panel across
    // their controls. Move those panels along with their newly bound triggers.
    replaceRegion(currentLayout, nextLayout, ".dd-stat-help-panel", currentLayout);
    replaceRegion(current, next, ".dd-contextual-check-popover", current);
    replaceRegion(current, next, "[data-mechanics-projection-status]", current, currentBody);

    for (const child of Array.from(currentBody.children))
        if (child !== currentLayout) child.remove();
    currentBody.prepend(...Array.from(nextBody.children).filter(child => child !== nextLayout));
    for (const element of current.querySelectorAll<HTMLElement>("[data-equipment-pending-inert]")) {
        element.inert = false;
        element.removeAttribute("data-equipment-pending-inert");
    }
    current.removeAttribute("data-equipment-update");
    current.querySelector(statusSelector)?.remove();
    panel.removeAttribute("aria-busy");
    return true;
}
