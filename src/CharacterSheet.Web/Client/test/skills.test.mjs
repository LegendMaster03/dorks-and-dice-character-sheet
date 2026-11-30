import test from "node:test";
import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { renderSkillsCard } from "../.test-dist/ui/skills.js";
import { renderCompetenciesCard, renderCompetencyLevelAdjustments } from "../.test-dist/ui/competencies.js";
import { buildCompetencyPresentation } from "../.test-dist/ui/character-mechanics.js";

class FakeStyle {
    values = new Map();
    setProperty(name, value) { this.values.set(name, String(value)); }
    getPropertyValue(name) { return this.values.get(name) ?? ""; }
}

class FakeElement {
    constructor(tagName) {
        this.tagName = String(tagName).toUpperCase();
        this.className = "";
        this.textContent = "";
        this.children = [];
        this.attributes = new Map();
        this.style = new FakeStyle();
        this.id = "";
        this.href = "";
        this.target = "";
        this.rel = "";
    }
    setAttribute(name, value) { this.attributes.set(name, String(value)); }
    getAttribute(name) { return this.attributes.get(name) ?? null; }
    append(...children) { this.children.push(...children); }
    addEventListener(name, handler) {
        this.listeners ??= new Map();
        const handlers = this.listeners.get(name) ?? [];
        handlers.push(handler);
        this.listeners.set(name, handlers);
    }
    dispatch(name) {
        for (const handler of this.listeners?.get(name) ?? []) handler({ target: this });
    }
    setCustomValidity(message) { this.validationMessage = String(message); }
    reportValidity() { return (this.validationMessage ?? "").length === 0; }
}

globalThis.document = { createElement: tagName => new FakeElement(tagName) };

function walk(root) {
    const nodes = [root];
    for (const child of root.children) nodes.push(...walk(child));
    return nodes;
}
function byClass(root, className) { return walk(root).filter(node => node.className.split(/\s+/).includes(className)); }
function byAttribute(root, name, value) { return walk(root).filter(node => node.getAttribute(name) === value); }
function visibleText(root) { return walk(root).map(node => node.textContent).filter(Boolean).join(" "); }

const competency = (key, label, formattedValue, extra = {}) => ({
    key, label, effectiveValue: formattedValue, formattedValue, ...extra
});
const standalone = value => ({ kind: "standalone", competency: value });
const composite = (parent, components, relationship = {}) => ({
    kind: "composite",
    parent,
    components,
    relationship: {
        parentKey: parent.key,
        componentKeys: components.map(value => value.key),
        ...relationship
    }
});

test("missing competency data keeps the Skills surface and shows a neutral dash", () => {
    for (const items of [null, []]) {
        const card = renderSkillsCard(items);
        assert.equal(byClass(card, "dd-skill-row--placeholder").length, 1);
        assert.match(visibleText(card), /-/);
        assert.doesNotMatch(
            visibleText(card),
            /Resolved competencies are not available|No competencies were supplied for this Character/);
    }
});

test("opt-in skill search still works across parent and component names", () => {
    const card = renderSkillsCard([
        standalone(competency("arcana", "Arcana", "+4", { governingAbility: "intelligence" })),
        composite(
            competency("acrobatics", "Acrobatics", "+3"),
            [
                competency("balance", "Balance", "+2", { governingAbility: "dexterity" }),
                competency("tumble", "Tumble", "+4", { governingAbility: "dexterity" })
            ]
        )
    ], {}, true);
    const search = byClass(card, "dd-skills-search")[0];
    assert.ok(search);
    search.value = "balance";
    search.dispatch("input");

    const arcana = byAttribute(card, "data-skill-id", "arcana")[0];
    const compositeDisclosure = byAttribute(card, "data-composite-skill", "acrobatics")[0];
    assert.equal(compositeDisclosure.getAttribute("name"), "dd-training-detail");
    assert.equal(arcana.hidden, true);
    assert.equal(compositeDisclosure.hidden, false);
});

