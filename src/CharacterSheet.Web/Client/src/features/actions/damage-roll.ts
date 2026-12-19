import { rollDie } from "../../dice/roll-selection.js";

export interface OrdinaryDamageDice {
    count: number;
    sides: number;
    modifier: number;
}

/** Only a single explicit dice term with an optional flat modifier is executable here.
 * Alternatives, riders, criticals, usage and target effects require separate rules. */
export function readOrdinaryDamageDice(formula: string | undefined): OrdinaryDamageDice | null {
    const match = /^(\d{1,2})d(\d{1,4})(?:\s*([+\-−])\s*(\d{1,4}))?$/i.exec(formula?.trim() ?? "");
    if (!match) return null;
    const count = Number(match[1]), sides = Number(match[2]);
    if (count < 1 || count > 40 || sides < 2 || sides > 1000) return null;
    return { count, sides, modifier: Number(match[4] ?? 0) * (match[3] === "-" || match[3] === "−" ? -1 : 1) };
}

export function rollOrdinaryDamage(damage: OrdinaryDamageDice, roll = (sides: number) => rollDie("normal", sides).selected) {
    const dice = Array.from({ length: damage.count }, () => roll(damage.sides));
    const total = dice.reduce((sum, die) => sum + die, damage.modifier);
    // Report the arithmetic only. Minimums, mitigation and outcome belong to the rules procedure.
    return { dice, total };
}
