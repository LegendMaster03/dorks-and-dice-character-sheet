import test from "node:test";
import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { renderCharacterWorkspace } from "../.test-dist/ui/sheet.js";
import { renderNativeRestControl } from "../.test-dist/features/health/native-rest-controls.js";
import { matchFixedSpellAttackGrant, renderActionsPresentation } from "../.test-dist/features/actions/actions.js";
import { filterAcquisitionCandidates } from "../.test-dist/features/spells/verified-magic-access.js";
import { renderInnateLedger } from "../.test-dist/features/spells/innate-ledger.js";
import { ordinaryCheckTargets, renderContextualCheck, taskCheckEntries } from "../.test-dist/features/checks/ordinary-checks.js";
import { inventorySnapshotMatches } from "../.test-dist/ui/character-mechanics.js";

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
        this.dataset = {};
        this.style = new FakeStyle();
        this.id = "";
        this.type = "";
        this.disabled = false;
        this.value = "";
        this.placeholder = "";
        this.inputMode = "";
        this.autocomplete = "";
        this.rows = 0;
        this.maxLength = 0;
        this.href = "";
        this.target = "";
        this.rel = "";
        this.tabIndex = 0;
        this.listeners = new Map();
    }
    setAttribute(name, value) { this.attributes.set(name, String(value)); }
    getAttribute(name) { return this.attributes.get(name) ?? null; }
    append(...children) { this.children.push(...children); }
    prepend(...children) { this.children.unshift(...children); }
    replaceChildren(...children) { this.children = [...children]; }
    removeAttribute(name) { this.attributes.delete(name); }
    addEventListener(type, listener) {
        const listeners = this.listeners.get(type) ?? [];
        listeners.push(listener);
        this.listeners.set(type, listeners);
    }
    dispatchEvent(event) {
        for (const listener of this.listeners.get(event.type) ?? []) listener(event);
        return true;
    }
    focus() { this.focused = true; }
    setCustomValidity(message) { this.validationMessage = message; }
    reportValidity() { this.validityReported = true; return !this.validationMessage; }
}
globalThis.document = { createElement: tagName => new FakeElement(tagName) };
globalThis.window = { confirm: () => true };

function walk(root) {
    const nodes = [root];
    for (const child of root.children) nodes.push(...walk(child));
    return nodes;
}
function byAttribute(root, name, value) { return walk(root).filter(node => node.getAttribute(name) === value); }
function byClass(root, className) { return walk(root).filter(node => node.className.split(/\s+/).includes(className)); }
function byTag(root, tagName) { return walk(root).filter(node => node.tagName === tagName.toUpperCase()); }
function visibleText(root) { return walk(root).map(node => node.textContent).filter(Boolean).join(" "); }

const characterId = "8f62ed58-0f5f-4e71-9a18-8d9dcfe71dc7";
const character = {
    characterId,
    name: "Projection Test",
    lifecycle: "Active",
    archivedAt: null,
    campaignIds: [],
    hasRichSheet: true,
    sheet: { schemaVersion: 1, builderStatus: "BuildInProgress", createdAt: "now", updatedAt: "now" }
};
const builder = {
    status: "idle",
    build: null,
    references: {
        species: { status: "none" },
        subspecies: { status: "none" },
        background: { status: "none" },
        deity: { status: "none" },
        startingClass: { status: "none" },
        subclass: { status: "none" }
    },
    chooser: { kind: "closed" },
    saving: null,
    savingAbility: null,
    savingAdvancementLevel: null,
    featReferences: {},
    featChooser: { kind: "closed" },
    savingFeat: null
};
const guidedBuilder = { open: false, activeSection: "species", returnSheetMode: "view" };
const handlers = {
    structural: {
        openChooser() {}, clearChoice() {}, submitChooserSearch() {}, closeChooser() {}, saveChoice() {},
        setAdvancementLevel() {}, setBaseAbilityScore() {}, clearBaseAbilityScore() {}
    },
    feats: { openChooser() {}, closeChooser() {}, search() {}, add() {}, remove() {} },
    spells: { openChooser() {}, closeChooser() {}, search() {}, add() {}, remove() {} },
    rules: {
        setChoice() {}, clearChoice() {}, setResource() {},
        setHitPointGain() {}, clearHitPointGain() {}
    },
    routine: {
        setInspiration() { return Promise.resolve(true); },
        setProfile() {},
        setAdvancementProgress() {},
        setCurrencyBalance() {},
        removeCurrencyBalance() {},
        uploadArt() {},
        setPortrait() {},
        clearPortrait() {},
        deleteArt() {},
        artContentUrl(assetId) { return `/art/${assetId}`; },
        setCurrentHitPoints() {},
        setDeathSaves() {},
        addNote() {}, updateNote() {}, deleteNote() {}, openInventoryChooser() {}, closeInventoryChooser() {},
        searchInventory() {}, addInventoryItem() {}, removeInventoryItem() {}
    },
    selectSection() {}, enterEditMode() {}, leaveEditMode() {}, openGuidedBuilder() {},
    closeGuidedBuilder() {}, selectGuidedBuilderSection() {}
};
const routine = (
    occurrences = [],
    references = {},
    readOnly = true,
    currentHitPoints = null,
    deathSaves = { successes: 0, failures: 0 }
) => ({
    status: "ready",
    state: {
        characterId,
        readOnly,
        currentHitPoints,
        deathSaves,
        inventoryItemOccurrences: occurrences,
        notes: [],
        conditions: []
    },
    references,
    inventoryChooser: { kind: "closed" },
    conditionChooser: { kind: "closed" },
    mutation: null
});
const mechanical = (key, label, formattedValue, extra = {}) => ({
    key, label, effectiveValue: formattedValue, formattedValue, ...extra
});
const resolvedItem = (conceptKey, displayName) => ({
    status: "resolved",
    conceptKey,
    rule: {
        ruleConceptId: "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa",
        conceptKey,
        entityType: "item",
        displayName,
        sourceEntityName: displayName,
        sourceCode: "SRD",
        packageKey: "fixture",
        packageDisplayName: "Fixture",
        editionKey: "5e",
        editionDisplayName: "5e"
    }
});
function render(section, mechanics, currentRoutine = routine()) {
    return renderCharacterWorkspace(
        character, builder, currentRoutine, section, true, "view", guidedBuilder,
        null, mechanics, handlers
    );
}

test("custom inventory additions use the existing inventory and validate quantity", () => {
    const submitted = [];
    const customHandlers = {
        ...handlers,
        routine: {
            ...handlers.routine,
            addCustomInventoryItem(name, quantity) { submitted.push({ name, quantity }); }
        }
    };
    const ordinary = routine([], {}, false);
    const closed = renderCharacterWorkspace(character, builder, ordinary,
        "inventory", false, "view", guidedBuilder, null, null, customHandlers);
    assert.equal(byAttribute(closed, "data-custom-inventory-form", "true").length, 0);
    const display = renderCharacterWorkspace(
        character, builder, { ...ordinary, inventoryChooser: { kind: "open", status: "ready", query: "", results: [] } },
        "inventory", false, "view", guidedBuilder, null, null, customHandlers
    );
    const form = byAttribute(display, "data-custom-inventory-form", "true")[0];
    assert.ok(form, "Custom item form belongs to Inventory management.");
    const itemName = byAttribute(form, "aria-label", "Custom item name")[0];
    const quantity = byAttribute(form, "aria-label", "Custom item quantity")[0];
    assert.ok(itemName && quantity);
    itemName.value = "  Chitin Plate  ";
    quantity.value = "4";
    form.dispatchEvent({ type: "submit", preventDefault() {} });
    assert.deepEqual(submitted, [{ name: "Chitin Plate", quantity: 4 }]);
    quantity.value = "0";
    form.dispatchEvent({ type: "submit", preventDefault() {} });
    quantity.value = "1.5";
    form.dispatchEvent({ type: "submit", preventDefault() {} });
    assert.equal(submitted.length, 1);
});

test("guided starting equipment navigates to ordinary inventory", () => {
    const calls = [];
    const guidedHandlers = {
        ...handlers,
        closeGuidedBuilder() { calls.push("close"); },
        selectSection(value) { calls.push(value); }
    };
    const editableBuilder = {
        ...builder,
        status: "ready",
        build: {
            characterId, builderStatus: "BuildInProgress", readOnly: false,
            foundationalSelections: [], baseAbilityScoreInputs: [],
            progressionEntries: []
        }
    };
    const displayed = renderCharacterWorkspace(
        character, editableBuilder,
        routine([], {}, false),
        "inventory", false, "view",
        { ...guidedBuilder, open: true, activeSection: "equipment" },
        null, null, guidedHandlers
    );
    const action = byTag(displayed, "button").find(button =>
        button.textContent === "Open Inventory");
    assert.ok(action, "Manual inventory remains reachable when native grants are missing.");
    action.dispatchEvent({ type: "click" });
    assert.deepEqual(calls, ["close", "inventory"]);
});

test("primary sheet sections expose tab and tabpanel semantics", () => {
    const rendered = render("actions", null);
    const nav = byClass(byClass(rendered, "dd-sheet__main")[0], "dd-primary-nav")[0];
    assert.ok(nav);
    assert.equal(nav.getAttribute("role"), "tablist");

    const tabs = byClass(nav, "dd-primary-nav__button");
    assert.equal(tabs.length, 6);
    const selected = tabs.filter(tab => tab.getAttribute("aria-selected") === "true");
    assert.equal(selected.length, 1);
    assert.equal(selected[0].id, "dd-sheet-tab-actions");
    assert.equal(selected[0].getAttribute("role"), "tab");

    const panel = byAttribute(rendered, "data-sheet-section", "actions")[0];
    assert.ok(panel);
    assert.equal(panel.getAttribute("role"), "tabpanel");
    assert.equal(panel.getAttribute("aria-labelledby"), "dd-sheet-tab-actions");
});

test("spellcasting tab is absent only for a confirmed noncaster", () => {
    const noCasting = render("spells", { spellcastingProfiles: [] });
    const tabs = byAttribute(noCasting, "role", "tab").filter(tab => tab.getAttribute("data-sheet-section-tab") !== null);
    assert.equal(tabs.length, 5);
    assert.equal(tabs.some(tab =>
        tab.getAttribute("data-sheet-section-tab") === "spells"), false);
    // A previously selected Spells tab falls back to the first available tab.
    assert.equal(byAttribute(noCasting, "data-sheet-section", "actions").length, 1);
    assert.equal(tabs.filter(tab => tab.getAttribute("aria-selected") === "true").length, 1);

    const caster = render("spells", { spellcastingProfiles: [{
        key: "native.pact-magic", label: "Pact Magic",
        resources: [{ key: "resource.pact-magic", label: "Pact Magic",
            state: "resolved", current: 1, maximum: 1 }]
    }] });
    assert.equal(byAttribute(caster, "data-sheet-section-tab", "spells").length, 1);
    assert.equal(byAttribute(caster, "data-sheet-section", "spells").length, 1);

    // Missing mechanics is not equivalent to proof that casting is impossible.
    const unavailable = render("spells", null);
    assert.equal(byAttribute(unavailable, "data-sheet-section-tab", "spells").length, 1);
    const unresolved = render("spells", { spellcastingProfiles: null });
    assert.equal(byAttribute(unresolved, "data-sheet-section-tab", "spells").length, 1);
});

test("Unavailable acquired provenance is not rendered as a confirmed empty repertoire", () => {
    const current = routine([], {}, false);
    current.state.rulesInputs = [{
        id: "native-learned", kind: "knownSpell",
        key: "native-spell.learned.8f62ed58-0f5f-4e71-9a18-8d9dcfe71dc7.spell.light",
        integerValue: null, booleanValue: null, textValue: null
    }];
    for (const display of [null, { status: "unavailable", acquisitions: [], occurrences: [], gameTick: null }]) {
        current.state.magicDisplay = display;
        const rendered = render("spells", { spellcastingProfiles: [] }, current);
        assert.equal(byAttribute(rendered, "data-sheet-section-tab", "spells").length, 1);
        assert.match(visibleText(rendered), /Saved magical provenance is unavailable/);
        assert.match(visibleText(byAttribute(rendered, "data-sheet-section-summary", "spells")[0]), /Acquired spells unavailable/);
        assert.doesNotMatch(visibleText(rendered), /No acquired spells or projected innate entitlements/);
        assert.equal(byAttribute(rendered, "data-known-spell-key", "spell.light").length, 0);
    }
});

test("primary sheet tabs use roving tabindex and horizontal arrow-key selection", () => {
    let selectedSection = null;
    const keyboardHandlers = {
        ...handlers,
        selectSection(section) { selectedSection = section; }
    };
    const rendered = renderCharacterWorkspace(
        character, builder, routine(), "actions", true, "view", guidedBuilder,
        null, null, keyboardHandlers
    );
    const nav = byClass(byClass(rendered, "dd-sheet__main")[0], "dd-primary-nav")[0];
    const tabs = byClass(nav, "dd-primary-nav__button");

    assert.equal(nav.getAttribute("aria-orientation"), "horizontal");
    assert.equal(tabs[0].tabIndex, 0);
    assert.deepEqual(tabs.slice(1).map(tab => tab.tabIndex), [-1, -1, -1, -1, -1]);
    assert.match(tabs[3].textContent, /^Features & Traits/);
    assert.equal(tabs[3].getAttribute("data-sheet-section-tab"), "features");

    let prevented = false;
    nav.dispatchEvent({
        type: "keydown",
        key: "ArrowRight",
        target: tabs[0],
        preventDefault() { prevented = true; }
    });
    assert.equal(prevented, true);
    assert.equal(selectedSection, "spells");

    nav.dispatchEvent({
        type: "keydown",
        key: "End",
        target: tabs[0],
        preventDefault() {}
    });
    assert.equal(selectedSection, "notes");
});

test("primary section tabs expose compact overview data for large desktop layouts", () => {
    const currentRoutine = routine([
        { id: "item-1", quantity: 1, isEquipped: true }
    ]);
    currentRoutine.state.notes = [
        { id: "note-1", content: "Fixture", createdAt: "now", updatedAt: "now" }
    ];
    currentRoutine.state.magicDisplay = { status: "resolved", acquisitions: [
        { spellId: "spell.fixture", occurrenceId: "source", classId: "class.fixture",
            classLevel: 1, eventId: "learn-fixture" }
    ], occurrences: [], gameTick: null };

    const rendered = render("actions", {
        actions: [{ key: "action.fixture", name: "Fixture Action" }],
        checks: [{ key: "check.fixture", name: "Fixture Check" }],
        procedures: [{ key: "procedure.fixture", name: "Fixture Procedure", components: [] }],
        spellcastingProfiles: [{ key: "casting.fixture", label: "Fixture Casting" }],
        features: [{ key: "feature.fixture", label: "Fixture Feature", kind: "feature", state: "resolved" }]
    }, currentRoutine);

    const nav = byClass(byClass(rendered, "dd-sheet__main")[0], "dd-primary-nav")[0];
    const summaries = byClass(nav, "dd-primary-nav__summary");
    assert.equal(summaries.length, 6);

    const summary = section => byAttribute(nav, "data-sheet-section-summary", section)[0];
    assert.match(visibleText(summary("actions")), /1 action · 2 workflows/);
    assert.match(visibleText(summary("spells")), /1 acquired spell · 1 casting profile/);
    assert.match(visibleText(summary("inventory")), /1 entry · 1 equipped/);
    assert.match(visibleText(summary("features")), /1 feature/);
    assert.match(visibleText(summary("notes")), /1 note/);
});