test("ordinary training cards render complete lists without search controls or empty search states", () => {
    const items = [
        standalone(competency("alpha", "Alpha", "0")),
        standalone(competency("beta", "Beta", "2")),
        composite(competency("parent", "Parent", "1"), [
            competency("child", "Child", "1")
        ])
    ];
    for (const [render, controlClass, searchClass, emptyClass] of [
        [renderSkillsCard, "dd-skills-controls", "dd-skills-search", "dd-skills-no-matches"],
        [renderCompetenciesCard, "dd-competency-controls", "dd-competency-search", "dd-competency-no-matches"]
    ]) {
        const card = render(items);
        assert.equal(byClass(card, controlClass).length, 0);
        assert.equal(byClass(card, searchClass).length, 0);
        assert.equal(byClass(card, emptyClass).length, 0);
        assert.match(visibleText(card), /Alpha/);
        assert.match(visibleText(card), /Beta/);
        assert.match(visibleText(card), /Parent/);
        assert.ok(walk(card).every(node => node.hidden !== true));
    }
});

test("opt-in competency search remains functional and can restore the full list", () => {
    const card = renderCompetenciesCard([
        standalone(competency("alchemy", "Alchemy", "0")),
        standalone(competency("smithing", "Smithing", "2"))
    ], {}, true);
    const search = byClass(card, "dd-competency-search")[0];
    assert.equal(search.placeholder, "Search competencies");
    const alchemy = byAttribute(card, "data-competency-list-item", "alchemy")[0];
    const smithing = byAttribute(card, "data-competency-list-item", "smithing")[0];
    const noMatches = byClass(card, "dd-competency-no-matches")[0];
    search.value = "smith";
    search.dispatch("input");
    assert.equal(alchemy.hidden, true);
    assert.equal(smithing.hidden, false);
    assert.equal(noMatches.hidden, true);
    search.value = "unknown";
    search.dispatch("input");
    assert.equal(noMatches.hidden, false);
    search.value = "";
    search.dispatch("input");
    assert.equal(alchemy.hidden, false);
    assert.equal(smithing.hidden, false);
    assert.equal(noMatches.hidden, true);
});

test("skill rows use one aligned line: proficiency, governing stat, name, then modifier", () => {
    const card = renderSkillsCard([
        standalone(competency("arcana", "Arcana", "+7", {
            governingAbility: "Intelligence",
            training: "Proficient"
        }))
    ]);
    const row = byAttribute(card, "data-skill-id", "arcana")[0];
    assert.ok(row);
    const rowChildren = row.children;
    assert.equal(rowChildren.length, 4);
    assert.match(rowChildren[0].className, /dd-skill-row__training/);
    assert.equal(rowChildren[1].className, "dd-skill-row__ability");
    assert.equal(rowChildren[1].textContent, "INT");
    assert.equal(rowChildren[2].className, "dd-skill-row__name");
    assert.equal(rowChildren[2].textContent, "Arcana");
    assert.equal(rowChildren[3].className, "dd-skill-row__value");
    assert.equal(rowChildren[3].textContent, "+7");
});

test("skill rows abbreviate multiple governing abilities without dropping the tag", () => {
    const card = renderSkillsCard([
        standalone(competency("animal-handling", "Animal Handling", "-", {
            governingAbility: "charisma / wisdom"
        }))
    ]);

    const row = byAttribute(card, "data-skill-id", "animal-handling")[0];
    assert.ok(row);
    assert.equal(row.children[1].textContent, "CHA/WIS");
});

test("standalone competency renders as one ordinary row", () => {
    const card = renderSkillsCard([standalone(competency("navigation", "Navigation", "+7"))]);
    assert.equal(byClass(card, "dd-skill-row--standalone").length, 1);
    assert.equal(byClass(card, "dd-skill-group--composite").length, 0);
    assert.equal(byAttribute(card, "data-skill-id", "navigation").length, 1);
    assert.match(visibleText(card), /Navigation/);
    assert.match(visibleText(card), /\+7/);
});

