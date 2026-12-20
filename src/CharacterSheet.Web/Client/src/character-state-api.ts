/**
 * Defines transport contracts for character-owned routine-state and inventory mutations. Request
 * bodies record player actions, not rule definitions.
 */
import {
    buildCharacterSheetApiUrl,
    CharacterSheetApiError,
    type FetchLike
} from "./character-api.js";
import type { HostEnvironment } from "./host-environment.js";

export type CharacterRulesInputKind =
    | "choice"
    | "competencyRank"
    | "training"
    | "classSkill"
    | "knownSpell"
    | "resource"
    | "integerFact"
    | "booleanFact"
    | "stringFact";

export interface CharacterRulesInputStateResponse {
    id: string;
    kind: CharacterRulesInputKind;
    key: string;
    integerValue: number | null;
    booleanValue: boolean | null;
    textValue: string | null;
    createdAt: string;
    updatedAt: string;
}

export interface CharacterRulesInputStateInput {
    kind: CharacterRulesInputKind;
    key: string;
    integerValue?: number | null;
    booleanValue?: boolean | null;
    textValue?: string | null;
}

export interface CharacterHitPointGainStateResponse {
    id: string;
    advancementOccurrenceId: string;
    classLevel: number;
    hitDieValue: number;
    createdAt: string;
    updatedAt: string;
}

export interface CharacterInventoryItemOccurrenceResponse {
    id: string;
    ruleConceptKey: string | null;
    customName: string | null;
    createdAt: string;
    quantity: number;
    isCarried: boolean;
    isEquipped: boolean;
    isAttuned: boolean;
    containerOccurrenceId: string | null;
    updatedAt: string;
    armorManufacturedSizeIndex?: number | null;
    shieldUsableOrdinaryUnmodified?: boolean | null;
}

export interface CharacterInventoryItemOccurrenceStateInput {
    quantity: number;
    isCarried: boolean;
    isEquipped: boolean;
    isAttuned: boolean;
    containerOccurrenceId?: string | null;
    armorManufacturedSizeIndex?: number | null;
    shieldUsableOrdinaryUnmodified?: boolean | null;
}

export interface CharacterInventoryConsumptionInput {
    occurrenceId: string;
    quantity: number;
}

export interface CharacterInventoryAdditionInput {
    conceptKey?: string | null;
    customName?: string | null;
    quantity?: number;
}

export interface CharacterInventoryTransactionInput {
    operationId?: string;
    consumptions?: CharacterInventoryConsumptionInput[];
    additions?: CharacterInventoryAdditionInput[];
}

export interface CharacterNoteResponse {
    id: string;
    content: string;
    createdAt: string;
    updatedAt: string;
}

export interface CharacterDeathSavesResponse {
    successes: number;
    failures: number;
}

export interface CharacterConditionOccurrenceResponse {
    id: string;
    ruleConceptKey: string | null;
    customName: string | null;
    level: number | null;
    counterCurrent: number | null;
    counterMaximum: number | null;
    duration: string | null;
    notes: string | null;
    createdAt: string;
    updatedAt: string;
}

export interface CharacterConditionStateInput {
    customName?: string | null;
    level?: number | null;
    counterCurrent?: number | null;
    counterMaximum?: number | null;
    duration?: string | null;
    notes?: string | null;
}

export interface CharacterConditionCreateInput extends CharacterConditionStateInput {
    conceptKey?: string | null;
}

export interface CharacterRecoveryChoiceOptionResponse {
    key: string;
    displayName: string;
    value?: string | null;
}

export interface CharacterRecoveryChoiceResponse {
    key: string;
    prompt: string;
    required: boolean;
    options: CharacterRecoveryChoiceOptionResponse[];
}

export interface CharacterRecoveryRollResponse {
    key: string;
    rollKind: string;
    prompt: string;
    required: boolean;
    mechanicKey?: string | null;
    rollMode?: string | null;
}

export interface CharacterRecoveryEffectResponse {
    effectKey: string;
    targetKind: string;
    targetKey: string;
    operation: string;
    amount?: number | null;
    value?: string | null;
    referenceKey?: string | null;
}

