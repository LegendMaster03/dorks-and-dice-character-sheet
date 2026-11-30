/**
 * Mirrors Rules Core's ordinary roll-selection contract for digital dice.
 * Cancelled Emphasis pairs have no selected result; without an applicable
 * special effect, the ordinary roller rerolls both dice.
 */
export type D20RollMode = "normal" | "advantage" | "disadvantage" | "emphasis";

export interface D20RollSelection {
    mode: D20RollMode;
    rolls: readonly number[];
    selectedIndex: number;
    selected: number;
    tied: boolean;
    cancelledPairs?: readonly (readonly [number, number])[];
}

export const D20_ROLL_MODES: readonly D20RollMode[] = [
    "normal",
    "advantage",
    "disadvantage",
    "emphasis"
];

export function normalizeD20RollMode(value: string | null | undefined): D20RollMode {
    const normalized = value?.trim().toLowerCase() ?? "";
    return D20_ROLL_MODES.includes(normalized as D20RollMode)
        ? normalized as D20RollMode
        : "normal";
}

export function rollModeLabel(mode: D20RollMode): string {
    switch (mode) {
        case "normal": return "Normal";
        case "advantage": return "Advantage";
        case "disadvantage": return "Disadvantage";
        case "emphasis": return "Emphasis";
    }
}

/** A null selection means that both dice cancelled. No face may be used. */
export function selectDieRoll(
    mode: D20RollMode, sides: number, first: number, second?: number
): D20RollSelection | null {
    if (!Number.isSafeInteger(sides) || sides < 1 || sides > 2147483647)
        throw new RangeError("Die sides must be a positive 32-bit integer.");
    validateDie(first, sides);
    if (mode === "normal") {
        if (second !== undefined) throw new Error("Normal rolls use exactly one die.");
        return { mode, rolls: [first], selectedIndex: 0, selected: first, tied: false };
    }
    if (second === undefined) throw new Error(`${mode} rolls require two dice.`);
    validateDie(second, sides);
    if (mode === "emphasis" && first !== second && first + second === sides + 1)
        return null;
    const score = (value: number): number => mode === "advantage" ? value :
        mode === "disadvantage" ? -value : Math.abs(2 * value - (sides + 1));
    const firstScore = score(first), secondScore = score(second);
    const selectedIndex = secondScore > firstScore ? 1 : 0;
    const rolls = [first, second] as const;
    return { mode, rolls, selectedIndex, selected: rolls[selectedIndex], tied: firstScore === secondScore };
}

export function selectD20Roll(mode: D20RollMode, first: number, second?: number): D20RollSelection | null {
    return selectDieRoll(mode, 20, first, second);
}

/** Ordinary rolling has no special cancellation effect. Preserve each cancelled pair for audit. */
export function rollDie(mode: D20RollMode, sides: number, generate: () => number = () => secureDie(sides)): D20RollSelection {
    if (!Number.isSafeInteger(sides) || sides < 1 || sides > 2147483647)
        throw new RangeError("Die sides must be a positive 32-bit integer.");
    const cancelledPairs: [number, number][] = [];
    for (;;) {
        const first = generate();
        const second = mode === "normal" ? undefined : generate();
        const selection = selectDieRoll(mode, sides, first, second);
        if (selection !== null)
            return cancelledPairs.length ? { ...selection, cancelledPairs } : selection;
        cancelledPairs.push([first, second!]);
    }
}

export function rollD20(mode: D20RollMode, generate?: () => number): D20RollSelection {
    return rollDie(mode, 20, generate);
}

export function formatD20Selection(selection: D20RollSelection): string {
    if (selection.mode === "normal") return `d20 ${selection.selected}`;
    const cancelled = selection.cancelledPairs?.map(pair => `[${pair.join(", ")}] cancelled`).join(" · ");
    const tie = selection.tied ? " · selection tie" : "";
    return `${rollModeLabel(selection.mode)} ${cancelled ? cancelled + " · " : ""}[${selection.rolls.join(", ")}] → ${selection.selected}${tie}`;
}

export function isD20RollKind(value: string | null | undefined): boolean {
    return value?.trim().toLowerCase() === "d20";
}

function validateDie(value: number, sides: number): void {
    if (!Number.isInteger(value) || value < 1 || value > sides)
        throw new RangeError(`Die results must be whole numbers from 1 through ${sides}.`);
}

function secureDie(sides: number): number {
    const buffer = new Uint32Array(1);
    const limit = Math.floor(0x100000000 / sides) * sides;
    do { crypto.getRandomValues(buffer); } while (buffer[0] >= limit);
    return (buffer[0] % sides) + 1;
}