test("Rules Core family metadata adds a nested specialty disclosure without changing ordinary rows", () => {
    const presentation = buildCompetencyPresentation({
        entries: [
            competency("family.artisan", "Artisan Work", "-", {
                family: "artisan",
                isFamily: true
            }),
            competency("specialty.glass", "Glasswork", "+6", {
                kind: "specialized-skill",
                family: "artisan",
                specialty: "glass",
                supportsRanks: true,
                ranks: 4
            }),
            competency("navigation", "Navigation", "+3")
        ],
        relationships: []
    });

    assert.equal(presentation.length, 2);
    const family = presentation.find(item => item.kind === "family");
    assert.ok(family);
    assert.equal(family.parent.key, "family.artisan");
    assert.deepEqual(family.members.map(member => member.key), ["specialty.glass"]);

    const card = renderSkillsCard(presentation);
    const familyDisclosure = byAttribute(card, "data-skill-family", "family.artisan")[0];
    assert.ok(familyDisclosure);
    assert.equal(byAttribute(familyDisclosure, "data-skill-family-summary", "family.artisan").length, 1);
    const indicator = byClass(familyDisclosure, "dd-skill-family-summary__indicator")[0];
    assert.ok(indicator);
    assert.equal(indicator.textContent, "▸");
    assert.equal(indicator.getAttribute("aria-hidden"), "true");
    assert.equal(byAttribute(familyDisclosure, "data-skill-id", "family.artisan").length, 0);
    assert.equal(byClass(familyDisclosure, "dd-skill-family-members").length, 1);
    assert.equal(byAttribute(familyDisclosure, "data-skill-id", "specialty.glass").length, 1);
    assert.equal(byClass(card, "dd-skill-disclosure--composite").length, 0);
    assert.equal(byAttribute(card, "data-skill-id", "navigation").length, 1);
});

test("family category without projected specialties does not render as an ordinary skill row", () => {
    const presentation = buildCompetencyPresentation({
        entries: [
            competency("skill.craft", "Craft", "-", {
                kind: "skill",
                family: "Craft",
                isFamily: true
            })
        ]
    });

    const card = renderSkillsCard(presentation);
    const familyDisclosure = byAttribute(card, "data-skill-family", "skill.craft")[0];
    assert.ok(familyDisclosure);
    assert.equal(byAttribute(card, "data-skill-id", "skill.craft").length, 0);
    assert.equal(byAttribute(card, "data-skill-family-summary", "skill.craft").length, 1);
    assert.match(visibleText(familyDisclosure), /Craft/);
    assert.match(visibleText(familyDisclosure), /No specialties/);
});


test("composite competency supports arbitrary component counts and preserves hierarchy", () => {
    const card = renderSkillsCard([
        composite(
            competency("fieldcraft", "Fieldcraft", "+5", { governingAbility: "wisdom" }),
            [
                competency("tracking", "Tracking", "+6", { governingAbility: "wisdom" }),
                competency("foraging", "Foraging", "+4", { governingAbility: "wisdom" }),
                competency("weather", "Weather Sense", "+3", { governingAbility: "wisdom" })
            ],
            { composition: "average-floor", resolutionKind: "derive-parent" }
        )
    ]);
    const group = byClass(card, "dd-skill-group--composite")[0];
    assert.equal(group.style.getPropertyValue("--dd-skill-component-count"), "3");
    assert.equal(byAttribute(group, "data-skill-role", "parent").length, 1);
    assert.equal(byAttribute(group, "data-skill-role", "component").length, 3);
    assert.equal(byClass(card, "dd-skill-disclosure--composite").length, 1);
    assert.match(visibleText(card), /Calculation/);
    assert.match(visibleText(card), /Average floor/);
    const parent = byAttribute(card, "data-skill-role", "parent")[0];
    assert.match(visibleText(parent), /WIS/);
    assert.doesNotMatch(visibleText(card), /\bDetails\b/);
});

test("composite skill sources are collapsed into one secondary disclosure", () => {
    const sourceA = { key: "srd3", label: "SRD3", detail: "3e" };
    const sourceB = { key: "srd35", label: "SRD35", detail: "3.5e" };
    const card = renderSkillsCard([
        composite(
            competency("parent", "Parent", "-", { sourceAttributions: [sourceA] }),
            [
                competency("a", "A", "-", { supportsRanks: true, sourceAttributions: [sourceA] }),
                competency("b", "B", "-", { supportsRanks: true, sourceAttributions: [sourceB] })
            ]
        )
    ]);
    assert.equal(byClass(card, "dd-source-attribution-disclosure").length, 1);
    assert.equal(byClass(card, "dd-source-attribution").length, 2);
    assert.equal(byClass(card, "dd-skill-mechanics-item").length, 2);
});