export interface CharacterRecoveryResolutionResponse {
    procedureKey: string;
    displayName: string;
    presentationRole?: string | null;
    status: string;
    missingCapabilityKeys: string[];
    missingInputKeys: string[];
    pendingChoices: CharacterRecoveryChoiceResponse[];
    pendingRolls: CharacterRecoveryRollResponse[];
    consequences: CharacterRecoveryEffectResponse[];
}

export interface CharacterRecoveryRequestInput {
    integerInputs?: Record<string, number>;
    booleanInputs?: Record<string, boolean>;
    stringInputs?: Record<string, string>;
    choices?: Record<string, string>;
    rolls?: Record<string, number>;
}

export interface CharacterRecoveryResponse {
    resolution: CharacterRecoveryResolutionResponse;
    state: CharacterStateResponse;
}

export interface CharacterCurrencyBalanceResponse {
    id: string;
    currencyKey: string;
    amount: number;
    createdAt: string;
    updatedAt: string;
}

export interface CharacterArtAssetResponse {
    id: string;
    originalFileName: string;
    contentType: string;
    byteLength: number;
    isPortrait: boolean;
    createdAt: string;
    updatedAt: string;
}

export interface CharacterProfileResponse {
    alignment: string | null;
    deity: string | null;
    age: string | null;
    height: string | null;
    weight: string | null;
    appearance: string | null;
    personalityTraits: string | null;
    ideals: string | null;
    bonds: string | null;
    flaws: string | null;
    backstory: string | null;
    alliesAndOrganizations: string | null;
    symbol: string | null;
    createdAt: string;
    updatedAt: string;
}

export type CharacterProfileInput = Omit<CharacterProfileResponse, "createdAt" | "updatedAt">;

export interface CharacterMagicDisplayResponse {
    status: string;
    acquisitions: { spellId: string; occurrenceId: string; classId: string; classLevel: number; eventId: string }[];
    gameTick: number | null;
    occurrences: {
        id: string; effectId: string; spellId: string | null; sourceId: string; sourceOccurrenceId: string;
        phase: string; paidTier: number | null; effectiveTier: number; expiresAt: number | null;
        maintenance: { kind: number; policyId: string; deadline: number | null; actionType: string | null }[];
        reservedPoolId: string | null; reservedAmount: number | null; suppressionCount: number; payloadRecorded: boolean;
    }[];
}

export interface CharacterStateResponse {
    magicDisplay?: CharacterMagicDisplayResponse | null;
    characterId: string;
    readOnly: boolean;
    currentHitPoints: number | null;
    advancementProgress: number | null;
    deathSaves: CharacterDeathSavesResponse;
    inventoryItemOccurrences: CharacterInventoryItemOccurrenceResponse[];
    notes: CharacterNoteResponse[];
    conditions: CharacterConditionOccurrenceResponse[];
    rulesInputs?: CharacterRulesInputStateResponse[];
    hitPointGains?: CharacterHitPointGainStateResponse[];
    profile?: CharacterProfileResponse | null;
    currencyBalances?: CharacterCurrencyBalanceResponse[];
    artAssets?: CharacterArtAssetResponse[];
}

export function buildCharacterStateBackendUrl(
    environment: HostEnvironment,
    characterId: string,
    resource?: "progression" | "currency" | "profile" | "health" | "health/adjust" | "death-saves" | "inventory" | "notes" | "conditions" | "rest/short" | "rest/long" | "rest/hit-dice-setup" | "magic/access" | "magic/acquisition" | "magic/table-payment" | "magic/ordinary-rest" | "magic/cast" | "magic/roll" | "magic/voluntary-end",
    entryId?: string
): string {
    let path = `/api/characters/${encodeURIComponent(characterId)}/state`;
    if (resource !== undefined) {
        path += `/${resource}`;
    }
    if (entryId !== undefined) {
        path += `/${encodeURIComponent(entryId)}`;
    }
    return buildCharacterSheetApiUrl(environment, path);
}

export async function loadCharacterState(
    environment: HostEnvironment,
    characterId: string,
    fetcher: FetchLike = window.fetch.bind(window)
): Promise<CharacterStateResponse> {
    return await requestState(
        fetcher,
        buildCharacterStateBackendUrl(environment, characterId),
        "GET",
        undefined,
        "Unable to load Character routine state.");
}

