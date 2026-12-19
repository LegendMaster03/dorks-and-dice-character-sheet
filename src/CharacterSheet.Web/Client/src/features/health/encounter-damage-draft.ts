/** Browser-local Tracker → Sheet draft. It carries a roll, not a target or authorization. */
export const encounterDamageDraftKey = "dorks-and-dice:tracker-damage-draft:v1";
const lifetimeMs = 300_000;
export type DamagePart = Readonly<{type: string; total: number}>;
export type EncounterDamageDraft = Readonly<{
    version: 1;
    action: string;
    parts: readonly DamagePart[];
    createdAt: number;
}>;

export function parseEncounterDamageDraft(value: unknown, now: number): EncounterDamageDraft | null {
    if (!value || typeof value !== "object") return null;
    const item = value as Record<string, unknown>;
    if (item.version !== 1 || typeof item.action !== "string" || !item.action.trim() || item.action.length > 160
        || typeof item.createdAt !== "number" || !Number.isSafeInteger(item.createdAt)
        || item.createdAt > now || now - item.createdAt >= lifetimeMs
        || !Array.isArray(item.parts) || !item.parts.length || item.parts.length > 20) return null;
    const parts: DamagePart[] = [];
    for (const raw of item.parts) {
        if (!raw || typeof raw !== "object") return null;
        const part = raw as Record<string, unknown>;
        if (typeof part.type !== "string" || !/^[a-z0-9][a-z0-9._-]{0,119}$/i.test(part.type)
            || typeof part.total !== "number" || !Number.isSafeInteger(part.total)
            || part.total < 0 || part.total > 1_000_000_000) return null;
        parts.push({type: part.type, total: part.total});
    }
    const sum = parts.reduce((total, part) => total + part.total, 0);
    if (sum < 1 || sum > 1_000_000_000) return null;
    return {version: 1, action: item.action.trim(), createdAt: item.createdAt, parts};
}

export function writeEncounterDamageDraft(storage: Pick<Storage,"setItem">, draft: EncounterDamageDraft, now: number): boolean {
    const valid = parseEncounterDamageDraft(draft, now);
    if (!valid) return false;
    try {
        storage.setItem(encounterDamageDraftKey, JSON.stringify(valid));
        return true;
    } catch {
        return false;
    }
}

export function takeEncounterDamageDraft(storage: Pick<Storage,"getItem"|"removeItem">, now: number): EncounterDamageDraft | null {
    try {
        const raw = storage.getItem(encounterDamageDraftKey);
        if (!raw) return null;
        storage.removeItem(encounterDamageDraftKey);
        if (raw.length > 4096) return null;
        return parseEncounterDamageDraft(JSON.parse(raw), now);
    } catch {
        return null;
    }
}


/** Previewing is non-destructive because a Sheet rerender can discard its controls. */
export function peekEncounterDamageDraft(
    storage: Pick<Storage,"getItem">,
    now: number
): EncounterDamageDraft | null {
    const raw = storage.getItem(encounterDamageDraftKey);
    if (!raw || raw.length > 4096) return null;
    try { return parseEncounterDamageDraft(JSON.parse(raw), now); }
    catch { return null; }
}

/** Only the reviewed, still-current draft may be consumed at confirmation. */
export function claimEncounterDamageDraft(
    storage: Pick<Storage,"getItem"|"removeItem">,
    expected: EncounterDamageDraft,
    now: number
): boolean {
    const current = peekEncounterDamageDraft(storage, now);
    if (!current || JSON.stringify(current) !== JSON.stringify(expected)) return false;
    storage.removeItem(encounterDamageDraftKey);
    return true;
}
