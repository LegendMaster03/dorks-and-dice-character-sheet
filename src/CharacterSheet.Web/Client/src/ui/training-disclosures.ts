/**
 * A single group of top-level training disclosures spans both lanes.
 * Only inline/fallback disclosures need document dismissal. Native floating
 * cards use the browser top layer, including nested popover Escape ordering.
 * Delegation is installed once and never captures a stale sheet.
 */
const installed = new WeakSet<Document>();
const openSelector = '.dd-sheet details[name="dd-training-detail"][open]';

function inlineDisclosures(doc: Document): HTMLDetailsElement[] {
    return [...doc.querySelectorAll<HTMLDetailsElement>(openSelector)].filter(panel =>
        !panel.querySelector(":scope > .dd-floating-card[popover]:popover-open"));
}

export function installTrainingDisclosureDismissal(doc: Document): void {
    if (typeof doc.addEventListener !== "function" || installed.has(doc)) return;
    installed.add(doc);
    doc.addEventListener("pointerdown", event => {
        const target = event.target;
        if (!(target instanceof Node)) return;
        for (const panel of inlineDisclosures(doc)) {
            if (!panel.contains(target)) panel.open = false;
        }
    }, true);
    doc.addEventListener("keydown", event => {
        if (event.key !== "Escape" || event.defaultPrevented) return;
        const target = event.target;
        if (target instanceof Element && target.closest('[role="dialog"]')) return;
        // A nested or unrelated native card gets the first Escape. Do not
        // consume the browser's native close request for an inline disclosure.
        if (doc.querySelector(".dd-floating-card[popover]:popover-open")) return;
        const panels = inlineDisclosures(doc);
        if (panels.length === 0) return;
        for (const panel of panels) {
            panel.open = false;
            if (target instanceof Node && panel.contains(target)) {
                panel.querySelector("summary")?.focus();
            }
        }
        event.preventDefault();
    });
}