export async function setCharacterAdvancementProgress(
    environment: HostEnvironment,
    characterId: string,
    value: number | null,
    fetcher: FetchLike = window.fetch.bind(window)
): Promise<CharacterStateResponse> {
    return await requestState(
        fetcher,
        buildCharacterStateBackendUrl(environment, characterId, "progression"),
        "PUT",
        { value },
        "Unable to update Character advancement progress.");
}

export async function setCharacterCurrencyBalance(
    environment: HostEnvironment,
    characterId: string,
    key: string,
    amount: number,
    fetcher: FetchLike = window.fetch.bind(window)
): Promise<CharacterStateResponse> {
    return await requestState(
        fetcher,
        buildCharacterStateBackendUrl(environment, characterId, "currency"),
        "PUT",
        { key, amount },
        "Unable to update Character currency.");
}

export async function removeCharacterCurrencyBalance(
    environment: HostEnvironment,
    characterId: string,
    key: string,
    fetcher: FetchLike = window.fetch.bind(window)
): Promise<CharacterStateResponse> {
    const base = buildCharacterStateBackendUrl(environment, characterId, "currency");
    return await requestState(
        fetcher,
        `${base}?key=${encodeURIComponent(key)}`,
        "DELETE",
        undefined,
        "Unable to remove Character currency.");
}

export async function setCharacterProfile(
    environment: HostEnvironment,
    characterId: string,
    profile: CharacterProfileInput,
    fetcher: FetchLike = window.fetch.bind(window)
): Promise<CharacterStateResponse> {
    return await requestState(
        fetcher,
        buildCharacterStateBackendUrl(environment, characterId, "profile"),
        "PUT",
        profile,
        "Unable to update Character details.");
}

export async function setCharacterCurrentHitPoints(
    environment: HostEnvironment,
    characterId: string,
    currentHitPoints: number | null,
    fetcher: FetchLike = window.fetch.bind(window)
): Promise<CharacterStateResponse> {
    return await requestState(
        fetcher,
        buildCharacterStateBackendUrl(environment, characterId, "health"),
        "PUT",
        { currentHitPoints },
        "Unable to update Character hit points.");
}

export interface NativeManualHealthInput {
    expectedCurrentHitPoints: number;
    operation: "damage" | "heal" | "stabilize";
    amount: number;
    critical: boolean;
}

export async function adjustNativeCharacterHealth(
    environment: HostEnvironment, characterId: string,
    request: NativeManualHealthInput & { eventId: string },
    fetcher: FetchLike = window.fetch.bind(window)
): Promise<CharacterStateResponse> {
    return await requestState(fetcher,
        buildCharacterStateBackendUrl(environment, characterId, "health/adjust"),
        "POST", request, "Unable to adjust native health.");
}

export async function setCharacterDeathSaves(
    environment: HostEnvironment,
    characterId: string,
    successes: number,
    failures: number,
    fetcher: FetchLike = window.fetch.bind(window)
): Promise<CharacterStateResponse> {
    return await requestState(
        fetcher,
        buildCharacterStateBackendUrl(environment, characterId, "death-saves"),
        "PUT",
        { successes, failures },
        "Unable to update Character death saves.");
}

export async function setCharacterRulesInput(
    environment: HostEnvironment,
    characterId: string,
    input: CharacterRulesInputStateInput,
    fetcher: FetchLike = window.fetch.bind(window)
): Promise<CharacterStateResponse> {
    return await requestState(
        fetcher,
        buildCharacterSheetApiUrl(
            environment,
            `/api/characters/${encodeURIComponent(characterId)}/state/rules-inputs`),
        "PUT",
        input,
        "Unable to update Character rules input.");
}

export async function removeCharacterRulesInput(
    environment: HostEnvironment,
    characterId: string,
    kind: CharacterRulesInputKind,
    key: string,
    fetcher: FetchLike = window.fetch.bind(window)
): Promise<CharacterStateResponse> {
    const base = `/api/characters/${encodeURIComponent(characterId)}/state/rules-inputs/${encodeURIComponent(kind)}`;
    return await requestState(
        fetcher,
        buildCharacterSheetApiUrl(
            environment,
            `${base}?key=${encodeURIComponent(key)}`),
        "DELETE",
        undefined,
        "Unable to clear Character rules input.");
}

