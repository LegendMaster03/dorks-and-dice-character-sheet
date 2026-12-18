import test from "node:test";
import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { createInitialState } from "../.test-dist/app-state.js";
import { createApplication } from "../.test-dist/render-lifecycle.js";
import { createHarvestingCraftingWorkflow } from "../.test-dist/features/harvesting/harvesting-workflow.js";
import { resolveHarvestingHelperTraining, isHarvestingHelperCurrent } from "../.test-dist/features/harvesting/harvesting-workflow-core.js";
import { getGuidedBuilderSectionStates } from "../.test-dist/ui/sheet-model.js";
import { readHarvestAward } from "../.test-dist/features/harvesting/harvesting-award-receipt.js";

const sourceAttribution = {
    workKey: "fixture",
    workDisplayName: "Fixture Harvesting",
    provider: "Fixture",
    gameEdition: "5e",
    releaseKind: "test",
    publicationDate: "2026-09-26",
    referenceUri: "https://example.test/harvesting"
};

function createWorkflowHarness(mutate = async () => false) {
    let renders = 0;
    let mutations = 0;
    const application = createApplication(
        createInitialState({ kind: "new" }),
        () => { renders += 1; });
    const routine = {
        current: () => application.getState().routine,
        mutate: async (_kind, operation) => { mutations += 1; return await mutate(operation); }
    };
    const presentation = { load: async () => {} };
    const environment = {
        embedded: false,
        toolBasePath: "",
        toolRoute: "/",
        contextUrl: null,
        standaloneDevelopment: true,
        rulesCoreDevelopmentBaseUrl: "https://rules.example.test"
    };
    const workflow = createHarvestingCraftingWorkflow(
        application,
        routine,
        presentation,
        environment);
    return {
        application,
        workflow,
        renderCount: () => renders,
        mutationCount: () => mutations,
        resetRenderCount: () => { renders = 0; }
    };
}

