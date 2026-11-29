/**
 * Browser-retained retry information, not authoritative inventory state.
 * The server receipt remains the authority on whether an operation committed.
 * Keep the exact ordered payload and ID until the player starts another harvest.
 */
export interface HarvestAwardRecord {
    operationId: string;
    additions: Array<{ customName: string; quantity: number }>;
    status: "pending" | "completed";
}

type ReceiptStorage = Pick<Storage, "getItem" | "setItem" | "removeItem">;

function key(characterId: string): string {
    return `dorks-and-dice:harvesting-award:v1:${characterId}`;
}

function validRecord(value: unknown): value is HarvestAwardRecord {
    if (typeof value !== "object" || value === null) return false;
    const record = value as Partial<HarvestAwardRecord>;
    return typeof record.operationId === "string"
        && /^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/i.test(record.operationId)
        && (record.status === "pending" || record.status === "completed")
        && Array.isArray(record.additions)
        && record.additions.length > 0
        && record.additions.every(item => item !== null && typeof item === "object"
            && typeof item.customName === "string" && item.customName.trim().length > 0
            && Number.isInteger(item.quantity) && item.quantity > 0 && item.quantity <= 2147483647);
}

export function readHarvestAward(
    storage: ReceiptStorage, characterId: string
): HarvestAwardRecord | null {
    const saved = storage.getItem(key(characterId));
    if (saved === null) return null;
    let record: unknown;
    try {
        record = JSON.parse(saved);
    } catch {
        throw new Error("The saved Harvesting award record is unreadable. Review Inventory before starting another award.");
    }
    if (!validRecord(record))
        throw new Error("The saved Harvesting award record is invalid. Review Inventory before starting another award.");
    return record;
}

export function storeHarvestAward(
    storage: ReceiptStorage, characterId: string, record: HarvestAwardRecord
): void {
    if (!validRecord(record)) throw new Error("The Harvesting award has invalid inventory inputs.");
    storage.setItem(key(characterId), JSON.stringify(record));
}

export function clearCompletedHarvestAward(
    storage: ReceiptStorage, characterId: string
): void {
    const record = readHarvestAward(storage, characterId);
    if (record?.status !== "completed")
        throw new Error("Resolve the pending Harvesting award before starting another attempt.");
    storage.removeItem(key(characterId));
}