export async function setCharacterHitPointGain(
    environment: HostEnvironment,
    characterId: string,
    advancementOccurrenceId: string,
    classLevel: number,
    hitDieValue: number,
    fetcher: FetchLike = window.fetch.bind(window)
): Promise<CharacterStateResponse> {
    return await requestState(
        fetcher,
        buildCharacterSheetApiUrl(
            environment,
            `/api/characters/${encodeURIComponent(characterId)}/state/hit-point-gains/${encodeURIComponent(advancementOccurrenceId)}/${classLevel}`),
        "PUT",
        { hitDieValue },
        "Unable to update Character hit point gain.");
}

export async function removeCharacterHitPointGain(
    environment: HostEnvironment,
    characterId: string,
    advancementOccurrenceId: string,
    classLevel: number,
    fetcher: FetchLike = window.fetch.bind(window)
): Promise<CharacterStateResponse> {
    return await requestState(
        fetcher,
        buildCharacterSheetApiUrl(
            environment,
            `/api/characters/${encodeURIComponent(characterId)}/state/hit-point-gains/${encodeURIComponent(advancementOccurrenceId)}/${classLevel}`),
        "DELETE",
        undefined,
        "Unable to clear Character hit point gain.");
}

export interface NativeCharacterResourceActionInput {
    resourceId: string;
    spend?: number;
    rest?: "short-rest" | "long-rest";
}

export interface NativeCharacterResourceActionResponse {
    resolution: {
        status: string;
        resourceId: string;
        current: number;
        maximum: number;
    };
    state: CharacterStateResponse;
}

export async function resolveNativeCharacterResource(
    environment: HostEnvironment,
    characterId: string,
    action: NativeCharacterResourceActionInput,
    fetcher: FetchLike = window.fetch.bind(window)
): Promise<NativeCharacterResourceActionResponse> {
    const response = await fetcher(
        buildCharacterSheetApiUrl(environment,
            `/api/characters/${encodeURIComponent(characterId)}/state/resources/resolve`), {
            method: "POST",
            headers: {
                Accept: "application/json",
                "Content-Type": "application/json"
            },
            body: JSON.stringify(action)
        });
    if (!response.ok) {
        throw new CharacterSheetApiError(
            await readApiError(response, "Unable to resolve native Character resource action."),
            response.status);
    }
    return await response.json() as NativeCharacterResourceActionResponse;
}

export async function resolveCharacterRecovery(
    environment: HostEnvironment,
    characterId: string,
    procedureKey: string,
    input: CharacterRecoveryRequestInput = {},
    fetcher: FetchLike = window.fetch.bind(window)
): Promise<CharacterRecoveryResponse> {
    const response = await fetcher(
        buildCharacterSheetApiUrl(
            environment,
            `/api/characters/${encodeURIComponent(characterId)}/state/recovery/${encodeURIComponent(procedureKey)}`),
        {
            method: "POST",
            headers: {
                Accept: "application/json",
                "Content-Type": "application/json"
            },
            body: JSON.stringify(input)
        });
    if (!response.ok) {
        throw new CharacterSheetApiError(
            await readApiError(response, "Unable to resolve Character recovery."),
            response.status);
    }
    return await response.json() as CharacterRecoveryResponse;
}

export async function addInventoryItemOccurrence(
    environment: HostEnvironment,
    characterId: string,
    conceptKey: string,
    fetcher: FetchLike = window.fetch.bind(window)
): Promise<CharacterStateResponse> {
    return await requestState(
        fetcher,
        buildCharacterStateBackendUrl(environment, characterId, "inventory"),
        "POST",
        { conceptKey },
        "Unable to add inventory item.");
}

export async function addCustomInventoryItemOccurrence(
    environment: HostEnvironment,
    characterId: string,
    customName: string,
    quantity = 1,
    fetcher: FetchLike = window.fetch.bind(window)
): Promise<CharacterStateResponse> {
    return await requestState(
        fetcher,
        buildCharacterStateBackendUrl(environment, characterId, "inventory"),
        "POST",
        { customName, quantity },
        "Unable to add custom inventory item.");
}

