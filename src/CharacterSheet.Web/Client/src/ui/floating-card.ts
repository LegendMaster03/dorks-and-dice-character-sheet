/**
 * Character Sheet floating cards. One native top-layer surface owns positioning,
 * light dismissal, Escape, focus state, and visual tokens. Consumers supply content.
 * Details disclosures can retain their native inline behavior on narrow layouts.
 */
import { createButton } from "./components.js";

let sequence = 0;
interface CardState {
    trigger?: HTMLElement;
}
const states = new WeakMap<HTMLElement, CardState>();
const responsiveDisclosures = new WeakMap<HTMLElement, () => void>();
const installed = new WeakSet<Document>();
const openSelector = ".dd-floating-card[popover]:popover-open";

function syncTrigger(panel: HTMLElement, trigger: HTMLElement | undefined): void {
    // A native summary already exposes the state of its owning details.
    if (trigger && trigger.tagName !== "SUMMARY") {
        trigger.setAttribute("aria-expanded", String(panel.matches(":popover-open")));
    }
}

function installViewportSync(doc: Document): void {
    const view = doc.defaultView;
    if (!view || installed.has(doc)) return;
    installed.add(doc);
    // One listener per document; no captured panel or stale workspace.
    // Native top-layer cards are viewport-positioned; an inner sheet scroll
    // does not move them automatically. Follow visible invokers and dismiss
    // cards whose invokers have scrolled entirely outside the scrollport.
    doc.addEventListener("scroll", event => {
        const target = event.target;
        for (const panel of doc.querySelectorAll<HTMLElement>(openSelector)) {
            const trigger = states.get(panel)?.trigger;
            if (!trigger?.isConnected) continue;
            if (target !== doc && (!(target instanceof Element) || !target.contains(trigger))) continue;
            const rect = trigger.getBoundingClientRect();
            const scrollport = trigger.closest("[data-sheet-scroll]")?.getBoundingClientRect();
            if (scrollport && (rect.bottom <= scrollport.top || rect.top >= scrollport.bottom ||
                rect.right <= scrollport.left || rect.left >= scrollport.right)) {
                panel.hidePopover();
                continue;
            }
            position(panel, trigger);
        }
    }, { capture: true, passive: true });
    view.addEventListener("resize", () => {
        for (const details of doc.querySelectorAll<HTMLElement>("details[data-floating-disclosure][open]")) {
            responsiveDisclosures.get(details)?.();
        }
        for (const panel of doc.querySelectorAll<HTMLElement>(openSelector)) {
            const trigger = states.get(panel)?.trigger;
            if (trigger?.isConnected) position(panel, trigger);
        }
    });
}

function resetPosition(panel: HTMLElement): void {
    panel.setAttribute("data-floating-positioned", "false");
}

function position(panel: HTMLElement, trigger: HTMLElement): void {
    if (!panel.matches(":popover-open")) return;
    // Measure against the unconstrained centered surface, not the previous
    // anchor's remaining-height limit.
    resetPosition(panel);
    const rect = trigger.getBoundingClientRect();
    const viewportWidth = panel.ownerDocument.documentElement.clientWidth;
    const viewportHeight = panel.ownerDocument.documentElement.clientHeight;
    const left = Math.max(8, Math.min(rect.left, viewportWidth - panel.offsetWidth - 8));
    const top = Math.max(8, Math.min(
        rect.bottom + panel.offsetHeight + 8 <= viewportHeight
            ? rect.bottom + 4 : rect.top - panel.offsetHeight - 4,
        viewportHeight - panel.offsetHeight - 8));
    panel.style.setProperty("--dd-floating-left", left + "px");
    panel.style.setProperty("--dd-floating-top", top + "px");
    panel.style.setProperty("--dd-floating-height", panel.offsetHeight + "px");
    panel.setAttribute("data-floating-positioned", "true");
}

/** Prepare the shared card without prescribing content or a trigger. */
export function prepareFloatingCard(
    panel: HTMLElement, label: string, id?: string, native = true
): void {
    if (states.has(panel)) return;
    const state: CardState = {};
    states.set(panel, state);
    if (panel.ownerDocument) installViewportSync(panel.ownerDocument);
    panel.className += " dd-floating-card";
    panel.id = id ?? "dd-floating-card-" + ++sequence;
    panel.setAttribute("data-floating-card", "true");
    if (native) panel.setAttribute("popover", "auto");
    panel.setAttribute("role", "group");
    panel.setAttribute("aria-label", label);
    panel.addEventListener("beforetoggle", () => {
        // Synchronous fallback: no stale desktop coordinates on the first
        // frame after reopening, switching cards or changing the viewport.
        resetPosition(panel);
    });
    panel.addEventListener("toggle", () => {
        if (typeof panel.matches !== "function") return;
        const open = panel.matches(":popover-open");
        syncTrigger(panel, state.trigger);
        if (open && state.trigger) position(panel, state.trigger);
    });
}

