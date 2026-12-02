import assert from "node:assert/strict";
import test from "node:test";
import {
    loadNativeRuleset, searchNativeOptions, evaluateNativeAdvancement, projectNativeCharacter,
    discoverNativeOriginPresets, discoverNativeOriginMethods, discoverNativeOriginChoiceCatalog,
    previewNativeLifeExperiences
} from "../.test-dist/rules-core-native-api.js";

const fingerprint = "a".repeat(64);
const metadata = {
    contractVersion: 1, rulesetId: "first-party-001", schemaVersion: 1, fingerprint,
    capabilities: { nativeOptionSearch: true, characterProjection: true, resourceResolution: true,
        advancementEligibility: "supported-subset", conditionRollMode: "conditional-subset",
        campaignEffectiveRules: false }
};
const env = { embedded: true, contextUrl: "/tool-host/registrations/character-sheet/context" };
const character = {
    rulesetId: metadata.rulesetId, fingerprint, abilityScores: {
        strength: 10, dexterity: 14, constitution: 12,
        intelligence: 10, wisdom: 10, charisma: 16
    },
    advancements: [{ classId: "class.warlock", level: 2, occurrenceId: "a-valid-occurrence" }],
    selectedOptions: ["pact.warlock.chain"]
};
const reply = (value, status = 200) => async () =>
    new Response(JSON.stringify(value), { status, headers: { "Content-Type": "application/json" } });

// The local compilation stub matches the upstream buildRulesCoreUrl path shape.
test("ruleset metadata calls the Character Sheet backend, not direct Rules Core", async () => {
    let observed;
    const result = await loadNativeRuleset(env, async (url, options) => {
        observed = { url, options };
        return new Response(JSON.stringify(metadata));
    });
    assert.deepEqual(result, metadata);
    assert.equal(observed.url,
        "/tool-host/registrations/character-sheet/api/upstream/api/native-rules/ruleset");
    assert.equal(observed.options.credentials, "same-origin");
});

test("option search passes the snapshot and returns only allowed summary fields", async () => {
    let called;
    const expected = { contractVersion: 1, rulesetId: metadata.rulesetId,
        fingerprint, category: "pact", total: 1, limit: 8, offset: 0,
        options: [{ id: "pact.warlock.chain", name: "Chain", kind: "pact",
            sourcePath: "/private/path", definition: { hidden: true } }] };
    const page = await searchNativeOptions(env, metadata, "pact", "Chain", 8, 0,
        async (url, options) => {
            called = { url, options };
            return new Response(JSON.stringify(expected));
        });
    assert.deepEqual(page.options, [{ id: "pact.warlock.chain", name: "Chain", kind: "pact" }]);
    assert.match(called.url, /fingerprint=a{64}/);
    assert.match(called.url, /category=pact/);
    assert.match(called.url, /q=Chain/);
});

test("stale catalog, unauthorized response, and suspicious options fail closed", async () => {
    await assert.rejects(searchNativeOptions(env, metadata, "pact", "", 10, 0,
        reply({ ...metadata, category: "pact", options: [], total: 0, fingerprint: "b".repeat(64) })),
        /different native snapshot/);
    await assert.rejects(searchNativeOptions(env, metadata, "source", "", 10, 0,
        reply({})), /Invalid native option/);
    await assert.rejects(searchNativeOptions(env, metadata, "pact", "", 101, 0,
        reply({})), /Invalid native option/);
    await assert.rejects(searchNativeOptions(env, metadata, "pact", "", 10, 0,
        reply({}, 403)), /not authorized/);
    await assert.rejects(searchNativeOptions(env, metadata, "pact", "", 10, 0,
        reply({}, 409)), /catalog changed/);
    await assert.rejects(searchNativeOptions(env, metadata, "pact", "", 10, 0,
        reply({ contractVersion: 1, rulesetId: metadata.rulesetId, fingerprint,
            category: "pact", total: 1, options: [{ id: "../working", name: "unsafe", kind: "pact" }] })),
        /invalid native option identity/);
});