test("ranked specialty competency discloses play mechanics without repeating family taxonomy", () => {
    const card = renderSkillsCard([standalone(competency("brewer", "Brewer", "+11", {
        kind: "skill",
        ranks: 8,
        governingAbility: "Wisdom",
        classSkill: true,
        trainedOnly: true,
        armorCheckPenalty: { applies: false },
        family: "Profession",
        specialty: "Brewer"
    }))]);
    const disclosure = byClass(card, "dd-skill-disclosure--standalone")[0];
    assert.ok(disclosure);
    assert.equal(byClass(card, "dd-skill-row__details").length, 0);
    const text = visibleText(disclosure);
    assert.doesNotMatch(text, /\bDetails\b/);
    assert.match(text, /Ranks/);
    assert.match(text, /Class skill/);
    assert.match(text, /Trained only/);
    assert.match(text, /Armor Check Penalty/);
    assert.doesNotMatch(text, /\bFamily\b|\bSpecialty\b|Profession/);
});

test("family and specialty metadata alone do not create a redundant Skill detail breakout", () => {
    const card = renderSkillsCard([
        standalone(competency("brewer", "Brewer", "-", {
            kind: "specialized-skill",
            family: "Profession",
            specialty: "Brewer"
        }))
    ]);

    assert.equal(byClass(card, "dd-skill-disclosure--standalone").length, 0);
    assert.equal(byClass(card, "dd-skill-row--standalone").length, 1);
    assert.equal(visibleText(card).includes("Brewer"), true);
    assert.equal(visibleText(card).includes("Profession"), false);
});

test("rank-capable competencies expose sparse Character-owned rank editing", () => {
    let saved = null;
    let cleared = null;
    const card = renderSkillsCard([
        standalone(competency("skill.arcana", "Arcana", "+9", {
            ranks: 5,
            supportsRanks: true
        }))
    ], {
        readOnly: false,
        onSetRank(key, ranks) { saved = [key, ranks]; },
        onClearRank(key) { cleared = key; }
    });

    const editor = byAttribute(card, "data-competency-rank-editor", "skill.arcana")[0];
    assert.ok(editor);
    const input = walk(editor).find(node => node.tagName === "INPUT");
    assert.ok(input);
    assert.equal(input.value, "5");
    input.value = "7";
    const buttons = walk(editor).filter(node => node.tagName === "BUTTON");
    const save = buttons.find(button => button.textContent === "Save");
    const clear = buttons.find(button => button.textContent === "Clear");
    assert.ok(save);
    assert.ok(clear);
    save.dispatch("click");
    clear.dispatch("click");
    assert.deepEqual(saved, ["skill.arcana", 7]);
    assert.equal(cleared, "skill.arcana");
});

test("universal competency rank editor persists through its implementation input key", () => {
    let saved = null;
    let cleared = null;
    const card = renderSkillsCard([
        standalone(competency("competency.arcana", "Arcana", "+9", {
            ranks: 5,
            supportsRanks: true,
            rankInputKey: "skill.arcana"
        }))
    ], {
        readOnly: false,
        onSetRank(key, ranks) { saved = [key, ranks]; },
        onClearRank(key) { cleared = key; }
    });

    const editor = byAttribute(card, "data-competency-rank-editor", "competency.arcana")[0];
    assert.ok(editor);
    assert.equal(editor.getAttribute("data-competency-rank-input"), "skill.arcana");

    const input = walk(editor).find(node => node.tagName === "INPUT");
    input.value = "7";
    const buttons = walk(editor).filter(node => node.tagName === "BUTTON");
    buttons.find(button => button.textContent === "Save").dispatch("click");
    buttons.find(button => button.textContent === "Clear").dispatch("click");

    assert.deepEqual(saved, ["skill.arcana", 7]);
    assert.equal(cleared, "skill.arcana");
});

test("semantic competency without an implementation rank key does not expose a rank editor", () => {
    const card = renderSkillsCard([
        standalone(competency("competency.blacksmithing", "Blacksmithing", "-", {
            supportsRanks: true
        }))
    ], {
        readOnly: false,
        onSetRank() {
            throw new Error("semantic-only competency must not invent a rank state key");
        }
    });

    assert.equal(byClass(card, "dd-skill-rank-editor").length, 0);
});

