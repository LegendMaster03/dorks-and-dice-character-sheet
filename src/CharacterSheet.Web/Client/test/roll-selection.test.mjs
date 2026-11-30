import assert from "node:assert/strict";
import test from "node:test";

import {
    formatD20Selection,
    isD20RollKind,
    normalizeD20RollMode,
    rollD20,
    rollDie,
    selectDieRoll,
    selectD20Roll
} from "../.test-dist/dice/roll-selection.js";

test("advantage selects the higher d20", () => {
    assert.equal(selectD20Roll("advantage", 6, 17).selected, 17);
});

test("disadvantage selects the lower d20", () => {
    assert.equal(selectD20Roll("disadvantage", 6, 17).selected, 6);
});

test("Emphasis is symmetric, cancels opposing faces, and keeps identical faces", () => {
    assert.equal(selectD20Roll("emphasis", 4, 13).selected, 4);
    assert.equal(selectD20Roll("emphasis", 7, 13).selected, 7);
    assert.equal(selectD20Roll("emphasis", 19, 2), null);
    assert.equal(selectD20Roll("emphasis", 1, 20), null);
    assert.equal(selectD20Roll("emphasis", 7, 7).selected, 7);
    for (const sides of [4, 6, 9, 20, 100]) {
        for (let x = 1; x <= sides; x++) {
            const y = sides + 1 - x;
            const result = selectDieRoll("emphasis", sides, x, y);
            if (x === y) assert.equal(result.selected, x);
            else assert.equal(result, null);
        }
    }
    assert.equal(selectDieRoll("emphasis", 10, 3, 9).selected, 9);
    assert.equal(selectDieRoll("emphasis", 10, 9, 3).selected, 9);
    assert.throws(() => selectDieRoll("emphasis", 6, 1, 7), RangeError);
});

test("ordinary Emphasis rerolls both dice until a valid selection and records cancellations", () => {
    const dice = [1, 20, 7, 14, 7, 7];
    const result = rollD20("emphasis", () => dice.shift());
    assert.equal(result.selected, 7);
    assert.deepEqual(result.cancelledPairs, [[1, 20], [7, 14]]);
    assert.deepEqual(result.rolls, [7, 7]);
    assert.match(formatD20Selection(result), /cancelled/);
    const d6 = [2, 5, 1, 2];
    assert.equal(rollDie("emphasis", 6, () => d6.shift()).selected, 1);
});

test("normal rolls once while modified modes roll twice", () => {
    const normalDice = [12];
    assert.deepEqual(rollD20("normal", () => normalDice.shift()).rolls, [12]);

    const disadvantageDice = [15, 3];
    const result = rollD20("disadvantage", () => disadvantageDice.shift());
    assert.deepEqual(result.rolls, [15, 3]);
    assert.equal(result.selected, 3);
});

test("d20 mode input is normalized and only explicit d20 roll kinds enable automatic selection", () => {
    assert.equal(normalizeD20RollMode("ADVANTAGE"), "advantage");
    assert.equal(normalizeD20RollMode("unknown"), "normal");
    assert.equal(isD20RollKind("d20"), true);
    assert.equal(isD20RollKind("die"), false);
});