test("eligibility submits native character state and preserves unresolved", async () => {
    let payload;
    const state = { contractVersion: 1, rulesetId: metadata.rulesetId, fingerprint,
        candidateId: "invocation.chain-gift", candidateKind: "invocation",
        status: "unresolved", eligible: null,
        requirements: [{ key: "cantrip", status: "unresolved", detail: "unknown" }] };
    const result = await evaluateNativeAdvancement(env, metadata,
        "invocation.chain-gift", character, async (_url, options) => {
            payload = JSON.parse(options.body);
            return new Response(JSON.stringify(state));
        });
    assert.equal(payload.character.selectedOptions[0], "pact.warlock.chain");
    assert.equal(payload.fingerprint, fingerprint);
    assert.equal(result.eligible, null);
    await assert.rejects(evaluateNativeAdvancement(env, metadata,
        "rule:legacy", character, reply(state)), /Native candidate ID is invalid/);
    await assert.rejects(evaluateNativeAdvancement(env, metadata,
        "invocation.chain-gift", { ...character, advancements: [{
            ...character.advancements[0], classId: "rule:warlock"
        }] }, reply(state)), /native class IDs/);
    await assert.rejects(evaluateNativeAdvancement(env, metadata,
        "invocation.chain-gift", character,
        reply({ ...state, eligible: true })), /inconsistent eligibility/);
});

test("character projection preserves unsupported numerical values and source identity", async () => {
    const expected = { contractVersion: 1, rulesetId: metadata.rulesetId, fingerprint,
        status: "partial", values: {
            "ac.touch": { status: "unsupported", value: null, reason: "Typed defenses required" },
            "ability.dexterity.modifier": { status: "resolved", value: 2, reason: null }
        }, featureIds: [], resources: [], requiredChoices: [], issues: [{
            code: "defense-unresolved", path: "ac.touch", detail: "unknown"
        }] };
    const result = await projectNativeCharacter(env, metadata, character, reply(expected));
    assert.equal(result.values["ac.touch"].value, null);
    assert.equal(result.values["ac.touch"].status, "unsupported");
    assert.equal(result.status, "partial");
    await assert.rejects(projectNativeCharacter(env, metadata,
        { ...character, fingerprint: "b".repeat(64) }, reply(expected)), /different Rules Core snapshot/);
    await assert.rejects(projectNativeCharacter(env, metadata, character,
        reply({ ...expected, fingerprint: "c".repeat(64) })), /different native snapshot/);
});

test("native Origin option categories use catalog identity without raw source", async () => {
    const metadata = {
        contractVersion: 1, rulesetId: "first-party-001",
        schemaVersion: 1, fingerprint: "a".repeat(64),
        capabilities: { nativeOptionSearch: true }
    };
    const env = {
        embedded: false, contextUrl: null, toolRoute: "/new",
        toolBasePath: "/", standaloneDevelopment: true,
        rulesCoreDevelopmentBaseUrl: null
    };
    const hits = [];
    for (const category of ["species", "ancestry"]) {
        const page = await searchNativeOptions(env, metadata, category, "", 10, 0,
            async (path) => {
                hits.push(String(path));
                return Response.json({
                    contractVersion: 1, rulesetId: "first-party-001",
                    fingerprint: metadata.fingerprint, category, total: 1,
                    options: [{ id: category + ".demo", name: "Demo", kind: category }]
                });
            });
        assert.equal(page.options[0].id, category + ".demo");
    }
    assert.ok(hits.some(path => path.includes("category=species")));
    assert.ok(hits.some(path => path.includes("category=ancestry")));
});