test("rank editing is not exposed for competencies that do not support ranks", () => {
    const card = renderSkillsCard([
        standalone(competency("tool.thieves-tools", "Thieves' Tools", "+5", {
            supportsRanks: false,
            ranks: 0,
            supportsTrainingState: true
        }))
    ], {
        readOnly: false,
        onSetRank() {
            throw new Error("rank callback should not be reachable");
        }
    });
    assert.equal(byClass(card, "dd-skill-rank-editor").length, 0);
    assert.doesNotMatch(visibleText(card), /Ranks/);
});

test("rank-bearing Skills retain a real zero rank value", () => {
    const card = renderSkillsCard([standalone(competency("skill.arcana", "Arcana", "+3", {
        ranks: 0, supportsRanks: true, allocatedRanks: 0
    }))]);
    assert.match(visibleText(card), /Ranks\s+0/);
});

test("skill rows use reference-style proficiency markers without guessing unresolved training", () => {
    const card = renderSkillsCard([
        standalone(competency("arcana", "Arcana", "+7", {
            governingAbility: "Intelligence",
            training: "Proficient"
        })),
        standalone(competency("history", "History", "+5", {
            governingAbility: "Intelligence"
        }))
    ]);

    const arcana = byAttribute(card, "data-skill-id", "arcana")[0];
    const history = byAttribute(card, "data-skill-id", "history")[0];
    const arcanaTraining = byAttribute(arcana, "data-skill-training", "Proficient")[0];
    const historyTraining = byAttribute(history, "data-skill-training", "unresolved")[0];

    assert.ok(arcanaTraining);
    assert.ok(historyTraining);
    assert.equal(arcanaTraining.textContent, "");
    assert.equal(historyTraining.textContent, "-");
    assert.equal(arcanaTraining.getAttribute("data-skill-training-state"), "proficient");
    assert.equal(historyTraining.getAttribute("data-skill-training-state"), "unresolved");
    assert.match(arcanaTraining.getAttribute("aria-label"), /Arcana training: Proficient/);
    assert.match(historyTraining.getAttribute("aria-label"), /History training unresolved/);
});


test("composite skill rows keep each backend-supplied proficiency marker independent", () => {
    const card = renderSkillsCard([
        composite(
            competency("fieldcraft", "Fieldcraft", "+5", { training: "Proficient" }),
            [
                competency("tracking", "Tracking", "+7", { training: "Expertise" }),
                competency("foraging", "Foraging", "+3", { training: "Untrained" })
            ]
        )
    ]);

    const parent = byAttribute(card, "data-skill-id", "fieldcraft")[0];
    const tracking = byAttribute(card, "data-skill-id", "tracking")[0];
    const foraging = byAttribute(card, "data-skill-id", "foraging")[0];

    assert.equal(byAttribute(parent, "data-skill-training-state", "proficient").length, 1);
    assert.equal(byAttribute(tracking, "data-skill-training-state", "expertise").length, 1);
    assert.equal(byAttribute(foraging, "data-skill-training-state", "none").length, 1);
});

test("specialty Skill and tool proficiency remain separate rows", () => {
    const card = renderSkillsCard([
        standalone(competency("specialty", "Specialty Work", "+11", { kind: "skill", specialty: "Fine work" })),
        standalone(competency("tool", "Artisan Tools", "Proficient", { kind: "tool", training: "Proficient" }))
    ]);
    assert.equal(byAttribute(card, "data-competency-kind", "skill").length, 1);
    assert.equal(byAttribute(card, "data-competency-kind", "tool").length, 1);
    assert.equal(byClass(card, "dd-skill-row--standalone").length, 2);
});

test("renderer remains generic and does not special-case known Rules Core skill names", async () => {
    const source = await readFile(new URL("../src/ui/skills.ts", import.meta.url), "utf8");
    assert.doesNotMatch(source, /\b(?:Stealth|Hide|Move Silently|Perception|Listen|Spot|Athletics|Climb|Jump|Swim|Acrobatics|Balance|Tumble|Craft|Perform|Profession)\b/);
});

test("presentation adds no permanent Derived, Independent, Composite, or Parent labels", () => {
    const card = renderSkillsCard([
        standalone(competency("solo", "Solo", "+1")),
        composite(competency("group", "Group", "+4"), [competency("part-a", "Part A", "+5"), competency("part-b", "Part B", "+3")])
    ]);
    assert.doesNotMatch(visibleText(card), /\b(?:Derived|Independent|Composite|Parent)\b/);
});

