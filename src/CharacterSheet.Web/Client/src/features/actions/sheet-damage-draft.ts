/** Same-origin browser handoff v1. This is a scratch draft, never an HP mutation. */
export const sheetDamageDraftKey = "dorks-and-dice:sheet-damage-draft:v1";
const lifetimeMs = 5 * 60_000;

export type SheetDamageDraft = Readonly<{
    version: 1;
    action: string;
    option: string;
    type: string;
    total: number;
    createdAt: number;
}>;

export function parseSheetDamageDraft(value: unknown, now: number): SheetDamageDraft | null {
    if (!value || typeof value !== "object") return null;
    const item = value as Record<string, unknown>;
    if (item.version !== 1
        || typeof item.action !== "string" || !item.action.trim() || item.action.length > 120
        || typeof item.option !== "string" || item.option.length > 120
        || typeof item.type !== "string" || !/^[a-z][a-z0-9 ._-]{0,63}$/i.test(item.type)
        || typeof item.total !== "number" || !Number.isSafeInteger(item.total) || item.total < 1 || item.total > 1_000_000_000
        || typeof item.createdAt !== "number" || !Number.isSafeInteger(item.createdAt)
        || item.createdAt > now || now - item.createdAt >= lifetimeMs) return null;
    return {version: 1, action: item.action.trim(), option: item.option.trim(),
        type: item.type.trim(), total: item.total, createdAt: item.createdAt};
}

export function writeSheetDamageDraft(storage: Pick<Storage,"setItem">, draft: SheetDamageDraft, now: number): boolean {
    const valid = parseSheetDamageDraft(draft, now);
    if (!valid) return false;
    try {
        storage.setItem(sheetDamageDraftKey, JSON.stringify(valid));
        return true;
    } catch {
        return false;
    }
}

/** Claim on explicit import, not on tab load. Roll again or resend from Sheet if discarded. */
export function takeSheetDamageDraft(storage: Pick<Storage,"getItem" | "removeItem">, now: number): SheetDamageDraft | null {
    try {
        const raw = storage.getItem(sheetDamageDraftKey);
        if (!raw) return null;
        storage.removeItem(sheetDamageDraftKey);
        if (raw.length > 1024) return null;
        return parseSheetDamageDraft(JSON.parse(raw), now);
    } catch {
        return null;
    }
}
