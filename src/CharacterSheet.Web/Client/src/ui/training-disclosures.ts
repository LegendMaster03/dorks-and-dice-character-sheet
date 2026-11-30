/**
 * A single group of top-level native training disclosures spans both lanes.
 * Document delegation is installed once, survives sheet rerenders and never
 * captures a stale sheet or editor. Nested family details keep native behavior.
 */
const installed = new WeakSet<Document>();
const openSelector = '.dd-sheet details[name="dd-training-detail"][open]';

export function installTrainingDisclosureDismissal(doc: Document): void {
    if (typeof doc.addEventListener !== "function" || installed.has(doc)) return;
    installed.add(doc);
    doc.addEventListener("pointerdown", event => {
        const target = event.target;
        if (!(target instanceof Node)) return;
        for (const panel of doc.querySelectorAll<HTMLDetailsElement>(openSelector)) {
            if (!panel.contains(target)) panel.open = false;
        }
    }, true);
    doc.addEventListener("keydown", event => {
        if (event.key !== "Escape" || event.defaultPrevented) return;
        const target = event.target;
        if (target instanceof Element && target.closest('[role="dialog"]')) return;
        const panels = [...doc.querySelectorAll<HTMLDetailsElement>(openSelector)];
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