function associate(panel: HTMLElement, trigger: HTMLElement): void {
    const state = states.get(panel);
    if (!state) return;
    if (state.trigger !== trigger && state.trigger?.tagName !== "SUMMARY")
        state.trigger?.setAttribute("aria-expanded", "false");
    state.trigger = trigger;
    trigger.setAttribute("aria-controls", panel.id);
    if (trigger.tagName !== "SUMMARY")
        trigger.setAttribute("aria-expanded", String(typeof panel.matches === "function" && panel.matches(":popover-open")));
}

/** Static content uses the browser's native declarative invoker. */
export function bindFloatingCard(trigger: HTMLButtonElement, panel: HTMLElement): void {
    associate(panel, trigger);
    trigger.setAttribute("popovertarget", panel.id);
}

/** Dynamic content (such as a contextual roll) uses the same surface. */
export function showFloatingCard(panel: HTMLElement, trigger: HTMLElement): void {
    if (typeof panel.showPopover !== "function" || !trigger.isConnected ||
        trigger.closest("[hidden], [inert]")) return;
    // Native source/ancestry is set when the popover opens, not when its
    // content is replaced. Reopen when moving between different invokers.
    if (panel.matches(":popover-open") && states.get(panel)?.trigger !== trigger)
        panel.hidePopover();
    associate(panel, trigger);
    resetPosition(panel);
    if (!panel.matches(":popover-open")) {
        panel.showPopover({ source: trigger });
    }
    syncTrigger(panel, trigger);
    position(panel, trigger);
}

export function toggleFloatingCard(panel: HTMLElement, trigger: HTMLElement): boolean {
    if (typeof panel.matches === "function" && panel.matches(":popover-open") &&
        states.get(panel)?.trigger === trigger) {
        panel.hidePopover();
        return false;
    }
    return true;
}

export function createFloatingCardClose(panel: HTMLElement): HTMLButtonElement {
    const close = createButton("Close", "dd-button dd-button--ghost dd-floating-card__close", () => {
        if (typeof panel.hidePopover === "function" && panel.matches(":popover-open")) {
            const trigger = states.get(panel)?.trigger;
            panel.hidePopover();
            trigger?.focus();
        }
    });
    close.setAttribute("popovertarget", panel.id);
    close.setAttribute("popovertargetaction", "hide");
    return close;
}

/** Restore an already associated card after a workspace mutation. */
export function restoreFloatingCard(panel: HTMLElement): void {
    const trigger = states.get(panel)?.trigger;
    if (trigger && !panel.closest("[hidden], [inert], details:not([open])"))
        showFloatingCard(panel, trigger);
}

export function closeFloatingCards(root: HTMLElement): void {
    root.querySelectorAll?.<HTMLElement>(openSelector).forEach(panel => {
        if (panel.matches?.(":popover-open") !== false) panel.hidePopover();
    });
}

/** Close cards before their owning group or filtered row becomes hidden. */
export function closeFloatingDisclosures(root: HTMLElement): void {
    closeFloatingCards(root);
    if (root.tagName === "DETAILS" && (responsiveDisclosures.has(root) ||
        root.getAttribute("name") === "dd-training-detail"))
        (root as HTMLDetailsElement).open = false;
    root.querySelectorAll?.<HTMLDetailsElement>("details[data-floating-disclosure][open], details[name=\"dd-training-detail\"][open]")
        .forEach(details => { details.open = false; });
}

/**
 * Preserve native details/summary semantics and the named training group.
 * Promote only top-level floating disclosures; nested members and narrow
 * training disclosures stay inline. Native top-layer dismissal synchronizes
 * the existing details state rather than introducing a second state store.
 */
export function attachFloatingDisclosure(details: HTMLElement, label: string, always = false): void {
    const disclosure = details as HTMLDetailsElement;
    const summary = details.children[0] as HTMLElement | undefined;
    const panel = details.children[1] as HTMLElement | undefined;
    if (!summary || !panel || typeof panel.showPopover !== "function") return;
    prepareFloatingCard(panel, label, undefined, false);
    details.setAttribute("data-floating-disclosure", "true");
    const close = createFloatingCardClose(panel);
    panel.append(close);
    const sync = (): void => {
        const floating = always || getComputedStyle(details).getPropertyValue("--dd-floating-disclosure").trim() === "1";
        if (disclosure.open && floating && !details.closest("[hidden], [inert]")) {
            if (!panel.hasAttribute("popover")) panel.setAttribute("popover", "auto");
            if (!panel.matches(":popover-open")) showFloatingCard(panel, summary);
        } else {
            // Removing the attribute first is intentional on an inline layout:
            // the resulting close event must not close the still-open details.
            panel.removeAttribute("popover");
        }
    };
    responsiveDisclosures.set(details, sync);
    details.addEventListener("toggle", event => {
        if (event.target === details) sync();
    });
    panel.addEventListener("toggle", () => {
        if (panel.hasAttribute("popover") && !panel.matches(":popover-open") && disclosure.open) {
            disclosure.open = false;
        }
    });
}
