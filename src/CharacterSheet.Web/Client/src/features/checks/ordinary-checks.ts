/**
 * Ordinary player checks use already-resolved native modifiers. Dice selection
 * is shared with the other Sheet workflows; this view never changes character
 * state or guesses an unresolved mechanic.
 */
import { D20_ROLL_MODES, formatD20Selection, rollD20, type D20RollMode } from "../../dice/roll-selection.js";
import { createButton, createElement } from "../../ui/components.js";
import type { CharacterMechanicsView, MechanicalScalar } from "../../ui/character-mechanics.js";

export interface OrdinaryCheckTarget {
    key: string;
    label: string;
    modifier: number;
    appliesTo: "ability-check" | "saving-throw";
    ability?: string;
}
export type OrdinaryCheckMode = "normal" | "advantage" | "disadvantage";
export type ResolveTaskCheck = (trainingKey: string, ability: string) => Promise<OrdinaryCheckTarget>;
export type ResolveOrdinaryCheckMode = (
    target: OrdinaryCheckTarget, fearSourceWithinLineOfSight?: boolean
) => Promise<OrdinaryCheckMode>;

function numeric(value: MechanicalScalar | undefined): value is number {
    return typeof value === "number" && Number.isSafeInteger(value);
}

/** The UI does not coerce unresolved strings or infer a modifier from a score. */
export function ordinaryCheckTargets(mechanics: CharacterMechanicsView | null): OrdinaryCheckTarget[] {
    const result: OrdinaryCheckTarget[] = [];
    for (const ability of mechanics?.abilityValues ?? []) {
        const modifier = ability.relatedValues?.find(value => value.key.toLowerCase() === "modifier");
        if (numeric(modifier?.effectiveValue))
            result.push({ key: "ability:" + ability.key, label: ability.label + " Check",
                modifier: modifier.effectiveValue, appliesTo: "ability-check", ability: ability.key });
    }
    for (const save of mechanics?.savingThrows ?? []) {
        if (numeric(save.effectiveValue)) {
            result.push({ key: "save:" + save.key, label: save.label,
                modifier: save.effectiveValue, appliesTo: "saving-throw", ability: save.governingAbility });
        }
    }
    const initiative = mechanics?.combatFundamentals?.find(value => value.key === "initiative");
    if (numeric(initiative?.effectiveValue))
        result.push({ key: "initiative", label: initiative.label, modifier: initiative.effectiveValue,
            appliesTo: "ability-check", ability: "dexterity" });
    for (const competency of mechanics?.competencies?.entries ?? []) {
        // A family is a container, not an individual check. Unresolved native
        // training and unknown ability values do not become a zero modifier.
        const isCompetency = competency.key.startsWith("competency.");
        const modifier = isCompetency ? competency.activityCheckModifier : competency.effectiveValue;
        if (!competency.isFamily && numeric(modifier))
            result.push({ key: "training:" + competency.key,
                label: competency.label + (isCompetency ? " activity check" : "") +
                    (competency.formattedValue?.endsWith(" (baseline)") ? " (baseline)" : ""),
                modifier, appliesTo: "ability-check",
                ability: isCompetency ? competency.activityCheckAbility : competency.governingAbility });
    }
    return result;
}

