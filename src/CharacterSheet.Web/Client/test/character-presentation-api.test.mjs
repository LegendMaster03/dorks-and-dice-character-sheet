import test from "node:test";
import assert from "node:assert/strict";
import {
    buildCharacterPresentationUrl,
    loadCharacterPresentation
} from "../.test-dist/character-presentation-api.js";
import { getRulesCoreContext } from "../.test-dist/rules-core-context.js";

const characterId = "8f62ed58-0f5f-4e71-9a18-8d9dcfe71dc7";
const embedded = {
    embedded: true,
    toolBasePath: "/tools/character-sheet",
    toolRoute: `/characters/${characterId}`,
    contextUrl: "/tool-host/character-sheet/context",
    standaloneDevelopment: false,
    rulesCoreDevelopmentBaseUrl: null
};

test("presentation endpoint uses the Character Sheet Tool Host upstream route", () => {
    assert.equal(
        buildCharacterPresentationUrl(embedded, characterId),
        `/tool-host/character-sheet/api/upstream/api/characters/${characterId}/presentation`);
});

test("presentation client returns advancement and mechanics without calling Rules Core directly", async () => {
    const calls = [];
    const payload = {
        advancement: {
            occurrences: [{
                occurrenceId: "feat-1",
                conceptKey: "feat:alert",
                kind: "feat",
                displayName: "Alert"
            }]
        },
        mechanics: {
            competencies: {
                entries: [{
                    key: "skill.hide",
                    label: "Hide",
                    effectiveValue: "Not configured",
                    kind: "skill"
                }]
            }
        },
        ruleProjection: {
            mechanics: [{
                mechanicKey: "defense.ac.touch",
                displayName: "Touch Armor Class",
                help: {
                    topicKey: "defense.ac.touch",
                    displayName: "Touch Armor Class",
                    shortText: "Use this defense only when the rule targets touch AC.",
                    fullText: null,
                    prominence: "prominent"
                }
            }],
            actions: [{
                actionKey: "action.ray",
                attackResolution: {
                    targetDefenseKey: "defense.ac.touch",
                    rollMode: "normal",
                    targetStateKeys: ["state.touch-attack"]
                }
            }],
            helpTopics: []
        }
    };
    const result = await loadCharacterPresentation(embedded, characterId, async (url, init) => {
        calls.push([String(url), init]);
        return new Response(JSON.stringify(payload), {
            status: 200,
            headers: { "Content-Type": "application/json" }
        });
    });
    assert.equal(calls.length, 1);
    assert.match(calls[0][0], /character-sheet\/api\/upstream/);
    assert.doesNotMatch(calls[0][0], /rules-core/);
    assert.equal(result.advancement.occurrences[0].displayName, "Alert");
    assert.equal(result.mechanics.competencies.entries[0].effectiveValue, "Not configured");

    const context = getRulesCoreContext(result.mechanics);
    assert.equal(context.mechanics[0].help.topicKey, "defense.ac.touch");
    assert.equal(context.actions[0].attackResolution.targetDefenseKey, "defense.ac.touch");
    assert.equal(context.actions[0].attackResolution.rollMode, "normal");
});

test("native availability status remains distinct from an unconfigured character", async () => {
    const payload = {
        advancement: { occurrences: [] },
        mechanics: null,
        mechanicsStatus: "unavailable",
        mechanicsMessage: "Native Rules Core mechanics are unavailable. Saved character data is unchanged."
    };
    const response = await loadCharacterPresentation(embedded, characterId,
        async () => new Response(JSON.stringify(payload), { status: 200 }));
    assert.equal(response.mechanicsStatus, "unavailable");
    assert.equal(response.mechanics, null);
    assert.match(response.mechanicsMessage, /Saved character data is unchanged/);
});


test("task projection is a read-only request with explicit activity parameters", async () => {
    const calls = [];
    await loadCharacterPresentation(embedded, characterId, async (url, init) => {
        calls.push([String(url), init]);
        return new Response(JSON.stringify({ advancement: { occurrences: [] }, mechanics: null }), { status: 200 });
    }, { trainingKey: "competency.cooking", ability: "wisdom" });
    assert.equal(calls[0][1].method, "GET");
    assert.match(calls[0][0], /\/presentation\?taskTrainingKey=competency\.cooking&taskAbility=wisdom$/);
});
