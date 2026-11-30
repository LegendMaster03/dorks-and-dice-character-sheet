/** Pure navigation registry for the nonsequential character editor.
 * Every projected choice has exactly one owning leaf page. Group and parent
 * badges are derived from those identities, never stored as notifications.
 */
import type { CharacterBuilderUiState } from "../app-state.js";
import type { CharacterAdvancementView } from "./character-advancement.js";
import type { CharacterMechanicsView, CharacterRuleChoiceView } from "./character-mechanics.js";
import { getGuidedBuilderChoiceSourceKeys } from "./sheet-model.js";

type EditorPageKind = "origin" | "life-experiences" | "abilities" | "classes" |
    "class-instance" | "deity" | "skills" | "competencies" | "other";

export interface EditorPage {
    id: string;
    label: string;
    group: string;
    kind: EditorPageKind;
    parentId?: string;
    occurrenceId?: string;
    choiceKeys: string[];
    classRequirements: EditorClassRequirement[];
}

export interface EditorClassRequirement {
    key: string;
    label: string;
    detail?: string;
}

/** The Core invocation requirement is an unspent budget, not a slot count.
 * Each supported configuration requirement contributes one obligation.
 * Unknown or unavailable requirements must not masquerade as selectable options.
 */
export function classRequirementsForEditor(
    mechanics: CharacterMechanicsView | null,
    classConceptKey: string
): EditorClassRequirement[] {
    const configuration = mechanics?.nativeClassConfiguration;
    if (configuration?.status !== "incomplete" || classConceptKey !== "class.warlock") return [];
    const result = new Map<string, EditorClassRequirement>();
    for (const requirement of configuration.requirements) {
        if (requirement === "advancement.class.warlock.patron")
            result.set("warlock.patron", { key: "warlock.patron", label: "Patron" });
        else if (requirement === "advancement.class.warlock.pact")
            result.set("warlock.pact", { key: "warlock.pact", label: "Pact" });
        else if (/^advancement\.class\.warlock\.invocations:[1-9]\d*$/.test(requirement))
            result.set("warlock.invocations", { key: "warlock.invocations", label: "Invocations",
                detail: requirement.split(":")[1] + " unspent invocation points" });
    }
    return [...result.values()];
}

export function editorPagePendingCount(page: EditorPage, pendingKeys: ReadonlySet<string>): number {
    return page.choiceKeys.filter(key => pendingKeys.has(key)).length + page.classRequirements.length;
}

export function editorPendingCount(pages: readonly EditorPage[], mechanics: CharacterMechanicsView | null): number {
    const keys = new Set(pendingEditorChoices(mechanics).map(choice => choice.choiceKey));
    return pages.reduce((sum, page) => sum + editorPagePendingCount(page, keys), 0);
}

export function editorChoices(mechanics: CharacterMechanicsView | null): readonly CharacterRuleChoiceView[] {
    return [...new Map((mechanics?.ruleChoices ?? [])
        .filter(choice => !["starting-class", "subclass", "starting-equipment"].includes(choice.kind))
        .map(choice => [choice.choiceKey, choice])).values()];
}

export function selectedElsewhereForChoice(
    choice: CharacterRuleChoiceView, choices: readonly CharacterRuleChoiceView[]
): Set<string> {
    return new Set(choices.filter(other => other.choiceKey !== choice.choiceKey &&
        other.groupKey === choice.groupKey && other.selectedValue !== undefined)
        .map(other => other.selectedValue!.trim().toLowerCase()));
}

export function actionableEditorChoice(
    choice: CharacterRuleChoiceView, choices: readonly CharacterRuleChoiceView[]
): boolean {
    if (choice.state === "resolved" || choice.state === "source-unavailable") return false;
    const used = selectedElsewhereForChoice(choice, choices);
    return choice.options.some(option => option.value.trim() !== "" &&
        !used.has(option.value.trim().toLowerCase()));
}

export function pendingEditorChoices(mechanics: CharacterMechanicsView | null): CharacterRuleChoiceView[] {
    return editorChoices(mechanics).filter(choice => actionableEditorChoice(choice, mechanics?.ruleChoices ?? []));
}

export function buildEditorNavigation(
    builder: CharacterBuilderUiState,
    advancement: CharacterAdvancementView | null,
    mechanics: CharacterMechanicsView | null
): EditorPage[] {
    const pages: EditorPage[] = [];
    const add = (id: string, label: string, group: string, kind: EditorPageKind, extra: Partial<EditorPage> = {}) =>
        pages.push({ id, label, group, kind, choiceKeys: [], classRequirements: [], ...extra });
    add("origin", "Origin", "Character Foundation", "origin");
    add("life-experiences", "Life Experiences", "Character Foundation", "life-experiences");
    add("abilities", "Ability Scores", "Character Foundation", "abilities");
    add("deity", "Deity", "Character Foundation", "deity");
    add("class", "Classes", "Advancement", "classes");
    const occurrences = advancement?.occurrences ?? [];
    const classes = occurrences.filter(value => value.kind === "class" || value.kind === "prestigeClass");
    for (const occurrence of classes)
        add("class:" + occurrence.occurrenceId, occurrence.displayName, "Advancement", "class-instance",
            { parentId: "class", occurrenceId: occurrence.occurrenceId,
                classRequirements: classes.filter(value => value.conceptKey === occurrence.conceptKey).length === 1
                    ? classRequirementsForEditor(mechanics, occurrence.conceptKey) : [] });

    const choices = editorChoices(mechanics);
    const ownership = new Map<string, string>();
    for (const choice of choices) {
        let id = "other";
        if (choice.kind === "ability-score" || choice.kind === "ability-score-set") id = "abilities";
        else if (choice.kind === "class-skill-proficiency" || choice.kind === "skill-duplicate-replacement") id = "skills";
        else if (choice.sourceConceptKey) {
            const source = choice.sourceConceptKey;
            const owners = classes.filter(value => value.conceptKey === source ||
                occurrences.some(child => child.parentOccurrenceId === value.occurrenceId && child.conceptKey === source));
            if (owners.length === 1) id = "class:" + owners[0].occurrenceId;
            else if (owners.length > 1 || getGuidedBuilderChoiceSourceKeys(builder, "class").includes(source)) id = "class";
            else if (getGuidedBuilderChoiceSourceKeys(builder, "background").includes(source) ||
                source.startsWith("upbringing.") || source.startsWith("background.")) id = "life-experiences";
            else if (source.startsWith("species.") || source.startsWith("subspecies.") || source.startsWith("origin.")) id = "origin";
            else if (getGuidedBuilderChoiceSourceKeys(builder, "other").includes(source)) id = "deity";
            else if (choice.kind === "weapon-mastery") id = "class";
        } else if (choice.kind === "weapon-mastery") id = "class";
        ownership.set(choice.choiceKey, id);
    }
    if ([...ownership.values()].includes("skills"))
        add("skills", "Skill Selections", "Capabilities", "skills");
    if (mechanics?.competencies?.entries.some(entry => entry.key.startsWith("competency.") && entry.supportsRanks === true))
        add("competencies", "Competency Levels", "Capabilities", "competencies");
    if ([...ownership.values()].includes("other"))
        add("other", "Other Selections", "Additional Configuration", "other");
    for (const choice of choices) pages.find(page => page.id === ownership.get(choice.choiceKey))?.choiceKeys.push(choice.choiceKey);
    return pages;
}