export async function applyInventoryTransaction(
    environment: HostEnvironment,
    characterId: string,
    input: CharacterInventoryTransactionInput,
    fetcher: FetchLike = window.fetch.bind(window)
): Promise<CharacterStateResponse> {
    return await requestState(
        fetcher,
        buildCharacterSheetApiUrl(
            environment,
            `/api/characters/${encodeURIComponent(characterId)}/state/inventory/transaction`),
        "POST",
        input,
        "Unable to apply inventory transaction.");
}

export async function updateInventoryItemOccurrence(
    environment: HostEnvironment,
    characterId: string,
    occurrenceId: string,
    input: CharacterInventoryItemOccurrenceStateInput,
    fetcher: FetchLike = window.fetch.bind(window)
): Promise<CharacterStateResponse> {
    return await requestState(
        fetcher,
        buildCharacterStateBackendUrl(environment, characterId, "inventory", occurrenceId),
        "PUT",
        input,
        "Unable to update inventory item.");
}

export async function removeInventoryItemOccurrence(
    environment: HostEnvironment,
    characterId: string,
    occurrenceId: string,
    fetcher: FetchLike = window.fetch.bind(window)
): Promise<CharacterStateResponse> {
    return await requestState(
        fetcher,
        buildCharacterStateBackendUrl(environment, characterId, "inventory", occurrenceId),
        "DELETE",
        undefined,
        "Unable to remove inventory item.");
}

export async function addCharacterNote(
    environment: HostEnvironment,
    characterId: string,
    content: string,
    fetcher: FetchLike = window.fetch.bind(window)
): Promise<CharacterStateResponse> {
    return await requestState(
        fetcher,
        buildCharacterStateBackendUrl(environment, characterId, "notes"),
        "POST",
        { content },
        "Unable to add Character note.");
}

export async function updateCharacterNote(
    environment: HostEnvironment,
    characterId: string,
    noteId: string,
    content: string,
    fetcher: FetchLike = window.fetch.bind(window)
): Promise<CharacterStateResponse> {
    return await requestState(
        fetcher,
        buildCharacterStateBackendUrl(environment, characterId, "notes", noteId),
        "PUT",
        { content },
        "Unable to update Character note.");
}

export async function removeCharacterNote(
    environment: HostEnvironment,
    characterId: string,
    noteId: string,
    fetcher: FetchLike = window.fetch.bind(window)
): Promise<CharacterStateResponse> {
    return await requestState(
        fetcher,
        buildCharacterStateBackendUrl(environment, characterId, "notes", noteId),
        "DELETE",
        undefined,
        "Unable to delete Character note.");
}

export async function addCharacterCondition(
    environment: HostEnvironment,
    characterId: string,
    input: CharacterConditionCreateInput,
    fetcher: FetchLike = window.fetch.bind(window)
): Promise<CharacterStateResponse> {
    return await requestState(
        fetcher,
        buildCharacterStateBackendUrl(environment, characterId, "conditions"),
        "POST",
        input,
        "Unable to add Character condition.");
}

export async function updateCharacterCondition(
    environment: HostEnvironment,
    characterId: string,
    conditionId: string,
    input: CharacterConditionStateInput,
    fetcher: FetchLike = window.fetch.bind(window)
): Promise<CharacterStateResponse> {
    return await requestState(
        fetcher,
        buildCharacterStateBackendUrl(environment, characterId, "conditions", conditionId),
        "PUT",
        input,
        "Unable to update Character condition.");
}

export async function removeCharacterCondition(
    environment: HostEnvironment,
    characterId: string,
    conditionId: string,
    fetcher: FetchLike = window.fetch.bind(window)
): Promise<CharacterStateResponse> {
    return await requestState(
        fetcher,
        buildCharacterStateBackendUrl(environment, characterId, "conditions", conditionId),
        "DELETE",
        undefined,
        "Unable to remove Character condition.");
}

async function requestState(
    fetcher: FetchLike,
    url: string,
    method: "GET" | "POST" | "PUT" | "DELETE",
    body: object | undefined,
    fallback: string
): Promise<CharacterStateResponse> {
    const response = await fetcher(url, {
        method,
        headers: body === undefined
            ? { Accept: "application/json" }
            : {
                Accept: "application/json",
                "Content-Type": "application/json"
            },
        body: body === undefined ? undefined : JSON.stringify(body)
    });
    if (!response.ok) {
        throw new CharacterSheetApiError(await readApiError(response, fallback), response.status);
    }
    return await response.json() as CharacterStateResponse;
}