test("Harvesting draft edits do not replace the action target before Calculate Harvest", async () => {
    const perform = async operation => {
        try { await operation(); return true; } catch { return false; }
    };
    const harness = createWorkflowHarness(perform);
    const { application, workflow } = harness;
    const table = {
        source: sourceAttribution,
        creatureType: "beast",
        creatureTypeDisplayName: "Beast",
        skillKey: "skill.survival",
        skillDisplayName: "Survival",
        components: [{
            key: "hide",
            displayName: "Hide",
            componentDc: 10,
            quantity: null,
            origin: null
        }],
        creatureConceptKey: null,
        creatureDisplayName: null,
        creatureSize: "Medium",
        creatureOverridesApplied: false,
        manualEditsApplied: false
    };
    application.dispatch({
        type: "harvesting-crafting-updated",
        state: {
            ...application.getState().harvestingCrafting,
            open: true,
            catalogStatus: "ready",
            tableStatus: "ready",
            tableRequest: { creatureType: "beast" },
            table,
            creatureType: "beast",
            creatureSize: "Medium",
            harvestOrder: ["hide"]
        }
    }, { render: false });
    harness.resetRenderCount();

    workflow.setAssessmentResult(20);
    workflow.setCarvingResult(20);
    await workflow.editHarvestComponent("hide", 10, 1);

    assert.equal(harness.renderCount(), 0);
    const draft = application.getState().harvestingCrafting;
    assert.equal(draft.assessmentResult, 20);
    assert.equal(draft.carvingResult, 20);
    assert.equal(draft.table.components[0].quantity, 1);
    assert.equal(draft.tableRequest.manualEdits.upsertComponents[0].quantity, 1);

    const requests = [];
    const awardRequests = [];
    const previousFetch = globalThis.fetch;
    const previousWindow = globalThis.window;
    const values = new Map();
    const localStorage = {
        getItem: key => values.get(key) ?? null,
        setItem: (key, value) => values.set(key, value),
        removeItem: key => values.delete(key)
    };
    const stub = async (_url, init) => {
        if (String(_url).endsWith("/state/inventory/transaction")) {
            awardRequests.push(JSON.parse(init.body));
            if (awardRequests.length === 1) throw new Error("Response lost");
            return Response.json({});
        }
        if (String(_url).endsWith("/api/native-rules/ruleset")) {
            return Response.json({
                contractVersion: 1, rulesetId: "first-party-001",
                fingerprint: "a".repeat(64),
                capabilities: { harvestingResolution: "type-monster-manual-edits" }
            });
        }
        const request = JSON.parse(init.body);
        requests.push(request);
        const edit = request.table.manualEdits.upsertComponents[0];
        return Response.json({
            table: {
                ...table,
                components: [{
                    ...table.components[0],
                    componentDc: edit.componentDc,
                    quantity: edit.quantity
                }],
                manualEditsApplied: true
            },
            assessmentRollMode: "normal",
            carvingRollMode: "normal",
            creatureSize: request.creatureSize,
            assessmentResult: request.assessmentResult,
            carvingResult: request.carvingResult,
            helperCount: 0,
            helperContribution: 0,
            harvestingResult: request.carvingResult,
            components: [{
                ...table.components[0],
                componentDc: edit.componentDc,
                harvestDc: edit.componentDc,
                quantity: edit.quantity,
                awarded: true
            }]
        });
    };
    globalThis.fetch = stub;
    globalThis.window = { fetch: stub, localStorage, crypto: globalThis.crypto };
    try {
        await workflow.evaluate();
        assert.equal(requests.length, 1);
        assert.equal(requests[0].table.rulesetId, "first-party-001");
        assert.equal(requests[0].table.fingerprint, "a".repeat(64));
        assert.equal(requests[0].table.manualEdits.upsertComponents[0].quantity, 1);
        const result = application.getState().harvestingCrafting;
        assert.equal(result.outcomeStatus, "ready");
        assert.equal(result.outcome.components[0].quantity, 1);
        assert.equal(result.tableRequest.manualEdits.upsertComponents[0].quantity, 1);
        assert.ok(harness.renderCount() >= 2);

        // A visible award action can outlive its outcome while quantity drafts
        // update without rendering. It must refresh the preview, not silently
        // return or award an unseen recomputation.
        await workflow.editHarvestComponent("hide", 10, 2);
        assert.equal(application.getState().harvestingCrafting.outcome, null);
        await workflow.awardHarvest("character");
        assert.equal(requests.length, 2);
        assert.equal(harness.mutationCount(), 0);
        const reviewed = application.getState().harvestingCrafting;
        assert.equal(reviewed.outcome.components[0].quantity, 2);
        assert.match(reviewed.message, /Review the updated result/);
        await workflow.awardHarvest("character");
        assert.equal(harness.mutationCount(), 1);
        assert.equal(awardRequests.length, 1);
        assert.equal(awardRequests[0].additions[0].quantity, 2);
        assert.match(awardRequests[0].operationId, /^[0-9a-f-]{36}$/);
        assert.equal(readHarvestAward(localStorage, "character").status, "pending");
        // A fresh workflow has no draft or in-memory outcome. The retained
        // transaction is sufficient to recover the exact request.
        const reloaded = createWorkflowHarness(perform);
        await reloaded.workflow.retryHarvestAward("character");
        assert.deepEqual(awardRequests[1], awardRequests[0]);
        assert.equal(readHarvestAward(localStorage, "character").status, "completed");
        await reloaded.workflow.retryHarvestAward("character");
        assert.equal(awardRequests.length, 2);
        reloaded.workflow.beginNewHarvest("character");
        assert.equal(readHarvestAward(localStorage, "character"), null);
    } finally {
        globalThis.fetch = previousFetch;
        globalThis.window = previousWindow;
    }
});

