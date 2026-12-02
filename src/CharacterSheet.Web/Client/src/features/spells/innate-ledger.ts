import { buildCharacterSheetApiUrl } from "../../character-api.js";
import type { HostEnvironment } from "../../host-environment.js";
import { createButton, createElement } from "../../ui/components.js";
import { bindFloatingCard, prepareFloatingCard } from "../../ui/floating-card.js";
import type { SpellcastingProfileView } from "../../ui/character-mechanics.js";

type Action = "initialize" | "spend" | "short-rest" | "long-rest" | "advance";
// Deduplicate overlapping initial reads from full workspace rerenders. No
// completed response is cached; the persisted ledger remains authoritative.
const pendingReads = new Map<string, Promise<LedgerResponse>>();

interface LedgerResponse {
    status: string;
    revision: number | null;
    reason?: string | null;
    ledger: { characterLevel: number; remainingFreeCasts: Record<string, number> } | null;
}

/** Read current persisted balances before enabling any ordinary declaration.
 * The server resolves every transition and checks the saved ledger revision.
 * This panel never executes a spell or charges a separate spell-slot pool. */
export function renderInnateLedger(
    environment: HostEnvironment, characterId: string,
    profiles: readonly SpellcastingProfileView[], readOnly: boolean,
    usageTargets?: ReadonlyMap<string, HTMLElement>
): HTMLElement {
    const root = createElement("div", "dd-innate-management");
    root.setAttribute("data-innate-ledger", "true");
    const trigger = createButton("Innate usage", "dd-button dd-button--secondary", () => {});
    const indicator = createElement("span", "dd-innate-management__status");
    indicator.setAttribute("role", "status");
    const card = createElement("section", "dd-innate-management__detail");
    prepareFloatingCard(card, "Innate spell usage");
    card.setAttribute("data-spell-card", "innate-usage");
    bindFloatingCard(trigger, card);
    root.append(trigger, indicator, card);
    card.append(createElement("h4", undefined, "Innate spell usage"));
    const url = buildCharacterSheetApiUrl(environment,
        "/api/characters/" + encodeURIComponent(characterId) + "/state/innate-spells");
    const body = createElement("div");
    const status = createElement("p", undefined, "Load saved free-cast balances.");
    const controls = createElement("div", "dd-innate-management__controls");
    let pending = false;
    const refresh = createButton("Load innate usage", "dd-button", () => void load());
    card.append(refresh, status, body, controls);
    status.setAttribute("role", "status");

    async function request(action?: Action, revision?: number | null, grantId?: string): Promise<LedgerResponse> {
        const response = await fetch(url, action ? {
            method: "POST", headers: { "Content-Type": "application/json" },
            body: JSON.stringify({ action, expectedRevision: revision ?? null, grantId: grantId ?? null })
        } : { cache: "no-store" });
        const data = await response.json() as LedgerResponse;
        if (!response.ok) throw new Error(explainRejection(data));
        return data;
    }

    function read(): Promise<LedgerResponse> {
        const existing = pendingReads.get(url);
        if (existing) return existing;
        const pending = request();
        pendingReads.set(url, pending);
        const clear = () => {
            if (pendingReads.get(url) === pending) pendingReads.delete(url);
        };
        void pending.then(clear, clear);
        return pending;
    }

    function explainRejection(data: LedgerResponse): string {
        switch (data.reason) {
            case "insufficient-free-casts": return "No free casts remain for this spell";
            case "spell-ledger-spell-locked": return "The spell is not yet unlocked at the saved character level";
            case "spell-ledger-free-cast-not-granted": return "This spell has no free-cast pool";
            case "spell-ledger-grant-not-selected": return "This spell is not granted by the committed Origin";
            case "committed-origin-catalog-changed":
            case "spell-ledger-course-changed":
            case "spell-ledger-snapshot-mismatch": return "The saved spell course needs reconciliation with current character progression or rules";
            case "committed_origin_source_mismatch": return "The saved Origin does not match its current native reconstruction";
            case "committed-origin-source-draft-unavailable": return "The saved Origin construction source is missing or has changed";
            case "native-class-progression-unavailable":
            case "native_character_projection_unresolved":
            case "innate_spell_advancement_history_unresolved": return "Review saved Class progression before synchronizing innate usage";
            case "spell-ledger-level-not-advanced": return "There is no new character level to synchronize";
            case "spell-ledger-revision-mismatch": return "The saved innate ledger revision has changed";
            case "spell-ledger-state-invalid": return "The saved free-cast balances do not match the native spell course";
            case "spell-free-use-formula-unresolved":
            case "spell-ledger-capacity-change-requires-policy": return "The free-use capacity is unresolved under the current rules";
            case "spell-ledger-recovery-unresolved": return "The authored recovery rule could not be resolved";
            case "saved-class-option-unmapped": return "Review an unmapped saved Class option";
            case "native-innate-ledger-contract-unavailable":
            case "native-catalog-identity-unavailable": return "The native ledger contract or ruleset is unavailable";
            default: return data.reason ? (data.status || "Unavailable") + " (" + data.reason + ")" :
                data.status || "Innate spell usage unavailable";
        }
    }

    async function load(action?: Action, revision?: number | null, grantId?: string): Promise<void> {
        if (pending) return;
        pending = true;
        refresh.disabled = true;
        controls.replaceChildren();
        body.replaceChildren();
        for (const target of usageTargets?.values() ?? []) target.replaceChildren();
        status.textContent = "Loading native usage…";
        indicator.textContent = "Loading…";
        try {
            if (action) {
                pendingReads.delete(url);
                await request(action, revision, grantId);
                pendingReads.delete(url);
            }
            const result = await read();
            body.replaceChildren();
            if (result.status === "LedgerMissing") {
                status.textContent = "No usage ledger has been initialized.";
                indicator.textContent = readOnly ? "Not initialized" : "Setup required";
                if (!readOnly) controls.append(createButton("Initialize innate usage", "dd-button",
                    () => void load("initialize")));
                return;
            }
            if (result.status !== "Ready" || result.ledger === null ||
                typeof result.revision !== "number")
                throw new Error("Saved innate usage is unavailable.");
            const rev = result.revision;
            indicator.textContent = "";
            status.textContent = "Saved free-cast balances at character level " + result.ledger.characterLevel +
                ". Recording use does not execute the spell.";
            for (const profile of profiles) {
                const grant = profile.key.slice("innate.".length);
                const current = result.ledger.remainingFreeCasts[grant];
                const target = usageTargets?.get(profile.key);
                // In the table, only explicitly rendered limited-use rows
                // have a destination. Do not recreate a separate spell list.
                if (usageTargets && !target) continue;
                const availability = profile.metadata?.find(field => field.key === "availability")?.value;
                if (availability !== undefined && availability !== "Available") continue;
                if (profile.metadata?.some(field => field.key === "at-will" && field.value === "At will")) continue;
                if (typeof current !== "number" || !Number.isSafeInteger(current) || current < 0) continue;
                const row = target ?? createElement("div");
                if (!target) row.append(createElement("strong", undefined, profile.label));
                const count = String(current);
                const control = readOnly
                    ? createElement("span", "dd-innate-row-usage__balance", count + " left")
                    : createButton("Use · " + count, "dd-button dd-button--secondary dd-innate-use",
                        () => void load("spend", rev, grant), current === 0);
                control.setAttribute("data-remaining-free-casts", count);
                control.setAttribute("aria-label", (readOnly ? "Free casts remaining: " : "Record free cast: " + profile.label + "; remaining: ") + count);
                control.setAttribute("title", "Free casts remaining: " + count + ". Records usage only.");
                row.append(control);
                if (!target) body.append(row);
            }
            if (!readOnly) controls.append(
                createButton("Record innate Short Rest", "dd-button", () => void load("short-rest", rev)),
                createButton("Record innate Long Rest", "dd-button", () => void load("long-rest", rev)),
                createButton("Synchronize level advancement", "dd-button", () => void load("advance", rev)));
        } catch (error) {
            body.replaceChildren();
            for (const target of usageTargets?.values() ?? []) target.replaceChildren();
            indicator.textContent = "Usage unavailable";
            status.textContent = "Innate usage: " + (error instanceof Error ? error.message : "Unavailable") +
                ". Reload usage before retrying.";
        } finally {
            pending = false;
            refresh.disabled = false;
        }
    }
    // Defer until the workspace is attached; discarded render trees must
    // not start network requests. The explicit reload remains available.
    queueMicrotask(() => { if (root.isConnected) void load(); });
    return root;
}
