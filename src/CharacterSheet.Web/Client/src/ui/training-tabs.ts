/** Both panels share a card while keeping the active choice through sheet rerenders. */
import { createButton, createElement } from "./components.js";
import { closeFloatingDisclosures } from "./floating-card.js";

type Tab = "training" | "competencies";
const storedTabs = new Map<string, Tab>();

export function renderTrainingTabs(characterId: string, training: HTMLElement, competencies: HTMLElement): HTMLElement {
    const card = createElement("aside", "dd-sheet__competencies dd-training-tabs");
    card.setAttribute("aria-label", "Training and competencies");
    const nav = createElement("div", "dd-primary-nav dd-training-tabs__nav");
    nav.setAttribute("role", "tablist");
    nav.setAttribute("aria-label", "Training and competencies");
    const panels = { training, competencies };
    const keys = ["training", "competencies"] as const;
    const buttons: HTMLButtonElement[] = [];
    const activate = (key: Tab, remember = true): void => {
        if (remember) storedTabs.set(characterId, key);
        keys.forEach((id, index) => {
            const selected = id === key;
            if (!selected && !panels[id].hidden) closeFloatingDisclosures(panels[id]);
            panels[id].hidden = !selected;
            buttons[index].className = "dd-primary-nav__button" + (selected ? " dd-primary-nav__button--active" : "");
            buttons[index].setAttribute("aria-selected", String(selected));
            buttons[index].tabIndex = selected ? 0 : -1;
        });
    };
    keys.forEach((key, index) => {
        const panel = panels[key];
        const button = createButton(key === "training" ? "Training" : "Competencies",
            "dd-primary-nav__button", () => activate(key)) as HTMLButtonElement;
        const tabId = "dd-training-tab-" + key;
        const panelId = "dd-training-panel-" + key;
        button.id = tabId;
        button.setAttribute("role", "tab");
        button.setAttribute("aria-controls", panelId);
        panel.id = panelId;
        panel.setAttribute("role", "tabpanel");
        panel.setAttribute("aria-labelledby", tabId);
        button.addEventListener("keydown", event => {
            const target = event.key === "Home" ? 0 : event.key === "End" ? 1
                : event.key === "ArrowLeft" || event.key === "ArrowRight" ? 1 - index : undefined;
            if (target === undefined) return;
            event.preventDefault();
            activate(keys[target]);
            buttons[target].focus();
        });
        buttons.push(button);
        nav.append(button);
    });
    card.append(nav, training, competencies);
    activate(storedTabs.get(characterId) ?? "training", false);
    return card;
}
