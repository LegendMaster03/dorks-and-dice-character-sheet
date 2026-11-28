import test from "node:test";
import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { createInitialState } from "../.test-dist/app-state.js";
import { attachRulesCoreContext } from "../.test-dist/rules-core-context.js";
import { getGuidedSourceFeatures } from "../.test-dist/ui/guided-source-features.js";
import {
    getGuidedBuilderChoiceSourceKeys,
    getGuidedBuilderOwnedChoiceSourceKeys,
    getGuidedBuilderSectionStates
} from "../.test-dist/ui/sheet-model.js";

const abilityKeys = ["strength", "dexterity", "constitution", "intelligence", "wisdom", "charisma"];
const startingClassId = "11111111-1111-1111-1111-111111111111";

function readyBuilder() {
    return {
        status: "ready",
        build: {
            characterId: "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa",
            builderStatus: "BuildInProgress",
            readOnly: false,
            foundationalSelections: [
                {
                    id: "20000000-0000-0000-0000-000000000001",
                    category: "background",
                    ruleConceptKey: "background:acolyte",
                    createdAt: "now",
                    updatedAt: "now"
                },
                {
                    id: "20000000-0000-0000-0000-000000000002",
                    category: "species",
                    ruleConceptKey: "species:human",
                    createdAt: "now",
                    updatedAt: "now"
                },
                {
                    id: "20000000-0000-0000-0000-000000000003",
                    category: "subspecies",
                    ruleConceptKey: "subspecies:variant-human",
                    createdAt: "now",
                    updatedAt: "now"
                },
                {
                    id: "20000000-0000-0000-0000-000000000004",
                    category: "deity",
                    ruleConceptKey: "deity:pelor",
                    createdAt: "now",
                    updatedAt: "now"
                }
            ],
            progressionEntries: [
                {
                    id: startingClassId,
                    ordinal: 0,
                    kind: "class",
                    ruleConceptKey: "class:fighter",
                    parentAdvancementEntryId: null,
                    createdAt: "now",
                    updatedAt: "now",
                    level: 1
                },
                {
                    id: "30000000-0000-0000-0000-000000000002",
                    ordinal: null,
                    kind: "subclass",
                    ruleConceptKey: "subclass:champion",
                    parentAdvancementEntryId: startingClassId,
                    createdAt: "now",
                    updatedAt: "now",
                    level: null
                }
            ],
            baseAbilityScoreInputs: abilityKeys.map((abilityKey, index) => ({
                id: `40000000-0000-0000-0000-00000000000${index}`,
                abilityKey,
                score: 10 + index,
                createdAt: "now",
                updatedAt: "now"
            }))
        },
        references: {},
        chooser: { kind: "closed" },
        saving: null,
        savingAbility: null,
        savingAdvancementLevel: null,
        featReferences: {},
        featChooser: { kind: "closed" },
        savingFeat: null
    };
}

function choice(choiceKey, kind, sourceConceptKey) {
    return {
        choiceKey,
        groupKey: `group:${choiceKey}`,
        displayName: choiceKey,
        kind,
        state: "choice-required",
        options: [],
        sourceConceptKey
    };
}

