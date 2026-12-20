import test from "node:test";
import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import {
    adjustCurrentHitPoints,
    findInitiativeValue,
    renderActionsPresentation,
    renderArmorClassQuickCard,
    renderCombatMechanicsSummary,
    renderDefenseMechanicsCard,
    renderHealthMechanicsCard,
    renderMovementValues,
    renderQuickMechanicalValue,
    renderRecoveryControls,
    renderSavingThrowsCard
} from "../.test-dist/ui/mechanics-components.js";
import { attachRulesCoreContext } from "../.test-dist/rules-core-context.js";
import { decorateContextualRulesHelp } from "../.test-dist/ui/contextual-help.js";
import { renderArmorClassCombatCard } from "../.test-dist/features/defense/defense.js";
import { prepareFloatingCard, bindFloatingCard, showFloatingCard, restoreFloatingCard } from "../.test-dist/ui/floating-card.js";
import { ordinaryCheckTargets } from "../.test-dist/features/checks/ordinary-checks.js";
import { renderChecksAndProceduresPresentation, renderProcedure } from "../.test-dist/ui/procedure-components.js";
import { getSafeExternalSourceUrl, renderSourceAttributions } from "../.test-dist/ui/source-attribution.js";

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
    listeners = new Map();
    querySelectorAll(selector) {
        if (selector === ".dd-floating-card[popover]:popover-open") {
            return walk(this).filter(node => node.className.split(/\s+/).includes("dd-floating-card") && node.popoverOpen);
        }
        return [];
    }
    isConnected = true;
    ownerDocument = document;
    offsetWidth = 200;
    offsetHeight = 100;
    getBoundingClientRect() { return { left: 40, bottom: 70, top: 40 }; }
    closest() { return null; }
    matches(selector) { return selector === ":popover-open" && this.popoverOpen === true; }
    showPopover() { this.popoverOpen = true; }
    hidePopover() { this.popoverOpen = false; }
    focus() { this.focused = true; }
    addEventListener(type, callback) {
        this.listeners.set(type, [...(this.listeners.get(type) ?? []), callback]);
    }
    dispatchEvent(event) {
        for (const callback of this.listeners.get(event.type) ?? []) callback(event);
    }
}

globalThis.document = { createElement: tagName => new FakeElement(tagName), documentElement: {clientWidth: 1280, clientHeight: 720} };

function walk(root) {
    const nodes = [root];
    for (const child of root.children) nodes.push(...walk(child));
    return nodes;
}
function byAttribute(root, name, value) { return walk(root).filter(node => node.getAttribute(name) === value); }
function byTag(root, tagName) { return walk(root).filter(node => node.tagName === tagName.toUpperCase()); }
function byClass(root, className) { return walk(root).filter(node => node.className.split(/\s+/).includes(className)); }
function visibleText(root) { return walk(root).map(node => node.textContent).filter(Boolean).join(" "); }
const mechanical = (key, label, formattedValue, extra = {}) => ({ key, label, effectiveValue: formattedValue, formattedValue, ...extra });

test("saving throw renderer accepts arbitrary three-save and six-save projections", () => {
    const three = renderSavingThrowsCard([
        mechanical("fort", "Fortitude", "+8"),
        mechanical("ref", "Reflex", "+5"),
        mechanical("will", "Will", "+7")
    ]);
    const six = renderSavingThrowsCard([
        "Strength", "Dexterity", "Constitution", "Intelligence", "Wisdom", "Charisma"
    ].map((label, index) => mechanical(`save-${index}`, label, `+${index}`)));
    assert.equal(byAttribute(three, "data-mechanic-key", "fort").length, 1);
    assert.equal(byClass(three, "dd-saving-throw").length, 3);
    assert.equal(byClass(six, "dd-saving-throw").length, 6);
});

test("saving throw breakdown is progressive disclosure with arbitrary contribution labels", () => {
    const card = renderSavingThrowsCard([
        mechanical("fort", "Fortitude", "+9", {
            breakdown: [
                mechanical("progression", "Progression", "+5"),
                mechanical("ability", "Constitution", "+3"),
                mechanical("item", "Resistance item", "+1")
            ]
        })
    ]);
    assert.equal(byTag(card, "details").length, 1);
    assert.match(visibleText(card), /Progression/);
    assert.match(visibleText(card), /Resistance item/);
});

test("Armor Class quick card uses the integrated shield with unresolved profiles", () => {
    const rendered = renderArmorClassQuickCard({
        defenses: {
            primaryKey: "defense.ac",
            values: [
                mechanical("defense.ac", "Armor Class", "18"),
                mechanical("defense.ac.touch", "Touch Armor Class", "13"),
                mechanical("defense.ac.flat-footed", "Flat-Footed Armor Class", "15"),
                mechanical("defense.damage-reduction", "Damage Reduction", "5 / magic")
            ]
        }
    });
    assert.equal(rendered.getAttribute("data-armor-class-card"), "true");
    assert.equal(byClass(rendered, "dd-ac-shield").length, 1);
    assert.equal(byClass(rendered, "dd-ac-shield__region").length, 5);
    assert.equal(byAttribute(rendered, "data-sheet-scaffold-key", "base-armor-class").length, 1);
    assert.equal(byAttribute(rendered, "data-sheet-scaffold-key", "touch-flat-footed-armor-class").length, 1);
    assert.equal(byAttribute(rendered, "data-mechanic-key", "defense.ac").length, 1);
    assert.equal(byAttribute(rendered, "data-mechanic-key", "defense.ac.touch").length, 1);
    assert.equal(byAttribute(rendered, "data-mechanic-key", "defense.ac.flat-footed").length, 1);
    assert.match(visibleText(rendered), /Armor Class/);
    assert.match(visibleText(rendered), /Touch AC/);
    assert.match(visibleText(rendered), /Flat-Footed AC/);
    assert.match(visibleText(rendered), /18/);
    assert.match(visibleText(rendered), /13/);
    assert.match(visibleText(rendered), /15/);
});

