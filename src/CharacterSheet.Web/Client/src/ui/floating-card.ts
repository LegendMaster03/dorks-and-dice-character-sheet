/**
 * Character Sheet floating cards. One native top-layer surface owns positioning,
 * light dismissal, Escape, focus state, and visual tokens. Consumers supply content.
 * Details disclosures can retain their native inline behavior on narrow layouts.
 */
import { createButton } from "./components.js";

let sequence = 0;
interface CardState {
    trigger?: HTMLElement;
    label: string;
}
const states = new WeakMap<HTMLElement, CardState>();

function resetPosition(panel: HTMLElement): void {
    panel.setAttribute("data-floating-positioned", "false");
}

function position(panel: HTMLElement, trigger: HTMLElement): void {
    if (!panel.matches(":popover-open")) return;
    const rect = trigger.getBoundingClientRect();
    const viewportWidth = document.documentElement.clientWidth;
    const viewportHeight = document.documentElement.clientHeight;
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
    const state: CardState = { label };
    states.set(panel, state);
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
        state.trigger?.setAttribute("aria-expanded", String(open));
        if (open && state.trigger) position(panel, state.trigger);
    });
}

function associate(panel: HTMLElement, trigger: HTMLElement): void {
    const state = states.get(panel);
    if (!state) return;
    if (state.trigger !== trigger) state.trigger?.setAttribute("aria-expanded", "false");
    state.trigger = trigger;
    trigger.setAttribute("aria-controls", panel.id);
    trigger.setAttribute("aria-expanded", String(typeof panel.matches === "function" && panel.matches(":popover-open")));
    trigger.setAttribute("aria-haspopup", "true");
}

/** Static content uses the browser's native declarative invoker. */
export function bindFloatingCard(trigger: HTMLButtonElement, panel: HTMLElement): void {
    associate(panel, trigger);
    trigger.setAttribute("popovertarget", panel.id);
}

/** Dynamic content (such as a contextual roll) uses the same surface. */
export function showFloatingCard(panel: HTMLElement, trigger: HTMLElement): void {
    associate(panel, trigger);
    if (typeof panel.showPopover !== "function") return;
    resetPosition(panel);
    if (!panel.matches(":popover-open")) {
        // The invoker also establishes native nested-popover ancestry.
        panel.showPopover({ source: trigger });
    }
    trigger.setAttribute("aria-expanded", "true");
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

export function closeFloatingCards(root: HTMLElement): void {
    root.querySelectorAll?.<HTMLElement>(".dd-floating-card[popover]:popover-open")
        .forEach(panel => panel.hidePopover());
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
    details.addEventListener("toggle", event => {
        if (event.target !== details) return;
        const floating = always || getComputedStyle(details).getPropertyValue("--dd-floating-disclosure").trim() === "1";
        if (disclosure.open && floating) {
            panel.setAttribute("popover", "auto");
            showFloatingCard(panel, summary);
        } else {
            if (panel.matches(":popover-open")) panel.hidePopover();
            panel.removeAttribute("popover");
        }
    });
    panel.addEventListener("toggle", () => {
        if (panel.hasAttribute("popover") && !panel.matches(":popover-open") && disclosure.open) {
            disclosure.open = false;
        }
    });
}
