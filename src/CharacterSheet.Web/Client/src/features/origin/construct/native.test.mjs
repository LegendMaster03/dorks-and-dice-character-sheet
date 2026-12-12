import test from "node:test";
import assert from "node:assert/strict";
import { loadConstructAllowance, loadConstructOptions, loadConstructCatalog } from "../../../../.test-dist/features/origin/construct/native.js";

const fingerprint = "a".repeat(64);
const metadata = { contractVersion: 1, rulesetId: "first-party-001", fingerprint,
    capabilities: { nativeOptionSearch: true } };
const env = { embedded: true, contextUrl: "/tool-host/registrations/character-sheet/context" };
const envelope = { contractVersion: 1, rulesetId: metadata.rulesetId, fingerprint, previewOnly: true };
const method = { reference: { ruleId: "rule.creature-origination", methodId: "construct-assembly" },
    support: "assembly-preview" };
const respond = body => async () => new Response(JSON.stringify(body));
test("allowance is fingerprint-pinned native metadata, never a fallback constant", async () => {
    assert.equal(await loadConstructAllowance(env, metadata, respond({ ...envelope, methods: [
        { ...method, initialConstructionAllowance: 137 }] })), 137);
    assert.equal(await loadConstructAllowance(env, metadata, respond({ ...envelope, methods: [method] })), null);
    assert.equal(await loadConstructAllowance(env, metadata, respond({ ...envelope, methods: [
        { ...method, support: "reference-only", initialConstructionAllowance: 137 }] })), null);
    await assert.rejects(loadConstructAllowance(env, metadata, respond({ ...envelope, fingerprint: "b".repeat(64), methods: [method] })));
    await assert.rejects(loadConstructAllowance(env, metadata, respond({ ...envelope, methods: [
        { ...method, initialConstructionAllowance: -1 }] })));
});
test("component identity browsing retains only native role metadata", async () => {
    let called;
    const options = await loadConstructOptions(env, metadata, "construct-component", async (url, request) => {
        called = { url, request };
        return new Response(JSON.stringify({ ...envelope, category: "construct-component", total: 1, offset: 0,
            options: [{ id: "construct-component.frame", name: "Frame", kind: "construct-component",
                componentCategory: "structural", characteristicFamilies: [], privateDefinition: { ignored: true } }] }));
    });
    assert.match(called.url, /\/api\/native-rules\/options\?/);
    assert.equal(called.request.credentials, "same-origin");
    assert.deepEqual(options, [{ id: "construct-component.frame", name: "Frame", componentCategory: "structural", characteristicFamilies: [] }]);
    await assert.rejects(loadConstructOptions(env, metadata, "construct-component",
        respond({ ...envelope, category: "construct-component", total: 1, offset: 0,
            options: [{ id: "../working", name: "Unsafe", kind: "construct-component" }] })));
});

test("Construct catalog filters generalized trait options by source usage families after paging", async () => {
    // Exercise the complete native catalog boundary, not a single-page fixture.
    // An internal record must not appear in the Origin list or alter the next offset.
    const allTraits = [
        { id: "trait.low-light-vision", name: "Low-Light Vision", kind: "trait", characteristicFamilies: ["biological", "construct"] },
        ...Array.from({ length: 99 }, (_, i) => ({
            id: "trait.fixture.internal-" + i, name: "Internal " + i, kind: "trait", characteristicFamilies: []
        })),
        { id: "trait.construct.ordinary-optical-sight", name: "Optical Sight", kind: "trait", characteristicFamilies: ["construct"] },
        { id: "trait.equipment.cleave", name: "Cleave", kind: "trait", characteristicFamilies: [] }
    ];
    const traitOffsets = [];
    const catalog = await loadConstructCatalog(env, metadata, async url => {
        if (url.includes("/origins/methods?"))
            return new Response(JSON.stringify({ ...envelope, methods: [method] }));
        const query = new URL(url, "https://example.test").searchParams;
        const category = query.get("category");
        const offset = Number(query.get("offset")), limit = Number(query.get("limit"));
        const options = category === "trait" ? allTraits : [];
        if (category === "trait") traitOffsets.push(offset);
        return new Response(JSON.stringify({ ...envelope, category, total: options.length, offset,
            options: options.slice(offset, offset + limit) }));
    });
    assert.deepEqual(traitOffsets, [0, 100]);
    assert.deepEqual(catalog.traits.map(x => x.id), ["trait.low-light-vision", "trait.construct.ordinary-optical-sight"]);
    assert.deepEqual(catalog.traits[0].characteristicFamilies, ["biological", "construct"]);
    for (const families of [undefined, ["unknown"], ["biological", "biological"], "construct"])
        await assert.rejects(loadConstructOptions(env, metadata, "trait", respond({
            ...envelope, category: "trait", total: 1, offset: 0, options: [
                { id: "trait.bad", name: "Bad", kind: "trait", characteristicFamilies: families }
            ] })));
});