test("both shield surfaces preserve independent AC values, region placement, details and extra profiles", () => {
    const mechanics = { defenses: { primaryKey: "ac.normal", values: [
        mechanical("ac.normal", "Armor Class", "24"),
        mechanical("ac.touch", "Touch AC", "16"),
        mechanical("ac.flat-footed", "Flat-Footed AC", "20"),
        mechanical("ac.touch-flat-footed", "Touch Flat-Footed AC", "12"),
        mechanical("ac.base", "Base AC", "11", {
            breakdown: [mechanical("size", "Size adjustment", "+1")]
        }),
        mechanical("ac.helpless", "Helpless AC", "8"),
        mechanical("defense.damage-reduction", "Damage Reduction", "5")
    ] } };
    for (const render of [renderArmorClassQuickCard, renderArmorClassCombatCard]) {
        const card = render(mechanics);
        const expected = [
            ["top", "ac.normal", "Standard AC 24"],
            ["left", "ac.touch", "Touch AC 16"],
            ["right", "ac.flat-footed", "Flat-Footed AC 20"],
            ["bottom", "ac.touch-flat-footed", "Exposed Touch AC 12"],
            ["center", "ac.base", "Base AC 11"]
        ];
        for (const [position, key, display] of expected) {
            const region = byClass(card, "dd-ac-shield__region--" + position)[0];
            assert.equal(region.getAttribute("data-mechanic-key"), key);
            assert.equal(visibleText(region), display);
        }
        assert.match(visibleText(card), /Additional AC profiles/);
        assert.equal(byAttribute(card, "data-mechanic-key", "ac.helpless").length, 1);
        assert.doesNotMatch(visibleText(card), /Damage Reduction/);
        const center = byClass(card, "dd-ac-shield__region--center")[0];
        byTag(center, "button")[0].dispatchEvent({ type: "click" });
        assert.equal(byClass(card, "dd-combat-ac__floating")[0].popoverOpen, true);
        const details = byAttribute(card, "data-ac-detail-key", "ac.base")[0];
        assert.equal(details.hidden, false);
        assert.match(visibleText(details), /Size adjustment/);
        assert.equal(byAttribute(card, "data-ac-detail-key", "ac.normal")[0].hidden, true);
    }
    const other = renderDefenseMechanicsCard(mechanics);
    assert.equal(byAttribute(other, "data-mechanic-key", "ac.base").length, 0);
    assert.equal(byAttribute(other, "data-mechanic-key", "ac.helpless").length, 0);
});

test("missing Base AC remains unresolved and cannot consume another AC value", () => {
    const card = renderArmorClassQuickCard({ defenses: { primaryKey: "ac.touch", values: [
        mechanical("ac.touch", "Touch AC", "16"),
        mechanical("ac.touch-flat-footed", "Exposed Touch AC", "12")
    ] } });
    assert.equal(visibleText(byClass(card, "dd-ac-shield__region--center")[0]), "Base AC —");
    assert.equal(visibleText(byClass(card, "dd-ac-shield__region--top")[0]), "Standard AC —");
    assert.equal(visibleText(byClass(card, "dd-ac-shield__region--left")[0]), "Touch AC 16");
});

test("shield matches known keys before legacy labels and never aliases Base AC", () => {
    const mechanics = { defenses: { primaryKey: "ac.touch", values: [
        mechanical("ac.touch", "Armor Class", "16"),
        mechanical("defense.ac", "Armor Class", "99"),
        mechanical("ac.normal", "Armor Class", "24"),
        mechanical("ac.helpless", "Base AC", "8"),
        mechanical("legacy.base", "Base AC", "7")
    ] } };
    const card = renderArmorClassQuickCard(mechanics);
    const region = position => byClass(card, "dd-ac-shield__region--" + position)[0];
    assert.equal(visibleText(region("top")), "Standard AC 24");
    assert.equal(visibleText(region("left")), "Touch AC 16");
    assert.equal(visibleText(region("center")), "Base AC —");
    assert.equal(byAttribute(card, "data-mechanic-key", "defense.ac").length, 0);
    assert.equal(byAttribute(card, "data-mechanic-key", "ac.helpless").length, 1);
    assert.equal(byAttribute(renderDefenseMechanicsCard(mechanics), "data-mechanic-key", "defense.ac").length, 0);
});

test("shield profiles share a floating surface and dismiss without expanding the card", () => {
    const mechanics = { defenses: { values: [
        mechanical("ac.touch", "Touch AC", "16"),
        mechanical("ac.base", "Base AC", "11")
    ] } };
    attachRulesCoreContext(mechanics, { helpTopics: [
        { topicKey: "ac.touch", displayName: "Touch AC", shortText: "Projected touch defense.", prominence: "prominent" },
        { topicKey: "ac.base", displayName: "Base AC", shortText: "Starting defense.", prominence: "standard" }
    ] });
    const card = renderArmorClassQuickCard(mechanics);
    decorateContextualRulesHelp(card, mechanics);
    const shield = byClass(card, "dd-ac-shield")[0];
    const button = position => byTag(byClass(card, "dd-ac-shield__region--" + position)[0], "button")[0];
    const panel = byClass(card, "dd-combat-ac__floating")[0];
    assert.equal(byTag(card, "details").length, 0);
    assert.equal(byTag(shield, "button").length, 5);
    const center = button("center"), touch = button("left");
    assert.equal(center.getAttribute("aria-controls"), panel.id);
    assert.equal(touch.getAttribute("aria-controls"), panel.id);
    center.dispatchEvent({type: "click"});
    assert.equal(center.getAttribute("aria-expanded"), "true");
    assert.equal(shield.getAttribute("data-ac-selected"), "center");
    const base = byAttribute(panel, "data-ac-detail-key", "ac.base")[0];
    assert.match(visibleText(base), /Starting defense/);
    assert.equal(base.hidden, false);
    touch.dispatchEvent({type: "click"});
    assert.equal(base.hidden, true);
    assert.equal(touch.getAttribute("aria-expanded"), "true");
    assert.equal(center.getAttribute("aria-expanded"), "false");
    panel.hidePopover();
    panel.dispatchEvent({type: "toggle"});
    assert.equal(shield.getAttribute("data-ac-selected"), "none");
    assert.equal(touch.getAttribute("aria-expanded"), "false");
});