test("guided builder routes rule choices to the selected entity that owns them", () => {
    const builder = readyBuilder();

    assert.deepEqual(
        new Set(getGuidedBuilderChoiceSourceKeys(builder, "class")),
        new Set(["class:fighter", "subclass:champion"]));
    assert.deepEqual(
        new Set(getGuidedBuilderChoiceSourceKeys(builder, "background")),
        new Set(["background:acolyte"]));
    assert.deepEqual(getGuidedBuilderChoiceSourceKeys(builder, "other"), ["deity:pelor"]);
    assert.deepEqual(
        new Set(getGuidedBuilderChoiceSourceKeys(builder, "species")),
        new Set(["species:human", "subspecies:variant-human"]));
    assert.deepEqual(
        new Set(getGuidedBuilderOwnedChoiceSourceKeys(builder)),
        new Set([
            "class:fighter",
            "subclass:champion",
            "background:acolyte",
            "deity:pelor",
            "species:human",
            "subspecies:variant-human"
        ]));

    const mechanics = {
        ruleChoices: [
            choice("Fighting Style", "fighting-style", "class:fighter"),
            choice("Background Ability", "ability-score", "background:acolyte"),
            choice("Deity Language", "language", "deity:pelor"),
            choice("Variant Human Feat", "feat", "species:human"),
            choice("General Ability", "ability-score-set", undefined)
        ]
    };
    const states = getGuidedBuilderSectionStates(builder, mechanics);

    assert.equal(states.find(section => section.id === "class").status, "incomplete");
    assert.equal(states.find(section => section.id === "background").status, "incomplete");
    assert.equal(states.find(section => section.id === "species").status, "incomplete");
    assert.equal(states.find(section => section.id === "abilities").status, "incomplete");
    assert.equal(states.find(section => section.id === "equipment").status, "incomplete");
    assert.match(states.find(section => section.id === "equipment").detail, /not yet been resolved/);
    assert.match(states.find(section => section.id === "background").detail, /1 required Background choice remains/);
    assert.match(states.find(section => section.id === "species").detail, /1 required Species choice remains/);
    assert.match(states.find(section => section.id === "abilities").detail, /1 required Ability Score choice remains/);

    const sourceResolved = {
        ruleChoices: mechanics.ruleChoices.map(value =>
            value.sourceConceptKey === undefined ? value : { ...value, state: "resolved" })
    };
    const sourceResolvedStates = getGuidedBuilderSectionStates(builder, sourceResolved);
    assert.equal(sourceResolvedStates.find(section => section.id === "class").status, "resolved");
    assert.equal(sourceResolvedStates.find(section => section.id === "background").status, "incomplete");
    assert.equal(sourceResolvedStates.find(section => section.id === "other").status, "resolved");
    assert.match(sourceResolvedStates.find(section => section.id === "background").detail, /Life Experiences integration is pending/);
    assert.equal(sourceResolvedStates.find(section => section.id === "species").status, "resolved");
    assert.equal(sourceResolvedStates.find(section => section.id === "abilities").status, "incomplete");
    assert.equal(sourceResolvedStates.find(section => section.id === "equipment").status, "incomplete");
});

test("canonical Origin uses its own state rather than the legacy Species step", () => {
    const builder = readyBuilder();
    const metadata = {
        status: "ready",
        savedState: null, draft: null, catalog: {}, preview: null,
        readOnly: false, chooser: { kind: "closed" }, busy: false
    };
    const legacy = getGuidedBuilderSectionStates(builder,
        { ruleChoices: [], projectionConflicts: [] }, null, false, metadata);
    assert.equal(legacy.find(section => section.id === "species").label, "Character Origins");
    assert.equal(legacy.find(section => section.id === "species").status, "incomplete");
    assert.match(legacy.find(section => section.id === "species").detail,
        /Legacy Species\/Subspecies selections require explicit Origin reconciliation/);

    const nativeBuilder = structuredClone(builder);
    nativeBuilder.build.foundationalSelections = nativeBuilder.build.foundationalSelections
        .filter(item => !["species", "subspecies"].includes(item.category));
    const saved = getGuidedBuilderSectionStates(nativeBuilder,
        { ruleChoices: [], projectionConflicts: [] }, null, false, {
            ...metadata,
            savedState: { revision: 1, profile: { underlying: {
                speciesId: "species.orc", ancestryId: null } } }
        });
    assert.equal(saved.find(section => section.id === "species").status, "resolved");
    assert.match(saved.find(section => section.id === "species").detail,
        /committed; current cross-pillar mechanics still need integration/);
});

