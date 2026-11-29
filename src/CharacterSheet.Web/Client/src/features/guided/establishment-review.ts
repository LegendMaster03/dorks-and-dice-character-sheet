/** Read-only consumer of Workstream B's establishment receipt. Neither a
 * missing receipt nor a resolved Guided Setup step authorizes establishment. */
import { buildCharacterSheetApiUrl, type FetchLike } from "../../character-api.js";
import type { HostEnvironment } from "../../host-environment.js";
import { createButton, createElement, createInlineState, createSectionCard } from "../../ui/components.js";

export type EstablishmentReview =
    | { kind: "idle" | "loading" | "unavailable" }
    | { kind: "not-recorded"; issues: readonly string[] }
    | { kind: "established"; deferredContent: readonly string[]; gameplayReady: boolean }
    | { kind: "blocked"; status: string; issues: readonly string[] };

const isRecord = (value: unknown): value is Record<string, unknown> =>
    value !== null && typeof value === "object" && !Array.isArray(value);
function strings(value: unknown): string[] | null {
    return Array.isArray(value) && value.every(item => typeof item === "string") ? value : null;
}

export function decodeEstablishmentReview(value: unknown): EstablishmentReview {
    if (!isRecord(value)) return { kind: "unavailable" };
    const issues = value.issues == null ? [] : strings(value.issues);
    if (!issues || typeof value.effectiveMechanicsReady !== "boolean") return { kind: "unavailable" };
    if (value.status === "NotRecorded" && value.receipt == null && !value.effectiveMechanicsReady)
        return { kind: "not-recorded", issues };
    if (["Applied", "AlreadyApplied", "AlreadyEstablished"].includes(String(value.status))) {
        const receipt = value.receipt;
        if (!isRecord(receipt) || typeof receipt.requestId !== "string" || !receipt.requestId ||
            !Number.isSafeInteger(receipt.committedCharacterRevision) ||
            !Number.isSafeInteger(receipt.committedOriginRevision) ||
            typeof receipt.establishedAt !== "string") return { kind: "unavailable" };
        const deferredContent = strings(receipt.deferredContent);
        if (!deferredContent) return { kind: "unavailable" };
        return { kind: "established", deferredContent, gameplayReady: value.effectiveMechanicsReady };
    }
    if (["VerificationUnavailable", "Blocked", "Conflict", "ProjectionUnavailable",
        "ArchivedReadOnly", "SheetNotInitialized", "InvalidRequest"].includes(String(value.status)))
        return { kind: "blocked", status: String(value.status), issues };
    return { kind: "unavailable" };
}

export function createEstablishmentReviewReader(environment: HostEnvironment, notify: () => void,
    fetcher: FetchLike = window.fetch.bind(window)) {
    let currentId: string | undefined;
    let sequence = 0;
    let current: EstablishmentReview = { kind: "idle" };
    return {
        current(characterId: string): EstablishmentReview {
            return currentId === characterId ? current : { kind: "idle" };
        },
        async load(characterId: string): Promise<void> {
            const generation = ++sequence;
            currentId = characterId;
            current = { kind: "loading" };
            notify();
            let result: EstablishmentReview;
            try {
                const response = await fetcher(buildCharacterSheetApiUrl(environment,
                    "/api/characters/" + encodeURIComponent(characterId) + "/establishment"),
                    { method: "GET", headers: { Accept: "application/json" }, cache: "no-store" });
                // 404 can mean missing endpoint or denied access. Neither means
                // that the character is new or eligible for establishment.
                if ([200, 400, 403, 409, 422, 503].includes(response.status))
                    result = decodeEstablishmentReview(await response.json());
                else result = { kind: "unavailable" };
                if (!response.ok && (result.kind === "established" || result.kind === "not-recorded"))
                    result = { kind: "unavailable" };
            } catch { result = { kind: "unavailable" }; }
            if (sequence !== generation || currentId !== characterId) return;
            current = result;
            notify();
        }
    };
}

export function renderEstablishmentReview(view: EstablishmentReview, refresh?: () => void): HTMLElement {
    const card = createSectionCard("Setup status and gameplay readiness");
    card.setAttribute("data-establishment-review", view.kind);
    if (view.kind === "established") {
        card.append(createInlineState("Establishment recorded.", "neutral"),
            createElement("p", undefined, view.gameplayReady
                ? "The server reports effective mechanics ready."
                : "Current gameplay readiness has not been verified."));
        if (view.deferredContent.length) {
            card.append(createElement("h4", undefined, "Deferred native content"));
            const list = createElement("ul");
            for (const item of view.deferredContent) list.append(createElement("li", undefined, item));
            card.append(list);
        }
    } else if (view.kind === "not-recorded") {
        card.append(createInlineState("No whole-character establishment receipt is recorded. Saved choices and independently applied Origins remain usable.", "neutral"),
            createElement("p", undefined, "Unresolved choices and unsupported mechanics remain subject to their own validation."));
    } else if (view.kind === "blocked") {
        const labels: Record<string, string> = {
            VerificationUnavailable: "Whole-character establishment status is unavailable.",
            Blocked: "Some setup requirements remain unresolved.",
            Conflict: "Character configuration changed. Refresh the review.",
            ProjectionUnavailable: "Current character verification is unavailable.",
            ArchivedReadOnly: "This character is read only.",
            SheetNotInitialized: "Character Sheet is not initialized.",
            InvalidRequest: "The establishment review request was rejected."
        };
        card.append(createInlineState(labels[view.status] ?? "Establishment verification is unavailable.", "warning"));
        if (view.issues.length) {
            const list = createElement("ul");
            for (const issue of view.issues) list.append(createElement("li", undefined, issue));
            card.append(list);
        }
    } else {
        card.append(createInlineState(view.kind === "loading" ? "Checking establishment receipt…" :
            "Establishment information is unavailable. No authorization or gameplay readiness is implied.",
            view.kind === "loading" ? "loading" : "warning"));
    }
    if (refresh) card.append(createButton("Refresh establishment status", "dd-button dd-button--secondary",
        refresh, view.kind === "loading"));
    return card;
}