test("each shield segment is an independent SVG hit area for the same accessible control", () => {
    for (const render of [renderArmorClassQuickCard, renderArmorClassCombatCard]) {
        const card = render(null);
        const shield = byClass(card, "dd-ac-shield")[0];
        const outline = byClass(card, "dd-ac-shield__outline")[0];
        const disclosure = byClass(card, "dd-combat-ac__floating")[0];
        const positions = ["top", "left", "right", "bottom", "center"];
        assert.deepEqual([...outline.innerHTML.matchAll(/data-ac-segment="([^"]+)"/g)].map(match => match[1]), positions);
        for (const position of positions) {
            const path = new FakeElement("path");
            path.setAttribute("data-ac-segment", position);
            outline.dispatchEvent({ type: "click", target: path });
            assert.equal(shield.getAttribute("data-ac-selected"), position);
            assert.equal(disclosure.popoverOpen, true);
            const selected = byTag(byClass(card, "dd-ac-shield__region--" + position)[0], "button")[0];
            assert.equal(selected.focused, true);
            assert.deepEqual(byAttribute(shield, "aria-pressed", "true"), [selected]);
        }
        const path = new FakeElement("path");
        path.setAttribute("data-ac-segment", "center");
        outline.dispatchEvent({ type: "click", target: path });
        assert.equal(disclosure.popoverOpen, false);
        assert.equal(shield.getAttribute("data-ac-selected"), "none");
    }
});

test("Defense card excludes the promoted AC trio while retaining other defensive mechanics", () => {
    const rendered = renderDefenseMechanicsCard({
        defenses: {
            primaryKey: "defense.ac",
            values: [
                mechanical("defense.ac", "Armor Class", "18"),
                mechanical("defense.ac.touch", "Touch Armor Class", "13"),
                mechanical("defense.ac.flat-footed", "Flat-Footed Armor Class", "15"),
                mechanical("defense.damage-reduction", "Damage Reduction", "5 / magic"),
                mechanical("defense.spell-resistance", "Spell Resistance", "17")
            ]
        }
    });
    assert.doesNotMatch(visibleText(rendered), /Armor Class|Touch AC|Flat-Footed/);
    assert.match(visibleText(rendered), /Damage Reduction/);
    assert.match(visibleText(rendered), /Spell Resistance/);
});

test("combat summary preserves named defense surfaces when values are missing", () => {
    const primaryOnly = renderCombatMechanicsSummary({
        defenses: { primaryKey: "ac", values: [mechanical("ac", "Armor Class", "18")] }
    });
    const text = visibleText(primaryOnly);
    assert.match(text, /Armor Class/);
    assert.match(text, /Touch Armor Class/);
    assert.match(text, /Flat-Footed Armor Class/);
    assert.match(text, /Damage Reduction/);
    assert.match(text, /Spell Resistance/);
    assert.equal(byAttribute(primaryOnly, "data-sheet-scaffold-key", "touch-armor-class").length, 1);
});

test("null mechanics projection retains the full named combat scaffold with neutral dashes", () => {
    const rendered = renderCombatMechanicsSummary(null);
    const text = visibleText(rendered);
    assert.equal(rendered.getAttribute("data-combat-mechanics-state"), "unavailable");
    for (const label of [
        "Armor Class",
        "Touch Armor Class",
        "Flat-Footed Armor Class",
        "Damage Reduction",
        "Spell Resistance",
        "Fortitude Save",
        "Reflex Save",
        "Will Save",
        "Hit Points",
        "Nonlethal Damage",
        "Base Attack Bonus",
        "Grapple Modifier"
    ]) {
        assert.ok(text.includes(label), label);
    }
    assert.ok(byClass(rendered, "dd-mechanic-value--scaffold").length >= 12);
});

test("combat summary groups defenses and saving throws using compact 3.x-style relationships", () => {
    const rendered = renderCombatMechanicsSummary({
        defenses: {
            primaryKey: "ac",
            values: [
                mechanical("ac", "Armor Class", "18"),
                mechanical("defense.ac.touch", "Touch Armor Class", "13"),
                mechanical("defense.ac.flat-footed", "Flat-Footed Armor Class", "15"),
                mechanical("defense.damage-reduction", "Damage Reduction", "5 / magic"),
                mechanical("defense.spell-resistance", "Spell Resistance", "17")
            ]
        },
        savingThrows: [
            mechanical("save.fortitude", "Fortitude Save", "+8"),
            mechanical("save.reflex", "Reflex Save", "+5"),
            mechanical("save.will", "Will Save", "+7")
        ]
    });
    assert.equal(byAttribute(rendered, "data-combat-group", "defense").length, 1);
    assert.equal(byAttribute(rendered, "data-combat-group", "saves").length, 1);
    assert.equal(byClass(rendered, "dd-saving-throw").length, 3);
});

test("movement presentation gives all five standard speeds fixed in-card slots", () => {
    const rendered = renderMovementValues([
        mechanical("movement.fly", "Fly", "60 ft."),
        mechanical("movement.walk", "Walk", "30 ft."),
        mechanical("movement.swim", "Swim", "20 ft."),
        mechanical("movement.climb", "Climb", "15 ft."),
        mechanical("movement.burrow", "Burrow", "10 ft.")
    ]);

    assert.equal(rendered.getAttribute("data-movement-state"), "resolved");
    const primary = byAttribute(rendered, "data-movement-primary", "movement.walk");
    assert.equal(primary.length, 1);
    assert.match(visibleText(primary[0]), /Walk\s+30 ft\./);
    assert.equal(byAttribute(rendered, "data-movement-mode", "burrow").length, 1);
    assert.equal(byAttribute(rendered, "data-movement-mode", "climb").length, 1);
    assert.equal(byAttribute(rendered, "data-movement-mode", "fly").length, 1);
    assert.equal(byAttribute(rendered, "data-movement-mode", "swim").length, 1);
    assert.match(visibleText(rendered), /Burrow\s+10 ft\./);
    assert.match(visibleText(rendered), /Climb\s+15 ft\./);
    assert.match(visibleText(rendered), /Fly\s+60 ft\./);
    assert.match(visibleText(rendered), /Swim\s+20 ft\./);
    assert.equal(byTag(rendered, "details").length, 0);
});

test("movement presentation keeps unresolved standard speeds visible without inventing values", () => {
    const rendered = renderMovementValues([
        mechanical("movement.fly", "Fly", "40 ft.")
    ]);

    assert.equal(byAttribute(rendered, "data-movement-primary", "movement.walk").length, 1);
    for (const mode of ["burrow", "climb", "fly", "swim"]) {
        assert.equal(byAttribute(rendered, "data-movement-mode", mode).length, 1);
    }
    assert.match(visibleText(rendered), /Walk\s+-/);
    assert.match(visibleText(rendered), /Burrow\s+-/);
    assert.match(visibleText(rendered), /Climb\s+-/);
    assert.match(visibleText(rendered), /Fly\s+40 ft\./);
    assert.match(visibleText(rendered), /Swim\s+-/);
});

test("nonstandard movement modes remain available in an additional-movement disclosure", () => {
    const rendered = renderMovementValues([
        mechanical("movement.walk", "Walk", "30 ft."),
        mechanical("movement.phase", "Phase", "15 ft."),
        mechanical("movement.glide", "Glide", "45 ft.")
    ]);

    const details = byTag(rendered, "details");
    assert.equal(details.length, 1);
    assert.match(visibleText(details[0]), /Additional movement/);
    assert.equal(byAttribute(details[0], "data-mechanic-key", "movement.phase").length, 1);
    assert.equal(byAttribute(details[0], "data-mechanic-key", "movement.glide").length, 1);
    assert.match(visibleText(details[0]), /Phase\s+15 ft\./);
    assert.match(visibleText(details[0]), /Glide\s+45 ft\./);
    assert.equal(byAttribute(details[0], "data-movement-mode", "burrow").length, 0);
});
test("hit point adjustment reuses the combat tracker behavior without imposing a 5e zero floor", () => {
    assert.equal(adjustCurrentHitPoints(12, 30, 5, -1), 7);
    assert.equal(adjustCurrentHitPoints(5, 30, 12, -1), -7);
    assert.equal(adjustCurrentHitPoints(27, 30, 8, 1), 30);
    assert.equal(adjustCurrentHitPoints(null, 30, 5, -1), null);
});

test("editable Hit Points card exposes direct and modifier controls while keeping max read-only", () => {
    const saved = [];
    const rendered = renderHealthMechanicsCard({
        healthTracks: [
            { key: "hp", label: "Hit Points", role: "hit-points", maximum: 30 }
        ]
    }, {
        currentHitPoints: 12,
        onSetCurrentHitPoints: value => saved.push(value)
    });

    assert.equal(byAttribute(rendered, "data-health-editor", "true").length, 1);
    assert.match(visibleText(rendered), /Current\s+12/);
    assert.match(visibleText(rendered), /Maximum\s+30/);
    assert.match(visibleText(rendered), /Adjust HP/);
    assert.match(visibleText(rendered), /Max HP\s+30/);

    const inputs = byClass(rendered, "dd-health-editor__input");
    const buttons = action => byAttribute(rendered, "data-health-action", action);
    inputs[1].value = "15";
    buttons("subtract")[0].dispatchEvent({ type: "click" });
    assert.equal(saved.at(-1), -3);

    inputs[1].value = "50";
    buttons("add")[0].dispatchEvent({ type: "click" });
    assert.equal(saved.at(-1), 30);

    inputs[0].value = "-8";
    buttons("set")[0].dispatchEvent({ type: "click" });
    assert.equal(saved.at(-1), -8);
});

test("recovery d20 UI preserves physical dice entry and exposes a manual roll-mode override", async () => {
    const source = await readFile(new URL("../src/features/health/health.ts", import.meta.url), "utf8");
    assert.match(source, /normalizeD20RollMode\(roll\.rollMode\)/);
    assert.match(source, /data-roll-mode-override/);
    assert.match(source, /Physical dice: enter the selected result directly/);
    assert.match(source, /input\.placeholder = "Enter result from physical dice or use the roller"/);
    assert.match(source, /rollD20\(normalizeD20RollMode\(mode\.value\)\)/);
    assert.doesNotMatch(source, /choose the Emphasis result manually/);
});

test("recovery controls render nothing when Rules Core supplies no procedures", () => {
    assert.equal(renderRecoveryControls(undefined, false, false, undefined), null);
    assert.equal(renderRecoveryControls([], false, false, undefined), null);
});

test("recovery controls use Rules Core procedure identity, labels, roles, and applicability", () => {
    const calls = [];
    const rendered = renderRecoveryControls([
        {
            procedureKey: "recovery.short.fixture",
            displayName: "Take a Breather",
            presentationRole: "short-rest",
            applicabilityState: "applicable"
        },
        {
            procedureKey: "recovery.long.fixture",
            displayName: "Full Recovery",
            presentationRole: "long-rest",
            applicabilityState: "not-applicable"
        }
    ], false, false, key => calls.push(key));
    assert.ok(rendered);

    const shortRest = byAttribute(rendered, "data-recovery-procedure", "recovery.short.fixture")[0];
    const longRest = byAttribute(rendered, "data-recovery-procedure", "recovery.long.fixture")[0];
    assert.ok(shortRest);
    assert.ok(longRest);
    assert.equal(shortRest.textContent, "Take a Breather");
    assert.equal(longRest.textContent, "Full Recovery");
    assert.equal(shortRest.getAttribute("data-rest-action"), "short");
    assert.equal(longRest.getAttribute("data-rest-action"), "long");
    assert.equal(shortRest.disabled, false);
    assert.equal(longRest.disabled, true);

    shortRest.dispatchEvent({ type: "click" });
    assert.deepEqual(calls, ["recovery.short.fixture"]);
});

test("read-only Hit Points card omits mutation controls", () => {
    const rendered = renderHealthMechanicsCard(null, {
        currentHitPoints: 10,
        readOnly: true,
        onSetCurrentHitPoints() {}
    });
    assert.equal(byAttribute(rendered, "data-health-editor", "true").length, 0);
    assert.match(visibleText(rendered), /Current\s+10/);
});

test("combat summary keeps HP, temporary HP, and nonlethal damage independent", () => {
    const rendered = renderCombatMechanicsSummary({
        healthTracks: [
            { key: "hp", label: "Hit Points", role: "hit-points", current: 20, maximum: 30 },
            { key: "temp", label: "Temporary HP", role: "temporary-hit-points", current: 4 },
            { key: "nonlethal", label: "Nonlethal Damage", role: "nonlethal-damage", current: 6 }
        ]
    });
    assert.equal(byAttribute(rendered, "data-health-track-role", "temporary-hit-points").length, 1);
    assert.equal(byAttribute(rendered, "data-health-track-role", "nonlethal-damage").length, 1);
});

test("BAB, maneuver value, and Proficiency Bonus can coexist without equivalence logic", () => {
    const rendered = renderCombatMechanicsSummary({
        combatFundamentals: [
            mechanical("bab", "Base Attack Bonus", "+6/+1"),
            mechanical("grapple", "Grapple", "+10"),
            mechanical("proficiency", "Proficiency Bonus", "+3")
        ]
    });
    assert.match(visibleText(rendered), /Base Attack Bonus/);
    assert.match(visibleText(rendered), /Grapple/);
    assert.match(visibleText(rendered), /Proficiency Bonus/);
});

test("Initiative is promoted to the quick-stat surface and omitted from the lower combat group", () => {
    const values = [
        mechanical("combat.base-attack-bonus", "Base Attack Bonus", "+6/+1"),
        mechanical("combat.initiative", "Initiative", "+4")
    ];
    const initiative = findInitiativeValue(values);
    assert.ok(initiative);
    assert.equal(initiative.key, "combat.initiative");

    const quick = renderQuickMechanicalValue(initiative);
    assert.equal(byAttribute(quick, "data-mechanic-key", "combat.initiative").length, 1);
    assert.match(visibleText(quick), /\+4/);

    const summary = renderCombatMechanicsSummary({ combatFundamentals: values });
    assert.match(visibleText(summary), /Base Attack Bonus/);
    assert.doesNotMatch(visibleText(summary), /Initiative/);
});

test("minimal attacks stay sparse while rich attacks expose optional critical, range, and ammunition fields", () => {
    const minimal = renderActionsPresentation([{ key: "simple", name: "Strike", damage: "1d8" }]);
    assert.doesNotMatch(visibleText(minimal), /Critical|Ammunition|Reach/);
    const rich = renderActionsPresentation([{
        key: "rich", name: "Longbow", actionType: "Attack",
        attackOrCheck: mechanical("attack", "Attack", "+8"),
        damage: "1d8+3", damageType: "piercing",
        criticalRange: "19-20", criticalMultiplier: "x3",
        range: "100 ft.", ammunition: "20 arrows"
    }]);
    assert.match(visibleText(rich), /Critical/);
    assert.match(visibleText(rich), /19-20 \/ x3/);
    assert.match(visibleText(rich), /Ammunition/);
});

test("procedure renderer accepts arbitrary component counts and displays only backend-supplied combined result", () => {
    const procedure = renderProcedure({
        key: "procedure", name: "Field Procedure",
        components: [0, 1, 2].map(index => ({
            key: `check-${index}`,
            name: `Step ${index + 1}`,
            effectiveModifierOrResult: mechanical(`mod-${index}`, "Modifier", `+${index + 2}`)
        })),
        result: { key: "result", label: "Outcome", value: "Backend result" }
    });
    assert.equal(byClass(procedure, "dd-check-card").length, 3);
    assert.match(visibleText(procedure), /Backend result/);
});

test("supplemental rules are omitted from the Character Sheet until a dedicated workflow exists", () => {
    const attribution = {
        key: "fixture-public",
        label: "Fixture Public Rules",
        detail: "Rules by Fixture Publisher · 5e · 2026-09-19",
        officialUrl: "https://example.test/public-rules",
        linkLabel: "Official rules",
        presentationRequired: true
    };
    const supplementalCheck = {
        key: "external",
        name: "External Check",
        supplemental: true,
        sourceAttributions: [attribution]
    };
    const rendered = renderChecksAndProceduresPresentation(
        [
            { key: "core", name: "Core Check" },
            supplementalCheck
        ],
        [{
            key: "external-procedure",
            name: "External Procedure",
            components: [supplementalCheck],
            supplemental: true,
            sourceAttributions: [attribution]
        }]
    );

    assert.match(visibleText(rendered), /Core Check/);
    assert.doesNotMatch(visibleText(rendered), /External Check|External Procedure|Fixture Public Rules/);
    assert.equal(byClass(rendered, "dd-check-procedure-presentation__supplemental").length, 0);
    assert.equal(byAttribute(rendered, "data-check-key", "external").length, 0);
});

test("supplemental-only mechanics leave a neutral empty state instead of exposing an incomplete subsystem", () => {
    const rendered = renderChecksAndProceduresPresentation(
        [{ key: "external", name: "External Check", supplemental: true }],
        []
    );
    assert.equal(rendered.getAttribute("data-check-procedure-state"), "resolved");
    assert.match(visibleText(rendered), /-/);
    assert.doesNotMatch(visibleText(rendered), /External Check/);
});

test("source attribution renders the official link supplied by data and has no source-specific assumption", async () => {
    const rendered = renderSourceAttributions([{
        key: "external", label: "External rules publisher",
        officialUrl: "https://example.test/official", linkLabel: "Official rules"
    }]);
    const links = byTag(rendered, "a");
    assert.equal(links.length, 1);
    assert.equal(links[0].href, "https://example.test/official");
    assert.equal(links[0].textContent, "Official rules");

    const genericSource = await readFile(new URL("../src/ui/source-attribution.ts", import.meta.url), "utf8");
    const mechanicsSource = await readFile(new URL("../src/ui/mechanics-components.ts", import.meta.url), "utf8");
    const procedureSource = await readFile(new URL("../src/ui/procedure-components.ts", import.meta.url), "utf8");
    assert.doesNotMatch(genericSource + mechanicsSource + procedureSource, /Loot Tavern|Harvest Assessment|Carving/i);
});


test("health track uses the standard mechanic value label and value classes", () => {
    const rendered = renderCombatMechanicsSummary({
        healthTracks: [{ key: "hp", label: "Hit Points", role: "hit-points", current: 7, maximum: 12 }]
    });
    const hp = byAttribute(rendered, "data-health-track-key", "hp")[0];
    assert.ok(hp);
    assert.equal(byClass(hp, "dd-mechanic-value__label").length, 1);
    assert.equal(byClass(hp, "dd-mechanic-value__value").length, 1);
    assert.equal(byClass(hp, "dd-mechanic-value-_label").length, 0);
    assert.equal(byClass(hp, "dd-mechanic-value-_value").length, 0);
});

test("source attribution only links valid HTTPS external URLs and retains invalid attribution text", () => {
    assert.equal(getSafeExternalSourceUrl("https://example.test/rules"), "https://example.test/rules");
    assert.equal(getSafeExternalSourceUrl("http://example.test/rules"), null);
    assert.equal(getSafeExternalSourceUrl("javascript:alert(1)"), null);
    assert.equal(getSafeExternalSourceUrl("not a url"), null);

    const rendered = renderSourceAttributions([
        { key: "good", label: "Safe source", officialUrl: "https://example.test/rules" },
        { key: "script", label: "Unsafe source", detail: "Attribution remains", officialUrl: "javascript:alert(1)" },
        { key: "bad", label: "Malformed source", officialUrl: "not a url" }
    ]);
    assert.equal(byTag(rendered, "a").length, 1);
    assert.match(visibleText(rendered), /Safe source/);
    assert.match(visibleText(rendered), /Unsafe source/);
    assert.match(visibleText(rendered), /Attribution remains/);
    assert.match(visibleText(rendered), /Malformed source/);
});


test("native AC profile identities survive baseline-qualified labels", () => {
    const card = renderArmorClassQuickCard({
        defenses: { primaryKey: "ac.normal", values: [
            mechanical("ac.normal", "Armor Class (baseline)", "12"),
            mechanical("ac.touch", "Touch AC (baseline)", "12"),
            mechanical("ac.flat-footed", "Flat-Footed AC (baseline)", "10"),
            mechanical("ac.touch-flat-footed", "Touch Flat-Footed AC (baseline)", "10")
        ] }
    });
    for (const key of ["ac.normal", "ac.touch", "ac.flat-footed", "ac.touch-flat-footed"])
        assert.equal(byAttribute(card, "data-mechanic-key", key).length, 1);
});

test("persistent Competency levels are not ordinary check modifiers", () => {
    const targets = ordinaryCheckTargets({ competencies: { entries: [
        { key: "skill.arcana", label: "Arcana", effectiveValue: 3 },
        { key: "competency.cooking", label: "Cooking", effectiveValue: 0 },
        { key: "competency.smithing", label: "Smithing", effectiveValue: 2,
            activityCheckModifier: 5, activityCheckAbility: "intelligence" }
    ] } });
    assert.deepEqual(targets.map(target => [target.key, target.modifier]), [
        ["training:skill.arcana", 3]
    ]);
    assert.ok(!targets.some(target => target.key.startsWith("training:competency.")));
});

test("action filters follow native metadata and preserve unknown activation categories", () => {
    const rendered = renderActionsPresentation([
        { key: "sword", name: "Longsword", actionType: "action",
            attackOrCheck: mechanical("attack.sword", "Attack", "+8"), damage: "1d8", damageType: "slashing" },
        { key: "ward", name: "Ward", actionType: "reaction" },
        { key: "heal", name: "Heal", actionType: "special-action" },
        { key: "unknown", name: "Unknown" },
        { key: "save", name: "Save-based spell", actionType: "action",
            attackOrCheck: mechanical("spell.dc", "Save DC", "15") }
    ], { projection: { actions: [
        { actionKey: "sword", attackMechanicKey: "attack.sword" },
        { actionKey: "ward", resourceKey: "resource.ward", resourceCost: 1, state: "resolved" },
        { actionKey: "save", attackMechanicKey: "spell.dc" }
    ], mechanics: [
        { mechanicKey: "attack.sword", displayName: "Attack", kind: "attack-bonus" },
        { mechanicKey: "spell.dc", displayName: "Save DC", kind: "spell-save-dc" }
    ], resources: [{ resourceKey: "resource.ward", displayName: "Ward Uses", state: "resolved", currentValue: 0, maximumValue: 2 }] } });
    const row = key => byAttribute(rendered, "data-action-row-key", key)[0];
    const click = key => byAttribute(rendered, "data-action-filter", key)[0].dispatchEvent({ type: "click" });
    assert.equal(byTag(rendered, "table").length, 1);
    assert.equal(byAttribute(rendered, "data-action-key", "sword").length, 1);
    assert.match(visibleText(row("ward")), /Ward Uses: 0 \/ 2/);
    const wardDetail = byAttribute(rendered, "data-action-key", "ward")[0];
    wardDetail.popoverOpen = true;
    click("attack");
    assert.equal(wardDetail.popoverOpen, false);
    assert.equal(row("sword").hidden, false);
    assert.equal(row("ward").hidden, true);
    assert.equal(row("save").hidden, true);
    click("limited-use");
    assert.equal(row("sword").hidden, true);
    assert.equal(row("ward").hidden, false);
    click("type:special-action");
    assert.equal(row("heal").hidden, false);
    assert.equal(row("unknown").hidden, true);
    click("all");
    assert.ok(["sword", "ward", "heal", "unknown", "save"].every(key => row(key).hidden === false));
});

test("limited-use actions delegate explicit resource expenditure to the existing handler", () => {
    const actions = [{ key: "ward", name: "Ward", actionType: "reaction" }];
    const projection = {
        actions: [{ actionKey: "ward", resourceKey: "resource.ward", resourceCost: 2, state: "resolved" }],
        resources: [{ resourceKey: "resource.ward", displayName: "Ward Uses", state: "resolved", currentValue: 3, maximumValue: 4 }]
    };
    const calls = [];
    const options = { projection, readOnly: false, onSpendResource: (...args) => calls.push(args) };
    const findSpend = root => byTag(root, "button").find(button => button.textContent === "Spend 2 Ward Uses");
    const rendered = renderActionsPresentation(actions, options);
    const spend = findSpend(rendered);
    assert.equal(spend.disabled, false);
    spend.dispatchEvent({ type: "click" });
    assert.deepEqual(calls, [["resource.ward", 2]]);
    assert.equal(findSpend(renderActionsPresentation(actions, { ...options, readOnly: true })), undefined);
    assert.equal(findSpend(renderActionsPresentation(actions, { ...options, resourceMutationPending: true })).disabled, true);
    assert.equal(findSpend(renderActionsPresentation(actions, { ...options, projection: {
        ...projection, resources: [{ ...projection.resources[0], currentValue: 0 }]
    }})).disabled, true);
});

test("unavailable action projection is distinct from a resolved empty action list", () => {
    const unavailable = renderActionsPresentation(undefined);
    const empty = renderActionsPresentation([]);
    assert.equal(unavailable.getAttribute("data-action-state"), "unavailable");
    assert.match(visibleText(unavailable), /Action projection unavailable/);
    assert.equal(empty.getAttribute("data-action-state"), "resolved");
    assert.match(visibleText(empty), /No actions available/);
});

test("attack roll controls consume the matching native modifier and explicit mode, not a DC or unresolved value", () => {
    const actions = [{ key: "sword", name: "Longsword", actionType: "action",
        attackOrCheck: mechanical("attack.sword", "Attack", "+8", { effectiveValue: 8 }) }];
    const projection = {
        actions: [{ actionKey: "sword", attackMechanicKey: "attack.sword", state: "resolved",
            attackResolution: { rollMode: "advantage", targetStateKeys: [] } }],
        mechanics: [{ mechanicKey: "attack.sword", displayName: "Attack", kind: "attack-bonus", state: "resolved", numericValue: 8 }]
    };
    const options = { projection, readOnly: false };
    const rendered = renderActionsPresentation(actions, options);
    const trigger = byAttribute(rendered, "data-action-roll", "sword")[0];
    const automatic = byAttribute(rendered, "data-action-roll-mode", "automatic")[0];
    assert.ok(trigger);
    assert.equal(trigger.getAttribute("aria-controls"), trigger.getAttribute("popovertarget"));
    assert.ok(byClass(rendered, "dd-floating-card").every(card => card.getAttribute("popover") === "auto"));
    assert.equal(automatic.textContent, "Roll (Advantage)");
    assert.equal(byAttribute(rendered, "data-action-roll-mode", "emphasis").length, 1);
    automatic.dispatchEvent({ type: "click" });
    assert.match(visibleText(byAttribute(rendered, "data-action-roll-result", "sword")[0]), /Advantage.*\+ 8 = \d+/);
    const noRoll = (input, control) => assert.equal(byAttribute(renderActionsPresentation(input, control),
        "data-action-roll", "sword").length, 0);
    noRoll(actions, { ...options, armorRolls: { trainingResolved: false, affectedSkills: [] } });
    for (const kind of ["attack-bonus", "spell-attack"]) {
        const untrained = renderActionsPresentation(actions, {
            ...options,
            projection: { ...projection,
                actions: [{ ...projection.actions[0], attackResolution: {
                    ...projection.actions[0].attackResolution, sourceKind: kind === "attack-bonus" ? "weapon" : "spell"
                } }],
                mechanics: [{ ...projection.mechanics[0], kind }] },
            armorRolls: { trainingResolved: true, attackAdjustment: -3, affectedSkills: [] }
        });
        byAttribute(untrained, "data-action-roll-mode", "automatic")[0].dispatchEvent({ type: "click" });
        assert.match(visibleText(byAttribute(untrained, "data-action-roll-result", "sword")[0]), /Advantage.*\+ 5 = \d+/);
    }
    const armorRolls = { trainingResolved: true, attackAdjustment: -3, affectedSkills: [] };
    noRoll(actions, { ...options, armorRolls }); // generic source is not established
    for (const sourceKind of ["unarmed", "natural"]) {
        const sourceProjection = { ...projection, actions: [{ ...projection.actions[0],
            attackResolution: { ...projection.actions[0].attackResolution, sourceKind } }] };
        for (const restrictions of [armorRolls, { trainingResolved: false, affectedSkills: [] }]) {
            const exempt = renderActionsPresentation(actions, { ...options, projection: sourceProjection, armorRolls: restrictions });
            byAttribute(exempt, "data-action-roll-mode", "automatic")[0].dispatchEvent({ type: "click" });
            assert.match(visibleText(byAttribute(exempt, "data-action-roll-result", "sword")[0]), /Advantage.*\+ 8 = \d+/);
        }
    }
    noRoll(actions, { ...options, readOnly: true });
    noRoll(actions, { ...options, projection: { ...projection, mechanics: [
        { ...projection.mechanics[0], kind: "spell-save-dc" }
    ] } });
    noRoll(actions, { ...options, projection: { ...projection, mechanics: [
        { ...projection.mechanics[0], state: "unresolved" }
    ] } });
    noRoll(actions, { ...options, projection: { ...projection, mechanics: [
        { ...projection.mechanics[0], numericValue: 7 }
    ] } });
    noRoll(actions, { ...options, projection: { ...projection, actions: [
        { ...projection.actions[0], attackResolution: { rollMode: "unknown", targetStateKeys: [] } }
    ] } });
    noRoll([{ ...actions[0], attackOrCheck: mechanical("attack.sword", "Attack", "+8") }], options);
});

test("native partial candidates use attack and limited-use filters without claiming executable mechanics", () => {
    const actions = [
        { key: "weapon:a", name: "Longsword", actionKind: "attack", actionStatus: "partial",
            unresolvedReason: "Weapon mechanics unavailable", sourceOccurrenceId: "a" },
        { key: "feature:rite", name: "Rite", actionKind: "activity", actionType: "other",
            actionStatus: "partial", limitedUse: true, description: "One minute",
            unresolvedReason: "Ledger unavailable" }
    ];
    const root = renderActionsPresentation(actions, { coverageStatus: "partial", readOnly: false });
    assert.equal(root.getAttribute("data-action-state"), "partial");
    assert.match(visibleText(root), /Action coverage is incomplete/);
    assert.match(visibleText(root), /Weapon mechanics unavailable/);
    assert.match(visibleText(root), /Ledger unavailable/);
    assert.match(visibleText(root), /Limited use · balance unavailable/);
    assert.equal(byAttribute(root, "data-action-roll", "weapon:a").length, 0);
    assert.equal(byTag(root, "button").some(button => button.textContent.startsWith("Spend")), false);
    byAttribute(root, "data-action-filter", "attack")[0].dispatchEvent({ type: "click" });
    assert.equal(byAttribute(root, "data-action-row-key", "feature:rite")[0].hidden, true);
    byAttribute(root, "data-action-filter", "limited-use")[0].dispatchEvent({ type: "click" });
    assert.equal(byAttribute(root, "data-action-row-key", "weapon:a")[0].hidden, true);
    const empty = renderActionsPresentation([], { coverageStatus: "partial" });
    assert.match(visibleText(empty), /No supported action entries/);
});


test("shared card restoration and contextual invoker switching use the native source", () => {
    const panel = new FakeElement("section");
    panel.ownerDocument = { documentElement: { clientWidth: 1000, clientHeight: 800 } };
    panel.isConnected = true;
    panel.offsetWidth = 300;
    panel.offsetHeight = 200;
    panel.matches = selector => selector === ":popover-open" && !!panel.popoverOpen;
    panel.closest = () => null;
    const calls = [];
    panel.showPopover = ({ source }) => { calls.push(["show", source]); panel.popoverOpen = true; };
    panel.hidePopover = () => { calls.push(["hide"]); panel.popoverOpen = false; };
    function trigger() {
        const result = new FakeElement("button");
        result.isConnected = true;
        result.closest = () => null;
        result.getBoundingClientRect = () => ({ left: 50, top: 50, bottom: 80 });
        return result;
    }
    const first = trigger(), second = trigger();
    prepareFloatingCard(panel, "Test");
    bindFloatingCard(first, panel);
    restoreFloatingCard(panel);
    assert.deepEqual(calls, [["show", first]]);
    assert.equal(first.getAttribute("aria-expanded"), "true");
    showFloatingCard(panel, second);
    assert.deepEqual(calls, [["show", first], ["hide"], ["show", second]]);
    assert.equal(first.getAttribute("aria-expanded"), "false");
    assert.equal(second.getAttribute("aria-expanded"), "true");
    panel.hidePopover();
    panel.closest = () => ({ hidden: true });
    restoreFloatingCard(panel);
    assert.equal(panel.popoverOpen, false);
});

test("ordinary damage rolls are independent and unsupported formulas remain reference-only", async () => {
    const { readOrdinaryDamageDice, rollOrdinaryDamage } = await import("../.test-dist/features/actions/damage-roll.js");
    assert.deepEqual(readOrdinaryDamageDice("2d6 − 1"), { count: 2, sides: 6, modifier: -1 });
    assert.deepEqual(rollOrdinaryDamage(readOrdinaryDamageDice("1d4 + 2"), () => 3), { dice: [3], total: 5 });
    for (const text of ["1d4 or 1d6", "1d6 + STR", "1d6 + 2d4", "0d6", "1d0", "99d6"]) {
        assert.equal(readOrdinaryDamageDice(text), null);
    }
    const row = key => ({ key, name: key, actionType: "attack", actionStatus: "resolved", damage: "1d6" });
    const actions = renderActionsPresentation([
        row("simple"),
        { ...row("unresolved"), actionStatus: "unresolved" },
        { ...row("conditional"), damage: "1d6 or 1d8" }
    ], { readOnly: false });
    assert.equal(byAttribute(actions, "data-action-damage-roll", "simple").length, 1);
    assert.equal(byAttribute(actions, "data-action-damage-roll", "unresolved").length, 0);
    assert.equal(byAttribute(actions, "data-action-damage-roll", "conditional").length, 0);
    assert.equal(byAttribute(renderActionsPresentation([row("archived")], { readOnly: true }),
        "data-action-damage-roll", "archived").length, 0);
});

test("Sheet damage is sent only on a separate explicit click after a typed roll", async () => {
    const { sheetDamageDraftKey, takeSheetDamageDraft } = await import("../.test-dist/features/actions/sheet-damage-draft.js");
    const prior = globalThis.window;
    const state = new Map();
    globalThis.window = { localStorage: {
        getItem: key => state.get(key) ?? null,
        setItem: (key, value) => state.set(key, value),
        removeItem: key => state.delete(key)
    }};
    try {
        const rendered = renderActionsPresentation([{
            key: "eldritch", name: "Eldritch Blast", actionType: "attack", actionStatus: "resolved",
            ordinaryDamage: [{ profileId: "beam", count: 1, sides: 10, modifier: 0, damageType: "force", delivery: "spell" }]
        }], {readOnly: false});
        const button = name => byTag(rendered, "button").find(button => button.textContent === name);
        const send = button("Send to Tracker");
        assert.equal(send.disabled, true);
        button("Roll damage").dispatchEvent({type: "click"});
        assert.equal(send.disabled, false);
        assert.equal(state.has(sheetDamageDraftKey), false);
        send.dispatchEvent({type: "click"});
        const draft = takeSheetDamageDraft(window.localStorage, Date.now());
        assert.equal(draft.action, "Eldritch Blast");
        assert.equal(draft.option, "Per beam");
        assert.equal(draft.type, "force");
        assert.ok(draft.total >= 1 && draft.total <= 10);
    } finally {
        if (prior === undefined) delete globalThis.window;
        else globalThis.window = prior;
    }
});

test("the Sheet stages each Tracker damage type but only applies the reviewed amount", async () => {
    const { renderHealthQuickCard } = await import("../.test-dist/features/health/health.js");
    const { writeEncounterDamageDraft, peekEncounterDamageDraft } = await import("../.test-dist/features/health/encounter-damage-draft.js");
    const prior = globalThis.window;
    const records = new Map();
    globalThis.window = { localStorage: {
        getItem: key => records.get(key) ?? null,
        setItem: (key, value) => records.set(key, value),
        removeItem: key => records.delete(key)
    }};
    try {
        const changes = [];
        const card = renderHealthQuickCard(null, {currentHitPoints: 11,onSetCurrentHitPoints: n=>changes.push(n)});
        const receive = byTag(card, "button").find(b=>b.textContent==="Use Tracker damage");
        const amount = byAttribute(card, "aria-label", "Hit point adjustment amount")[0];
        const damage = byAttribute(card, "data-health-action", "damage")[0];
        const now = Date.now();
        assert.ok(writeEncounterDamageDraft(window.localStorage,{version:1,action:"Wolf · bite",
            parts:[{type:"piercing",total:4},{type:"poison",total:2}],createdAt:now},now));
        receive.dispatchEvent({type:"click"});
        assert.equal(amount.value,"6");
        assert.match(visibleText(card), /4 piercing \+ 2 poison/);
        assert.deepEqual(changes,[]);
        assert.ok(peekEncounterDamageDraft(window.localStorage, now), "rerendering before confirmation must not consume it");
        const refreshed = renderHealthQuickCard(null, {currentHitPoints: 11,onSetCurrentHitPoints: n=>changes.push(n)});
        byTag(refreshed,"button").find(b=>b.textContent==="Use Tracker damage").dispatchEvent({type:"click"});
        assert.equal(byAttribute(refreshed,"aria-label","Hit point adjustment amount")[0].value,"6");
        amount.value="4";
        damage.dispatchEvent({type:"click"});
        assert.deepEqual(changes,[7]);
        assert.equal(peekEncounterDamageDraft(window.localStorage, now),null);
        byAttribute(refreshed,"data-health-action","damage")[0].dispatchEvent({type:"click"});
        assert.deepEqual(changes,[7],"a second preview cannot apply the consumed draft");
        assert.equal(amount.value,"");
        damage.dispatchEvent({type:"click"});
        assert.deepEqual(changes,[7]);
        const readOnly=renderHealthQuickCard(null,{currentHitPoints:11,readOnly:true,onSetCurrentHitPoints:()=>{}});
        assert.equal(byTag(readOnly,"button").some(b=>b.textContent==="Use Tracker damage"),false);
    } finally {
        if (prior === undefined) delete globalThis.window;
        else globalThis.window = prior;
    }
});

test("native health buttons send adjudicated amounts instead of writing raw HP", async () => {
    const { renderHealthQuickCard } = await import("../.test-dist/features/health/health.js");
    const direct = [], settlements = [];
    const controls = {
        onSetCurrentHitPoints: value => direct.push(value),
        onAdjustNativeHealth: async input => { settlements.push(input); return true; }
    };
    const card = renderHealthQuickCard(null, { ...controls, currentHitPoints: 4 });
    byAttribute(card, "aria-label", "Hit point adjustment amount")[0].value = "7";
    byAttribute(card, "data-health-action", "damage")[0].dispatchEvent({type:"click"});
    assert.deepEqual(direct, []);
    assert.deepEqual(settlements, [{expectedCurrentHitPoints:4,operation:"damage",amount:7,critical:false}]);

    const dying = renderHealthQuickCard(null, { ...controls, currentHitPoints: 0 });
    byTag(dying, "input").find(input => input.type === "checkbox").checked = true;
    byAttribute(dying, "aria-label", "Hit point adjustment amount")[0].value = "1";
    byAttribute(dying, "data-health-action", "damage")[0].dispatchEvent({type:"click"});
    assert.deepEqual(settlements[1], {expectedCurrentHitPoints:0,operation:"damage",amount:1,critical:true});

    const negative = renderHealthQuickCard(null, { ...controls, currentHitPoints: -3 });
    byAttribute(negative, "aria-label", "Hit point adjustment amount")[0].value = "3";
    byAttribute(negative, "data-health-action", "heal")[0].dispatchEvent({type:"click"});
    assert.match(visibleText(negative), /correct negative Current HP/);
    assert.equal(settlements.length, 2);
    assert.deepEqual(direct, []);
});

test("First Aid records stabilization separately from HP and death-save counter edits", async () => {
    const { renderHealthQuickCard } = await import("../.test-dist/features/health/health.js");
    const submitted = [];
    const controls = {
        onSetDeathSaves: () => assert.fail("First Aid should not edit raw counters"),
        onAdjustNativeHealth: async input => { submitted.push(input); return true; }
    };
    const render = (hp, successes, failures, more = {}) => renderHealthQuickCard(null, {
        ...controls, currentHitPoints: hp, deathSaves: {successes, failures}, ...more
    });
    const button = card => byAttribute(card, "data-health-action", "stabilize")[0];
    const dying = render(0, 0, 0);
    assert.equal(button(dying).disabled, false);
    button(dying).dispatchEvent({type:"click"});
    button(dying).dispatchEvent({type:"click"});
    assert.deepEqual(submitted, [{expectedCurrentHitPoints:0, operation:"stabilize", amount:0, critical:false}]);

    const reloadedStable = render(0, 3, 0);
    assert.match(visibleText(reloadedStable), /Stable at 0 HP/);
    assert.equal(button(reloadedStable), undefined);
    const damagedAgain = render(0, 0, 1);
    assert.match(visibleText(damagedAgain), /S 0 • F 1/);
    assert.equal(button(damagedAgain).disabled, false);
    assert.equal(button(render(1, 0, 0)), undefined);
    assert.equal(button(render(0, 0, 3)), undefined);
    assert.equal(button(render(0, 0, 0, {readOnly:true})), undefined);
});