test("invalid Harvesting component drafts still surface validation immediately", async () => {
    const harness = createWorkflowHarness();
    const { application, workflow } = harness;
    application.dispatch({
        type: "harvesting-crafting-updated",
        state: {
            ...application.getState().harvestingCrafting,
            tableStatus: "ready",
            tableRequest: { creatureType: "beast" },
            table: {
                source: sourceAttribution,
                creatureType: "beast",
                creatureTypeDisplayName: "Beast",
                skillKey: "skill.survival",
                skillDisplayName: "Survival",
                components: [{
                    key: "hide",
                    displayName: "Hide",
                    componentDc: 10,
                    quantity: null,
                    origin: null
                }],
                creatureConceptKey: null,
                creatureDisplayName: null,
                creatureSize: "Medium",
                creatureOverridesApplied: false,
                manualEditsApplied: false
            },
            harvestOrder: ["hide"]
        }
    }, { render: false });
    harness.resetRenderCount();

    await workflow.editHarvestComponent("hide", 0, 1);

    assert.match(
        application.getState().harvestingCrafting.message,
        /positive whole numbers/i);
    assert.equal(harness.renderCount(), 1);
});

test("Crafting scalar drafts persist without rerendering the modal", () => {
    const harness = createWorkflowHarness();
    const { application, workflow } = harness;

    workflow.setCraftingRecipeName("Moonsteel Blade");
    workflow.setCraftingOutputName("Moonsteel Longsword");
    workflow.setCraftingOutputQuantity(1);
    workflow.setCraftingManualName("Blacksmithing");
    workflow.setCraftingManualContribution(7);
    workflow.setCraftingManufacturingManualAbilityModifier(4);
    workflow.setCraftingTargetDc(18);
    workflow.setCraftingOtherModifier(2);
    workflow.setCraftingManufacturingRequiredHours(8);
    workflow.setCraftingManufacturingCompletedHours(8);

    assert.equal(harness.renderCount(), 0);
    const state = application.getState().harvestingCrafting;
    assert.equal(state.craftingRecipeName, "Moonsteel Blade");
    assert.equal(state.craftingOutputName, "Moonsteel Longsword");
    assert.equal(state.craftingManualContribution, 7);
    assert.equal(state.craftingManufacturingManualAbilityModifier, 4);
    assert.equal(state.craftingTargetDc, 18);
    assert.equal(state.craftingOtherModifier, 2);
    assert.equal(state.craftingManufacturingCompletedHours, 8);
});