async function readApiError(response: Response, fallback: string): Promise<string> {
    try {
        const payload = await response.json() as { error?: unknown; detail?: unknown; title?: unknown };
        if (typeof payload.error === "string" && payload.error.trim().length > 0) return payload.error;
        if (typeof payload.detail === "string" && payload.detail.trim().length > 0) return payload.detail;
        if (typeof payload.title === "string" && payload.title.trim().length > 0) return payload.title;
        return fallback;
    } catch {
        return fallback;
    }
}

export interface NativeMagicEntitlementResponse {
    spellId: string; grantId: string; sourceId: string; occurrenceId: string;
    castingAbility: string; level: number; compatibleMethods: number[];
    paymentRoute: string; acquisitionEventId: string | null;
    verbal: boolean; somatic: boolean; material: boolean;
    reviewedMinimumTier?: number | null; reviewedMaximumTier?: number | null;
    acquisitionGrantSourceId?: string | null; acquisitionGrantOccurrenceId?: string | null;
    attackProfileStatus?: string | null;
    attackDelivery?: string | null;
    attackAccuracy?: import("./ui/character-mechanics.js").OrdinaryWeaponAttackOptionView | null;
    attackAccuracyReason?: string | null;
}
export interface NativeMagicOpportunityResponse {
    id: string; classId: string; occurrenceId: string; classLevel: number; operation: number;
    maximumAccessLevel: number; category: number;
    candidates: { spellId: string; level: number }[];
    priorSelections: NativeMagicEntitlementResponse[];
    grantSourceId?: string | null; grantOccurrenceId?: string | null;
}
export interface NativeMagicAccessResponse {
    status: string; revision?: number; entitlements?: NativeMagicEntitlementResponse[];
    opportunities?: NativeMagicOpportunityResponse[]; castingAvailable: boolean; reason?: string;
    pendingCast?: NativePendingTableCastResponse | null;
    tablePaymentAvailable?: boolean; pactPaymentTier?: number | null; tableOrdinaryRestAvailable?: boolean;
}
export interface NativeTableSpellPaymentRequest {
    eventId: string; grantId: string; occurrenceId: string; spellId: string;
    method: number; actualTier: number; expectedRevision: number; completedAtTable: boolean;
}
export async function recordTableSpellPayment(environment: HostEnvironment, characterId: string,
    intent: NativeTableSpellPaymentRequest, fetcher: FetchLike = window.fetch.bind(window)): Promise<CharacterStateResponse> {
    return requestState(fetcher, buildCharacterStateBackendUrl(environment, characterId, "magic/table-payment"),
        "POST", intent, "Unable to record spell payment.");
}
export interface NativeShortRestAvailability {
    status: string;
    reason?: string;
    revision?: number;
    pools?: readonly { occurrenceId: string; faces: number; remaining: number }[];
    setupPools?: readonly { occurrenceId: string; classId: string; faces: number; maximum: number }[];
    setupResourceKey?: string | null;
}
export interface NativeHitDiceSetupDeclaration {
    eventId: string;
    expectedRevision: number;
    balances: readonly { occurrenceId: string; remaining: number }[];
}
export async function recordNativeHitDiceSetup(environment: HostEnvironment, characterId: string,
    intent: NativeHitDiceSetupDeclaration, fetcher: FetchLike = window.fetch.bind(window)): Promise<CharacterStateResponse> {
    return recordRestState(environment, characterId, "rest/hit-dice-setup", intent, "Hit Dice setup", fetcher);
}
export interface NativeShortRestDeclaration {
    eventId: string;
    expectedRevision: number;
    completedQualifyingRest: boolean;
    ordinaryHealingEligible: boolean;
    noAdditionalRecoveryEffects: boolean;
    hitDice: readonly { occurrenceId: string; roll: number }[];
}
export async function inspectNativeShortRest(environment: HostEnvironment, characterId: string,
    fetcher: FetchLike = window.fetch.bind(window)): Promise<NativeShortRestAvailability> {
    const response = await fetcher(buildCharacterStateBackendUrl(environment, characterId, "rest/short"),
        { credentials: "include", cache: "no-store" });
    if (!response.ok) throw new Error("Unable to verify Short Rest availability.");
    return await response.json() as NativeShortRestAvailability;
}
export async function recordNativeShortRest(environment: HostEnvironment, characterId: string,
    intent: NativeShortRestDeclaration, fetcher: FetchLike = window.fetch.bind(window)): Promise<CharacterStateResponse> {
    return recordRestState(environment, characterId, "rest/short", intent, "Short Rest", fetcher);
}
export interface NativeLongRestDeclaration {
    eventId: string;
    expectedRevision: number;
    completedQualifyingRest: boolean;
    noAdditionalRecoveryEffects: boolean;
}
export async function inspectNativeLongRest(environment: HostEnvironment, characterId: string,
    fetcher: FetchLike = window.fetch.bind(window)): Promise<NativeShortRestAvailability> {
    const response = await fetcher(buildCharacterStateBackendUrl(environment, characterId, "rest/long"),
        { credentials: "include", cache: "no-store" });
    if (!response.ok) throw new Error("Unable to verify Long Rest availability.");
    return await response.json() as NativeShortRestAvailability;
}
export async function recordNativeLongRest(environment: HostEnvironment, characterId: string,
    intent: NativeLongRestDeclaration, fetcher: FetchLike = window.fetch.bind(window)): Promise<CharacterStateResponse> {
    return recordRestState(environment, characterId, "rest/long", intent, "Long Rest", fetcher);
}
async function recordRestState(environment: HostEnvironment, characterId: string, path: "rest/short" | "rest/long" | "rest/hit-dice-setup",
    intent: unknown, label: string, fetcher: FetchLike): Promise<CharacterStateResponse> {
    const response = await fetcher(buildCharacterStateBackendUrl(environment, characterId, path), {
        method: "POST", credentials: "include",
        headers: { Accept: "application/json", "Content-Type": "application/json" }, body: JSON.stringify(intent)
    });
    if (!response.ok) throw new CharacterSheetApiError(await readApiError(response, label + " was not recorded."), response.status);
    const payload = await response.json() as { status: string; state?: CharacterStateResponse };
    if (payload.status !== "committed" || !payload.state || payload.state.characterId !== characterId)
        throw new Error(label + " did not return a saved character state.");
    return payload.state;
}
export interface NativeTableOrdinaryRestRequest {
    eventId: string; expectedRevision: number; completedLongRest: boolean;
}
export async function recordTableOrdinaryRest(environment: HostEnvironment, characterId: string,
    intent: NativeTableOrdinaryRestRequest, fetcher: FetchLike = window.fetch.bind(window)): Promise<CharacterStateResponse> {
    return requestState(fetcher, buildCharacterStateBackendUrl(environment, characterId, "magic/ordinary-rest"),
        "POST", intent, "Unable to recover ordinary spell resources.");
}
export interface NativeSpellAcquisitionRequest {
    eventId: string; opportunityId: string; occurrenceId: string; spellId: string | null;
    priorAcquisitionEventId: string | null; expectedRevision: number;
}
export async function loadVerifiedMagicAccess(environment: HostEnvironment, characterId: string,
    fetcher: FetchLike = window.fetch.bind(window)): Promise<NativeMagicAccessResponse> {
    const response = await fetcher(buildCharacterStateBackendUrl(environment, characterId, "magic/access"), {
        credentials: "include", cache: "no-store"
    });
    if (!response.ok) throw new Error("Unable to load verified class spell access.");
    return await response.json() as NativeMagicAccessResponse;
}
export async function acquireVerifiedSpell(environment: HostEnvironment, characterId: string,
    intent: NativeSpellAcquisitionRequest, fetcher: FetchLike = window.fetch.bind(window)): Promise<CharacterStateResponse> {
    return requestState(fetcher, buildCharacterStateBackendUrl(environment, characterId, "magic/acquisition"),
        "POST", intent, "Unable to commit verified spell acquisition.");
}