test("guided preset discovery preserves hierarchy and excludes unexpected rule bodies", async () => {
    const preset = { id: "species.example", name: "Example", kind: "species",
        parentId: null, selectable: false, defaultUpbringingId: null,
        acquisitionMethodIds: [], ancestrySelectionRequired: true };
    const result = await discoverNativeOriginPresets(env, metadata, reply({
        ...metadata, previewOnly: true, presets: [{ ...preset, definition: { private: true } }]
    }));
    assert.deepEqual(result.presets, [preset]);
    await assert.rejects(discoverNativeOriginPresets(env, metadata, reply({
        ...metadata, fingerprint: "b".repeat(64), previewOnly: true, presets: [preset]
    })), /different native snapshot/);
});
test("method discovery retains native support and choice membership is not eligibility", async () => {
    const method = { reference: { ruleId: "rule.example", methodId: "example" },
        name: "Example", stage: "post-origination", support: "reference-only", defaultAvailability: null };
    assert.deepEqual((await discoverNativeOriginMethods(env, metadata, undefined,
        reply({ ...metadata, previewOnly: true, methods: [method, { ...method, stage: null, support: "initial-preview" }] }))).methods,
        [method, { ...method, stage: null, support: "initial-preview" }]);
    await assert.rejects(discoverNativeOriginMethods(env, metadata, undefined,
        reply({ ...metadata, previewOnly: true, methods: [{ ...method, stage: 42 }] })), /Invalid native method/);
    const described = { ...method, stage: null, description: "An authored method description." };
    assert.deepEqual((await discoverNativeOriginMethods(env, metadata, undefined,
        reply({ ...metadata, previewOnly: true, methods: [described] }))).methods, [described]);
    await assert.rejects(discoverNativeOriginMethods(env, metadata, undefined,
        reply({ ...metadata, previewOnly: true, methods: [{ ...method, description: "x".repeat(4001) }] })), /Invalid native discovery description/);
    const choices = { catalogId: "example", status: "supported", requiresCharacterAuthority: true,
        options: [{ id: "feat.example", name: "Example" }] };
    assert.deepEqual((await discoverNativeOriginChoiceCatalog(env, metadata, "example",
        reply({ ...metadata, previewOnly: true, choices }))).choices, choices);
});
test("Life Experiences accepts candidates only, not an earned or committed projection", async () => {
    const result = { status: "incomplete", sources: [], choices: [], selectedPaths: [], candidateGrants: [],
        candidateEquipment: null, equipmentReplacements: [], startingItems: [], currency: [], issues: [], earnedProjection: null };
    const preview = { ...metadata, previewOnly: true, committed: false, result };
    const proposal = { upbringingId: "upbringing.example", backgroundId: "background.example" };
    assert.deepEqual((await previewNativeLifeExperiences(env, metadata, proposal, reply(preview))).result, result);
    await assert.rejects(previewNativeLifeExperiences(env, metadata, proposal, reply({ ...preview, committed: true })),
        /Invalid native Life Experiences preview/);
    await assert.rejects(previewNativeLifeExperiences(env, metadata, proposal, reply({ ...preview, result: { ...result, earnedProjection: {} } })),
        /Invalid native Life Experiences preview/);
});

test("spell discovery retains only bounded authored facts and never executable instructions", async () => {
    const page = await searchNativeOptions(env, metadata, "spell", "", 10, 0, reply({
        ...metadata, category: "spell", total: 2, options: [
            { id: "spell.acid-splash", name: "Acid Splash", kind: "spell",
                spellPresentation: { level: 0, castingTime: "1 action", range: "60 feet",
                    duration: "Instantaneous", components: "V, S", ritual: false,
                    concentration: false, sourceRelease: "srd-5.2.1",
                    sourceUrl: "https://example.org/srd", sourceAttribution: "Fixture attribution", sourceLicense: "CC-BY-4.0",
                    savingThrowAbilities: ["dexterity"], damageTypes: ["acid", "acid"],
                    attackKinds: ["ranged"],
                    execution: { spend: 1 }, definition: { private: true } } },
            { id: "spell.unknown", name: "Unknown", kind: "spell",
                spellPresentation: { level: -1, range: { unsafe: true }, school: "x".repeat(241),
                    sourceUrl: "javascript:alert(1)", sourceAttribution: "x".repeat(1001),
                    attackKinds: ["invalid"], savingThrowAbilities: ["luck"], damageTypes: ["fire", "<invalid>"] } }
        ]
    }));
    assert.deepEqual(page.options[0].spellPresentation, { level: 0, castingTime: "1 action",
        range: "60 feet", duration: "Instantaneous", components: "V, S",
        ritual: false, concentration: false, sourceRelease: "srd-5.2.1",
        sourceUrl: "https://example.org/srd", sourceAttribution: "Fixture attribution", sourceLicense: "CC-BY-4.0",
        attackKinds: ["ranged"], savingThrowAbilities: ["dexterity"], damageTypes: ["acid"] });
    assert.equal(page.options[1].spellPresentation, undefined);
});