test("Skill disclosures use native details-summary keyboard semantics with visible focus", async () => {
    const skills = await readFile(new URL("../src/ui/skills.ts", import.meta.url), "utf8");
    const foundation = await readFile(new URL("../src/styles/foundation.css", import.meta.url), "utf8");

    assert.match(skills, /createElement\("details", "dd-skill-disclosure/);
    assert.match(skills, /createElement\("summary", "dd-skill-disclosure__summary"\)/);
    assert.doesNotMatch(skills, /summary\.setAttribute\("role",\s*"button"\)/);
    assert.doesNotMatch(skills, /summary\.setAttribute\("tabindex"/i);
    assert.doesNotMatch(skills, /summary\.tabIndex\s*=/);
    assert.doesNotMatch(skills, /summary\.addEventListener\("keydown"/);
    assert.match(
        foundation,
        /\.dd-sheet summary:focus-visible\s*\{[^}]*outline:\s*3px solid var\(--dd-sheet-focus\)/s);
});

test("core Proficiency Bonus consumes Rules Core proficiency mechanics from Training", async () => {
    const coreStats = await readFile(new URL("../src/ui/core-stats.ts", import.meta.url), "utf8");

    assert.match(coreStats, /\.\.\.\(mechanics\?\.training \?\? \[\]\)/);
    assert.match(coreStats, /\.\.\.\(mechanics\?\.combatFundamentals \?\? \[\]\)/);
    assert.match(coreStats, /renderProficiencyQuickCard\(proficiencyValues\)/);
});

test("Guided Abilities remains incomplete while Rules Core requires Ability Score choices", async () => {
    const abilityKeys = ["strength", "dexterity", "constitution", "intelligence", "wisdom", "charisma"];
    const builder = {
        status: "ready",
        build: {
            characterId: "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa",
            builderStatus: "BuildInProgress",
            readOnly: false,
            foundationalSelections: [],
            progressionEntries: [],
            baseAbilityScoreInputs: abilityKeys.map((abilityKey, index) => ({
                id: `00000000-0000-0000-0000-00000000000${index}`,
                abilityKey,
                score: 10 + index,
                createdAt: "now",
                updatedAt: "now"
            }))
        }
    };
    const choice = {
        choiceKey: "choice.background.acolyte.ability.0.0",
        groupKey: "choice-group.background.acolyte.ability.0",
        displayName: "Acolyte Ability +2",
        kind: "ability-score",
        state: "choice-required",
        options: [
            { value: "intelligence", displayName: "Intelligence" },
            { value: "wisdom", displayName: "Wisdom" },
            { value: "charisma", displayName: "Charisma" }
        ]
    };

    const pending = getGuidedBuilderSectionStates(builder, { ruleChoices: [choice] });
    const pendingAbilities = pending.find(section => section.id === "abilities");
    assert.equal(pendingAbilities.status, "incomplete");
    assert.match(pendingAbilities.detail, /1 required Ability Score choice remains/);

    const resolved = getGuidedBuilderSectionStates(builder, {
        ruleChoices: [{ ...choice, state: "resolved", selectedValue: "wisdom" }]
    });
    const resolvedAbilities = resolved.find(section => section.id === "abilities");
    assert.equal(resolvedAbilities.status, "resolved");

    const sheet = await readFile(new URL("../src/ui/sheet.ts", import.meta.url), "utf8");
    assert.match(sheet, /getGuidedBuilderSectionStates\(\s*builder,\s*mechanics,\s*nativeEquipment,\s*equipmentReceived,\s*origin\)/);
    assert.match(sheet, /heading:\s*"Required Ability Choices"/);
    assert.match(sheet, /choiceKinds:\s*\["ability-score", "ability-score-set"\]/);
});

test("ordinary advancement uses a dedicated floating workspace instead of raw level editing", async () => {
    const advancement = await readFile(new URL("../src/ui/advancement.ts", import.meta.url), "utf8");
    const panel = await readFile(new URL("../src/features/advancement/advancement-panel.ts", import.meta.url), "utf8");
    const css = await readFile(new URL("../src/styles/advancement.css", import.meta.url), "utf8");

    assert.match(advancement, /"Advance Character"/);
    assert.match(advancement, /renderCharacterAdvancementPanel/);
    assert.doesNotMatch(advancement, /Save Level/);
    assert.doesNotMatch(advancement, /data-advancement-level-editor/);

    assert.match(panel, /dd-character-advancement-overlay/);
    assert.match(panel, /aria-modal", "true"/);
    assert.match(panel, /Take a level in another Class/);
    assert.match(panel, /Qualify for a Prestige Class/);
    assert.match(panel, /What will change/);
    assert.match(panel, /Apply Advancement/);
    assert.doesNotMatch(panel, /Save Level|data-advancement-level-editor/);

    assert.match(css, /\.dd-character-advancement-overlay\s*\{[\s\S]*position:\s*fixed/);
    assert.match(css, /\.dd-character-advancement-surface\s*\{[\s\S]*width:\s*min\(78rem, 100%\)/);
});

test("Prestige Class advancement remains inspectable when eligibility is unresolved", async () => {
    const panel = await readFile(new URL("../src/features/advancement/advancement-panel.ts", import.meta.url), "utf8");
    const workflow = await readFile(new URL("../src/features/advancement/advancement-workflow.ts", import.meta.url), "utf8");

    assert.match(workflow, /"class" \| "prestigeClass" \| "subclass"/);
    assert.match(workflow, /prestigeClassConceptKey/);
    assert.match(workflow, /searchNativeOptions/);
    assert.doesNotMatch(workflow, /searchResolvedRules\(environment, entityType, normalizedQuery\)/);
    assert.match(workflow, /Native eligibility for this advancement category is not implemented yet/);
    assert.doesNotMatch(workflow, /eligible[^\n]*filter/i);

    assert.match(panel, /Eligibility unresolved/);
    assert.match(panel, /Known requirements are shown below/);
    assert.match(panel, /Check Requirements/);
    assert.match(panel, /Rules Core does not yet have enough normalized prerequisite data/);
});

test("advancement choices use preview-only drafts and cancel discards them", async () => {
    const { createAdvancementWorkflow } = await import("../.test-dist/features/advancement/advancement-workflow.js");
    const requests = [];
    const application = createApplication(createInitialState({ kind: "new" }), () => {});
    const build = { progressionEntries: [{ id: "warlock-occurrence", kind: "class", ruleConceptKey: "class.warlock", level: 1 }] };
    const buildState = { current: () => ({ build }), resolveReferences: async () => {} };
    const environment = { embedded: false, toolBasePath: "", toolRoute: "/", contextUrl: null, standaloneDevelopment: true };
    const previousWindow = globalThis.window;
    globalThis.window = { fetch: async (url, init) => {
        requests.push({ url, body: JSON.parse(init.body) });
        return Response.json({ canApply: false, requiredChoices: [], blockingConflicts: [] });
    } };
    try {
        const workflow = createAdvancementWorkflow(application, buildState, { load: async () => {} }, environment);
        await workflow.previewExisting("character", "warlock-occurrence");
        await workflow.resolveChoice("character", "native-option.class.warlock.invocation.2", "invocation.armor-of-shadows");
        assert.equal(requests.length, 2);
        assert.ok(requests.every(request => request.url.endsWith("/advancement/preview")));
        assert.equal(requests[1].body.selectedOptions["native-option.class.warlock.invocation.2"], "invocation.armor-of-shadows");
        assert.equal(requests[1].body.expectedClassLevel, 1);
        workflow.closeAdvancement();
        assert.equal(workflow.current().request, null);
        await workflow.configureCurrent("character", "warlock-occurrence");
        assert.equal(requests.at(-1).body.configureCurrentLevel, true);
        assert.equal(requests.at(-1).body.selectedOptions, undefined);
        assert.equal(build.progressionEntries[0].level, 1);
    } finally { globalThis.window = previousWindow; }
});


test("Harvesting helpers use exact native Skill proficiency and do not treat not proficient as proficient", () => {
    const mechanics = training => ({
        combatFundamentals: [{ key: "proficiency.standard", label: "Proficiency bonus", effectiveValue: 3 }],
        competencies: { entries: [
            { key: "skill.survival", training },
            { key: "competency.survival", training: "proficient" },
            { key: "skill.tracking", training: "proficient" }
        ]}
    });
    assert.deepEqual(resolveHarvestingHelperTraining(mechanics("proficient"), "skill.survival"),
        { proficiencyBonus: 3, isProficient: true });
    assert.deepEqual(resolveHarvestingHelperTraining(mechanics("not proficient"), "skill.survival"),
        { proficiencyBonus: 3, isProficient: false });
    assert.equal(resolveHarvestingHelperTraining(mechanics(undefined), "skill.survival"), null);
    assert.equal(resolveHarvestingHelperTraining(mechanics("proficient"), "competency.survival"), null);
    assert.equal(resolveHarvestingHelperTraining(mechanics("proficient"), "skill.arcana"), null);
    assert.equal(resolveHarvestingHelperTraining({ competencies: mechanics("proficient").competencies }, "skill.survival"), null);
});


test("Campaign helper proficiency is usable only for the exact resolved Harvesting Skill", () => {
    const helper = { source: "campaign-character", resolutionStatus: "ready",
        resolvedSkillKey: "skill.survival", proficiencyBonus: 3, isProficient: true };
    assert.equal(isHarvestingHelperCurrent(helper, "skill.survival"), true);
    assert.equal(isHarvestingHelperCurrent(helper, "skill.arcana"), false);
    assert.equal(isHarvestingHelperCurrent({ ...helper, resolutionStatus: "loading" }, "skill.survival"), false);
    assert.equal(isHarvestingHelperCurrent({ ...helper, resolutionStatus: "error" }, "skill.survival"), false);
    assert.equal(isHarvestingHelperCurrent({ ...helper, source: "manual" }, "skill.arcana"), true);
});


test("Campaign helper roster uses native harvesting rules and changing the Skill requires refresh", async () => {
    const { application, workflow } = createWorkflowHarness();
    const campaignId = "campaign-a";
    const table = { source: sourceAttribution, creatureType: "beast", creatureTypeDisplayName: "Beast",
        skillKey: "skill.survival", skillDisplayName: "Survival",
        components: [{ key: "hide", displayName: "Hide", componentDc: 5, quantity: 1, origin: null }],
        creatureSize: "Medium" };
    const setState = patch => application.dispatch({ type: "harvesting-crafting-updated",
        state: { ...application.getState().harvestingCrafting, ...patch } }, { render: false });
    setState({ scopeCampaignId: campaignId, campaignCharacters: [{ characterId: "helper-a", name: "Helper" }],
        table, tableStatus: "ready", tableRequest: { creatureType: "beast" },
        harvestOrder: ["hide"], assessmentResult: 10, carvingResult: 10, creatureSize: "Medium" });
    workflow.addHelper();
    const previousFetch = globalThis.fetch;
    const previousWindow = globalThis.window;
    const outcomes = [];
    const fetcher = async (url, init) => {
        const path = String(url);
        if (path.endsWith("/presentation")) return Response.json({ advancement: {}, mechanics: {
            combatFundamentals: [{ key: "proficiency.standard", label: "Proficiency bonus", effectiveValue: 3 }],
            competencies: { entries: [{ key: "skill.survival", training: "not proficient" }] }
        } });
        if (path.endsWith("/api/native-rules/ruleset")) return Response.json({
            contractVersion: 1, rulesetId: "first-party-001", fingerprint: "a".repeat(64),
            capabilities: { harvestingResolution: "type-monster-manual-edits" }
        });
        if (path.endsWith("/harvesting/outcome")) {
            outcomes.push(JSON.parse(init.body));
            return Response.json({ table, harvestingResult: 21, components: [] });
        }
        throw Error("Unexpected request: " + path);
    };
    globalThis.fetch = fetcher;
    globalThis.window = { fetch: fetcher };
    try {
        await workflow.setHelperCharacter(0, "helper-a");
        const helper = application.getState().harvestingCrafting.helpers[0];
        assert.equal(helper.resolutionStatus, "ready");
        assert.equal(helper.isProficient, false);
        assert.equal(helper.resolvedSkillKey, "skill.survival");
        await workflow.evaluate();
        assert.equal(outcomes.length, 1);
        assert.equal(outcomes[0].helpers[0].isProficient, false);
        assert.equal(outcomes[0].helpers[0].proficiencyBonus, 3);
        assert.equal(application.getState().harvestingCrafting.outcomeStatus, "ready");
        setState({ table: { ...table, skillKey: "skill.arcana", skillDisplayName: "Arcana" },
            outcome: null, outcomeStatus: "idle" });
        await workflow.evaluate();
        assert.equal(outcomes.length, 1);
        assert.equal(application.getState().harvestingCrafting.outcomeStatus, "error");
        await workflow.setHelperCharacter(0, null);
        const manual = application.getState().harvestingCrafting.helpers[0];
        assert.equal(manual.source, "manual");
        assert.equal(manual.proficiencyBonus, 0);
        assert.equal(manual.isProficient, false);
    } finally { globalThis.fetch = previousFetch; globalThis.window = previousWindow; }
});

test("Harvesting uses a consolidated creature's selected level and preset through evaluation", async () => {
    const { application, workflow } = createWorkflowHarness();
    const table = { source: sourceAttribution, creatureType: "dragon", creatureTypeDisplayName: "Dragon",
        skillKey: "skill.survival", skillDisplayName: "Survival",
        components: [{ key: "scale", displayName: "Scale", componentDc: 5, quantity: 1, origin: null }],
        creatureSize: "Small", creatureConceptKey: "monster.dragon-red",
        creatureProgression: { minimumLevel: 1, maximumLevel: 20, selectedLevel: 1, selectedPresetId: null,
            presets: [{id: "adult", name: "Adult Red Dragon", totalLevel: 10}] } };
    const state = () => application.getState().harvestingCrafting;
    application.dispatch({ type: "harvesting-crafting-updated", state: {
        ...state(), sourceKind: "monster", creatureConceptKey: "monster.dragon-red",
        creatureSize: "Small", table, tableStatus: "ready",
        tableRequest: { creatureConceptKey: "monster.dragon-red", manualEdits: { removeComponentKeys: ["hide"] } },
        harvestOrder: ["scale"], assessmentResult: 12, carvingResult: 14
    } }, { render: false });

    const calls = [];
    const previousFetch = globalThis.fetch;
    const previousWindow = globalThis.window;
    const fetcher = async (url, init) => {
        const path = String(url);
        if (path.endsWith("/api/native-rules/ruleset")) return Response.json({
            contractVersion: 1, rulesetId: "first-party-001", fingerprint: "a".repeat(64),
            capabilities: { harvestingResolution: "type-monster-manual-edits" }
        });
        const payload = JSON.parse(init.body);
        calls.push({path, payload});
        if (path.endsWith("/harvesting/resolve")) return Response.json({
            ...table, creatureSize: payload.creatureLevel === 16 ? "Huge" : "Medium",
            creatureProgression: { ...table.creatureProgression, selectedLevel: payload.creatureLevel ?? 10,
                selectedPresetId: payload.creaturePresetId ?? null }
        });
        if (path.endsWith("/harvesting/outcome")) return Response.json({ table, harvestingResult: 26, components: [] });
        throw Error("Unexpected request: " + path);
    };
    globalThis.fetch = fetcher;
    globalThis.window = { fetch: fetcher };
    try {
        await workflow.setCreatureProgression("adult", null);
        assert.equal(state().table.creatureProgression.selectedLevel, 10);
        assert.equal(state().creatureSize, "Medium");
        assert.equal(calls[0].payload.creaturePresetId, "adult");
        assert.equal(calls[0].payload.creatureLevel, undefined);
        workflow.setCreatureSize("Large");
        await workflow.setCreatureProgression("adult", 16);
        assert.equal(state().table.creatureSize, "Huge");
        assert.equal(state().creatureSize, "Large");
        assert.deepEqual(state().harvestOrder, ["scale"]);
        await workflow.evaluate();
        assert.equal(calls[2].payload.table.creaturePresetId, "adult");
        assert.equal(calls[2].payload.table.creatureLevel, 16);
        assert.equal(calls[2].payload.creatureSize, "Large");
        assert.deepEqual(calls[2].payload.table.manualEdits.removeComponentKeys, ["hide"]);
        await workflow.setCreatureProgression("fake", 1);
        assert.equal(calls.length, 3);
    } finally {
        globalThis.fetch = previousFetch;
        globalThis.window = previousWindow;
    }
});