export interface NativeMagicRollRequirement {
    definitionId: string; sourceRelease: string; sourcePage: number;
    componentId: string; diceCount: number; faces: number; temporaryHitPoints: boolean;
}
export interface NativeCastingIdentity {
    casterId: string; eventId: string; rulesetId: string; fingerprint: string;
    grantId: string; occurrenceId: string; spellId: string; formId: string; method: number;
    actualTier: number; timingIndex: number; targetRef: string; encounterId: string | null; paymentRoute: number;
}
export interface NativePendingTableCastResponse {
    identity: NativeCastingIdentity; rollRequirement: NativeMagicRollRequirement; gestureManipulatorId: string | null;
}
export interface NativeMagicTableFacts {
    outsideEncounter: boolean; actionAuthorized: boolean; physicalRequirementsMet: boolean;
    targetEligible: boolean; noOtherRequirements: boolean; gestureManipulatorId: string | null;
    procedureCompleted: boolean; procedureInterrupted: boolean; rolls: number[] | null; temporaryChoice: number | null;
}
export interface NativeCastingRequest {
    castId: string; grantId: string; occurrenceId: string; spellId: string; formId: string;
    method: number; actualTier: number; timingIndex: number; targetRef: string; encounterId: string | null;
    paymentRoute: number; phase: number; expectedRevision: number; tableFacts: NativeMagicTableFacts;
}
export interface NativeCastingResponse {
    status: string; state?: CharacterStateResponse | null; revision?: number | null;
    rollRequirement?: NativeMagicRollRequirement | null; reason?: string;
}
export async function submitVerifiedCast(environment: HostEnvironment, characterId: string,
    intent: NativeCastingRequest, fetcher: FetchLike = window.fetch.bind(window)): Promise<NativeCastingResponse> {
    const response = await fetcher(buildCharacterStateBackendUrl(environment, characterId, "magic/cast"), {
        method: "POST", headers: { Accept: "application/json", "Content-Type": "application/json" },
        body: JSON.stringify(intent)
    });
    if (!response.ok) throw new CharacterSheetApiError(await readApiError(response, "Unable to verify casting."), response.status);
    return await response.json() as NativeCastingResponse;
}