test("only the current native equipment preview can mark the Equipment step resolved", () => {
    const builder = readyBuilder();
    const pendingEquipment = {
        ruleChoices: [choice(
            "choice.class-fighter.starting-equipment.0.0",
            "starting-equipment",
            "class:fighter")],
        projectionConflicts: []
    };
    attachRulesCoreContext(pendingEquipment, {
        grants: [{
            grantKey: "grant.class-fighter.starting-equipment.fixed.item",
            kind: "starting-equipment-item",
            targetKey: "item:dagger",
            displayName: "Dagger",
            sourceConceptKey: "class:fighter"
        }]
    });

    const pendingStates = getGuidedBuilderSectionStates(builder, pendingEquipment);
    assert.equal(pendingStates.find(section => section.id === "class").status, "resolved");
    assert.equal(pendingStates.find(section => section.id === "equipment").status, "incomplete");
    assert.match(
        pendingStates.find(section => section.id === "equipment").detail,
        /Native starting-equipment options have not yet been resolved/);

    const resolvedEquipment = {
        ruleChoices: [{
            ...pendingEquipment.ruleChoices[0],
            state: "resolved",
            selectedValue: "package-a"
        }],
        projectionConflicts: []
    };
    attachRulesCoreContext(resolvedEquipment, {
        grants: [{
            grantKey: "grant.class-fighter.starting-equipment.selected.item",
            kind: "starting-equipment-item",
            targetKey: "item:longsword",
            displayName: "Longsword",
            sourceConceptKey: "class:fighter"
        }]
    });
    const resolvedStates = getGuidedBuilderSectionStates(builder, resolvedEquipment);
    assert.equal(resolvedStates.find(section => section.id === "equipment").status, "incomplete");
    const nativeResult = getGuidedBuilderSectionStates(builder, resolvedEquipment, {
        contractVersion: 1, rulesetId: "first-party-001",
        fingerprint: "a".repeat(64), status: "resolved",
        grants: [{ grantKey: "native.initial", kind: "item",
            targetKey: "item.demo.knife", displayName: "Demo Knife", quantity: 1 }],
        choices: [], issues: []
    });
    assert.equal(nativeResult.find(section => section.id === "equipment").status, "resolved");
    const unavailable = getGuidedBuilderSectionStates(builder, resolvedEquipment, {
        contractVersion: 1, rulesetId: "first-party-001",
        fingerprint: "a".repeat(64), status: "unavailable",
        grants: [], choices: [],
        issues: [{ code: "native-equipment-not-reconciled",
            path: "class.demo", detail: "Still being developed." }]
    });
    assert.equal(unavailable.find(section => section.id === "equipment").status, "incomplete");
    const received = getGuidedBuilderSectionStates(builder, resolvedEquipment, null, true);
    assert.equal(received.find(section => section.id === "equipment").status, "resolved");

    const conflictOnly = {
        projectionConflicts: [{
            conflictKey: "conflict.class:fighter.starting-equipment.item.0",
            kind: "source-unavailable",
            message: "Fighter: starting equipment can not be resolved.",
            relatedMechanicKeys: [],
            relatedConceptKeys: ["class:fighter"]
        }]
    };
    attachRulesCoreContext(conflictOnly, { grants: [] });
    const conflictStates = getGuidedBuilderSectionStates(builder, conflictOnly);
    assert.equal(conflictStates.find(section => section.id === "class").status, "resolved");
    assert.equal(conflictStates.find(section => section.id === "equipment").status, "incomplete");
    assert.match(
        conflictStates.find(section => section.id === "equipment").detail,
        /Native starting-equipment options have not yet been resolved/);
});

test("guided feature summaries follow explicit owning sources without name parsing", () => {
    const builder = readyBuilder();
    const mechanics = {
        features: [
            { key: "fighter-one", label: "Fighting Style", kind: "class-feature", state: "active", sourceConceptKey: "class:fighter", acquisitionLevel: 1 },
            { key: "champion-three", label: "Improved Critical", kind: "subclass-feature", state: "active", sourceConceptKey: "subclass:champion", acquisitionLevel: 3 },
            { key: "human-trait", label: "Versatile", kind: "species-trait", state: "active", sourceConceptKey: "species:human" },
            { key: "other", label: "Unrelated Feature", kind: "feature", state: "active", sourceConceptKey: "class:wizard", acquisitionLevel: 1 }
        ]
    };

    const classFeatures = getGuidedSourceFeatures(
        mechanics,
        getGuidedBuilderChoiceSourceKeys(builder, "class"));
    assert.deepEqual(classFeatures.map(feature => feature.label), ["Fighting Style", "Improved Critical"]);

    const speciesFeatures = getGuidedSourceFeatures(
        mechanics,
        getGuidedBuilderChoiceSourceKeys(builder, "species"));
    assert.deepEqual(speciesFeatures.map(feature => feature.label), ["Versatile"]);
    assert.equal(classFeatures.some(feature => feature.label === "Unrelated Feature"), false);
});