test("composite accessibility groups components under the real parent competency label", () => {
    const card = renderSkillsCard([
        composite(competency("analysis", "Analysis", "+4"), [competency("evidence", "Evidence", "+5"), competency("inference", "Inference", "+3")])
    ]);
    const group = byClass(card, "dd-skill-group--composite")[0];
    assert.equal(group.getAttribute("role"), "group");
    const labelledBy = group.getAttribute("aria-labelledby");
    assert.ok(labelledBy);
    const labels = walk(group).filter(node => node.id === labelledBy);
    assert.equal(labels.length, 1);
    assert.equal(labels[0].textContent, "Analysis");
});

test("production Character Sheet drives competencies from the nullable mechanics projection", async () => {
    const sheetSource = await readFile(new URL("../src/ui/sheet.ts", import.meta.url), "utf8");
    assert.doesNotMatch(sheetSource, /renderSkillsCard\(null\)/);
    assert.match(sheetSource, /mechanics\?\.competencies === undefined/);
    assert.match(sheetSource, /partitionCompetencyCollection\(mechanics\.competencies\)/);
    assert.match(sheetSource, /buildCompetencyPresentation\(competencyCollections\.skills\)/);
    assert.match(sheetSource, /buildCompetencyPresentation\(competencyCollections\.competencies\)/);
    assert.match(sheetSource, /renderSkillsCard\(skillPresentation/);
    assert.match(sheetSource, /renderTrainingCard\(mechanics\)/);
    assert.match(
        sheetSource,
        /renderCompetenciesCard\(\s*broaderCompetencyPresentation,/);
    assert.match(sheetSource, /onSetRank:\s*handlers\.rules\.setCompetencyRank/);
    assert.match(sheetSource, /onClearRank:\s*handlers\.rules\.clearCompetencyRank/);
});


test("Competency details show one shared proficiency plus only play-relevant mechanics", () => {
    const skills = renderSkillsCard([standalone(competency("arcana", "Arcana", "+7"))]);
    const competencies = renderCompetenciesCard([
        standalone(competency("alchemy", "Alchemy", "-", {
            training: "Proficient",
            ranks: 4,
            supportsRanks: true,
            supportsClassSkillState: true,
            supportsTrainingState: true,
            governingAbility: "intelligence",
            classSkill: true,
            trainedOnly: false,
            armorCheckPenalty: { applies: false },
            family: "Craft",
            specialty: "Alchemy",
            facets: [
                {
                    facetType: "skill",
                    supportsRanks: true,
                    supportsClassSkillState: true,
                    supportsTrainingState: true
                },
                {
                    facetType: "tool",
                    supportsRanks: false,
                    supportsClassSkillState: false,
                    supportsTrainingState: true
                }
            ],
            sourceAttributions: [
                { key: "history", label: "Historical source" }
            ],
            relatedCompetencies: [
                {
                    kind: "related-competency",
                    targetType: "competency",
                    targetName: "Herbalism",
                    scope: "materials"
                }
            ]
        }))
    ]);

    assert.equal(byAttribute(skills, "data-competency-card", "skills").length, 1);
    assert.equal(byAttribute(competencies, "data-competency-card", "competencies").length, 1);
    assert.match(competencies.className, /dd-support-card/);
    assert.match(competencies.className, /dd-competencies-card/);
    assert.equal(byClass(competencies, "dd-skills-card").length, 0);
    assert.equal(byClass(competencies, "dd-skill-row").length, 0);
    assert.equal(byClass(competencies, "dd-competency-row").length, 1);

    const text = visibleText(competencies);
    assert.match(visibleText(skills), /Skills/);
    assert.match(text, /Competencies/);
    assert.match(text, /Competency details/);
    assert.match(text, /Training \/ Proficiency\s+Proficient/);
    assert.match(text, /Ranks\s+4/);
    assert.match(text, /Ability\s+intelligence/);
    assert.match(text, /Class skill\s+Yes/);
    assert.match(text, /Trained only\s+No/);
    assert.match(text, /Armor Check Penalty\s+Does not apply/);
    assert.match(text, /Related competencies/);
    assert.match(text, /Herbalism/);
    assert.doesNotMatch(text, /Implementations/);
    assert.doesNotMatch(text, /Family\s+Craft/);
    assert.doesNotMatch(text, /Specialty\s+Alchemy/);
    assert.doesNotMatch(text, /Historical source|Sources/);
    assert.doesNotMatch(text, /Skill rules/);
    assert.equal(byClass(skills, "dd-skills-search").length, 0);
    assert.equal(byClass(competencies, "dd-competency-search").length, 0);
});

test("a competency with only shared training state stays a simple row without a redundant breakout", () => {
    const card = renderCompetenciesCard([
        standalone(competency("glassblowing", "Glassblowing", "-", {
            training: "Proficient",
            supportsTrainingState: true,
            family: "Craft",
            specialty: "Glassblowing",
            facets: [{
                facetType: "tool",
                supportsRanks: false,
                supportsClassSkillState: false,
                supportsTrainingState: true
            }],
            sourceAttributions: [{ key: "source", label: "Source history" }]
        }))
    ]);

    assert.equal(byClass(card, "dd-competency-row--standalone").length, 1);
    assert.equal(byClass(card, "dd-competency-disclosure").length, 0);
    assert.match(visibleText(card), /Glassblowing/);
    assert.match(visibleText(card), /Proficient/);
    assert.doesNotMatch(visibleText(card), /Competency details|Craft|Source history/);
});

test("Competencies are globally alphabetized by visible name and share one top-level wrapper shape", () => {
    const card = renderCompetenciesCard([
        standalone(competency("woodcarving", "Woodcarving", "-", { supportsTrainingState: true })),
        standalone(competency("brewing", "Brewing", "-", { supportsTrainingState: true })),
        standalone(competency("alchemy", "Alchemy", "-", {
            supportsRanks: true,
            supportsTrainingState: true,
            governingAbility: "intelligence"
        })),
        standalone(competency("cartography", "Cartography", "-", { supportsTrainingState: true }))
    ]);

    const items = byClass(card, "dd-competency-list-item");
    assert.equal(items.length, 4);
    assert.deepEqual(
        items.map(item => visibleText(item).match(/Alchemy|Brewing|Cartography|Woodcarving/)?.[0]),
        ["Alchemy", "Brewing", "Cartography", "Woodcarving"]);
    assert.deepEqual(
        items.map(item => item.getAttribute("data-competency-list-item")),
        ["alchemy", "brewing", "cartography", "woodcarving"]);
    assert.equal(byClass(items[0], "dd-competency-disclosure").length, 1);
    assert.equal(byClass(items[1], "dd-competency-row--standalone").length, 1);
});

test("category routing remains generic and does not parse tool or Craft names", async () => {
    const mechanicsSource = await readFile(new URL("../src/ui/character-mechanics.ts", import.meta.url), "utf8");
    assert.doesNotMatch(mechanicsSource, /Craft\s*\(|Smith's Tools|\bKit\b|\bSupplies\b/);
});


test("native Competency shows the Core level name inline and edits only in the character editor", () => {
    let saved = null;
    const value = competency("competency.smithing", "Smithing", "3", {
        effectiveValue: 3, allocatedRanks: 1, supportsRanks: true,
        rankInputKey: "competency.smithing", levelName: "Expert", maximumLevel: 6,
        maximumAllocatedRanks: 4, sourceAttributions: [{ key: "source.guild", label: "Guild Artisan" }]
    });
    const controls = { onSetRank(key, value) { saved = [key, value]; } };
    const card = renderCompetenciesCard([standalone(value)], controls);
    assert.equal(byClass(card, "dd-competency-row__state")[0].textContent, "Expert");
    assert.equal(byClass(card, "dd-competency-disclosure")[0].getAttribute("name"), "dd-training-detail");
    assert.match(visibleText(card), /Level\s+Expert · 3 \/ 6/);
    assert.match(visibleText(card), /Guild Artisan/);
    assert.doesNotMatch(visibleText(card), /Manual level adjustment|Additional levels|Maximum allocated ranks|Allocated ranks|Earned ranks|Rank allocation/);
    assert.equal(byAttribute(card, "data-competency-rank-editor", value.key).length, 0);
    const adjustments = renderCompetencyLevelAdjustments([value], controls);
    assert.match(visibleText(adjustments), /Additional levels: 0–4/);
    const editor = byAttribute(adjustments, "data-competency-rank-editor", value.key)[0];
    const input = walk(editor).find(node => node.tagName === "INPUT");
    const save = walk(editor).find(node => node.tagName === "BUTTON");
    assert.equal(input.max, "4");
    input.value = "5";
    save.dispatch("click");
    assert.equal(saved, null);
    input.value = "4";
    save.dispatch("click");
    assert.deepEqual(saved, [value.key, 4]);
    assert.equal(renderCompetencyLevelAdjustments([value], { ...controls, readOnly: true }), null);
    const missing = renderCompetencyLevelAdjustments([{ ...value, maximumAllocatedRanks: undefined }], controls);
    assert.equal(byAttribute(missing, "data-competency-rank-editor", value.key).length, 0);
});

test("unresolved native training cannot present a definitive named level or editable cap", () => {
    let cleared = null;
    const value = competency("competency.smithing", "Smithing", "3", {
        effectiveValue: 3, allocatedRanks: 1, supportsRanks: true, rankInputKey: "competency.smithing",
        levelName: "Expert", maximumLevel: 6, maximumAllocatedRanks: 4,
        trainingDependency: "An earned source is unresolved."
    });
    const controls = { onSetRank() { throw new Error("unresolved allocation"); }, onClearRank(key) { cleared = key; } };
    const card = renderCompetenciesCard([standalone(value)], controls);
    assert.equal(byClass(card, "dd-competency-row__state")[0].textContent, "Unresolved");
    assert.match(visibleText(card), /Level\s+3 \(provisional\)/);
    assert.match(visibleText(card), /An earned source is unresolved/);
    assert.equal(byAttribute(card, "data-competency-rank-editor", value.key).length, 0);
    const adjustments = renderCompetencyLevelAdjustments([value], controls);
    assert.equal(byAttribute(adjustments, "data-competency-rank-editor", value.key).length, 0);
    walk(adjustments).find(node => node.tagName === "BUTTON" && node.textContent === "Clear allocation").dispatch("click");
    assert.equal(cleared, value.key);
});

test("rankless native Skills expose disclosures only for additional information", () => {
    const plain = competency("skill.arcana", "Arcana", "+1", {
        governingAbility: "intelligence", supportsRanks: false, training: "not proficient"
    });
    const source = { key: "trait.example", label: "Example Trait" };
    const card = renderSkillsCard([
        standalone(plain),
        standalone({ ...plain, key: "skill.history", label: "History", sourceAttributions: [source] }),
        composite({ ...plain, key: "skill.parent", label: "Parent" }, [
            { ...plain, key: "skill.component", label: "Component" }
        ], { composition: "arithmetic-mean" })
    ]);
    assert.equal(byAttribute(card, "data-skill-disclosure", plain.key).length, 0);
    assert.equal(byAttribute(card, "data-skill-disclosure", "skill.history").length, 1);
    assert.equal(byClass(card, "dd-skill-mechanics-item").length, 0);
    assert.match(visibleText(card), /Arithmetic mean/);
    assert.match(visibleText(card), /Example Trait/);
    assert.doesNotMatch(visibleText(card), /Skill rules|Skill mechanics|Ranks/);
});


test("catalog usage descriptions open compact Skill and Competency details without redundant rules", () => {
    const plain = competency("skill.arcana", "Arcana", "+1", {
        supportsRanks: false, training: "not proficient", description: ["Analyze magical phenomena."]
    });
    const skillCard = renderSkillsCard([standalone(plain)]);
    assert.equal(byAttribute(skillCard, "data-skill-disclosure", plain.key).length, 1);
    assert.match(visibleText(skillCard), /Analyze magical phenomena/);
    assert.doesNotMatch(visibleText(skillCard), /Skill rules|Ranks/);
    const craft = competency("competency.alchemy", "Alchemy", "0", {
        effectiveValue: 0, maximumLevel: 6, levelName: "Untrained",
        supportsRanks: true, description: ["Prepare alchemical compounds."]
    });
    const competencyCard = renderCompetenciesCard([standalone(craft)]);
    assert.match(visibleText(competencyCard), /Prepare alchemical compounds/);
    assert.match(visibleText(competencyCard), /Untrained · 0 \/ 6/);
});
