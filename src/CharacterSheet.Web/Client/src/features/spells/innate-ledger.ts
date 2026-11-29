import { buildCharacterSheetApiUrl } from "../../character-api.js";
import type { HostEnvironment } from "../../host-environment.js";
import { createButton, createElement, createSectionCard } from "../../ui/components.js";
import type { SpellcastingProfileView } from "../../ui/character-mechanics.js";

type Action = "initialize" | "spend" | "short-rest" | "long-rest" | "advance";
interface LedgerResponse {
    status: string;
    revision: number | null;
    ledger: { characterLevel: number; remainingFreeCasts: Record<string, number> } | null;
}

/** Read current persisted balances before enabling any ordinary declaration.
 * The server resolves every transition and checks the saved ledger revision.
 * This panel never executes a spell or charges a separate spell-slot pool. */
export function renderInnateLedger(
    environment: HostEnvironment, characterId: string,
    profiles: readonly SpellcastingProfileView[], readOnly: boolean
): HTMLElement {
    const card = createSectionCard("Innate spell usage");
    card.setAttribute("data-innate-ledger", "true");
    const url = buildCharacterSheetApiUrl(environment,
        "/api/characters/" + encodeURIComponent(characterId) + "/state/innate-spells");
    const body = createElement("div");
    const status = createElement("p", undefined, "Load saved free-cast balances.");
    const controls = createElement("div");
    let pending = false;
    const refresh = createButton("Load innate usage", "dd-button", () => void load());
    card.append(refresh, status, body, controls);

    async function request(action?: Action, revision?: number | null, grantId?: string): Promise<LedgerResponse> {
        const response = await fetch(url, action ? {
            method: "POST", headers: { "Content-Type": "application/json" },
            body: JSON.stringify({ action, expectedRevision: revision ?? null, grantId: grantId ?? null })
        } : { cache: "no-store" });
        const data = await response.json() as LedgerResponse;
        if (!response.ok) throw new Error(data.status || "Innate spell usage unavailable");
        return data;
    }

    async function load(action?: Action, revision?: number | null, grantId?: string): Promise<void> {
        if (pending) return;
        pending = true;
        refresh.disabled = true;
        controls.replaceChildren();
        status.textContent = "Loading native usage…";
        try {
            if (action) await request(action, revision, grantId);
            const result = await request();
            body.replaceChildren();
            if (result.status === "LedgerMissing") {
                status.textContent = "No usage ledger has been initialized.";
                if (!readOnly) controls.append(createButton("Initialize innate usage", "dd-button",
                    () => void load("initialize")));
                return;
            }
            if (result.status !== "Ready" || result.ledger === null ||
                typeof result.revision !== "number")
                throw new Error("Saved innate usage is unavailable.");
            const rev = result.revision;
            status.textContent = "Saved free-cast balances at character level " + result.ledger.characterLevel +
                ". Recording use does not execute the spell.";
            for (const profile of profiles) {
                const grant = profile.key.slice("innate.".length);
                const current = result.ledger.remainingFreeCasts[grant];
                const row = createElement("div");
                row.append(createElement("strong", undefined, profile.label));
                if (typeof current === "number") {
                    row.append(createElement("p", undefined, "Free casts remaining: " + current));
                    if (!readOnly) row.append(createButton("Record free cast", "dd-button",
                        () => void load("spend", rev, grant), current <= 0));
                } else row.append(createElement("p", undefined,
                    "No saved free-cast pool; see the authored entitlement."));
                body.append(row);
            }
            if (!readOnly) controls.append(
                createButton("Record innate Short Rest", "dd-button", () => void load("short-rest", rev)),
                createButton("Record innate Long Rest", "dd-button", () => void load("long-rest", rev)),
                createButton("Synchronize level advancement", "dd-button", () => void load("advance", rev)));
        } catch (error) {
            body.replaceChildren();
            status.textContent = "Innate usage: " + (error instanceof Error ? error.message : "Unavailable") +
                ". Reload usage before retrying.";
        } finally {
            pending = false;
            refresh.disabled = false;
        }
    }
    return card;
}