test("section-tab CSS keeps every destination visible by using vertical space on narrow stages", async () => {
    const css = (await Promise.all([
        "../src/styles/foundation.css",
        "../src/styles/builder.css",
        "../src/styles/advancement.css",
        "../src/styles/mechanics.css",
        "../src/styles/abilities.css",
        "../src/styles/supplemental.css"
    ].map(path => readFile(new URL(path, import.meta.url), "utf8")))).join("\n");
    const navBlock = css.match(/\.dd-primary-nav\s*\{[\s\S]*?\n\}/)?.[0] ?? "";
    const buttonBlock = css.match(/\.dd-primary-nav__button\s*\{[\s\S]*?\n\}/)?.[0] ?? "";

    assert.match(navBlock, /display:\s*grid/);
    assert.match(navBlock, /grid-template-columns:\s*repeat\(3,\s*minmax\(0,\s*1fr\)\)/);
    assert.match(navBlock, /overflow:\s*visible/);
    assert.doesNotMatch(navBlock, /overflow-x:\s*auto/);
    assert.match(buttonBlock, /min-width:\s*0/);
    assert.match(buttonBlock, /white-space:\s*normal/);
    assert.match(buttonBlock, /border-inline-end:/);
    assert.match(css, /@container character-stage \(min-width: 50rem\)[\s\S]*?\.dd-primary-nav\s*\{[^}]*repeat\(6,/s);
    assert.match(css, /@container character-stage \(max-width: 30rem\)[\s\S]*?\.dd-primary-nav\s*\{[^}]*repeat\(2,/s);
});

test("player-facing setup copy avoids architecture-first terminology", async () => {
    const sources = await Promise.all([
        "../src/app.ts",
        "../src/ui/sheet.ts",
        "../src/ui/builder.ts",
        "../src/ui/sheet-model.ts",
        "../src/ui/primary-content.ts",
        "../src/features/features/features-section.ts",
        "../src/features/inventory/inventory-section.ts",
        "../src/features/notes/notes-section.ts"
    ].map(path => readFile(new URL(path, import.meta.url), "utf8")));
    const copy = sources.join("\n");

    assert.doesNotMatch(copy, /Site-owned Character|digital build state|canonical Character identity/i);
    assert.doesNotMatch(copy, /backend-supported base Ability Score|current backend can determine/i);
    assert.doesNotMatch(copy, /normalized ordinary-Character feature\/effect consumer contract/i);
    assert.doesNotMatch(copy, /Character-owned|Rules Core (?:catalog|Feat|item)|No (?:Feat|item) occurrences/i);
});

test("Ability cards pair effective score, modifier, and matching Ability save", () => {
    const rendered = render("actions", {
        abilityValues: [
            mechanical("strength", "Strength", "18", {
                relatedValues: [
                    { key: "modifier", label: "Modifier", effectiveValue: "+4", formattedValue: "+4" }
                ]
            })
        ],
        savingThrows: [
            mechanical("save.strength", "Strength Save", "+6", { governingAbility: "strength" })
        ]
    });

    const strength = byAttribute(rendered, "data-ability-key", "strength")[0];
    assert.ok(strength);
    assert.equal(byClass(strength, "dd-split-stat").length, 1);
    assert.equal(byAttribute(strength, "data-ability-modifier", "strength").length, 1);
    assert.equal(byAttribute(strength, "data-ability-save", "strength").length, 1);
    assert.equal(byAttribute(strength, "data-saving-throw-key", "save.strength").length, 1);
    assert.match(visibleText(strength), /Strength/);
    assert.match(visibleText(strength), /Modifier\s+\+4/);
    assert.match(visibleText(strength), /Save\s+\+6/);
});

test("3.x Fortitude, Reflex, and Will remain independent from six Ability saves", () => {
    const rendered = render("actions", {
        savingThrows: [
            mechanical("save.dexterity", "Dexterity Save", "+4", { governingAbility: "dexterity" }),
            mechanical("save.constitution", "Constitution Save", "+3", { governingAbility: "constitution" }),
            mechanical("save.wisdom", "Wisdom Save", "+5", { governingAbility: "wisdom" }),
            mechanical("save.fortitude", "Fortitude Save", "+8"),
            mechanical("save.reflex", "Reflex Save", "+5"),
            mechanical("save.will", "Will Save", "+7")
        ]
    });

    const constitution = byAttribute(rendered, "data-ability-key", "constitution")[0];
    const dexterity = byAttribute(rendered, "data-ability-key", "dexterity")[0];
    const wisdom = byAttribute(rendered, "data-ability-key", "wisdom")[0];
    const saveCard = byClass(rendered, "dd-saving-throws-card")[0];

    assert.match(visibleText(constitution), /Save\s+\+3/);
    assert.doesNotMatch(visibleText(constitution), /Fortitude|Fort Save/);
    assert.match(visibleText(dexterity), /Save\s+\+4/);
    assert.doesNotMatch(visibleText(dexterity), /Reflex|Ref Save/);
    assert.match(visibleText(wisdom), /Save\s+\+5/);
    assert.doesNotMatch(visibleText(wisdom), /Will Save\s+\+7/);

    assert.ok(saveCard);
    assert.match(visibleText(saveCard), /Fortitude Save\s+\+8/);
    assert.match(visibleText(saveCard), /Reflex Save\s+\+5/);
    assert.match(visibleText(saveCard), /Will Save\s+\+7/);
});

test("workspace consumes supplied saving throws, competencies, combat, actions, movement, checks, and procedures", () => {
    const mechanics = {
        savingThrows: [mechanical("fort", "Fortitude", "+8")],
        competencies: { entries: [mechanical("listen", "Listen", "+7", { kind: "skill" })] },
        defenses: { primaryKey: "ac", values: [mechanical("ac", "Armor Class", "18")] },
        healthTracks: [{ key: "hp", label: "Hit Points", role: "hit-points", current: 20, maximum: 30 }],
        combatFundamentals: [mechanical("bab", "Base Attack Bonus", "+6/+1")],
        movement: [mechanical("walk", "Walk", "30 ft.")],
        actions: [{ key: "sword", name: "Longsword", attackOrCheck: mechanical("attack", "Attack", "+8") }],
        checks: [{ key: "assessment", name: "Assessment", effectiveModifierOrResult: mechanical("check", "Modifier", "+5") }],
        procedures: [{ key: "field", name: "Field Procedure", components: [] }]
    };
    const rendered = render("actions", mechanics);
    assert.equal(byAttribute(rendered, "data-mechanic-key", "fort").length, 1);
    assert.equal(byAttribute(rendered, "data-skill-id", "listen").length, 1);
    assert.equal(byAttribute(rendered, "data-mechanic-key", "ac").length, 1);
    assert.match(visibleText(rendered), /Current\s+20/);
    assert.match(visibleText(rendered), /Max\s+30/);
    assert.equal(byAttribute(rendered, "data-mechanic-key", "bab").length, 1);
    assert.equal(byAttribute(rendered, "data-mechanic-key", "walk").length, 1);
    assert.equal(byAttribute(rendered, "data-action-key", "sword").length, 1);
    assert.equal(byAttribute(rendered, "data-check-key", "assessment").length, 1);
    assert.equal(byAttribute(rendered, "data-procedure-key", "field").length, 1);
});

test("Rules Core recovery actions live in the top control bar rather than the Hit Points card", () => {
    const editableBuilder = {
        ...builder,
        status: "ready",
        build: {
            characterId,
            builderStatus: "BuildInProgress",
            readOnly: false,
            foundationalSelections: [],
            baseAbilityScoreInputs: [],
            progressionEntries: []
        }
    };
    const activeRoutine = routine([], {}, false, 10);
    const recoveryCalls = [];
    const rendered = renderCharacterWorkspace(
        character,
        editableBuilder,
        activeRoutine,
        "actions",
        false,
        "view",
        guidedBuilder,
        null,
        {
            healthTracks: [{ key: "hp", label: "Hit Points", role: "hit-points", maximum: 20 }],
            recoveryProcedures: [
                {
                    procedureKey: "recovery.short.fixture",
                    displayName: "Short Rest",
                    presentationRole: "short-rest",
                    applicabilityState: "applicable"
                },
                {
                    procedureKey: "recovery.long.fixture",
                    displayName: "Long Rest",
                    presentationRole: "long-rest",
                    applicabilityState: "applicable"
                }
            ]
        },
        {
            ...handlers,
            routine: {
                ...handlers.routine,
                recover(key) { recoveryCalls.push(key); }
            }
        }
    );

    const modeBar = byClass(rendered, "dd-sheet-mode-bar")[0];
    const healthCard = byClass(rendered, "dd-health-quick")[0];
    assert.ok(modeBar);
    assert.ok(healthCard);
    const shortRest = byAttribute(modeBar, "data-recovery-procedure", "recovery.short.fixture")[0];
    const longRest = byAttribute(modeBar, "data-recovery-procedure", "recovery.long.fixture")[0];
    assert.ok(shortRest);
    assert.ok(longRest);
    assert.equal(byAttribute(healthCard, "data-recovery-procedure", "recovery.short.fixture").length, 0);
    shortRest.dispatchEvent({ type: "click" });
    longRest.dispatchEvent({ type: "click" });
    assert.deepEqual(recoveryCalls, ["recovery.short.fixture", "recovery.long.fixture"]);
});

test("sheet does not invent rest buttons when Rules Core supplies no recovery procedures", () => {
    const editableBuilder = {
        ...builder,
        status: "ready",
        build: {
            characterId,
            builderStatus: "BuildInProgress",
            readOnly: false,
            foundationalSelections: [],
            baseAbilityScoreInputs: [],
            progressionEntries: []
        }
    };
    const rendered = renderCharacterWorkspace(
        character,
        editableBuilder,
        routine([], {}, false, 10),
        "actions",
        false,
        "view",
        guidedBuilder,
        null,
        { healthTracks: [{ key: "hp", label: "Hit Points", role: "hit-points", maximum: 20 }] },
        handlers
    );
    const modeBar = byClass(rendered, "dd-sheet-mode-bar")[0];
    assert.equal(byClass(modeBar, "dd-rest-button").length, 0);
});

test("Character-owned current HP overrides mechanics presentation and is editable for active Characters", () => {
    const rendered = renderCharacterWorkspace(
        character,
        builder,
        routine([], {}, false, -2),
        "actions",
        false,
        "view",
        guidedBuilder,
        null,
        {
            healthTracks: [{ key: "hp", label: "Hit Points", role: "hit-points", current: 99, maximum: 30 }]
        },
        handlers
    );

    const card = byClass(rendered, "dd-health-quick")[0];
    assert.ok(card);
    assert.match(visibleText(card), /Current\s+-2/);
    assert.doesNotMatch(visibleText(card), /Current\s+99/);
    assert.equal(byAttribute(card, "data-health-editor", "true").length, 1);
});

test("Inspiration is a Character-owned boolean the player can toggle at will without rebuilding the sheet", async () => {
    const loading = renderCharacterWorkspace(
        character,
        builder,
        { ...routine(), status: "loading", state: null },
        "actions",
        false,
        "view",
        guidedBuilder,
        null,
        null,
        handlers
    );
    const loadingCard = byClass(loading, "dd-stat--inspiration")[0];
    assert.ok(loadingCard);
    assert.equal(loadingCard.getAttribute("data-inspiration-state"), "unavailable");
    assert.match(visibleText(loadingCard), /Inspiration\s+-/);

    const calls = [];
    const inspired = routine([], {}, false);
    inspired.state.rulesInputs = [{
        id: "44444444-4444-4444-4444-444444444444",
        kind: "booleanFact",
        key: "inspiration",
        integerValue: null,
        booleanValue: true,
        textValue: null,
        createdAt: "now",
        updatedAt: "now"
    }];

    const rendered = renderCharacterWorkspace(
        character,
        builder,
        inspired,
        "actions",
        false,
        "view",
        guidedBuilder,
        null,
        null,
        {
            ...handlers,
            routine: {
                ...handlers.routine,
                setInspiration(value) {
                    calls.push(value);
                    return Promise.resolve(true);
                }
            }
        }
    );
    const card = byClass(rendered, "dd-stat--inspiration")[0];
    const toggle = byAttribute(card, "data-inspiration-toggle", "true")[0];
    assert.equal(card.getAttribute("data-inspiration-state"), "on");
    assert.equal(toggle.getAttribute("aria-pressed"), "true");
    assert.equal(toggle.disabled, false);
    toggle.dispatchEvent({ type: "click" });
    await Promise.resolve();
    assert.deepEqual(calls, [false]);
    assert.equal(card.getAttribute("data-inspiration-state"), "off");
    assert.equal(toggle.getAttribute("aria-pressed"), "false");
    assert.equal(toggle.disabled, false);

    const uninspired = routine([], {}, false);
    uninspired.state.rulesInputs = [];
    const off = renderCharacterWorkspace(
        character,
        builder,
        uninspired,
        "actions",
        false,
        "view",
        guidedBuilder,
        null,
        null,
        {
            ...handlers,
            routine: {
                ...handlers.routine,
                setInspiration(value) {
                    calls.push(value);
                    return Promise.resolve(true);
                }
            }
        }
    );
    const offCard = byClass(off, "dd-stat--inspiration")[0];
    const offToggle = byAttribute(offCard, "data-inspiration-toggle", "true")[0];
    assert.equal(offCard.getAttribute("data-inspiration-state"), "off");
    assert.equal(offToggle.getAttribute("aria-pressed"), "false");
    offToggle.dispatchEvent({ type: "click" });
    await Promise.resolve();
    assert.deepEqual(calls, [false, true]);
    assert.equal(offCard.getAttribute("data-inspiration-state"), "on");
    assert.equal(offToggle.getAttribute("aria-pressed"), "true");
    assert.equal(offToggle.disabled, false);

    const readonly = renderCharacterWorkspace(
        character,
        builder,
        inspired,
        "actions",
        true,
        "view",
        guidedBuilder,
        null,
        null,
        handlers
    );
    assert.equal(
        byAttribute(readonly, "data-inspiration-toggle", "true")[0].disabled,
        true);
});

test("top-row Hit Points card keeps current, max, temporary, and nonlethal values dense and distinct", () => {
    const rendered = render("actions", {
        healthTracks: [
            { key: "hp", label: "Hit Points", role: "hit-points", current: 21, maximum: 30 },
            { key: "temp", label: "Temporary HP", role: "temporary-hit-points", current: 5 },
            { key: "nonlethal", label: "Nonlethal Damage", role: "nonlethal-damage", current: 3 },
            { key: "resource.hit-dice", label: "Hit Dice", role: "hit-dice", current: 2, maximum: 4 }
        ]
    });
    const card = byClass(rendered, "dd-health-quick")[0];
    assert.ok(card);
    assert.match(visibleText(card), /Current\s+21/);
    assert.match(visibleText(card), /Max\s+30/);
    assert.match(visibleText(card), /Temporary HP\s+5/);
    assert.match(visibleText(card), /Nonlethal Damage\s+3/);
    assert.match(visibleText(card), /Hit Dice\s+2 \/ 4/);
    assert.match(visibleText(card), /Death Saves\s+S 0 • F 0/);
    assert.equal(byAttribute(card, "data-health-track-key", "hp").length, 2);
    assert.equal(byAttribute(card, "data-health-track-key", "temp").length, 1);
    assert.equal(byAttribute(card, "data-health-track-key", "nonlethal").length, 1);
});

test("top-row Hit Points tracker exposes D&D Beyond-style Heal and Damage controls while retaining direct-set access", () => {
    const saved = [];
    const rendered = renderCharacterWorkspace(
        character,
        builder,
        routine([], {}, false, 18),
        "actions",
        false,
        "view",
        guidedBuilder,
        null,
        {
            healthTracks: [
                { key: "hp", label: "Hit Points", role: "hit-points", current: 99, maximum: 30 },
                { key: "temp", label: "Temporary HP", role: "temporary-hit-points", current: 4 },
                { key: "nonlethal", label: "Nonlethal Damage", role: "nonlethal-damage", current: 2 }
            ]
        },
        {
            ...handlers,
            routine: {
                ...handlers.routine,
                setCurrentHitPoints(value) { saved.push(value); }
            }
        }
    );

    const card = byClass(rendered, "dd-health-quick")[0];
    assert.ok(card);
    const input = byClass(card, "dd-health-quick__adjust-input")[0];
    const damage = byAttribute(card, "data-health-action", "damage")[0];
    const heal = byAttribute(card, "data-health-action", "heal")[0];
    const directSetter = byAttribute(card, "data-health-direct-setter", "true")[0];
    assert.ok(input);
    assert.ok(damage);
    assert.ok(heal);
    assert.ok(directSetter);

    input.value = "5";
    damage.dispatchEvent({ type: "click" });
    assert.equal(saved.at(-1), 13);

    input.value = "20";
    heal.dispatchEvent({ type: "click" });
    assert.equal(saved.at(-1), 30);

    assert.match(visibleText(card), /Temporary HP\s+4/);
    assert.match(visibleText(card), /Nonlethal Damage\s+2/);
});

test("missing current HP offers a direct setter without assuming full HP", () => {
    const saved = [];
    const rendered = renderCharacterWorkspace(character, builder, routine([], {}, false, null), "actions",
        false, "view", guidedBuilder, null,
        { healthTracks: [{ key: "hp", label: "Hit Points", role: "hit-points", maximum: 10 }] },
        { ...handlers, routine: { ...handlers.routine, setCurrentHitPoints(value) { saved.push(value); } } });
    const card = byClass(rendered, "dd-health-quick")[0];
    const toggle = byClass(card, "dd-health-quick__details-toggle")[0];
    assert.equal(toggle.textContent, "Set Current HP");
    assert.equal(byAttribute(card, "data-health-action", "damage")[0].disabled, true);
    assert.equal(byAttribute(card, "data-health-action", "heal")[0].disabled, true);
    const setter = byAttribute(card, "data-health-direct-setter", "true")[0];
    const field = byClass(setter, "dd-health-editor__input")[0];
    assert.equal(field.value, "");
    assert.deepEqual(saved, []);
    field.value = "7";
    byAttribute(setter, "data-health-action", "set-current")[0].dispatchEvent({ type: "click" });
    assert.deepEqual(saved, [7]);
});

test("Death Saves remain visible and editable through persisted runtime handlers", () => {
    const saved = [];
    const rendered = renderCharacterWorkspace(
        character,
        builder,
        routine([], {}, false, 18, { successes: 1, failures: 2 }),
        "actions",
        false,
        "view",
        guidedBuilder,
        null,
        {
            healthTracks: [
                { key: "hp", label: "Hit Points", role: "hit-points", maximum: 30 },
                { key: "resource.hit-dice", label: "Hit Dice", role: "hit-dice", current: 3, maximum: 5 }
            ]
        },
        {
            ...handlers,
            routine: {
                ...handlers.routine,
                setDeathSaves(successes, failures) { saved.push([successes, failures]); }
            }
        }
    );

    const card = byClass(rendered, "dd-health-quick")[0];
    assert.match(visibleText(card), /Hit Dice\s+3 \/ 5/);
    assert.match(visibleText(card), /Death Saves\s+S 1 • F 2/);
    assert.equal(byAttribute(card, "data-death-saves-editor", "true").length, 1);

    byAttribute(card, "data-death-save-action", "success-increment")[0].dispatchEvent({ type: "click" });
    assert.deepEqual(saved.at(-1), [2, 2]);

    byAttribute(card, "data-death-save-action", "failure-decrement")[0].dispatchEvent({ type: "click" });
    assert.deepEqual(saved.at(-1), [1, 1]);

    byAttribute(card, "data-death-save-action", "reset")[0].dispatchEvent({ type: "click" });
    assert.deepEqual(saved.at(-1), [0, 0]);
});

test("workspace promotes Armor Class beside Initiative and keeps all non-AC defenses in one combat-band card", () => {
    const rendered = render("actions", {
        defenses: {
            primaryKey: "defense.ac",
            values: [
                mechanical("defense.ac", "Armor Class", "18", {
                    breakdown: [
                        mechanical("armor", "Armor", "6"),
                        mechanical("dexterity", "Dexterity", "2")
                    ]
                }),
                mechanical("defense.ac.touch", "Touch Armor Class", "13"),
                mechanical("defense.ac.flat-footed", "Flat-Footed Armor Class", "15"),
                mechanical("defense.miss-chance", "Miss Chance", "20%"),
                mechanical("defense.damage-reduction", "Damage Reduction", "5 / magic"),
                mechanical("defense.spell-resistance", "Spell Resistance", "17")
            ]
        },
        combatFundamentals: [mechanical("combat.initiative", "Initiative", "+4")]
    });

    const acCard = byAttribute(rendered, "data-armor-class-card", "true")[0];
    assert.ok(acCard);
    assert.match(visibleText(acCard), /Armor Class/);
    assert.match(visibleText(acCard), /Touch AC/);
    assert.match(visibleText(acCard), /Flat-Footed AC/);
    assert.match(visibleText(acCard), /18/);
    assert.match(visibleText(acCard), /13/);
    assert.match(visibleText(acCard), /15/);
    assert.match(visibleText(acCard), /Armor Class breakdown/);
    assert.doesNotMatch(visibleText(acCard), /AC Details/);
    assert.match(visibleText(acCard), /Armor\s+6/);
    assert.match(visibleText(acCard), /Dexterity\s+2/);

    const defense = byClass(rendered, "dd-combat-band__defenses")[0];
    assert.ok(defense);
    assert.doesNotMatch(visibleText(defense), /Armor Class|Touch AC|Flat-Footed/);
    assert.match(visibleText(defense), /Resistances/);
    assert.match(visibleText(defense), /Immunities/);
    assert.match(visibleText(defense), /Vulnerabilities/);
    assert.match(visibleText(defense), /Damage Reduction\s+5 \/ magic/);
    assert.match(visibleText(defense), /Spell Resistance\s+17/);
    assert.match(visibleText(defense), /More defenses/);
    assert.match(visibleText(defense), /Miss Chance\s+20%/);
    assert.equal(byClass(rendered, "dd-defense-card").length, 0);
});

test("Defense and combat fundamentals stay above the tabs instead of trailing Skills", () => {
    const rendered = render("actions", null);
    const skills = byClass(rendered, "dd-sheet__skills")[0];
    const band = byClass(rendered, "dd-combat-band")[0];
    assert.ok(skills);
    assert.ok(band);
    assert.equal(byClass(rendered, "dd-mechanics-summary-grid").length, 0);
    assert.equal(byClass(rendered, "dd-defense-card").length, 0);
    assert.equal(byClass(rendered, "dd-combat-fundamentals-card").length, 0);
    assert.deepEqual(band.children.map(child => child.className.split(" ")[0]), [
        "dd-combat-band__initiative", "dd-combat-band__ac",
        "dd-combat-band__defenses", "dd-combat-band__conditions"
    ]);
    const labels = byClass(band, "dd-combat-initiative__secondary-label");
    assert.deepEqual(labels.map(label => label.children[0].textContent), ["BAB", "Grapple"]);
    assert.deepEqual(labels.map(label => label.children[1].textContent), ["Base Attack Bonus", "Grapple Modifier"]);
    assert.match(visibleText(band), /Base Attack Bonus/);
    assert.match(visibleText(band), /Grapple Modifier/);
    assert.match(visibleText(band), /Damage Reduction/);
    assert.match(visibleText(band), /Spell Resistance/);
});

test("wide shell gives Competencies an adjacent lane rather than burying it in the reference rail", () => {
    const rendered = render("actions", null);
    const body = byClass(rendered, "dd-sheet__body")[0];
    const dashboard = byClass(rendered, "dd-sheet__dashboard")[0];
    const rail = byClass(rendered, "dd-sheet__reference-rail")[0];
    const skills = byClass(rendered, "dd-sheet__skills")[0];
    const competencies = byClass(rendered, "dd-sheet__competencies")[0];
    const competencyCard = byAttribute(rendered, "data-competency-card", "competencies")[0];
    const topRow = byClass(rendered, "dd-sheet__top-row")[0];
    const main = byClass(rendered, "dd-sheet__main")[0];
    assert.ok(body);
    assert.ok(dashboard);
    assert.ok(rail);
    assert.ok(skills);
    assert.ok(competencies);
    assert.ok(competencyCard);
    assert.ok(topRow);
    assert.ok(main);
    assert.equal(walk(body).includes(topRow), true);
    assert.equal(walk(body).includes(dashboard), true);
    assert.equal(byClass(topRow, "dd-health-quick").length, 1);
    assert.equal(walk(byClass(rendered, "dd-combat-band__initiative")[0]).includes(byClass(rendered, "dd-saving-throws-card")[0]), true);
    assert.equal(walk(rail).includes(byClass(rendered, "dd-senses-summary-card")[0]), true);
    assert.equal(walk(rail).includes(competencyCard), false);
    assert.equal(walk(competencies).includes(competencyCard), true);
    assert.equal(walk(skills).includes(main), false);
    assert.equal(byClass(rendered, "dd-defense-card").length, 0);
    assert.equal(byClass(rendered, "dd-combat-fundamentals-card").length, 0);
    assert.equal(byClass(rendered, "dd-combat-band__defenses").length, 1);
    assert.equal(byClass(rendered, "dd-combat-band__initiative").length, 1);
});

test("support surfaces stay neutral when unavailable and consume supplied values without edition guesses", () => {
    const empty = render("actions", null);
    const emptyText = visibleText(empty);
    assert.match(emptyText, /Senses/);
    assert.match(emptyText, /Passive Values/);
    assert.match(emptyText, /Additional Senses/);
    assert.match(emptyText, /Proficiencies & Training/);
    assert.doesNotMatch(emptyText, /Passive Values\s+Perception|Light Armor|Simple Weapons|Common/);
    assert.match(emptyText, /Armor & Shields\s+No confirmed entries\s+Weapons\s+No confirmed entries\s+Languages/);
    assert.equal(byAttribute(empty, "data-support-scaffold-state", "unavailable").length, 2);

    const supplied = render("actions", {
        passiveValues: [mechanical("passive.awareness", "Awareness", "17")],
        senses: [mechanical("sense.darkvision", "Darkvision", "60 ft.")],
        training: [
            mechanical("training.armor.light", "Light Armor", "Proficient"),
            mechanical("training.weapon.dagger", "Dagger", "Trained · Mastery 1"),
            mechanical("training.language.common", "Common", "Known")
        ],
        competencies: { entries: [
            mechanical("tool.alchemist", "Alchemist's Supplies", "-", {
                kind: "tool", training: "Proficient"
            })
        ] }
    });
    assert.match(visibleText(supplied), /Awareness\s+17/);
    assert.match(visibleText(supplied), /Darkvision\s+60 ft\./);
    const suppliedText = visibleText(supplied);
    assert.match(suppliedText, /Armor & Shields\s+Light Armor\s+Proficient/);
    assert.match(suppliedText, /Weapons\s+Dagger\s+Trained · Mastery 1/);
    assert.match(suppliedText, /Languages\s+Common\s+Known/);
    assert.match(suppliedText, /Competencies/);
    assert.match(suppliedText, /Alchemist's Supplies/);
    assert.match(suppliedText, /Training\s+Proficient/);

    const trainingCard = byAttribute(supplied, "data-support-values-kind", "training")[0];
    const competenciesCard = byAttribute(supplied, "data-competency-card", "competencies")[0];
    assert.ok(trainingCard);
    assert.ok(competenciesCard);
    assert.equal(walk(trainingCard).includes(competenciesCard), false);
});

test("Low-Light Vision senses display verified grant source without fabricating one", () => {
    const source = {
        key: "origin-grant:grant:vision",
        label: "Native Species/Ancestry trait",
        detail: "species.orc/traits/0",
        presentationRequired: true
    };
    const vision = mechanical(
        "sense.low-light-vision", "Low-Light Vision",
        "Dim Light perceived as Bright Light; Darkness unchanged",
        { sourceAttributions: [source] }
    );
    const sheet = render("actions", { senses: [vision] });
    assert.match(visibleText(sheet), /Low-Light Vision/);
    assert.match(visibleText(sheet), /Dim Light perceived as Bright Light/);
    assert.match(visibleText(sheet), /Darkness unchanged/);
    const shown = byClass(sheet, "dd-support-scaffold__source");
    assert.equal(shown.length, 1);
    assert.match(shown[0].textContent,
        /Native Species\/Ancestry trait: species\.orc\/traits\/0/);

    const other = render("actions", {
        senses: [mechanical("sense.placeholder", "Unverified", "Unknown", {
            sourceAttributions: [{ ...source, presentationRequired: false }]
        })]
    });
    assert.equal(byClass(other, "dd-support-scaffold__source").length, 0);
});

test("null mechanics projection keeps the normal sheet structure and uses neutral dashes", () => {
    const rendered = render("actions", null);
    const text = visibleText(rendered);
    assert.equal(byClass(rendered, "dd-skill-row--placeholder").length, 1);
    assert.equal(byClass(rendered, "dd-competency-row--placeholder").length, 1);
    assert.doesNotMatch(text, /Saving throw mechanics are not available|Resolved competencies are not available|Combat mechanics are not available|Movement mechanics are not available|Resolved checks and procedures are not available|Resolved actions and attacks are not available/);
    assert.equal(byAttribute(rendered, "data-action-state", "unavailable").length, 1);

    for (const label of [
        "Armor Class",
        "Touch AC",
        "Flat-Footed AC",
        "Damage Reduction",
        "Spell Resistance",
        "Hit Points",
        "Nonlethal Damage",
        "Base Attack Bonus",
        "Grapple Modifier"
    ]) {
        assert.ok(text.includes(label), label);
    }

    assert.equal(byAttribute(rendered, "data-support-scaffold-state", "unavailable").length, 2);
    assert.equal(byAttribute(rendered, "data-support-scaffold-key", "passive-perception").length, 0);
    assert.equal(byAttribute(rendered, "data-support-scaffold-key", "armor-training").length, 0);
    assert.equal(byAttribute(rendered, "data-sheet-scaffold-key", "armor-class").length, 1);
    assert.equal(byClass(rendered, "dd-health-quick").length, 1);
});

test("Background renders Rules Core character metadata generically with calculation detail", () => {
    const rendered = render("details", {
        characterMetadata: [{
            key: "character.size-category",
            label: "Size",
            effectiveValue: "Medium",
            sourceAttributions: [{
                key: "fixture",
                label: "Fixture Rules"
            }]
        }]
    });
    const size = byAttribute(rendered, "data-mechanic-key", "character.size-category")[0];

    assert.ok(size);
    assert.match(visibleText(size), /Size\s+Medium/);
    assert.match(visibleText(size), /Details/);
});

test("Background renders Character-authored profile separately from rule-derived identity", () => {
    const currentRoutine = routine([], {}, true);
    currentRoutine.state.profile = {
        alignment: "Neutral",
        deity: "The Traveler",
        age: "34",
        height: "5 ft. 11 in.",
        weight: "180 lb.",
        appearance: "Scarred",
        personalityTraits: "Curious",
        ideals: "Freedom",
        bonds: "Old company",
        flaws: "Impatient",
        backstory: "A long-form history.",
        alliesAndOrganizations: "Cartographers Guild",
        symbol: "Compass rose",
        createdAt: "now",
        updatedAt: "now"
    };

    const rendered = render("details", null, currentRoutine);
    const details = byClass(rendered, "dd-profile")[0];
    assert.ok(details);
    const text = visibleText(details);

    assert.match(text, /Alignment\s+Neutral/);
    assert.match(text, /Custom \/ Historical Deity\s+The Traveler/);
    assert.match(text, /Backstory\s+A long-form history/);
    assert.doesNotMatch(text, /Background|Size|Player Name|Campaign/);
});

test("header follows the Beyond identity hierarchy instead of metadata cards", () => {
    const rendered = render("actions", null);
    const header = byClass(rendered, "dd-sheet-header")[0];
    assert.ok(header);

    assert.equal(byAttribute(header, "data-sheet-header-identity", "species").length, 1);
    assert.equal(byAttribute(header, "data-sheet-header-identity", "subspecies").length, 1);
    assert.equal(byAttribute(header, "data-sheet-header-identity", "advancement").length, 1);
    assert.equal(byClass(header, "dd-sheet-header__summary").length, 0);
    assert.doesNotMatch(
        visibleText(header),
        /Background|Deity|Advancement Progress|Player Name/);
});

test("Background tab owns rule-backed Background and Deity placement", () => {
    const rendered = render("details", null);
    const identity = byAttribute(rendered, "data-background-identity", "true")[0];
    assert.ok(identity);
    assert.match(visibleText(identity), /Background/);
    assert.match(visibleText(identity), /Deity/);
});

test("read-only Character art remains visible without mutation controls", () => {
    const currentRoutine = routine([], {}, true);
    currentRoutine.state.artAssets = [{
        id: "portrait-one",
        originalFileName: "portrait.png",
        contentType: "image/png",
        byteLength: 100,
        isPortrait: true,
        createdAt: "now",
        updatedAt: "now"
    }, {
        id: "scene-two",
        originalFileName: "scene.webp",
        contentType: "image/webp",
        byteLength: 200,
        isPortrait: false,
        createdAt: "now",
        updatedAt: "now"
    }];

    const rendered = render("details", null, currentRoutine);

    assert.equal(byClass(rendered, "dd-character-art__asset").length, 2);
    assert.equal(byClass(rendered, "dd-character-art__image").length, 2);
    const portrait = byClass(rendered, "dd-sheet-header__portrait-image")[0];
    assert.ok(portrait);
    assert.equal(portrait.src, "/art/portrait-one");

    const text = visibleText(rendered);
    assert.match(text, /portrait\.png/);
    assert.match(text, /scene\.webp/);
    assert.doesNotMatch(text, /Upload Art|Use as Portrait|Clear Portrait|Delete/);
});

test("advancement progress renders in its own control and does not imply XP", async () => {
    const { renderAdvancementProgress } = await import("../.test-dist/ui/advancement.js");
    let savedProgress;
    const rendered = renderAdvancementProgress({
        value: 1450, readOnly: false, saving: false, onSet(value) { savedProgress = value; }
    });
    assert.match(visibleText(rendered), /Advancement Progress/);
    assert.doesNotMatch(visibleText(rendered), /\bXP\b/);

    const progress = byAttribute(rendered, "data-advancement-progress", "true")[0];
    assert.ok(progress);
    const input = byTag(progress, "input")[0];
    assert.ok(input);
    assert.equal(input.value, "1450");
    input.value = "1600";
    const save = byTag(progress, "button").find(button => button.textContent === "Save Progress");
    assert.ok(save);
    save.dispatchEvent({ type: "click" });
    assert.equal(savedProgress, 1600);
});

test("Background editing delegates one complete Character-authored profile mutation", () => {
    let savedProfile = null;
    const editableRoutine = routine([], {}, false);
    const profileHandlers = {
        ...handlers,
        routine: {
            ...handlers.routine,
            setProfile(input) { savedProfile = input; }
        }
    };
    const rendered = renderCharacterWorkspace(
        character,
        builder,
        editableRoutine,
        "details",
        false,
        "view",
        guidedBuilder,
        null,
        null,
        profileHandlers
    );

    const alignment = byAttribute(rendered, "data-profile-field", "alignment")[0];
    const deity = byAttribute(rendered, "data-profile-field", "deity")[0];
    assert.ok(alignment);
    assert.ok(deity);
    alignment.value = "Chaotic good";
    deity.value = "The Traveler";

    const form = byClass(rendered, "dd-profile__form")[0];
    form.dispatchEvent({ type: "submit", preventDefault() {} });

    assert.ok(savedProfile);
    assert.equal(savedProfile.alignment, "Chaotic good");
    assert.equal(savedProfile.deity, "The Traveler");
    assert.equal(savedProfile.backstory, null);
});

test("Inventory and Notes empty states remain visible and task-oriented", () => {
    const inventory = render("inventory", null);
    assert.match(visibleText(inventory), /No items have been added/);
    assert.equal(byClass(inventory, "dd-inventory-item").length, 0);

    const notes = render("notes", null);
    assert.match(visibleText(notes), /No notes have been added/);
    assert.equal(byClass(notes, "dd-note").length, 0);
});

test("active Character exposes edit and guided setup entry points", () => {
    const editableBuilder = {
        ...builder,
        status: "ready",
        build: {
            characterId,
            builderStatus: "BuildInProgress",
            readOnly: false,
            foundationalSelections: [],
            baseAbilityScoreInputs: [],
            progressionEntries: []
        }
    };
    const rendered = renderCharacterWorkspace(
        character,
        editableBuilder,
        routine([], {}, false),
        "actions",
        false,
        "view",
        guidedBuilder,
        null,
        null,
        handlers
    );

    assert.match(visibleText(rendered), /Edit Character/);
    assert.match(visibleText(rendered), /Guided Setup/);
    assert.equal(byAttribute(rendered, "data-sheet-mode-control", "edit").length, 1);
    assert.equal(byAttribute(rendered, "data-sheet-mode-control", "guided").length, 1);
});

test("Inventory joins mechanics by stable occurrence identity and keeps duplicate concepts independent", () => {
    const occurrences = [
        { id: "item-one", ruleConceptKey: "item:rope", createdAt: "now" },
        { id: "item-two", ruleConceptKey: "item:rope", createdAt: "now" }
    ];
    const references = {
        "item-one": resolvedItem("item:rope", "Rope"),
        "item-two": resolvedItem("item:rope", "Rope")
    };
    const mechanics = {
        inventory: {
            itemOccurrences: [
                { occurrenceId: "item-one", facts: [{ key: "marker", label: "State", value: "First occurrence mechanics" }] },
                { occurrenceId: "item-two", facts: [{ key: "marker", label: "State", value: "Second occurrence mechanics" }] }
            ]
        }
    };
    const rendered = render("inventory", mechanics, routine(occurrences, references));
    const first = byAttribute(rendered, "data-inventory-occurrence-id", "item-one")[0];
    const second = byAttribute(rendered, "data-inventory-occurrence-id", "item-two")[0];
    assert.match(visibleText(first), /First occurrence mechanics/);
    assert.doesNotMatch(visibleText(first), /Second occurrence mechanics/);
    assert.match(visibleText(second), /Second occurrence mechanics/);
    assert.doesNotMatch(visibleText(second), /First occurrence mechanics/);
});

test("Inventory carrying, components, procedures, and crafting render only when supplied", () => {
    const populated = render("inventory", {
        inventory: {
            carrying: {
                carried: { key: "carried", label: "Carried", value: "42 lb." },
                thresholds: [{ key: "heavy", label: "Heavy", value: "67-100 lb." }]
            },
            components: [{ key: "component-a", label: "Recovered Component", quantity: "2" }],
            procedures: [{ key: "procedure-a", name: "General Procedure", components: [] }],
            crafting: [{ key: "craft-a", name: "Craft Item", progress: { key: "progress", label: "Progress", value: "1 / 3" } }]
        }
    });
    assert.equal(byClass(populated, "dd-inventory-mechanics").length, 1);
    assert.equal(byClass(populated, "dd-component-card").length, 1);
    assert.equal(byAttribute(populated, "data-procedure-key", "procedure-a").length, 1);
    assert.equal(byAttribute(populated, "data-crafting-key", "craft-a").length, 1);
    assert.match(visibleText(populated), /42 lb/);

    const sparse = render("inventory", { inventory: { itemOccurrences: [] } });
    assert.equal(byClass(sparse, "dd-component-card").length, 0);
    assert.equal(byClass(sparse, "dd-crafting-card").length, 0);
    assert.doesNotMatch(visibleText(sparse), /Carrying & Load/);
});

test("Spells renders receipt-backed canonical references without manual mutation controls", () => {
    const current = routine([], {}, false);
    current.state.magicDisplay = { status: "resolved", acquisitions: [
        { spellId: "spell.magic-missile", occurrenceId: "source-1", classId: "class.fixture",
            classLevel: 1, eventId: "learn-missile" },
        { spellId: "spell.magic-missile", occurrenceId: "source-2", classId: "class.other",
            classLevel: 2, eventId: "learn-other" }
    ], occurrences: [], gameTick: null };
    current.state.rulesInputs = [{ id: "old", kind: "knownSpell", key: "spell.darkness" }];
    current.references["acquired-spell:spell.magic-missile"] = {
        status: "resolved", conceptKey: "spell.magic-missile",
        rule: { id: "spell.magic-missile", name: "Magic Missile", kind: "spell" }
    };
    const rendered = renderCharacterWorkspace(character, builder, current, "spells", false, "view",
        guidedBuilder, null, { spellcastingProfiles: [] }, handlers);
    const spells = byAttribute(rendered, "data-known-spell-key", "spell.magic-missile");
    assert.equal(spells.length, 1);
    assert.match(visibleText(spells[0]), /Magic Missile/);
    assert.match(visibleText(spells[0]), /learn-missile/);
    assert.match(visibleText(spells[0]), /learn-other/);
    assert.equal(byAttribute(rendered, "data-known-spell-key", "spell.darkness").length, 0);
    assert.equal(byTag(rendered, "button").some(button => ["Manage Spells", "Remove", "Add"].includes(button.textContent)), false);
});


test("spellcasting profiles keep independent resource systems and runtime resources", () => {
    const supplied = render("spells", {
        spellcastingProfiles: [{
            key: "wizard",
            label: "Wizard Spellcasting",
            castingAbility: "Intelligence",
            resourceSystem: { key: "resource-system", label: "Resource System", value: "spell-points" },
            resources: [{
                key: "resource.spell-points",
                label: "Spell Points",
                state: "resolved",
                current: 8,
                maximum: 14
            }],
            saveDc: mechanical("dc", "Save DC", "16")
        }, {
            key: "warlock",
            label: "Warlock Pact Magic",
            castingAbility: "Charisma",
            resourceSystem: { key: "resource-system", label: "Resource System", value: "pact-magic" },
            resources: [{
                key: "resource.pact-slot.warlock.level-3",
                label: "Pact Slots",
                state: "resolved",
                current: 1,
                maximum: 2
            }]
        }]
    });
    assert.equal(byAttribute(supplied, "data-spellcasting-profile-key", "wizard").length, 1);
    assert.equal(byAttribute(supplied, "data-spellcasting-profile-key", "warlock").length, 1);
    assert.match(visibleText(supplied), /Wizard Spellcasting/);
    assert.match(visibleText(supplied), /Spell Points 8 \/ 14/);
    assert.match(visibleText(supplied), /Warlock Pact Magic/);
    assert.match(visibleText(supplied), /Pact Slots 1 \/ 2/);

    const unavailable = render("spells", null);
    assert.equal(byAttribute(unavailable, "data-spellcasting-state", "unavailable").length, 1);
    assert.equal(byClass(unavailable, "dd-spellcasting-profile").length, 0);
});

test("spellcasting resource editor persists the backend resource key and current value", () => {
    let saved = null;
    const resourceHandlers = {
        ...handlers,
        rules: {
            ...handlers.rules,
            setResource(resourceKey, currentValue) { saved = [resourceKey, currentValue]; }
        }
    };
    const rendered = renderCharacterWorkspace(
        character,
        builder,
        routine([], {}, false),
        "spells",
        false,
        "view",
        guidedBuilder,
        null,
        {
            spellcastingProfiles: [{
                key: "wizard",
                label: "Wizard Spellcasting",
                resourceSystem: { key: "resource-system", label: "Resource System", value: "spell-points" },
                resources: [{
                    key: "resource.spell-points",
                    label: "Spell Points",
                    state: "resolved",
                    current: 8,
                    maximum: 14
                }]
            }]
        },
        resourceHandlers
    );

    const resource = byAttribute(rendered, "data-spellcasting-resource-key", "resource.spell-points")[0];
    assert.ok(resource);
    const input = byTag(resource, "input")[0];
    input.value = "6";
    const save = byTag(resource, "button").find(button => button.textContent === "Set");
    assert.ok(save);
    for (const invalid of ["15", "-1", "1.5", ""]) {
        input.value = invalid;
        save.dispatchEvent({ type: "click" });
        assert.equal(saved, null);
        assert.equal(input.value, "8");
        assert.match(visibleText(resource), /between 0 and 14.*Value was not changed/);
    }
    input.value = "6";
    input.dispatchEvent({ type: "input" });
    assert.doesNotMatch(visibleText(resource), /Value was not changed/);
    save.dispatchEvent({ type: "click" });
    assert.deepEqual(saved, ["resource.spell-points", 6]);
});

test("native resource actions expose spend and supported recovery without claiming a full rest", () => {
    const actions = [];
    const resourceHandlers = {
        ...handlers,
        rules: {
            ...handlers.rules,
            spendResource(key, amount) { actions.push(["spend", key, amount]); },
            recoverResource(key, rest) { actions.push(["recover", key, rest]); }
        }
    };
    const rendered = renderCharacterWorkspace(
        character, builder, routine([], {}, false), "spells", false,
        "view", guidedBuilder, null, {
            spellcastingProfiles: [{
                key: "warlock", label: "Pact Magic",
                resources: [{
                    key: "resource.pact-magic", label: "Pact Magic",
                    state: "resolved", current: 1, maximum: 2,
                    recoveryProcedureKey: "short-or-long-rest"
                }]
            }]
        }, resourceHandlers);
    const resource = byAttribute(rendered, "data-spellcasting-resource-key", "resource.pact-magic")[0];
    assert.ok(resource);
    const buttons = byTag(resource, "button");
    const spend = buttons.find(button => button.textContent === "Spend 1");
    const recover = buttons.find(button => button.textContent === "Recover Resource (Short Rest)");
    const longRest = buttons.find(button => button.textContent === "Recover Resource (Long Rest)");
    assert.ok(spend);
    assert.ok(recover);
    assert.ok(longRest);
    spend.dispatchEvent({ type: "click" });
    recover.dispatchEvent({ type: "click" });
    longRest.dispatchEvent({ type: "click" });
    assert.deepEqual(actions, [
        ["spend", "resource.pact-magic", 1],
        ["recover", "resource.pact-magic", "short-rest"],
        ["recover", "resource.pact-magic", "long-rest"]
    ]);
});

test("guided advancement exposes one raw hit-die outcome per owned Class level", () => {
    let saved = null;
    const hpHandlers = {
        ...handlers,
        rules: {
            ...handlers.rules,
            setHitPointGain(occurrenceId, classLevel, hitDieValue) {
                saved = [occurrenceId, classLevel, hitDieValue];
            }
        }
    };
    const configuredBuilder = {
        ...builder,
        status: "ready",
        build: {
            characterId,
            builderStatus: "BuildInProgress",
            readOnly: false,
            foundationalSelections: [],
            baseAbilityScoreInputs: [],
            progressionEntries: [{
                id: "fighter-entry",
                ordinal: 0,
                kind: "class",
                ruleConceptKey: "class.fighter",
                parentAdvancementEntryId: null,
                createdAt: "now",
                updatedAt: "now",
                level: 2
            }]
        }
    };
    const openGuided = { open: true, activeSection: "class", returnSheetMode: "view" };
    const currentRoutine = routine([], {}, false);
    currentRoutine.state.hitPointGains = [{
        id: "gain-one",
        advancementOccurrenceId: "fighter-entry",
        classLevel: 1,
        hitDieValue: 10,
        createdAt: "now",
        updatedAt: "now"
    }];

    const rendered = renderCharacterWorkspace(
        character,
        configuredBuilder,
        currentRoutine,
        "actions",
        false,
        "view",
        openGuided,
        {
            occurrences: [{
                occurrenceId: "fighter-entry",
                conceptKey: "class.fighter",
                kind: "class",
                displayName: "Fighter",
                progression: { label: "Level", value: 2, formattedValue: "Level 2" }
            }]
        },
        {},
        hpHandlers
    );

    assert.equal(byAttribute(rendered, "data-hit-point-gain-key", "fighter-entry:1").length, 1);
    const levelTwo = byAttribute(rendered, "data-hit-point-gain-key", "fighter-entry:2")[0];
    assert.ok(levelTwo);
    const input = byTag(levelTwo, "input")[0];
    input.value = "7";
    const save = byTag(levelTwo, "button").find(button => button.textContent === "Save");
    assert.ok(save);
    save.dispatchEvent({ type: "click" });
    assert.deepEqual(saved, ["fighter-entry", 2, 7]);
});

test("Features & Traits renders Rules Core-granted features without replacing Character-owned Feats", () => {
    const supplied = render("features", {
        features: [{
            key: "feature.second-wind",
            label: "Second Wind",
            kind: "class-feature",
            state: "resolved",
            sourceConceptKey: "class.fighter",
            grantingSourceKind: "class",
            acquisitionLevel: 1,
            effects: [{ key: "effect", label: "Resource", value: "Second Wind use" }]
        }]
    });
    assert.equal(byAttribute(supplied, "data-feature-key", "feature.second-wind").length, 1);
    assert.match(visibleText(supplied), /Second Wind/);
    assert.match(visibleText(supplied), /Level 1/);
    assert.match(visibleText(supplied), /class\.fighter/);
    assert.match(visibleText(supplied), /Resource: Second Wind use/);
});

test("Edit Character notifications route outstanding choices to their editor sections", () => {
    const configuredBuilder = {
        ...builder,
        status: "ready",
        build: {
            characterId,
            builderStatus: "BuildInProgress",
            readOnly: false,
            foundationalSelections: [],
            baseAbilityScoreInputs: [],
            progressionEntries: []
        }
    };
    const pending = [
        { choiceKey: "native-class-skill.class-a:1", kind: "class-skill-proficiency", state: "choice-required" },
        { choiceKey: "native-duplicate.skill-a", kind: "skill-duplicate-replacement", state: "incomplete" },
        { choiceKey: "native-asi.class-a:4", kind: "ability-score", state: "incomplete" }
    ].map(choice => ({
        ...choice, groupKey: choice.choiceKey, displayName: choice.choiceKey,
        options: [{ value: "option-a", displayName: "Option A" }]
    }));
    const completed = { ...pending[0], choiceKey: "native-class-skill.class-a:2", groupKey: "completed",
        state: "resolved", selectedValue: "option-a" };
    let destination;
    let saved;
    const choiceHandlers = {
        ...handlers,
        enterEditMode() { destination = "edit"; },
        openGuidedBuilder(section) { destination = section; },
        rules: { ...handlers.rules, setChoice(key, value) { saved = [key, value]; } }
    };
    const draw = (choices, guided = guidedBuilder, readOnly = false, mode = "view", editorSection, advancement = null, refreshing = false) =>
        renderCharacterWorkspace(character, configuredBuilder, routine([], {}, readOnly),
            "actions", readOnly, mode, guided, refreshing ? null : advancement,
            refreshing ? null : { ruleChoices: choices },
            { ...choiceHandlers, editorSection, selectEditorSection(section) { destination = section; },
                editorRefresh: refreshing ? { mechanics: { ruleChoices: choices }, advancement } : undefined },
            undefined, refreshing ? { status: "loading" } : undefined);
    const unavailable = { ...pending[0], choiceKey: "unavailable", state: "source-unavailable" };
    const equipment = { ...pending[0], choiceKey: "equipment", kind: "starting-equipment" };
    const choices = [...pending, completed];
    const exhausted = { ...pending[0], choiceKey: "exhausted", groupKey: completed.groupKey };
    const duplicate = { ...pending[0] };
    const ordinary = draw([...choices, unavailable, equipment, exhausted, duplicate]);
    for (const choice of choices)
        assert.equal(byAttribute(ordinary, "data-rule-choice-key", choice.choiceKey).length, 0);
    const edit = byAttribute(ordinary, "data-sheet-mode-control", "edit")[0];
    assert.equal(byAttribute(edit, "data-editor-notification-count", "3").length, 1);
    edit.dispatchEvent({ type: "click" });
    assert.equal(destination, "edit");
    assert.equal(byAttribute(ordinary, "data-sheet-mode-control", "outstanding-selections").length, 0);
    const editor = draw([...choices, unavailable, equipment, exhausted, duplicate], guidedBuilder, false, "edit", "skills");
    const skills = byAttribute(editor, "data-character-editor-section", "skills")[0];
    assert.equal(byAttribute(skills, "data-editor-notification-count", "2").length, 1);
    assert.equal(byAttribute(editor, "data-character-editor-section", "abilities").length, 0);
    const abilitiesNav = byAttribute(editor, "data-character-editor-navigation", "abilities")[0];
    assert.equal(byAttribute(abilitiesNav, "data-editor-notification-count", "1").length, 1);
    abilitiesNav.dispatchEvent({ type: "click" });
    assert.equal(destination, "abilities");
    const abilityEditor = draw(choices, guidedBuilder, false, "edit", destination);
    assert.equal(byAttribute(abilityEditor, "data-character-editor-section", "skills").length, 0);
    assert.equal(byAttribute(abilityEditor, "data-rule-choice-key", pending[2].choiceKey).length, 1);
    const multiclass = { occurrences: [
        { occurrenceId: "class-a", conceptKey: "class.a", kind: "class", displayName: "Class A" },
        { occurrenceId: "class-b", conceptKey: "class.b", kind: "class", displayName: "Class B" }
    ] };
    const classChoice = { ...pending[0], choiceKey: "class-option", kind: "single-select", sourceConceptKey: "class.b" };
    const classEditor = draw([classChoice], guidedBuilder, false, "edit", "class:class-b", multiclass);
    assert.equal(byAttribute(classEditor, "data-rule-choice-key", classChoice.choiceKey).length, 1);
    assert.equal(byAttribute(byAttribute(classEditor, "data-character-editor-navigation", "class")[0],
        "data-editor-notification-count", "1").length, 1);
    assert.equal(byAttribute(byAttribute(classEditor, "data-character-editor-navigation", "class:class-b")[0],
        "data-editor-notification-count", "1").length, 1);
    assert.equal(byAttribute(classEditor, "data-character-editor-section", "class:class-a").length, 0);
    const refreshing = draw(choices, guidedBuilder, false, "edit", "skills", null, true);
    const retainedPage = byAttribute(refreshing, "data-character-editor-section", "skills")[0];
    assert.equal(retainedPage.getAttribute("aria-busy"), "true");
    assert.equal(retainedPage.getAttribute("inert"), "");
    assert.match(visibleText(refreshing), /Refreshing character choices/);
    assert.equal(byAttribute(retainedPage, "data-rule-choice-key", pending[0].choiceKey).length, 1);
    assert.equal(byAttribute(editor, "data-editor-choice-notification", completed.choiceKey).length, 0);
    assert.equal(byAttribute(editor, "data-editor-choice-notification", unavailable.choiceKey).length, 0);
    assert.equal(byAttribute(editor, "data-editor-choice-notification", exhausted.choiceKey).length, 0);
    assert.equal(byAttribute(editor, "data-rule-choice-key", pending[0].choiceKey).length, 1);
    assert.match(visibleText(byAttribute(editor, "data-rule-choice-key", exhausted.choiceKey)[0]), /No unused options/);
    assert.equal(byAttribute(editor, "data-rule-choice-key", equipment.choiceKey).length, 0);
    const editorReplacement = byAttribute(skills, "data-rule-choice-key", pending[1].choiceKey)[0];
    byTag(editorReplacement, "select")[0].value = "option-a";
    byTag(editorReplacement, "button").find(button => button.textContent === "Choose").dispatchEvent({ type: "click" });
    assert.deepEqual(saved, [pending[1].choiceKey, "option-a"]);
    assert.equal(byClass(draw([completed]), "dd-editor-notification").length, 0);
    assert.equal(byClass(draw(choices, guidedBuilder, true), "dd-editor-notification").length, 0);

    const review = draw(choices, { ...guidedBuilder, open: true, activeSection: "review" });
    assert.match(visibleText(review), /Outstanding Character Selections/);
    for (const choice of choices)
        assert.equal(byAttribute(review, "data-rule-choice-key", choice.choiceKey).length, 1);
    const replacement = byAttribute(review, "data-rule-choice-key", pending[1].choiceKey)[0];
    byTag(replacement, "select")[0].value = "option-a";
    byTag(replacement, "button").find(button => button.textContent === "Choose").dispatchEvent({ type: "click" });
    assert.deepEqual(saved, [pending[1].choiceKey, "option-a"]);
    const one = byAttribute(draw(pending.slice(0, 1)), "data-sheet-mode-control", "edit")[0];
    assert.equal(byAttribute(one, "data-editor-notification-count", "1").length, 1);
});

test("Guided Setup renders Rules Core choices and delegates the selected value without interpreting it", () => {
    let saved = null;
    const choiceHandlers = {
        ...handlers,
        rules: {
            ...handlers.rules,
            setChoice(choiceKey, value) { saved = [choiceKey, value]; }
        }
    };
    const configuredBuilder = {
        ...builder,
        status: "ready",
        build: {
            characterId,
            builderStatus: "BuildInProgress",
            readOnly: false,
            foundationalSelections: [],
            baseAbilityScoreInputs: [],
            progressionEntries: []
        }
    };
    const openGuided = { open: true, activeSection: "review", returnSheetMode: "view" };
    const rendered = renderCharacterWorkspace(
        character,
        configuredBuilder,
        routine([], {}, false),
        "actions",
        false,
        "view",
        openGuided,
        null,
        {
            ruleChoices: [{
                choiceKey: "spellcasting.resource-system",
                groupKey: "spellcasting",
                displayName: "Spellcasting Resource System",
                kind: "single-select",
                state: "choice-required",
                options: [
                    { value: "spell-slots", displayName: "Spell Slots" },
                    { value: "spell-points", displayName: "Spell Points" }
                ]
            }],
            projectionConflicts: [{
                conflictKey: "conflict.fixture",
                kind: "fixture",
                message: "Choose one resource system.",
                relatedMechanicKeys: [],
                relatedConceptKeys: []
            }]
        },
        choiceHandlers
    );

    const choice = byAttribute(rendered, "data-rule-choice-key", "spellcasting.resource-system")[0];
    assert.ok(choice);
    assert.match(visibleText(choice), /Spellcasting Resource System/);
    assert.match(visibleText(choice), /Spell Slots/);
    assert.match(visibleText(choice), /Spell Points/);
    assert.equal(byAttribute(rendered, "data-rule-conflict-key", "conflict.fixture").length, 1);

    const select = byTag(choice, "select")[0];
    select.value = "spell-points";
    const choose = byTag(choice, "button").find(button => button.textContent === "Choose");
    assert.ok(choose);
    choose.dispatchEvent({ type: "click" });
    assert.deepEqual(saved, ["spellcasting.resource-system", "spell-points"]);
});

test("production consumes backend advancement and mechanics projections instead of hard-coded nulls", async () => {
    const source = await readFile(new URL("../src/app.ts", import.meta.url), "utf8");
    assert.match(source, /state\.presentation\.status === "ready" \? state\.presentation\.advancement : null/);
    assert.match(source, /state\.presentation\.status === "ready" \? state\.presentation\.mechanics : null/);
    assert.doesNotMatch(source, /state\.guidedBuilder,\s*null,\s*null,\s*\{/s);
});

test("production refreshes presentation after structural, Ability, Feat, and Inventory mutations", async () => {
    const sources = await Promise.all([
        "../src/core/application/presentation-workflow.ts",
        "../src/features/inventory/inventory-workflow.ts",
        "../src/features/features/feat-workflow.ts",
        "../src/features/advancement/advancement-workflow.ts",
        "../src/features/abilities/ability-workflow.ts"
    ].map(path => readFile(new URL(path, import.meta.url), "utf8")));
    const [presentation, inventory, feats, advancement, abilities] = sources;
    assert.match(presentation, /loadCharacterPresentation/);
    assert.match(inventory, /async add[\s\S]*presentation\.load\(characterId\)/);
    assert.match(inventory, /async remove[\s\S]*presentation\.load\(characterId\)/);
    assert.match(feats, /async function mutate[\s\S]*presentation\.load\(characterId\)/);
    assert.match(advancement, /async function mutate[\s\S]*presentation\.load\(characterId\)/);
    assert.match(abilities, /async function persist[\s\S]*presentation\.load\(characterId\)/);
    assert.doesNotMatch(sources.join("\n"), /calculateAbilityModifier|score\s*-\s*10/i);
});

test("generalized presentation contains no source-specific Loot Tavern formula or prose", async () => {
    const sources = await Promise.all([
        "character-mechanics.ts", "mechanics-components.ts", "procedure-components.ts",
        "source-attribution.ts", "sheet.ts"
    ].map(name => readFile(new URL(`../src/ui/${name}`, import.meta.url), "utf8")));
    assert.doesNotMatch(sources.join("\n"), /Loot Tavern|Harvest Assessment|Carving/i);
});

test("generalized mechanics styles use host semantic tokens and include mobile layout rules", async () => {
    const css = (await Promise.all([
    "../src/styles/foundation.css",
    "../src/styles/builder.css",
    "../src/styles/advancement.css",
    "../src/styles/mechanics.css",
    "../src/styles/abilities.css",
    "../src/styles/supplemental.css"
].map(path => readFile(new URL(path, import.meta.url), "utf8")))).join("\n");
    assert.match(css, /\.dd-mechanic-value/);
    assert.match(css, /\.dd-source-attribution/);
    assert.match(css, /\.dd-procedure-card/);
    assert.match(css, /\.dd-crafting-card/);
    assert.match(css, /\.dd-spellcasting-profile/);
    assert.match(css, /@media \(max-width: 720px\)[\s\S]*\.dd-action-list/s);
    const marker = "/* Generalized Character mechanics presentation */";
    const start = css.indexOf(marker);
    assert.notEqual(start, -1);
    const mechanicsCss = css.slice(start);
    assert.match(mechanicsCss, /var\(--dd-sheet-/);
    assert.doesNotMatch(mechanicsCss, /#[0-9a-f]{3,8}\b|rgba?\s*\(|hsla?\s*\(/i);
});


test("effective Ability projection is separate from Character-owned base Ability input", () => {
    const configuredBuilder = {
        ...builder,
        status: "ready",
        build: {
            characterId,
            builderStatus: "BuildInProgress",
            readOnly: false,
            foundationalSelections: [],
            baseAbilityScoreInputs: [{ abilityKey: "strength", score: 12 }],
            progressionEntries: []
        }
    };
    const mechanics = {
        abilityValues: [{
            key: "strength",
            label: "Strength",
            effectiveValue: 18,
            formattedValue: "18",
            relatedValues: [{ key: "modifier", label: "Modifier", effectiveValue: 4, formattedValue: "+4" }],
            breakdown: [{ key: "enhancement", label: "Enhancement", effectiveValue: 6, formattedValue: "+6" }],
            sourceAttributions: [{ key: "module", label: "Rules module" }]
        }]
    };
    const rendered = renderCharacterWorkspace(
        character,
        configuredBuilder,
        routine([], {}, false),
        "actions",
        false,
        "edit",
        guidedBuilder,
        null,
        mechanics,
        { ...handlers, editorSection: "abilities" }
    );
    const strength = byAttribute(byAttribute(rendered, "data-character-editor-section", "abilities")[0],
        "data-ability-key", "strength")[0];
    assert.equal(strength.getAttribute("data-effective-ability-state"), "resolved");
    assert.match(visibleText(strength), /18/);
    assert.match(visibleText(strength), /Base input: 12/);
    assert.match(visibleText(strength), /Modifier \+4/);
    const modifier = byAttribute(strength, "data-ability-modifier", "strength");
    assert.equal(modifier.length, 1);
    assert.match(visibleText(modifier[0]), /Modifier \+4/);
    assert.match(visibleText(strength), /Enhancement \+6/);
    assert.match(visibleText(strength), /Rules module/);

    const editor = byTag(strength, "input")[0];
    assert.ok(editor);
    assert.equal(editor.value, "12");
    assert.notEqual(editor.value, "18");
});

test("absent effective Ability mechanics preserve base input and honest modifier unavailability", () => {
    const configuredBuilder = {
        ...builder,
        status: "ready",
        build: {
            characterId,
            builderStatus: "BuildInProgress",
            readOnly: false,
            foundationalSelections: [],
            baseAbilityScoreInputs: [{ abilityKey: "strength", score: 12 }],
            progressionEntries: []
        }
    };
    const rendered = renderCharacterWorkspace(
        character,
        configuredBuilder,
        routine([], {}, false),
        "actions",
        false,
        "view",
        guidedBuilder,
        null,
        { abilityValues: [] },
        handlers
    );
    const strength = byAttribute(rendered, "data-ability-key", "strength")[0];
    assert.equal(strength.getAttribute("data-effective-ability-state"), "unavailable");
    assert.match(visibleText(strength), /12/);
    assert.match(visibleText(strength), /Base Score/);
    assert.match(visibleText(strength), /Modifier -/);
    const modifier = byAttribute(strength, "data-ability-modifier", "strength");
    assert.equal(modifier.length, 1);
    assert.match(visibleText(modifier[0]), /Modifier -/);
});

test("backend-supplied Ability values outside the six structural keys use the generic fallback presentation", () => {
    const rendered = render("actions", {
        abilityValues: [mechanical("honor", "Honor", "14", {
            relatedValues: [{ key: "modifier", label: "Modifier", effectiveValue: 2, formattedValue: "+2" }]
        })]
    });
    const extra = byAttribute(rendered, "data-additional-ability-key", "honor")[0];
    assert.ok(extra);
    assert.match(visibleText(extra), /Honor/);
    assert.match(visibleText(extra), /14/);
    assert.match(visibleText(extra), /Modifier/);
});

test("top-level Character mechanics attribution renders once as a projection-wide rules-module surface", () => {
    const rendered = render("actions", {
        sourceAttributions: [{
            key: "module",
            label: "External rules module",
            detail: "Applies across several Character mechanics",
            officialUrl: "https://example.test/module"
        }]
    });
    const surfaces = byClass(rendered, "dd-character-mechanics-sources");
    assert.equal(surfaces.length, 1);
    assert.match(visibleText(surfaces[0]), /Rules modules/);
    assert.match(visibleText(surfaces[0]), /Sources \(1\)/);
    assert.match(visibleText(surfaces[0]), /External rules module/);
    assert.equal(byTag(surfaces[0], "details").length, 1);
    assert.equal(byTag(surfaces[0], "a").length, 1);
});

test("production Ability presentation contains no D&D Ability modifier formula", async () => {
    const sources = await Promise.all([
        "sheet.ts",
        "character-mechanics.ts",
        "mechanics-components.ts"
    ].map(name => readFile(new URL(`../src/ui/${name}`, import.meta.url), "utf8")));
    const production = sources.join("\n");
    assert.doesNotMatch(production, /score\s*-\s*10|Math\.floor\s*\([^\n]*-\s*10|calculateAbilityModifier/i);
});

test("legacy combat placeholder renderer is removed in favor of generalized mechanic cards", async () => {
    const source = await readFile(new URL("../src/ui/sheet.ts", import.meta.url), "utf8");
    const coreStatsSource = await readFile(new URL("../src/ui/core-stats.ts", import.meta.url), "utf8");
    assert.doesNotMatch(source, /function renderCombatSummary\s*\(/);
    assert.doesNotMatch(source, /renderDefenseMechanicsCard\(mechanics\)/);
    assert.doesNotMatch(source, /renderCombatFundamentalsCard\(mechanics\)/);
    assert.match(source, /renderCombatSummaryBand\(/);
    assert.match(coreStatsSource, /renderHealthQuickCard\(mechanics, healthControl\)/);
    assert.doesNotMatch(source, /renderSavingThrowsCard\(mechanics\?\.savingThrows\)/);
    assert.match(source, /renderSavingThrowsCard\(detachedSavingThrows, true\)/);
});


test("backend-supplied Proficiency Bonus is promoted into the top stat strip without duplication", () => {
    const rendered = render("actions", {
        combatFundamentals: [mechanical("proficiency-bonus", "Proficiency Bonus", "+3")],
        training: [mechanical("proficiency.bonus", "Proficiency Bonus", "+3"),
            mechanical("training.armor.light", "Light Armor", "Proficient")]
    });
    const resolved = byAttribute(rendered, "data-mechanic-key", "proficiency-bonus");
    const card = byClass(rendered, "dd-stat--proficiency")[0];
    assert.equal(resolved.length, 0);
    assert.equal(byAttribute(rendered, "data-mechanic-key", "proficiency.bonus").length, 1);
    assert.equal(byAttribute(rendered, "data-mechanic-key", "training.armor.light").length, 1);
    assert.ok(card);
    assert.equal(walk(card).includes(byAttribute(rendered, "data-mechanic-key", "proficiency.bonus")[0]), true);
    assert.match(visibleText(card), /Proficiency Bonus/);
    assert.match(visibleText(card), /\+3/);
    assert.equal(byAttribute(rendered, "data-unimplemented-mechanic", "proficiency").length, 0);
    assert.doesNotMatch(visibleText(rendered), /Proficiency Bonus\s+Not (?:configured|yet configured)/i);
});

test("missing Proficiency Bonus keeps the reference slot but does not invent a numeric value", () => {
    const rendered = render("actions", { combatFundamentals: [] });
    const card = byClass(rendered, "dd-stat--proficiency")[0];
    assert.ok(card);
    assert.match(visibleText(card), /Proficiency Bonus/);
    assert.match(visibleText(card), /-/);
    assert.equal(card.getAttribute("data-proficiency-bonus-state"), "unavailable");
    assert.equal(byAttribute(rendered, "data-unimplemented-mechanic", "proficiency").length, 0);
});


test("workspace renders specialized, composite, independent, and unconfigured competencies from backend data", () => {
    const mechanics = {
        competencies: {
            entries: [
                mechanical("skill.stealth", "Stealth", "-", { kind: "skill" }),
                mechanical("skill.hide", "Hide", "-", { kind: "skill", governingAbility: "dexterity" }),
                mechanical("skill.move-silently", "Move Silently", "-", { kind: "skill" }),
                mechanical("skill.craft", "Craft", "-", {
                    kind: "skill",
                    family: "Craft",
                    isFamily: true
                }),
                mechanical("skill.craft-alchemy", "Craft (Alchemy)", "-", {
                    kind: "specialized-skill",
                    family: "Craft",
                    specialty: "alchemy",
                    supportsRanks: true,
                    supportsClassSkillState: true,
                    supportsTrainingState: true,
                    trainedOnly: true,
                    armorCheckPenalty: { applies: false }
                }),
                mechanical("skill.perception", "Perception", "-", { kind: "skill" }),
                mechanical("skill.listen", "Listen", "-", { kind: "skill" }),
                mechanical("skill.spot", "Spot", "-", { kind: "skill" })
            ],
            relationships: [{
                parentKey: "skill.stealth",
                componentKeys: ["skill.hide", "skill.move-silently"]
            }]
        }
    };

    const rendered = render("actions", mechanics);
    assert.equal(byAttribute(rendered, "data-skill-id", "skill.stealth")[0].getAttribute("data-skill-role"), "parent");
    assert.equal(byAttribute(rendered, "data-skill-id", "skill.hide")[0].getAttribute("data-skill-role"), "component");
    assert.equal(byAttribute(rendered, "data-skill-id", "skill.move-silently")[0].getAttribute("data-skill-role"), "component");

    const family = byAttribute(rendered, "data-skill-family", "skill.craft")[0];
    const specialtyRow = byAttribute(rendered, "data-skill-id", "skill.craft-alchemy")[0];
    const specialty = byAttribute(rendered, "data-skill-disclosure", "skill.craft-alchemy")[0];
    assert.ok(family);
    assert.ok(specialty);
    assert.match(visibleText(family), /Craft/);
    assert.match(visibleText(specialtyRow), /Craft \(Alchemy\)/);
    assert.doesNotMatch(visibleText(specialty), /Family\s+Craft/);
    assert.doesNotMatch(visibleText(specialty), /Specialty\s+alchemy/);
    assert.match(visibleText(specialty), /Ranks\s+-/);
    assert.match(visibleText(specialty), /Training\s+-/);
    assert.match(visibleText(specialty), /Class skill\s+-/);
    assert.doesNotMatch(visibleText(specialty), /\b0\b/);

    for (const key of ["skill.perception", "skill.listen", "skill.spot"]) {
        assert.equal(byAttribute(rendered, "data-skill-id", key)[0].getAttribute("data-skill-role"), "standalone");
    }
});

test("workspace renders backend-supplied 3.x saving throws, defenses, combat, and nonlethal state without formulas", () => {
    const mechanics = {
        savingThrows: [
            mechanical("save.fortitude", "Fortitude Save", "+7"),
            mechanical("save.reflex", "Reflex Save", "+5"),
            mechanical("save.will", "Will Save", "+6")
        ],
        defenses: {
            primaryKey: "defense.ac",
            values: [
                mechanical("defense.ac.touch", "Touch Armor Class", "13"),
                mechanical("defense.ac.flat-footed", "Flat-Footed Armor Class", "17"),
                mechanical("defense.spell-resistance", "Spell Resistance", "18"),
                mechanical("defense.damage-reduction", "Damage Reduction", "5/magic")
            ]
        },
        combatFundamentals: [
            mechanical("combat.initiative", "Initiative", "+4"),
            mechanical("combat.base-attack-bonus", "Base Attack Bonus", "+6/+1"),
            mechanical("combat.grapple", "Grapple", "+9")
        ],
        healthTracks: [{
            key: "resource.nonlethal-damage",
            label: "Nonlethal Damage",
            role: "nonlethal-damage",
            current: 4
        }]
    };

    const rendered = render("actions", mechanics);
    for (const key of [
        "save.fortitude",
        "save.reflex",
        "save.will",
        "defense.ac.touch",
        "defense.ac.flat-footed",
        "defense.spell-resistance",
        "defense.damage-reduction",
        "combat.initiative",
        "combat.base-attack-bonus",
        "combat.grapple"
    ]) {
        assert.equal(byAttribute(rendered, "data-mechanic-key", key).length, 1, key);
    }
    const nonlethal = byAttribute(rendered, "data-health-quick-field", "nonlethal");
    assert.equal(nonlethal.length, 1);
    assert.match(visibleText(nonlethal[0]), /Nonlethal Damage/);
    assert.match(visibleText(nonlethal[0]), /4/);
    const initiative = byAttribute(rendered, "data-mechanic-key", "combat.initiative")[0];
    assert.ok(initiative);
    assert.ok(byClass(rendered, "dd-stat--initiative").some(node => walk(node).includes(initiative)));
    assert.match(visibleText(rendered), /Touch AC/);
    assert.match(visibleText(rendered), /Base Attack Bonus/);
    assert.match(visibleText(rendered), /Grapple/);
    assert.match(visibleText(rendered), /Damage Reduction/);
    assert.match(visibleText(rendered), /Spell Resistance/);
    assert.match(visibleText(rendered), /Nonlethal Damage/);

    const defensesCard = byClass(rendered, "dd-combat-band__defenses")[0];
    assert.ok(defensesCard);
    assert.match(visibleText(defensesCard), /Resistances/);
    assert.match(visibleText(defensesCard), /Immunities/);
    assert.match(visibleText(defensesCard), /Vulnerabilities/);
    assert.match(visibleText(defensesCard), /Damage Reduction/);
    assert.match(visibleText(defensesCard), /Spell Resistance/);

    const initiativeCard = byClass(rendered, "dd-combat-band__initiative")[0];
    assert.match(visibleText(initiativeCard), /Base Attack Bonus/);
    assert.match(visibleText(initiativeCard), /Grapple/);
    assert.equal(byClass(rendered, "dd-defense-card").length, 0);
    assert.equal(byClass(rendered, "dd-combat-fundamentals-card").length, 0);
});


test("Inventory currency stays denomination-agnostic and rejects unsafe browser integers", () => {
    const calls = [];
    const currentRoutine = routine([], {}, false);
    currentRoutine.state.currencyBalances = [{
        id: "33333333-3333-3333-3333-333333333333",
        currencyKey: "campaign-scrip",
        amount: -7,
        createdAt: "now",
        updatedAt: "now"
    }];

    const rendered = renderCharacterWorkspace(
        character,
        builder,
        currentRoutine,
        "inventory",
        false,
        "view",
        guidedBuilder,
        null,
        null,
        {
            ...handlers,
            routine: {
                ...handlers.routine,
                setCurrencyBalance(key, amount) { calls.push(["set", key, amount]); },
                removeCurrencyBalance(key) { calls.push(["remove", key]); }
            }
        }
    );

    const section = byClass(rendered, "dd-inventory-currency")[0];
    assert.ok(section);
    assert.match(visibleText(section), /campaign-scrip\s+-7/);
    assert.doesNotMatch(visibleText(section), /Copper|Silver|Electrum|Gold|Platinum/);

    const existing = byAttribute(section, "data-currency-key", "campaign-scrip")[0];
    const existingInput = byTag(existing, "input")[0];
    const existingButtons = byTag(existing, "button");
    existingInput.value = "42";
    existingButtons.find(button => button.textContent === "Save").dispatchEvent({ type: "click" });
    existingButtons.find(button => button.textContent === "Remove").dispatchEvent({ type: "click" });

    const form = byTag(section, "form")[0];
    const inputs = byTag(form, "input");
    inputs[0].value = "gp";
    inputs[1].value = String(Number.MAX_SAFE_INTEGER + 1);
    form.dispatchEvent({ type: "submit", preventDefault() {} });
    assert.deepEqual(calls, [
        ["set", "campaign-scrip", 42],
        ["remove", "campaign-scrip"]
    ]);

    inputs[0].value = "campaign-scrip";
    inputs[1].value = "-125";
    form.dispatchEvent({ type: "submit", preventDefault() {} });
    assert.deepEqual(calls.at(-1), ["set", "campaign-scrip", -125]);

    const readonly = renderCharacterWorkspace(
        character,
        builder,
        currentRoutine,
        "inventory",
        true,
        "view",
        guidedBuilder,
        null,
        null,
        handlers
    );
    const readonlySection = byClass(readonly, "dd-inventory-currency")[0];
    assert.match(visibleText(readonlySection), /campaign-scrip\s+-7/);
    assert.equal(byTag(readonlySection, "form").length, 0);
});

test("current HP can be initialized from an unset value using an actual click event", () => {
    const saved = [];
    const rendered = renderCharacterWorkspace(character, builder, routine([], {}, false, null),
        "actions", false, "view", guidedBuilder, null, { healthTracks: [{ key: "hp", label: "Hit Points", role: "hit-points", maximum: 15 }] },
        { ...handlers, routine: { setCurrentHitPoints(value) { saved.push(value); } } });
    const setter = byAttribute(rendered, "data-health-direct-setter", "true")[0];
    const input = byTag(setter, "input")[0];
    input.value = "15";
    byAttribute(setter, "data-health-action", "set-current")[0].dispatchEvent({ type: "click" });
    assert.deepEqual(saved, [15]);
});

test("Harvesting totals reach the workflow on input before another control rerenders", async () => {
    const { createInitialHarvestingCraftingState } = await import("../.test-dist/app-state.js");
    const { renderHarvestingCraftingWorkspace } = await import("../.test-dist/features/harvesting/harvesting-workspace.js");
    let state = { ...createInitialHarvestingCraftingState(), catalogStatus: "ready",
        catalog: { procedure: { helpers: { maximumByCreatureSize: { Medium: 2 } } }, source: { workDisplayName: "Fixture" }, creatureTypes: [{ key: "beast", displayName: "Beast" }] },
        tableStatus: "ready", table: { source: {}, creatureSize: null, components: [
            { key: "antenna", displayName: "Antenna", componentDc: 5, quantity: null }
        ], skillDisplayName: "Survival" },
        creatureType: "beast", tableRequest: { creatureType: "beast" },
        harvestOrder: ["antenna"] };
    const workflow = { close() {}, setMode() {}, setSourceKind() {}, setCreatureSize(value) { state.creatureSize = value; },
        setAssessmentResult(value) { state.assessmentResult = value; },
        setCarvingResult(value) { state.carvingResult = value; },
        async editHarvestComponent(key, componentDc, quantity) {
            state.table = { ...state.table, components: state.table.components.map(component =>
                component.key === key ? { ...component, componentDc, quantity } : component) };
        } };
    const rendered = renderHarvestingCraftingWorkspace(character, state, workflow, false);
    const labels = byTag(rendered, "label");
    for (const name of ["Assessment result", "Carving result"]) {
        const label = labels.find(node => node.children.some(child => child.textContent === name));
        const input = byTag(label, "input")[0];
        input.value = "10";
        input.dispatchEvent({ type: "input" });
    }
    const quantity = labels.find(node => node.children.some(child => child.textContent === "Quantity"));
    byTag(quantity, "input")[0].value = "1";
    byTag(quantity, "input")[0].dispatchEvent({ type: "input" });
    workflow.setCreatureSize("Medium");
    assert.equal(state.table.components[0].quantity, 1);
    assert.equal(state.assessmentResult, 10);
    assert.equal(state.carvingResult, 10);
    const refreshed = renderHarvestingCraftingWorkspace(character, state, workflow, false);
    const totals = byTag(refreshed, "label").filter(node => node.children.some(child =>
        child.textContent === "Assessment result" || child.textContent === "Carving result"));
    assert.deepEqual(totals.map(label => byTag(label, "input")[0].value), ["10", "10"]);
    const refreshedQuantity = byTag(refreshed, "label")
        .find(node => node.children.some(child => child.textContent === "Quantity"));
    assert.equal(byTag(refreshedQuantity, "input")[0].value, "1");
});

test("Manufacturing text, time and entered roll survive input-only edits", async () => {
    const { createInitialHarvestingCraftingState } = await import("../.test-dist/app-state.js");
    const { renderHarvestingCraftingWorkspace } = await import("../.test-dist/features/harvesting/harvesting-workspace.js");
    const state = { ...createInitialHarvestingCraftingState(), mode: "crafting",
        craftingRequiresManufacturing: true, craftingRequiresEnchanting: false,
        craftingProcedure: "manufacturing", craftingCompetencyMode: "manual",
        craftingManufacturingAbilityMode: "manual" };
    const workflow = {
        close() {}, setMode() {}, setCraftingManualName(value) { state.craftingManualName = value; },
        setCraftingManufacturingRequiredHours(value) { state.craftingManufacturingRequiredHours = value; },
        setCraftingManufacturingCompletedHours(value) { state.craftingManufacturingCompletedHours = value; },
        setCraftingSelectedRoll(value) { state.craftingSelectedRoll = value; }
    };
    const rendered = renderHarvestingCraftingWorkspace(character, state, workflow, false);
    for (const [name, value] of [["Tool or skill", "Blacksmithing"],
        ["Manufacturing time required (hours)", "2.5"],
        ["Manufacturing time completed (hours)", "2.5"], ["d20 result", "13"]]) {
        const label = byTag(rendered, "label").find(node =>
            node.children.some(child => child.textContent === name));
        const input = byTag(label, "input")[0];
        input.value = value;
        input.dispatchEvent({ type: "input" });
    }
    assert.equal(state.craftingManualName, "Blacksmithing");
    assert.equal(state.craftingManufacturingRequiredHours, 2.5);
    assert.equal(state.craftingManufacturingCompletedHours, 2.5);
    assert.equal(state.craftingSelectedRoll, 13);
    assert.equal(byTag(rendered, "button").find(button =>
        button.textContent === "Use Entered Roll").disabled, false);
});

test("ordinary checks only use resolved numeric modifiers and exclude Competencies and families", () => {
    const targets = ordinaryCheckTargets({
        abilityValues: [
            { key: "strength", label: "Strength", effectiveValue: 18,
                relatedValues: [{ key: "modifier", label: "Modifier", effectiveValue: 4 }] },
            { key: "dexterity", label: "Dexterity", effectiveValue: 16 }
        ],
        savingThrows: [{ key: "save.will", label: "Will Save", effectiveValue: -1 }],
        combatFundamentals: [{ key: "initiative", label: "Initiative", effectiveValue: 3 }],
        competencies: { entries: [
            { key: "skill.athletics", label: "Athletics", effectiveValue: 5 },
            { key: "skill.craft", label: "Craft", effectiveValue: 5, isFamily: true },
            { key: "skill.stealth", label: "Stealth", effectiveValue: "—" },
            { key: "competency.cooking", label: "Cooking", effectiveValue: 3,
                levelName: "Expert", activityCheckModifier: 5, activityCheckAbility: "wisdom" }
        ] }
    });
    assert.deepEqual(targets.map(x => [x.key, x.modifier]), [
        ["ability:strength", 4], ["save:save.will", -1], ["initiative", 3], ["training:skill.athletics", 5]
    ]);
    assert.deepEqual(ordinaryCheckTargets(null), []);
    assert.deepEqual(taskCheckEntries(null), []);
    assert.equal(ordinaryCheckTargets({
        combatFundamentals: [{ key: "initiative", label: "Initiative", effectiveValue: 0 }]
    })[0].modifier, 0);
});

test("contextual Skill task checks use a transient native modifier and exclude Competencies and composite parents", async () => {
    const calls = [];
    const mechanics = {
        competencies: { entries: [
            { key: "skill.stealth", label: "Stealth", effectiveValue: 4, childCompetencyKeys: ["skill.hide", "skill.move-silently"] },
            { key: "skill.hide", label: "Hide", effectiveValue: 4, governingAbility: "dexterity" },
            { key: "skill.move-silently", label: "Move Silently", effectiveValue: "—" },
            { key: "competency.cooking", label: "Cooking", effectiveValue: 0, associatedAbilities: ["constitution"] }
        ], relationships: [{ parentKey: "skill.stealth", componentKeys: ["skill.hide", "skill.move-silently"] }] }
    };
    const entries = taskCheckEntries(mechanics);
    assert.deepEqual(entries.map(entry => entry.key), ["skill.hide", "skill.move-silently"]);
    const panel = renderContextualCheck(undefined, entries[1], async () => "normal", async (key, ability) => {
        calls.push([key, ability]);
        return { key: "training:" + key, label: "Move Silently", modifier: 3, appliesTo: "ability-check", ability };
    });
    const ability = byAttribute(panel, "aria-label", "Task ability")[0];
    assert.equal(ability.value, "");
    assert.equal(byTag(panel, "select").length, 1);
    const roll = byAttribute(panel, "data-check-roll-mode", "automatic")[0];
    roll.dispatchEvent({ type: "click" });
    assert.equal(calls.length, 0);
    ability.value = "wisdom";
    roll.dispatchEvent({ type: "click" });
    await new Promise(resolve => setImmediate(resolve));
    assert.deepEqual(calls, [["skill.move-silently", "wisdom"]]);
    assert.match(byAttribute(panel, "data-ordinary-check-result", "true")[0].textContent, /Move Silently:.*\+ 3 =/);
    const skill = renderContextualCheck(ordinaryCheckTargets(mechanics).find(x => x.key === "training:skill.hide"),
        entries[0], async () => "normal", async () => { throw new Error("default should use projected modifier"); });
    byAttribute(skill, "data-check-roll-mode", "automatic")[0].dispatchEvent({ type: "click" });
    await new Promise(resolve => setImmediate(resolve));
    assert.match(byAttribute(skill, "data-ordinary-check-result", "true")[0].textContent, /Hide:.*\+ 4 =/);
});

test("ordinary roll uses native condition selection and does not invent missing modifiers", async () => {
    const calls = [];
    const [target] = ordinaryCheckTargets({
        savingThrows: [{ key: "save.dexterity", label: "Dexterity Save", effectiveValue: 3, governingAbility: "dexterity" }]
    });
    const panel = renderContextualCheck(target, undefined,
        async (entry, visible) => { calls.push([entry.key, visible]); return "disadvantage"; });
    assert.equal(byTag(panel, "select").length, 0);
    assert.equal(byAttribute(panel, "data-check-roll-mode", "take-10").length, 0);
    assert.equal(byAttribute(panel, "data-check-roll-mode", "take-20").length, 0);
    assert.equal(byAttribute(panel, "data-check-roll-mode", "emphasis").length, 1);
    const roll = byAttribute(panel, "data-check-roll-mode", "automatic")[0];
    roll.dispatchEvent({ type: "click" });
    await new Promise(resolve => setImmediate(resolve));
    assert.deepEqual(calls, [["save:save.dexterity", undefined]]);
    const result = byAttribute(panel, "data-ordinary-check-result", "true")[0];
    const match = result.textContent.match(/Dexterity Save: Disadvantage \[(\d+), (\d+)\] → (\d+)(?: · selection tie)? \+ 3 = (\d+)/);
    assert.ok(match, result.textContent);
    assert.equal(Number(match[3]), Math.min(Number(match[1]), Number(match[2])));
    assert.equal(Number(match[4]), Number(match[3]) + 3);
    byAttribute(panel, "data-check-roll-mode", "normal")[0].dispatchEvent({ type: "click" });
    await new Promise(resolve => setImmediate(resolve));
    assert.equal(calls.length, 1);
    assert.match(result.textContent, /player-declared roll mode/);
});

test("armor roll restrictions apply to affected Skills and preserve mixed composites for contextual resolution", () => {
    const skills = { entries: [
        { key: "skill.stealth", label: "Stealth", effectiveValue: 2, childCompetencyKeys: ["skill.hide", "skill.move-silently"] },
        { key: "skill.hide", label: "Hide", effectiveValue: 4 },
        { key: "skill.move-silently", label: "Move Silently", effectiveValue: 1 }
    ] };
    const affectedSkills = ["skill.move-silently"];
    const confirmed = ordinaryCheckTargets({ competencies: skills,
        armorRolls: { trainingResolved: true, attackAdjustment: -3, affectedSkills } });
    assert.match(confirmed[0].armorRollBlock, /Select the Skill/);
    assert.equal(confirmed[1].armorDisadvantage, undefined);
    assert.equal(confirmed[2].armorDisadvantage, true);
    assert.equal(confirmed[2].modifier, 1);
    const incomplete = ordinaryCheckTargets({ competencies: skills,
        armorRolls: { trainingResolved: false, affectedSkills } });
    assert.match(incomplete[2].armorRollBlock, /Armor training is unresolved/);
    assert.equal(incomplete[1].armorRollBlock, undefined);
});


test("Native configuration obligations count categories, not individual points", async () => {
    const { buildEditorNavigation, editorPendingCount, editorPagePendingCount } =
        await import("../.test-dist/ui/character-editor-model.js");
    const advancement = { occurrences: [{ occurrenceId: "warlock-one", conceptKey: "class.warlock",
        kind: "class", displayName: "Warlock" }, { occurrenceId: "fighter-one", conceptKey: "class.fighter",
        kind: "class", displayName: "Fighter" }, { occurrenceId: "bard-one", conceptKey: "class.bard",
        kind: "class", displayName: "Bard" }] };
    const mechanics = { nativeClassConfiguration: { status: "incomplete", issues: [],
        requirements: ["advancement.class.warlock.patron", "advancement.class.warlock.pact",
            "advancement.class.warlock.invocations:4", "advancement.class.warlock.invocations:4",
            "advancement.class.fighter.subclass", "advancement.class.bard.artistic-expression"] } };
    const pages = buildEditorNavigation(builder, advancement, mechanics);
    assert.equal(editorPendingCount(pages, mechanics), 5);
    const warlock = pages.find(page => page.id === "class:warlock-one");
    assert.equal(editorPagePendingCount(warlock, new Set()), 3);
    assert.equal(warlock.classRequirements.find(value => value.key === "warlock.invocations").detail,
        "4 remaining");
    assert.equal(pages.find(page => page.id === "class:fighter-one").classRequirements.length, 1);
    assert.equal(pages.find(page => page.id === "class:bard-one").classRequirements[0].label, "Artistic Expression");
    for (const status of ["resolved", "unavailable", "invalid"]) {
        const next = { nativeClassConfiguration: { ...mechanics.nativeClassConfiguration, status } };
        assert.equal(editorPendingCount(buildEditorNavigation(builder, advancement, next), next), 0);
    }
});


test("compact inventory groups occurrences, filters known equipment, and preserves occurrence state on quick equip", () => {
    const occurrence = (id, name, extra = {}) => ({
        id, ruleConceptKey: null, customName: name, quantity: 1, isCarried: true,
        isEquipped: false, isAttuned: false, containerOccurrenceId: null, ...extra
    });
    const items = [
        occurrence("armor", "Armor", { ruleConceptKey: "baseitem.chain-mail", customName: null,
            armorManufacturedSizeIndex: 0 }),
        occurrence("unfitted", "Unfitted armor", { ruleConceptKey: "baseitem.leather-armor", customName: null }),
        occurrence("stack", "Stack of swords", { quantity: 2 }),
        occurrence("bag", "Bag"),
        occurrence("rope", "Rope", { containerOccurrenceId: "bag" }),
        occurrence("gem", "Gem", { isAttuned: true }),
        occurrence("stored", "Stored", { isCarried: false })
    ];
    const saved = [];
    const data = { characterMetadata: [{ key: "origin.base-size", label: "Base Size", effectiveValue: "medium" }],
        inventory: { itemOccurrences: [
        { occurrenceId: "armor", facts: [{ key: "equipment-category", label: "Equipment category", value: "armor" },
            { key: "weight", label: "Weight", value: "10 lb." }] },
        { occurrenceId: "unfitted", facts: [{ key: "equipment-category", label: "Equipment category", value: "armor" }] },
        { occurrenceId: "stack", facts: [{ key: "equipment-category", label: "Equipment category", value: "weapon" }] }
    ] } };
    const rendered = renderCharacterWorkspace(character, builder, routine(items, {}, false),
        "inventory", false, "view", guidedBuilder, null, data,
        { ...handlers, routine: { ...handlers.routine, updateInventoryItem(id, input) { saved.push([id, input]); } } });
    const row = id => byAttribute(rendered, "data-inventory-occurrence-id", id)[0];
    assert.equal(byClass(rendered, "dd-inventory-item--compact").length, items.length);
    assert.equal(byAttribute(byAttribute(rendered, "data-inventory-group", "container:bag")[0],
        "data-inventory-occurrence-id", "rope").length, 1);
    assert.equal(byAttribute(byAttribute(rendered, "data-inventory-group", "stored")[0],
        "data-inventory-occurrence-id", "stored").length, 1);
    assert.match(visibleText(row("armor")), /10 lb/);
    assert.equal(byAttribute(row("armor"), "popover", "auto").length, 1);
    assert.equal(byAttribute(row("armor"), "popovertarget", "inventory-item-armor").length, 1);
    const toggle = byClass(row("armor"), "dd-inventory-equip-toggle")[0];
    const size = byTag(row("armor"), "select")[0];
    assert.equal(size.value, "0");
    assert.ok(byTag(size, "option").some(option => option.textContent === "Medium" && option.value === "0"));
    assert.ok(byTag(size, "option").some(option => option.textContent === "Large" && option.value === "1"));
    const priorConfirm = window.confirm;
    try {
        window.confirm = () => { throw new Error("Equipment must not require confirmation"); };
        toggle.checked = true;
        toggle.dispatchEvent({ type: "change" });
        assert.equal(toggle.checked, true);
    } finally { window.confirm = priorConfirm; }
    assert.deepEqual(saved, [["armor", { quantity: 1, isCarried: true, isEquipped: true, isAttuned: false, containerOccurrenceId: null,
        armorManufacturedSizeIndex: 0 }]]);
    const unfittedToggle = byClass(row("unfitted"), "dd-inventory-equip-toggle")[0];
    assert.equal(unfittedToggle.disabled, true);
    unfittedToggle.checked = true;
    unfittedToggle.dispatchEvent({ type: "change" });
    assert.equal(saved.length, 1);
    const stackToggle = byClass(row("stack"), "dd-inventory-equip-toggle")[0];
    assert.equal(stackToggle.disabled, true);
    stackToggle.checked = true;
    stackToggle.dispatchEvent({ type: "change" });
    assert.equal(saved.length, 1);
    const filter = name => byAttribute(rendered, "data-inventory-filter-option", name)[0].dispatchEvent({ type: "click" });
    filter("equipment");
    assert.equal(row("armor").hidden, false);
    assert.equal(row("rope").hidden, true);
    filter("attunement");
    assert.equal(row("gem").hidden, false);
    assert.equal(row("armor").hidden, true);
    filter("all");
    const search = byAttribute(rendered, "data-inventory-search", "true")[0];
    search.value = "rope";
    search.dispatchEvent({ type: "input" });
    assert.equal(row("rope").hidden, false);
    assert.equal(row("bag").hidden, true);
    assert.match(visibleText(rendered), /Weight carried\s+Unavailable/);
    const currency = byClass(rendered, "dd-inventory-currency")[0];
    assert.equal(currency.getAttribute("popover"), "auto");
});

test("armor editor defaults to catalog size, validates the size control, and equips without declarations", () => {
    const item = { id: "mail", ruleConceptKey: "baseitem.chain-mail", customName: null,
        quantity: 1, isCarried: true, isEquipped: false, isAttuned: false, containerOccurrenceId: null };
    const data = { characterMetadata: [{ key: "origin.base-size", label: "Base Size", effectiveValue: "medium" }],
        inventory: { itemOccurrences: [{ occurrenceId: "mail", facts: [
            { key: "equipment-category", label: "Equipment category", value: "armor" },
            { key: "armor-manufactured-size-index", label: "Manufactured size index", value: "0" }
        ] }] } };
    const saved = [];
    const rendered = renderCharacterWorkspace(character, builder, routine([item], {}, false),
        "inventory", false, "view", guidedBuilder, null, data,
        { ...handlers, routine: { ...handlers.routine, updateInventoryItem(id, input) { saved.push([id, input]); } } });
    const row = byAttribute(rendered, "data-inventory-occurrence-id", "mail")[0];
    const editor = byAttribute(row, "data-inventory-state-editor", "mail")[0];
    const controls = byTag(editor, "input");
    const quantity = controls.find(input => input.type === "number");
    const equipped = byTag(editor, "label").find(label => visibleText(label) === "Equipped");
    const equippedCheck = byTag(equipped, "input")[0];
    const size = byTag(editor, "select")[0];
    const save = byTag(editor, "button").find(button => button.textContent === "Save item state");
    assert.equal(size.value, "0");
    assert.equal(byClass(row, "dd-inventory-equip-toggle")[0].disabled, false);
    assert.doesNotMatch(visibleText(editor), /Fits this character|Ordinary, unmodified armor/);
    equippedCheck.checked = true;
    size.value = "2";
    save.dispatchEvent({ type: "click" });
    assert.match(size.validationMessage, /within one size category/);
    assert.equal(size.validityReported, true);
    assert.equal(quantity.validationMessage, "");
    assert.equal(saved.length, 0);
    size.value = "1";
    size.dispatchEvent({ type: "change" });
    const priorConfirm = window.confirm;
    try {
        window.confirm = () => { throw new Error("Equipment must not require confirmation"); };
        save.dispatchEvent({ type: "click" });
    } finally { window.confirm = priorConfirm; }
    assert.equal(saved.length, 1);
    assert.equal(saved[0][1].armorManufacturedSizeIndex, 1);
    assert.equal(saved[0][1].isEquipped, true);
    assert.equal("armorFits" in saved[0][1], false);
    assert.equal("armorOrdinaryUnmodified" in saved[0][1], false);
});

 test("native inventory does not display a previous carrying total after saved quantity changes", () => {
    const item = { id: "sword", ruleConceptKey: "baseitem.longsword", customName: null,
        quantity: 2, isCarried: true, isEquipped: false, isAttuned: false, containerOccurrenceId: null };
    const mechanics = { inventory: { snapshot: [{ ...item, quantity: 1 }],
        carrying: { carried: { key: "carried-weight", label: "Weight carried", value: "3 lb" } },
        itemOccurrences: [{ occurrenceId: "sword", facts: [{ key: "weight", label: "Weight", value: "3 lb" }] }] } };
    const stale = render("inventory", mechanics, routine([item], {}, false));
    assert.match(visibleText(stale), /Weight carried\s+Unavailable/);
    assert.doesNotMatch(visibleText(stale), /3 lb/);
    const current = render("inventory", { inventory: { ...mechanics.inventory,
        snapshot: [item], carrying: { carried: { key: "carried-weight", label: "Weight carried", value: "6 lb" } } } },
        routine([item], {}, false));
    assert.match(visibleText(current), /Weight carried\s+6 lb/);
    assert.match(visibleText(current), /Currency weight excluded/);
});

test("Spells tab groups known references and innate entitlements with native detail cards", () => {
    const current = routine([], {}, false);
    const spells = [
        ["spell.acid-splash", "Acid Splash", { level: 0, castingTime: "Action", range: "60 feet", components: "V, S", sourceRelease: "srd-5.2.1", savingThrowAbilities: ["dexterity"], damageTypes: ["acid"] }],
        ["spell.magic-missile", "Magic Missile", { level: 1, castingTime: "Action", range: "120 feet", components: "V, S", sourceRelease: "srd-5.2.1", damageTypes: ["force"] }],
        ["spell.unknown", "Unknown Spell", undefined]
    ];
    current.state.magicDisplay = { status: "resolved", occurrences: [], gameTick: null,
        acquisitions: spells.map(([key, name, spellPresentation], index) => {
            current.references["acquired-spell:" + key] = { status: "resolved", conceptKey: key,
                rule: { id: key, name, kind: "spell", spellPresentation } };
            return { spellId: key, occurrenceId: "source-" + index, classId: "class.fixture",
                classLevel: 1, eventId: "learn-" + index };
        }) };
    const rendered = renderCharacterWorkspace(character, builder, current, "spells", false, "view",
        guidedBuilder, null, { spellcastingProfiles: [
            { key: "native.pact-magic", label: "Pact Magic",
                resources: [{ key: "resource.pact-magic", label: "Pact Magic", state: "resolved", current: 1, maximum: 2, spellLevel: 3 }] },
            { key: "innate.grant-1", label: "Innate — Darkness", castingSource: "Origin",
                metadata: [{ key: "availability", label: "Entitlement", value: "Unlocks at character level 5" }] }
        ] }, handlers);
    assert.equal(byAttribute(rendered, "data-spell-resource-level", "3").length, 1);
    const acid = byAttribute(rendered, "data-known-spell-key", "spell.acid-splash")[0];
    const missile = byAttribute(rendered, "data-known-spell-key", "spell.magic-missile")[0];
    const innate = byAttribute(rendered, "data-innate-spell-key", "innate.grant-1")[0];
    assert.match(visibleText(acid), /Acid Splash.*60 feet/);
    assert.equal(byClass(acid, "dd-spell-row__hit")[0].textContent, "DEX save");
    assert.equal(byClass(acid, "dd-spell-row__effect")[0].textContent, "Acid");
    assert.equal(byClass(missile, "dd-spell-row__effect")[0].textContent, "Force");
    assert.equal(byClass(missile, "dd-spell-row__hit")[0].textContent, "—");
    assert.match(visibleText(innate), /Unlocks at character level 5/);
    assert.equal(byClass(acid, "dd-floating-card").length, 1);
    assert.equal(byAttribute(acid, "data-spell-card", "recorded:spell.acid-splash").length, 1);
    assert.equal(byAttribute(rendered, "data-spell-card", "resource:resource.pact-magic").length, 1);
    assert.equal(byClass(innate, "dd-floating-card").length, 1);
    assert.equal(byTag(rendered, "button").some(b => b.textContent === "Cast" || b.textContent === "Use"), false);
    byAttribute(rendered, "data-spell-filter", "0")[0].dispatchEvent({ type: "click" });
    assert.equal(acid.hidden, false);
    assert.equal(missile.hidden, true);
    assert.equal(innate.hidden, true);
    assert.equal(byAttribute(rendered, "data-spell-selected-filter", "0").length, 1);
    byAttribute(rendered, "data-spell-filter", "all")[0].dispatchEvent({ type: "click" });
    const search = byClass(rendered, "dd-spell-search")[0];
    search.value = "magic missile";
    search.dispatchEvent({ type: "input" });
    assert.equal(acid.hidden, true);
    assert.equal(missile.hidden, false);
    assert.equal(innate.hidden, true);
    assert.equal(byAttribute(rendered, "data-spell-group", "unclassified").length, 1);
    search.value = "60 feet action";
    search.dispatchEvent({ type: "input" });
    assert.equal(acid.hidden, false);
    assert.equal(missile.hidden, true);
    search.value = "dexterity saving throw acid";
    search.dispatchEvent({ type: "input" });
    assert.equal(acid.hidden, false);
    assert.equal(missile.hidden, true);
    search.value = "force";
    search.dispatchEvent({ type: "input" });
    assert.equal(acid.hidden, true);
    assert.equal(missile.hidden, false);
    search.value = "character level 5";
    search.dispatchEvent({ type: "input" });
    assert.equal(innate.hidden, false);
    assert.equal(acid.hidden, true);
});

test("Read-only native casting previews do not offer balance or recovery controls", () => {
    const rendered = render("spells", { spellcastingProfiles: [
        { key: "native.spell-slots", label: "Spell Slots",
            resourceSystem: { key: "native-resource-system", label: "Resource System", value: "spell-slots" },
            resources: [{ key: "resource.spell-slot.1", label: "Level 1 Slots",
                state: "resolved", current: 1, maximum: 4, spellLevel: 1,
                recoveryProcedureKey: "long-rest", readOnlyPreview: true }] }
    ] });
    const resource = byAttribute(rendered, "data-spellcasting-resource-key", "resource.spell-slot.1")[0];
    assert.ok(resource);
    assert.equal(byTag(resource, "input").length, 0);
    assert.equal(byTag(resource, "button").some(button =>
        /Spend|Recover|Initialize|Save/.test(button.textContent)), false);
    assert.match(visibleText(resource), /1 \/ 4/);
});

test("Ordinary spell slots are shown exactly once in their level headers, even without recorded spells", () => {
    const rendered = render("spells", { spellcastingProfiles: [
        { key: "native.spell-slots", label: "Spell Slots",
            resourceSystem: { key: "native-resource-system", label: "Resource System", value: "spell-slots" },
            resources: [
                { key: "resource.spell-slot.1", label: "Level 1 Slots", state: "resolved", current: 0, maximum: 4, spellLevel: 1 },
                { key: "resource.spell-slot.2", label: "Level 2 Slots", state: "unconfigured", maximum: 2, spellLevel: 2 }
            ] },
        { key: "native.pact-magic", label: "Pact Magic",
            resources: [{ key: "resource.pact-magic", label: "Pact Magic", state: "resolved", current: 1, maximum: 2, spellLevel: 3 }] }
    ] });
    const first = byAttribute(rendered, "data-spell-group", "1")[0];
    const second = byAttribute(rendered, "data-spell-group", "2")[0];
    assert.ok(first);
    assert.ok(second);
    assert.match(visibleText(first), /Level 1 Slots 0 \/ 4/);
    assert.match(visibleText(second), /Level 2 Slots Max 2/);
    assert.equal(byAttribute(first, "data-available", "false").length, 4);
    assert.equal(byClass(second, "dd-slot-pip").length, 0);
    assert.equal(byAttribute(rendered, "data-spellcasting-resource-key", "resource.spell-slot.1").length, 1);
    assert.equal(byAttribute(rendered, "data-spellcasting-profile-key", "native.spell-slots").length, 0);
    const pact = byAttribute(rendered, "data-spellcasting-profile-key", "native.pact-magic")[0];
    assert.equal(byAttribute(pact, "data-spellcasting-resource-key", "resource.pact-magic").length, 1);
    assert.equal(byAttribute(rendered, "data-spell-group", "3").length, 0);
    byAttribute(rendered, "data-spell-filter", "2")[0].dispatchEvent({ type: "click" });
    assert.equal(first.hidden, true);
    assert.equal(second.hidden, false);
});

test("Acquisition search filters only the server-supplied candidates", () => {
    const candidates = [
        { spellId: "spell.acid-splash", level: 0 },
        { spellId: "spell.magic-missile", level: 1 }
    ];
    assert.deepEqual(filterAcquisitionCandidates(candidates, "  magic MISSILE "), [candidates[1]]);
    assert.deepEqual(filterAcquisitionCandidates(candidates, "acid cantrip"), [candidates[0]]);
    assert.deepEqual(filterAcquisitionCandidates(candidates, "level 1"), [candidates[1]]);
    assert.deepEqual(filterAcquisitionCandidates(candidates, "fireball"), []);
    assert.deepEqual(filterAcquisitionCandidates(candidates, ""), candidates);
});

test("Innate usage controls are assigned to the corresponding unique spell row", () => {
    const profile = { key: "innate.grant-1", label: "Innate — Darkness", castingSource: "Origin" };
    let target;
    const rendered = renderCharacterWorkspace(character, builder, routine([], {}, false), "spells", false,
        "view", guidedBuilder, null, { spellcastingProfiles: [profile] }, {
            ...handlers, renderInnateLedger(profiles, readOnly, targets) {
                assert.deepEqual(profiles, [profile]);
                assert.equal(readOnly, false);
                assert.equal(targets.size, 1);
                target = targets.get(profile.key);
                target.append(document.createElement("button"));
                return document.createElement("div");
            }
        });
    const row = byAttribute(rendered, "data-innate-spell-key", profile.key)[0];
    assert.equal(byAttribute(row, "data-innate-usage-key", profile.key)[0], target);
    assert.equal(byAttribute(rendered, "data-innate-usage-key", profile.key).length, 1);
});


test("Innate ledger renders saved free-cast balances and delegates expenditure by grant and revision", async () => {
    const originalFetch = globalThis.fetch;
    const requests = [];
    let balance = 1;
    let revision = 7;
    globalThis.fetch = async (url, options) => {
        requests.push({ url, options });
        if (options.method === "POST") {
            const action = JSON.parse(options.body);
            assert.deepEqual(action, { action: "spend", expectedRevision: 7, grantId: "grant-1" });
            balance = 0;
            revision = 8;
        }
        return { ok: true, json: async () => ({
            status: "Ready", revision,
            ledger: { characterLevel: 3, remainingFreeCasts: { "grant-1": balance } }
        }) };
    };
    try {
        const target = document.createElement("div");
        const ledger = renderInnateLedger({ embedded: false }, characterId,
            [{ key: "innate.grant-1", label: "Innate — Darkness" }], false,
            new Map([["innate.grant-1", target]]));
        byTag(ledger, "button").find(b => b.textContent === "Load innate usage").dispatchEvent({ type: "click" });
        await new Promise(resolve => setImmediate(resolve));
        assert.equal(byAttribute(target, "data-remaining-free-casts", "1").length, 1);
        assert.doesNotMatch(visibleText(ledger), /Innate — Darkness|Free casts remaining:/);
        const spend = byTag(target, "button").find(b => b.textContent === "Use · 1");
        assert.ok(spend);
        assert.equal(spend.disabled, false);
        spend.dispatchEvent({ type: "click" });
        await new Promise(resolve => setImmediate(resolve));
        assert.equal(requests.length, 3);
        assert.equal(byAttribute(target, "data-remaining-free-casts", "0").length, 1);
        assert.equal(byTag(target, "button")[0].disabled, true);
    } finally {
        globalThis.fetch = originalFetch;
    }
});


test("At-will and locked innate spells retain compact access labels without limited-use destinations", () => {
    const profiles = [
        { key: "innate.cantrip", label: "Innate — Fire Bolt", metadata: [
            { key: "availability", label: "Entitlement", value: "Available" },
            { key: "at-will", label: "Usage", value: "At will" }
        ] },
        { key: "innate.locked", label: "Innate — Darkness", metadata: [
            { key: "availability", label: "Entitlement", value: "Unlocks at character level 5" },
            { key: "free-uses", label: "Free uses per recovery", value: "1" }
        ] },
        { key: "innate.available", label: "Innate — Hellish Rebuke", metadata: [
            { key: "availability", label: "Entitlement", value: "Available" },
            { key: "free-uses", label: "Free uses per recovery", value: "1" }
        ] }
    ];
    let targets;
    const rendered = renderCharacterWorkspace(character, builder, routine([], {}, false), "spells", false,
        "view", guidedBuilder, null, { spellcastingProfiles: profiles }, {
            ...handlers, renderInnateLedger(profiles, readOnly, usageTargets) {
                targets = usageTargets;
                return document.createElement("div");
            }
        });
    assert.deepEqual([...targets.keys()], ["innate.available"]);
    const cantrip = byAttribute(rendered, "data-innate-spell-key", "innate.cantrip")[0];
    const locked = byAttribute(rendered, "data-innate-spell-key", "innate.locked")[0];
    assert.equal(byClass(cantrip, "dd-spell-access-label")[0].textContent, "At will");
    assert.equal(byClass(locked, "dd-spell-access-label")[0].textContent, "Locked");
    assert.equal(byClass(locked, "dd-spell-access-label")[0].getAttribute("title"), "Unlocks at character level 5");
});


test("Innate grants share ordinary spell-level groups without combining independent uses", () => {
    const profiles = [
        { key: "innate.one", label: "Innate — Darkness", castingSource: "Origin A",
            spellConceptKey: "spell.darkness", spellReference: { name: "Darkness", level: 2, range: "60 feet", concentration: true } },
        { key: "innate.two", label: "Innate — Darkness", castingSource: "Origin B",
            spellConceptKey: "spell.darkness", spellReference: { name: "Darkness", level: 2, range: "60 feet" } },
        { key: "innate.unknown", label: "Innate — Unknown", spellConceptKey: "spell.unknown" }
    ];
    let targets;
    const rendered = renderCharacterWorkspace(character, builder, routine([], {}, false), "spells", false,
        "view", guidedBuilder, null, { spellcastingProfiles: profiles }, {
            ...handlers, renderInnateLedger(profiles, readOnly, usageTargets) {
                targets = usageTargets;
                return document.createElement("div");
            }
        });
    const levelTwo = byAttribute(rendered, "data-spell-group", "2")[0];
    assert.equal(byAttribute(levelTwo, "data-innate-spell-key", "innate.one").length, 1);
    assert.equal(byAttribute(levelTwo, "data-innate-spell-key", "innate.two").length, 1);
    assert.match(visibleText(levelTwo), /60 feet/);
    assert.equal(byAttribute(rendered, "data-spell-group", "innate").length, 0);
    assert.equal(byAttribute(byAttribute(rendered, "data-spell-group", "unclassified")[0],
        "data-innate-spell-key", "innate.unknown").length, 1);
    assert.ok(targets.has("innate.one") && targets.has("innate.two"));
});


test("encumbrance check grants use the Core-supplied ability identities and block unresolved load", () => {
    const mechanics = {
        savingThrows: [
            { key: "save.fortitude", label: "Fortitude", effectiveValue: 2, governingAbility: "constitution" },
            { key: "save.will", label: "Will", effectiveValue: 3, governingAbility: "wisdom" }
        ],
        inventory: { carrying: { encumbranceEnabled: true, encumbranceStatus: "heavily-encumbered",
            disadvantagedAbilityIds: ["ability.strength", "ability.dexterity", "ability.constitution"] } }
    };
    const [fortitude, will] = ordinaryCheckTargets(mechanics);
    assert.equal(fortitude.encumbranceDisadvantage, true);
    assert.equal(will.encumbranceDisadvantage, undefined);
    mechanics.inventory.carrying.encumbranceStatus = "unresolved";
    assert.ok(ordinaryCheckTargets(mechanics).every(target => target.encumbranceRollBlock));
    mechanics.inventory.carrying.encumbranceEnabled = false;
    assert.ok(ordinaryCheckTargets(mechanics).every(target => target.encumbranceDisadvantage === undefined &&
        target.encumbranceRollBlock === undefined));
});

 test("inventory snapshot comparison rejects changed quantities or carriage", () => {
    const item = { id: "bag", ruleConceptKey: "item.backpack", quantity: 1, isCarried: true,
        isEquipped: false, isAttuned: false, containerOccurrenceId: null };
    const mechanics = { snapshot: [item] };
    assert.equal(inventorySnapshotMatches(mechanics, [item]), true);
    assert.equal(inventorySnapshotMatches(mechanics, [{ ...item, quantity: 2 }]), false);
    assert.equal(inventorySnapshotMatches(mechanics, [{ ...item, isCarried: false }]), false);
    assert.equal(inventorySnapshotMatches(undefined, [item]), false);
});

test("Training defaults first and replaces the display in its shared Competencies card", () => {
    const rendered = render("actions", {
        training: [mechanical("training.armor.light", "Light Armor", "Trained")]
    });
    const card = byClass(rendered, "dd-training-tabs")[0];
    const tabs = byAttribute(card, "role", "tab");
    assert.deepEqual(tabs.map(tab => tab.textContent), ["Training", "Competencies"]);
    assert.equal(tabs[0].getAttribute("aria-selected"), "true");
    assert.equal(byAttribute(card, "role", "tabpanel").find(panel => panel.id === "dd-training-panel-competencies").hidden, true);
    tabs[0].dispatchEvent({ type: "keydown", key: "End", preventDefault() {} });
    assert.equal(tabs[1].getAttribute("aria-selected"), "true");
    assert.equal(tabs[1].focused, true);
    assert.equal(byAttribute(card, "role", "tabpanel").find(panel => panel.id === "dd-training-panel-training").hidden, true);
    tabs[1].dispatchEvent({ type: "keydown", key: "Home", preventDefault() {} });
    assert.equal(tabs[0].getAttribute("aria-selected"), "true");
});


test("partial actions offer only structured baseline damage from Core", () => {
    const report = {
        actionProjectionStatus: "partial",
        actions: [
            { key: "feature:blast", name: "Eldritch Blast", actionKind: "attack", actionStatus: "partial",
                ordinaryDamage: [{ profileId: "beam", delivery: "spell", count: 1, sides: 10, modifier: 0, damageType: "force" }] },
            { key: "weapon:dagger", name: "Dagger", actionKind: "attack", actionStatus: "partial",
                ordinaryAccuracy: { status: "resolved", knownSourcesOnly: true, trainingLevel: 1,
                    options: [{ profileId: "melee", delivery: "melee", governingAbility: "dexterity", modifier: 2,
                        baseAttackBonus: 0, proficiencyModifier: 0, trainingContribution: 0,
                        abilityModifier: 2, armorAdjustment: 0, conditionAdjustment: 0 }] },
                ordinaryDamage: [
                    { profileId: "melee", delivery: "melee", governingAbility: "strength", count: 1, sides: 4, modifier: -1, damageType: "piercing" },
                    { profileId: "melee", delivery: "melee", governingAbility: "dexterity", count: 1, sides: 4, modifier: 2, damageType: "piercing" }
                ] },
            { key: "weapon:unverified", name: "Unverified", actionKind: "attack", actionStatus: "partial", damage: "2d6" }
        ]
    };
    const sheet = renderCharacterWorkspace(character, builder, routine([], {}, false), "actions", false, "view", guidedBuilder, null, report, handlers);
    assert.match(visibleText(byAttribute(sheet, "data-action-damage-roll", "feature:blast")[0]), /1d10 force \/ beam/);
    const dagger = byAttribute(sheet, "data-action-row-key", "weapon:dagger")[0];
    assert.match(visibleText(dagger), /\+2 \(baseline\)/);
    assert.doesNotMatch(visibleText(dagger), /Unresolved/);
    const blast = byAttribute(sheet, "data-action-row-key", "feature:blast")[0];
    assert.match(visibleText(blast), /Hit unavailable/);
    assert.doesNotMatch(visibleText(blast), /Unresolved/);
    const unverified = byAttribute(sheet, "data-action-row-key", "weapon:unverified")[0];
    assert.match(visibleText(unverified), /Unresolved/);
    assert.match(visibleText(dagger), /Melee · Strength · 1d4 − 1 piercing/);
    assert.match(visibleText(dagger), /Melee · Dexterity · 1d4 \+ 2 piercing/);
    assert.equal(byAttribute(sheet, "data-action-damage-roll", "weapon:unverified").length, 0);
});


test("native rest entry points remain visible without a legacy recovery projection", () => {
    const editable = {...builder, status: "ready", build: {
        characterId, readOnly: false, builderStatus: "BuildInProgress",
        baseAbilityScoreInputs: [], foundationalSelections: [], progressionEntries: []
    }};
    const rendered = renderCharacterWorkspace(character, editable, routine([], {}, false), "actions",
        false, "view", guidedBuilder, null, {}, {
            ...handlers,
            routine: {...handlers.routine, inspectNativeShortRest: async () => ({status: "unavailable"})}
        });
    const controls = byClass(rendered, "dd-sheet-mode-bar")[0];
    assert.equal(byAttribute(controls, "data-rest-action", "short").length, 1);
    assert.equal(byAttribute(controls, "data-rest-action", "long").length, 1);
    assert.ok(!walk(controls).some(node => node.getAttribute?.("data-recovery-procedure")));
});

test("both native rests navigate to Spells when Pact Magic needs a starting balance", async () => {
    for (const kind of ["short", "long"]) {
        let visits = 0;
        let commits = 0;
        const inspect = async () => ({
            status: "unavailable", reason: "Recovery resources could not be verified.",
            setupResourceKey: "resource.pact-magic"
        });
        const record = async () => { commits++; return true; };
        const control = renderNativeRestControl(kind, {
            inspectNativeShortRest: inspect, inspectNativeLongRest: inspect,
            recordNativeShortRest: record, recordNativeLongRest: record
        }, undefined, undefined, false, () => visits++);
        const card = byTag(control, "section")[0];
        card.isConnected = true;
        card.ownerDocument = {documentElement: {clientWidth: 1000, clientHeight: 800}};
        card.offsetWidth = 200;
        card.offsetHeight = 100;
        byTag(control, "button")[0].getBoundingClientRect = () => ({left: 0, top: 0, bottom: 20});
        let closed = false;
        card.matches = selector => selector === ":popover-open" && !closed;
        card.hidePopover = () => { closed = true; };
        card.dispatchEvent({ type: "toggle" });
        await new Promise(resolve => setImmediate(resolve));
        assert.match(visibleText(card), /Pact Magic has no saved balance/);
        assert.match(visibleText(card), /Manage Pact Magic/);
        const button = byTag(card, "button").find(node => node.textContent === "Open Spells");
        assert.ok(button);
        button.dispatchEvent({ type: "click" });
        assert.equal(visits, 1);
        assert.equal(closed, true);
        assert.equal(commits, 0);
    }
});


test("Actions uses only the verified fixed spell grant from the same class occurrence", async () => {
    const sourceId = "class-feature.warlock.eldritch-blast";
    const occurrenceId = "e8403809-a17e-4865-af03-619124393084";
    const action = { key: "feature:" + sourceId, name: "Eldritch Blast", actionKind: "attack",
        actionStatus: "partial",
        featureGrant: { classId: "class.warlock", classOccurrenceId: occurrenceId, acquisitionLevel: 1 },
        ordinaryDamage: [{ profileId: "beam", delivery: "spell", count: 1, sides: 10, modifier: 0, damageType: "force" }] };
    const grant = { spellId: "spell.eldritch-blast", grantId: "fixed-blast", sourceId, occurrenceId,
        level: 0, paymentRoute: "at-will", acquisitionEventId: null, attackProfileStatus: "attack",
        castingAbility: "charisma", attackDelivery: "ranged",
        attackAccuracy: { delivery: "ranged", governingAbility: "charisma", modifier: 2,
            abilityModifier: 2, baseAttackBonus: 0, armorAdjustment: 0, conditionAdjustment: 0,
            rollMode: "normal" } };
    const access = { status: "resolved", revision: 4, entitlements: [grant] };
    assert.equal(matchFixedSpellAttackGrant(action, access), grant);
    for (const invalid of [
        {...access, status: "unavailable"},
        {...access, revision: undefined},
        {...access, entitlements: [grant, grant]},
        {...access, entitlements: [{...grant, occurrenceId: "different-class-occurrence"}]},
        {...access, entitlements: [{...grant, paymentRoute: "ordinary"}]},
        {...access, entitlements: [{...grant, acquisitionEventId: "learned-spell"}]},
        {...access, entitlements: [{...grant, attackProfileStatus: "unresolved"}]}
    ]) assert.equal(matchFixedSpellAttackGrant(action, invalid), undefined);
    assert.equal(matchFixedSpellAttackGrant({...action, featureGrant: undefined}, access), undefined);
    assert.equal(matchFixedSpellAttackGrant({...action, limitedUse: true}, access), undefined);

    let requested = 0;
    const loadVerifiedSpellAccess = async () => ++requested === 1 ? access : {...access, revision: 5};
    const sheet = renderActionsPresentation([action], { readOnly: false, loadVerifiedSpellAccess });
    assert.equal(requested, 0);
    const button = byAttribute(sheet, "aria-label", "Check Eldritch Blast attack roll")[0];
    assert.ok(button);
    assert.match(visibleText(sheet), /1d10 force \/ beam/);
    const card = byAttribute(sheet, "id", button.getAttribute("aria-controls"))[0] ??
        walk(sheet).find(item => item.id === button.getAttribute("aria-controls"));
    assert.ok(card);
    card.isConnected = true;
    card.ownerDocument = { documentElement: { clientWidth: 800, clientHeight: 600 } };
    card.offsetWidth = 200;
    card.offsetHeight = 120;
    button.getBoundingClientRect = () => ({ left: 10, top: 10, bottom: 30 });
    card.matches = selector => selector === ":popover-open";
    card.dispatchEvent({type: "toggle"});
    await new Promise(resolve => setImmediate(resolve));
    assert.equal(requested, 1);
    assert.match(visibleText(card), /ranged spell attack · \+2/);
    assert.ok(byTag(card, "button").some(item => item.textContent === "Roll (Normal)"));
    const readonly = renderActionsPresentation([action], { readOnly: true, loadVerifiedSpellAccess });
    assert.equal(byAttribute(readonly, "aria-label", "Check Eldritch Blast attack roll").length, 0);
});
