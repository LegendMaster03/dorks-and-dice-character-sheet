import { CHARACTER_ABILITY_KEYS } from "../../builder-api.js";
import { createElement } from "../../ui/components.js";

export interface EarnedFeatChoices {
    revision: number;
    opportunities: { id: string; characterLevel: number }[];
    feats: { id: string; name: string; description: string; abilityAllocation: boolean;
        trainingChoiceCount?: number; mechanicsMode?: string }[];
    trainingOptions?: { id: string; name: string; kind: string }[];
}

export interface EarnedFeatHandlers {
    load(): Promise<EarnedFeatChoices>;
    commit(revision: number, opportunityId: string, featId: string, allocation?: string, training?: string): Promise<void>;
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
            const training = createElement("fieldset", "dd-rule-chooser__results dd-earned-feat-training");
            training.append(createElement("legend", "dd-routine-meta", "Choose three different training options"));
            const trainingPicks = Array.from({ length: 3 }, (_, i) => {
                const pick = createElement("select", "dd-rule-chooser__input");
                pick.setAttribute("aria-label", `Training choice ${i + 1}`);
                const prompt = createElement("option", "", "Choose Skill or Competency");
                prompt.value = "";
                pick.append(prompt);
                for (const option of view.trainingOptions ?? []) {
                    const choice = createElement("option", "", option.name + (option.kind === "skill"
                        ? " (Skill proficiency)" : " (+1 Competency rank)"));
                    choice.value = option.id;
                    pick.append(choice);
                }
                training.append(pick);
                return pick;
            });
            const description = createElement("p", "dd-routine-meta");
            const status = createElement("p", "dd-routine-meta");
            status.setAttribute("role", "status");
            const save = createElement("button", "dd-button dd-button--primary", "Use feat choice");
            save.type = "submit";
            const sync = () => {
                const option = view.feats.find(f => f.id === feat.value);
                const manual = option?.mechanicsMode === "tabletop" ? " Resolve this at the table." : "";
                description.textContent = (option?.description ?? "") + manual;
                allocation.hidden = !option?.abilityAllocation;
                training.hidden = option?.trainingChoiceCount !== 3;
            };
            feat.addEventListener("change", sync);
            sync();
            form.append(slot, feat, allocation, training, save);
            body.append(form, description, status);
            form.addEventListener("submit", async event => {
                event.preventDefault();
                if (save.disabled) return;
                const chosenTraining = training.hidden ? [] : trainingPicks.map(pick => pick.value);
                if (!training.hidden && (chosenTraining.some(value => !value) ||
                    new Set(chosenTraining).size !== trainingPicks.length)) {
                    status.textContent = "Choose three different Skills or Competencies.";
                    return;
                }
                save.disabled = true;
                status.textContent = "Saving feat…";
                try {
                    await handlers.commit(view.revision, slot.value, feat.value, allocation.hidden ? undefined : allocation.value,
                        training.hidden ? undefined : chosenTraining.join(","));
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