export function renderOrdinaryChecks(
    mechanics: CharacterMechanicsView | null,
    resolveMode: ResolveOrdinaryCheckMode,
    resolveTaskCheck?: ResolveTaskCheck
): HTMLElement {
    const targets = ordinaryCheckTargets(mechanics);
    const panel = createElement("details", "dd-support-card dd-ordinary-checks");
    panel.setAttribute("data-ordinary-checks", "true");
    panel.append(createElement("summary", "dd-stat__label", "Roll a Check"));
    const appendDependencies = (): void => {
        const unavailable = mechanics?.unavailableChecks ?? [];
        if (unavailable.length > 0) {
            const details = createElement("details", "dd-stat__detail");
            details.append(createElement("summary", undefined, "Unavailable checks (" + unavailable.length + ")"));
            for (const entry of unavailable)
                details.append(createElement("p", undefined, entry.label + ": " + entry.reason));
            panel.append(details);
        }

    };
    const trainingTasks = resolveTaskCheck ? mechanics?.competencies?.entries.filter(entry =>
        !entry.isFamily && !entry.childCompetencyKeys?.length &&
        !mechanics?.competencies?.relationships?.some(relation => relation.parentKey === entry.key) &&
        (entry.key.startsWith("competency.") || entry.key.startsWith("skill."))) ?? [] : [];
    // Keep the panel visible without manufacturing a missing modifier.
    if (targets.length === 0 && trainingTasks.length === 0) {
        panel.open = true;
        const notice = createElement("p", "dd-stat__detail", mechanics === null
            ? "Character calculations are loading or unavailable. Retry the Rules Core projection."
            : "No numeric check modifiers are currently resolved. See the specific missing inputs under Unavailable checks.");
        notice.setAttribute("role", "status");
        panel.append(notice);
        appendDependencies();
        return panel;
    }
    const controls = createElement("div", "dd-stat__editor");
    const target = createElement("select", "dd-rule-chooser__input");
    target.setAttribute("aria-label", "Check or saving throw");
    for (const entry of targets) {
        const option = createElement("option");
        option.value = entry.key;
        option.textContent = entry.label + " (" + (entry.modifier >= 0 ? "+" : "") + entry.modifier + ")";
        target.append(option);
    }
    for (const entry of trainingTasks) {
        const option = createElement("option", undefined, entry.label + " — task-specific ability");
        option.value = "task:" + entry.key;
        target.append(option);
    }
    target.value = targets[0]?.key ?? "task:" + trainingTasks[0].key;
    const ability = createElement("select", "dd-rule-chooser__input");
    ability.setAttribute("aria-label", "Task ability");
    const prompt = createElement("option", undefined, "Select the activity's ability");
    prompt.value = "";
    ability.append(prompt);
    for (const name of ["strength", "dexterity", "constitution", "intelligence", "wisdom", "charisma"]) {
        const option = createElement("option", undefined, name[0].toUpperCase() + name.slice(1));
        option.value = name;
        ability.append(option);
    }
    const taskContext = createElement("div", "dd-stat__detail");
    const guidance = createElement("p", undefined,
        "Select the ability appropriate to the activity or approved by the table. This check does not save a character setting.");
    const associations = createElement("p", undefined);
    associations.setAttribute("data-task-ability-associations", "true");
    taskContext.append(ability, associations, guidance);
    function showTaskContext(): void {
        const entry = trainingTasks.find(value => "task:" + value.key === target.value);
        taskContext.hidden = entry === undefined;
        ability.value = entry?.governingAbility ?? "";
        const applicable = entry?.associatedAbilities ?? [];
        associations.hidden = applicable.length === 0;
        associations.textContent = applicable.length === 0 ? "" :
            "Associated abilities: " + applicable.map(name => name[0].toUpperCase() + name.slice(1)).join(", ") +
            ". A different ability may be appropriate for the specific procedure.";
    }
    target.addEventListener("change", showTaskContext);
    showTaskContext();
    const mode = createElement("select", "dd-rule-chooser__input");
    mode.setAttribute("aria-label", "Check roll mode");
    const automatic = createElement("option");
    automatic.value = "automatic";
    automatic.textContent = "Automatic (native conditions)";
    mode.append(automatic);
    for (const key of D20_ROLL_MODES.filter(key => key !== "emphasis")) {
        const option = createElement("option");
        option.value = key;
        option.textContent = key[0].toUpperCase() + key.slice(1) + " (declared)";
        mode.append(option);
    }
    // Take values are declared by the player/DM, not automatic eligibility
    // rulings. They are check declarations, not saving throws or initiative.
    for (const [key, label] of [["take-10", "Take 10"], ["take-20", "Take 20"]]) {
        const option = createElement("option");
        option.value = key;
        option.textContent = label + " (table-approved)";
        mode.append(option);
    }
    mode.value = "automatic";
    const fear = createElement("select", "dd-rule-chooser__input");
    fear.setAttribute("aria-label", "Fear source in line of sight");
    for (const [value, label] of [["unknown", "Fear source visibility: unspecified"],
        ["yes", "Fear source in sight"], ["no", "Fear source out of sight"]]) {
        const option = createElement("option");
        option.value = value;
        option.textContent = label;
        fear.append(option);
    }
    fear.value = "unknown";
    const status = createElement("p", "dd-stat__detail");
    status.setAttribute("role", "status");
    status.setAttribute("data-ordinary-check-result", "true");
    let pending = false;
    const roll = createButton("Roll", "dd-stat__button", () => { void execute(); });
    async function execute(): Promise<void> {
        if (pending) return;
        const ordinary = targets.find(value => value.key === target.value);
        const task = trainingTasks.find(value => "task:" + value.key === target.value);
        if (!ordinary && !task) return;
        if (task && !ability.value) {
            status.textContent = "Select the activity's governing ability before rolling.";
            return;
        }
        const requestedMode = mode.value;
        const visible = fear.value === "unknown" ? undefined : fear.value === "yes";
        pending = true;
        roll.disabled = true;
        target.disabled = true;
        mode.disabled = true;
        fear.disabled = true;
        ability.disabled = true;
        status.textContent = "Resolving check…";
        try {
            const entry = task ? await resolveTaskCheck!(task.key, ability.value) : ordinary!;
            const selected = requestedMode === "automatic"
                ? await resolveMode(entry, visible) : requestedMode;
            const fixed = selected === "take-10" ? 10 : selected === "take-20" ? 20 : null;
            if (fixed !== null && (entry.appliesTo !== "ability-check" || entry.key === "initiative"))
                throw new Error("Take 10 and Take 20 are declared task checks, not saves or initiative.");
            if (fixed === null && selected !== "normal" && selected !== "advantage" && selected !== "disadvantage")
                throw new Error("This roll mode is not supported for ordinary checks.");
            const selection = fixed === null ? rollD20(selected as D20RollMode) : null;
            const total = (fixed ?? selection!.selected) + entry.modifier;
            if (!Number.isSafeInteger(total)) throw new Error("Check total is outside the supported range.");
            status.textContent = entry.label + ": " + (selection ? formatD20Selection(selection) : "Take " + fixed)
                + " " + (entry.modifier >= 0 ? "+ " : "− ") + Math.abs(entry.modifier)
                + " = " + total + (requestedMode === "automatic" ? "" : " (player-declared roll mode)");
        } catch (error) {
            status.textContent = error instanceof Error ? error.message : "The check could not be resolved.";
        } finally {
            pending = false;
            roll.disabled = false;
            target.disabled = false;
            mode.disabled = false;
            fear.disabled = false;
            ability.disabled = false;
        }
    }
    controls.append(target);
    if (trainingTasks.length > 0) controls.append(taskContext);
    controls.append(mode, fear, roll, status);
    panel.append(controls);
    panel.append(createElement("p", "dd-stat__detail",
        "Only checks with calculated numeric modifiers are executable. Declare a final roll mode when automatic adjudication is unavailable. Take 10 and Take 20 require table approval for the task; the sheet does not determine time, risk, retries, or eligibility."));
    appendDependencies();
    return panel;
}