test("guided builder opens on Class and renderer uses the same source routing model", async () => {
    const state = createInitialState({ kind: "new" });
    assert.equal(state.guidedBuilder.activeSection, "class");

    const source = await readFile(new URL("../src/ui/sheet.ts", import.meta.url), "utf8");
    assert.match(source, /sourceConceptKeys:\s*getGuidedBuilderChoiceSourceKeys\(builder, "class"\)/);
    assert.match(source, /sourceConceptKeys:\s*getGuidedBuilderChoiceSourceKeys\(builder, "background"\)/);
    assert.match(source, /case "species": \{/);
    assert.match(source, /renderOriginBuilder\(characterId, origin, builder\.build/);
    assert.doesNotMatch(source, /choices:\s*\["species", "subspecies"\]/);
    assert.match(source, /excludedSourceConceptKeys:\s*getGuidedBuilderOwnedChoiceSourceKeys\(builder\)/);
    assert.match(source, /excludedChoiceKinds:\s*\["subclass", "starting-equipment"\]/);
    assert.match(source, /excludedChoiceKinds:\s*\["starting-equipment"\]/);
    assert.match(source, /excludedChoiceKinds:\s*\["starting-class", "subclass", "starting-equipment"\]/);
    assert.match(source, /renderGuidedSourceFeatures\([\s\S]*"Class Features"/);
    assert.match(source, /renderGuidedSourceFeatures\([\s\S]*"Background Features"/);
    // Origin grants are not yet projected through legacy Species source keys.
    assert.doesNotMatch(source, /"Species Traits"/);
    assert.doesNotMatch(source, /getGuidedBuilderSectionStates\(builder, mechanics\)\.map/);
    assert.doesNotMatch(source, /choice\.kind,\s*choice\.sourceConceptKey/);
});

test("Life Experiences uses the native source picker for both Upbringing and Background", async () => {
    const sheet = await readFile(new URL("../src/ui/sheet.ts", import.meta.url), "utf8");
    const step = sheet.slice(sheet.indexOf('case "background": {'), sheet.indexOf('case "species": {'));
    assert.match(step, /renderExperiencePicker\("upbringing"\), handlers\.renderExperiencePicker\("background"\)/);
    assert.doesNotMatch(step, /renderCharacterBuilder/);
});

test("guided builder uses numbered steps, sequential navigation, a Rules Core-backed Equipment step, and a non-blocking sheet exit", async () => {
    const source = await readFile(new URL("../src/ui/sheet.ts", import.meta.url), "utf8");
    const builderSource = await readFile(new URL("../src/ui/builder.ts", import.meta.url), "utf8");

    assert.match(source, /`\$\{index \+ 1\}\. \$\{section\.label\} · \$\{guidedStatusLabel\(section\.status\)\}`/);
    assert.match(source, /const unavailable = section\.status === "unavailable"/);
    assert.match(source, /createButton\([\s\S]*handlers\.selectGuidedBuilderSection\(section\.id\),\s*unavailable\)/);
    assert.match(source, /sectionStates\.slice\(activeIndex \+ 1\)\.find\(section => section\.status !== "unavailable"\)/);
    assert.match(source, /case "equipment":/);
    assert.match(source, /projectNativeStartingEquipment\(nativeEquipment/);
    assert.doesNotMatch(source, /projectGuidedStartingEquipment\(/);
    assert.match(source, /renderGuidedStartingEquipment\(/);
    assert.match(source, /handlers\.rules\.setChoice/);
    assert.match(source, /handlers\.routine\.materializeStartingEquipment/);
    assert.match(source, /"Starting Equipment"/);
    assert.match(source, /not yet available from the native Rules Core contract/);
    assert.match(source, /projectNativeStartingEquipment\(nativeEquipment/);
    assert.match(source, /`Previous: \$\{previousSection\.label\}`/);
    assert.match(source, /`Next: \$\{nextSection\.label\}`/);
    assert.match(source, /"Review Character"/);
    assert.match(source, /"Review & What's Next"/);
    assert.match(source, /"View Character Sheet"/);
    assert.match(source, /handlers\.closeGuidedBuilder/);
    assert.match(builderSource, /reference\.status === "none" \? "Choose" : "Change"/);
    assert.match(builderSource, /const actionLabel = reference\.status === "none" \? "Choose" : "Change"/);
});

test("committed native Origin completes construction without asserting full mechanics readiness", () => {
    const builder = readyBuilder();
    builder.build.foundationalSelections = builder.build.foundationalSelections
        .filter(item => !["species", "subspecies"].includes(item.category));
    const nativeOrigin = {
        status: "ready", savedState: null, draft: null, catalog: {}, preview: null,
        readOnly: false, chooser: { kind: "closed" }, busy: false
    };
    const mechanics = {
        ruleChoices: [choice("Unresolved Class Choice", "fighting-style", "class:fighter")],
        projectionConflicts: [{
            conflictKey: "conflict.class:fighter", kind: "source-unavailable",
            message: "Class effects unresolved.", relatedMechanicKeys: [],
            relatedConceptKeys: ["class:fighter"]
        }]
    };
    const section = (state, rules = mechanics, source = builder) =>
        getGuidedBuilderSectionStates(source, rules, null, false, state)
            .find(entry => entry.id === "species");

    assert.equal(section(nativeOrigin).status, "incomplete",
        "A character without an Origin has not completed construction.");
    const savedUncommitted = { ...nativeOrigin, draft: {
        revision: 1, proposal: { intent: 0, selectedSpeciesId: "species.orc" }
    }};
    assert.equal(section(savedUncommitted).status, "incomplete",
        "Saving a draft does not activate it.");
    const incompleteHuman = { ...savedUncommitted, preview: {
        previewOnly: true, result: { status: 1, issues: [
            { code: "origin-feat-required" }
        ] }
    }, draft: { revision: 2, proposal: { intent: 0,
        selectedSpeciesId: "species.human" } } };
    assert.equal(section(incompleteHuman).status, "incomplete");

    const committedOrc = { ...nativeOrigin, savedState: { revision: 1,
        profile: { underlying: { speciesId: "species.orc", ancestryId: null } } } };
    const complete = section(committedOrc);
    assert.equal(complete.status, "resolved");
    assert.match(complete.detail, /committed; current cross-pillar mechanics still need integration/);
    const all = getGuidedBuilderSectionStates(builder, mechanics, null, false, committedOrc);
    assert.equal(all.find(x => x.id === "class").status, "incomplete",
        "Committing Origin must not resolve downstream class conflicts.");
    assert.equal(all.find(x => x.id === "equipment").status, "incomplete");
    assert.equal(section({ ...committedOrc, status: "loading" }).status, "incomplete");
    assert.equal(section(committedOrc, mechanics, readyBuilder()).status, "incomplete",
        "An unresolved legacy Species selection prevents claiming reconciliation.");
});


test("native class readiness requires authoritative configuration evidence", () => {
    const builder = readyBuilder();
    builder.build.progressionEntries = [{ ...builder.build.progressionEntries[0], ruleConceptKey: "class.warlock" }];
    const section = mechanics => getGuidedBuilderSectionStates(builder, mechanics)
        .find(value => value.id === "class");
    assert.equal(section({}).status, "incomplete");
    for (const status of ["incomplete", "invalid", "unavailable"]) {
        assert.equal(section({ nativeClassConfiguration: {
            status, requirements: ["advancement.class.warlock.invocations:1"], issues: []
        }}).status, "incomplete");
    }
    assert.match(section({ nativeClassConfiguration: {
        status: "incomplete", requirements: ["advancement.class.warlock.invocations:1"], issues: []
    }}).detail, /Invocation points: 1 remaining/);
    assert.equal(section({ nativeClassConfiguration: {
        status: "resolved", requirements: [], issues: []
    }}).status, "resolved");
    builder.build.progressionEntries = [];
    assert.equal(section({}).status, "incomplete");
});

test("guided ability drafts survive refresh and unrelated saves without becoming saved scores", async () => {
    const { createGuidedAbilityDrafts } = await import("../.test-dist/features/abilities/ability-stats.js");
    const drafts = createGuidedAbilityDrafts();
    drafts.write("strength", "10", "14");
    drafts.write("dexterity", "", "16");
    assert.deepEqual(drafts.read("strength", "10"), { value: "14", dirty: true, changed: false });
    assert.deepEqual(drafts.read("dexterity", ""), { value: "16", dirty: true, changed: false });
    assert.deepEqual(drafts.read("strength", "12"), { value: "14", dirty: true, changed: true });
    assert.deepEqual(drafts.read("strength", "14"), { value: "14", dirty: false, changed: false });
    assert.deepEqual(drafts.read("dexterity", ""), { value: "16", dirty: true, changed: false });
    drafts.discard("dexterity");
    assert.equal(drafts.read("dexterity", "").dirty, false);
    assert.equal(createGuidedAbilityDrafts().read("strength", "10").value, "10");
});

test("establishment review distinguishes historical receipt, missing receipt and unavailable authority", async () => {
    const { decodeEstablishmentReview } = await import("../.test-dist/features/guided/establishment-review.js");
    assert.deepEqual(decodeEstablishmentReview({ status: "NotRecorded", receipt: null,
        issues: ["establishment-not-recorded"], effectiveMechanicsReady: false }),
        { kind: "not-recorded", issues: ["establishment-not-recorded"] });
    assert.deepEqual(decodeEstablishmentReview({ status: "AlreadyEstablished",
        receipt: { requestId: "test-receipt", committedCharacterRevision: 5,
            committedOriginRevision: 1, deferredContent: ["spell-catalog"], establishedAt: "now" },
        effectiveMechanicsReady: false }),
        { kind: "established", deferredContent: ["spell-catalog"], gameplayReady: false });
    assert.equal(decodeEstablishmentReview({ status: "AlreadyEstablished", receipt: null,
        effectiveMechanicsReady: false }).kind, "unavailable");
    assert.equal(decodeEstablishmentReview({ status: "VerificationUnavailable", receipt: null,
        issues: ["establishment-verifier-unavailable"], effectiveMechanicsReady: false }).kind, "blocked");
    assert.equal(decodeEstablishmentReview({ status: "NotRecorded", receipt: null,
        effectiveMechanicsReady: true }).kind, "unavailable");
});
