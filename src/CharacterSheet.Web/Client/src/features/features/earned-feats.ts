import { CHARACTER_ABILITY_KEYS } from "../../builder-api.js";
import { createElement } from "../../ui/components.js";

export interface EarnedFeatChoices {
    revision: number;
    opportunities: { id: string; characterLevel: number }[];
    feats: { id: string; name: string; description: string; abilityAllocation: boolean }[];
}

export interface EarnedFeatHandlers {
    load(): Promise<EarnedFeatChoices>;
    commit(revision: number, opportunityId: string, featId: string, allocation?: string): Promise<void>;
}

export function renderEarnedFeatChooser(handlers: EarnedFeatHandlers, open = false): HTMLElement {
    const details = createElement("details", "dd-rule-chooser dd-earned-feats");
    details.append(createElement("summary", "dd-rule-chooser__title", "Earned general feats"));
    const body = createElement("div", "dd-rule-chooser__results");
    details.append(body);
    let loaded = false;
    details.addEventListener("toggle", async () => {
        if (!details.open || loaded) return;
        loaded = true;
        body.setAttribute("aria-busy", "true");
        body.textContent = "Checking earned choices…";
        try {
            const view = await handlers.load();
            body.textContent = "";
            if (view.opportunities.length === 0) {
                body.textContent = "No unspent general feat choices.";
                return;
            }
            if (view.feats.length === 0) {
                body.textContent = "No native general feats are available in this ruleset.";
                return;
            }
            const form = createElement("form", "dd-rule-chooser__search");
            const slot = createElement("select", "dd-rule-chooser__input");
            slot.setAttribute("aria-label", "Earned character level");
            for (const entry of view.opportunities) {
                const option = createElement("option", "", `Character level ${entry.characterLevel}`);
                option.value = entry.id;
                slot.append(option);
            }
            const feat = createElement("select", "dd-rule-chooser__input");
            feat.setAttribute("aria-label", "General feat");
            for (const entry of view.feats) {
                const option = createElement("option", "", entry.name);
                option.value = entry.id;
                feat.append(option);
            }
            const allocation = createElement("select", "dd-rule-chooser__input");
            allocation.setAttribute("aria-label", "Ability score improvement");
            const label = (k: string) => k[0].toUpperCase() + k.slice(1);
            for (const [i, a] of CHARACTER_ABILITY_KEYS.entries()) {
                const one = createElement("option", "", `+2 ${label(a)}`);
                one.value = `${a},${a}`;
                allocation.append(one);
                for (const b of CHARACTER_ABILITY_KEYS.slice(i + 1)) {
                    const two = createElement("option", "", `+1 ${label(a)}, +1 ${label(b)}`);
                    two.value = `${a},${b}`;
                    allocation.append(two);
                }
            }
            const description = createElement("p", "dd-routine-meta");
            const status = createElement("p", "dd-routine-meta");
            status.setAttribute("role", "status");
            const save = createElement("button", "dd-button dd-button--primary", "Use feat choice");
            save.type = "submit";
            const sync = () => {
                const option = view.feats.find(f => f.id === feat.value);
                description.textContent = option?.description ?? "";
                allocation.hidden = !option?.abilityAllocation;
            };
            feat.addEventListener("change", sync);
            sync();
            form.append(slot, feat, allocation, save);
            body.append(form, description, status);
            form.addEventListener("submit", async event => {
                event.preventDefault();
                if (save.disabled) return;
                save.disabled = true;
                status.textContent = "Saving feat…";
                try {
                    await handlers.commit(view.revision, slot.value, feat.value, allocation.hidden ? undefined : allocation.value);
                    status.textContent = "Feat saved.";
                } catch (error) {
                    status.textContent = error instanceof Error ? error.message : "The feat could not be saved.";
                    loaded = false;
                    save.disabled = false;
                }
            });
        } catch (error) {
            body.textContent = error instanceof Error ? error.message : "Earned feat choices are unavailable.";
            loaded = false;
        } finally {
            body.removeAttribute("aria-busy");
        }
    });
    if (open) details.open = true;
    return details;
}