export interface NativeMagicRollContribution {
    status: string; addition?: number | null; rolls?: number[] | null;
    definitionId?: string | null; occurrenceId?: string | null;
}
export async function resolveMagicRollContribution(environment: HostEnvironment, characterId: string,
    rollTargetId: string, fetcher: FetchLike = window.fetch.bind(window)): Promise<NativeMagicRollContribution> {
    const response = await fetcher(buildCharacterStateBackendUrl(environment, characterId, "magic/roll"), {
        method: "POST", headers: { Accept: "application/json", "Content-Type": "application/json" },
        body: JSON.stringify({ rollTargetId })
    });
    if (!response.ok) throw new CharacterSheetApiError(await readApiError(response,
        "Ongoing magic contributions could not be resolved."), response.status);
    return await response.json() as NativeMagicRollContribution;
}

export interface NativeMagicVoluntaryEndResponse {
    status: string; revision?: number | null; scopeRevision?: number | null; occurrenceIds?: string[] | null;
}
export interface NativeMagicVoluntaryEndRequest {
    requestId: string; occurrenceId: string; expectedRevision: number; expectedScopeRevision: number;
}
export async function loadVoluntaryMagicEnds(environment: HostEnvironment, characterId: string,
    fetcher: FetchLike = window.fetch.bind(window)): Promise<NativeMagicVoluntaryEndResponse> {
    const response = await fetcher(buildCharacterStateBackendUrl(environment, characterId, "magic/voluntary-end"),
        { credentials: "include", cache: "no-store" });
    if (!response.ok) throw new Error("Unable to review ongoing effect termination.");
    return await response.json() as NativeMagicVoluntaryEndResponse;
}
export async function endVoluntaryMagic(environment: HostEnvironment, characterId: string,
    intent: NativeMagicVoluntaryEndRequest, fetcher: FetchLike = window.fetch.bind(window)): Promise<CharacterStateResponse> {
    return requestState(fetcher, buildCharacterStateBackendUrl(environment, characterId, "magic/voluntary-end"),
        "POST", intent, "Unable to end ongoing magic.");
}
