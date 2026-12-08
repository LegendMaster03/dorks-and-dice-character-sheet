import { createButton, createElement, createInlineState } from "../../ui/components.js";
import { bindFloatingCard, prepareFloatingCard } from "../../ui/floating-card.js";
import type { NativeMagicAccessResponse, NativeMagicOpportunityResponse, NativeMagicEntitlementResponse } from "../../character-state-api.js";
import { D20_ROLL_MODES, formatD20Selection, rollD20, rollModeLabel, type D20RollMode } from "../../dice/roll-selection.js";
import type { KnownSpellCharacterHandlers } from "../../ui/sheet-contracts.js";
import { renderVerifiedLocalCasting } from "./verified-local-casting.js";

const methods = ["Component", "Vocal", "Inscribed", "Material", "Ritual"];
const name = (id: string): string => id.replace(/^(spell|class)\./, "").replace(/[-.]/g, " ")
    .replace(/\b[a-z]/g, ch => ch.toUpperCase());

/** Search only the opportunity candidates supplied by the verified Core-backed response. */
export function filterAcquisitionCandidates(candidates: NativeMagicOpportunityResponse["candidates"], query: string):
    NativeMagicOpportunityResponse["candidates"] {
    const terms = query.trim().toLowerCase().split(/\s+/).filter(Boolean);
    return candidates.filter(spell => {
        const searchable = [name(spell.spellId), spell.spellId, spell.level === 0 ? "cantrip" : "level " + spell.level]
            .join(" ").toLowerCase();
        return terms.every(term => searchable.includes(term));
    });
}

/** Fetch current authority when the player opens access or the workspace restores it. */
export function renderVerifiedMagicAccess(handlers: KnownSpellCharacterHandlers, editable: boolean): HTMLElement | null {
    if (!handlers.loadVerifiedAccess) return null;
    const wrapper = createElement("div", "dd-spell-toolbar");
    const trigger = createButton("Verified spell access", "dd-button dd-button--secondary", () => {});
    const card = createElement("section", "dd-spell-detail");
    prepareFloatingCard(card, "Verified class spell access");
    bindFloatingCard(trigger, card);
    card.setAttribute("data-verified-magic-access", "true");
    card.setAttribute("data-spell-card", "verified-access");
    card.addEventListener("toggle", () => {
        if (card.isConnected && card.matches(":popover-open")) void load();
    });
    let loading = false;
    async function load(): Promise<void> {
        if (loading) return;
        loading = true;
        card.replaceChildren(createElement("h4", "dd-spell-detail__title", "Verified class spell access"),
            createInlineState("Checking current source grants and earned opportunities…", "loading"));
        try {
            const result = await handlers.loadVerifiedAccess!();
            if (!card.isConnected) return;
            card.replaceChildren(createElement("h4", "dd-spell-detail__title", "Verified class spell access"));
            if (result.status !== "resolved" || !Number.isSafeInteger(result.revision)) {
                card.append(createElement("p", "dd-routine-meta", "Verified class access is unavailable. Saved selections are not casting permission."));
                return;
            }
            const revision = result.revision!;
            card.append(createElement("p", "dd-routine-meta",
                "Current source entitlements. Casting procedures and effect execution require separate authority."));
            for (const grant of result.entitlements ?? []) {
                const row = createElement("div", "dd-definition-row");
                row.append(createElement("strong", undefined, name(grant.spellId)),
                    createElement("span", "dd-routine-meta", [
                        name(grant.sourceId), grant.level === 0 ? "Cantrip" : "Level " + grant.level,
                        grant.castingAbility, grant.compatibleMethods.map(i => methods[i] ?? "Unresolved").join(" / "),
                        [grant.verbal ? "V" : "", grant.somatic ? "S" : "", grant.material ? "M" : ""].filter(Boolean).join(", "),
                        name(grant.paymentRoute)
                    ].filter(Boolean).join(" · ")));
                if (grant.acquisitionGrantSourceId && grant.acquisitionGrantOccurrenceId) {
                    row.dataset.acquisitionGrantSource = grant.acquisitionGrantSourceId;
                    row.dataset.acquisitionGrantOccurrence = grant.acquisitionGrantOccurrenceId;
                    row.append(createElement("p", "dd-routine-meta", "Acquired through " + name(grant.acquisitionGrantSourceId)));
                }
                if (grant.attackProfileStatus === "attack" || grant.attackProfileStatus === "unresolved")
                    row.append(renderSpellAttack(grant, editable, revision, handlers.loadVerifiedAccess!, () => void load()));
                card.append(row);
            }
            if (editable && result.tablePaymentAvailable && handlers.recordTableSpellPayment) {
                const payment = renderTablePayment(result, revision, handlers.recordTableSpellPayment, () => void load());
                if (payment) card.append(payment);
            }
            if (editable && result.tableOrdinaryRestAvailable && handlers.recordTableOrdinaryRest) {
                const status = createElement("p", "dd-routine-meta");
                const recover = createButton("Recover ordinary spell resources after a Long Rest",
                    "dd-button dd-button--secondary", () => {
                        recover.disabled = true;
                        void handlers.recordTableOrdinaryRest!({
                            eventId: "native-ordinary-rest:" + crypto.randomUUID(), expectedRevision: revision,
                            completedLongRest: true
                        }).then(ok => {
                            if (ok) void load();
                            else status.textContent = "Recovery was not recorded. Reload verified access before retrying.";
                        }).catch(() => { status.textContent = "Recovery was not recorded. Reload verified access before retrying."; });
                    });
                card.append(recover, status);
            }
            if (editable) {
                const casting = renderVerifiedLocalCasting(result, handlers, () => void load());
                if (casting) card.append(casting);
            }
            card.append(createElement("h4", "dd-spell-detail__title", "Earned acquisition opportunities"));
            if (!result.opportunities?.length)
                card.append(createElement("p", "dd-routine-meta", "No authorized unconsumed opportunities."));
            else
                card.append(createElement("p", "dd-routine-meta",
                    "Make these selections before taking your next level in the granting class."));
            for (const opportunity of result.opportunities ?? []) {
                const row = createElement("div", "dd-definition-row");
                row.append(createElement("strong", undefined, [ "Acquire", "Replace", "Remove" ][opportunity.operation] +
                    " · " + name(opportunity.classId) + " · level " + opportunity.classLevel),
                    createElement("p", "dd-routine-meta", (opportunity.category === 2
                        ? opportunity.operation === 0 ? "Mystic Arcanum · Spell level " + opportunity.maximumAccessLevel
                            : "Mystic Arcanum · Same spell level"
                        : (opportunity.category === 0 ? "Cantrip" : "Leveled spell") +
                            " · maximum access " + opportunity.maximumAccessLevel)));
                if (opportunity.grantSourceId && opportunity.grantOccurrenceId) {
                    row.dataset.opportunityGrantSource = opportunity.grantSourceId;
                    row.dataset.opportunityGrantOccurrence = opportunity.grantOccurrenceId;
                    row.append(createElement("p", "dd-routine-meta", "Additional acquisition grant · " + name(opportunity.grantSourceId)));
                }
                if (!editable || !handlers.acquireVerified) { card.append(row); continue; }
                const prior = createElement("select", "dd-sheet-screen__input");
                prior.setAttribute("aria-label", "Previously acquired spell");
                const candidate = createElement("select", "dd-sheet-screen__input");
                candidate.setAttribute("aria-label", "Spell to acquire");
                const option = (value: string, label: string): HTMLOptionElement => {
                    const entry = createElement("option", undefined, label); entry.value = value; return entry;
                };
                if (opportunity.operation !== 0) {
                    prior.append(option("", "Select acquired spell"));
                    for (const grant of opportunity.priorSelections)
                        if (grant.acquisitionEventId) prior.append(option(grant.acquisitionEventId, name(grant.spellId)));
                    row.append(prior);
                }
                if (opportunity.operation !== 2) {
                    const search = createElement("input", "dd-rule-chooser__input");
                    search.type = "search";
                    search.placeholder = "Search eligible spells";
                    search.setAttribute("aria-label", "Search eligible spells");
                    const matches = createElement("span", "dd-routine-meta");
                    const refreshCandidates = (): void => {
                        const selected = candidate.value;
                        const priorTier = opportunity.category === 2 && opportunity.operation === 1
                            ? opportunity.priorSelections.find(grant => grant.acquisitionEventId === prior.value)?.level
                            : undefined;
                        const candidates = priorTier === undefined ? opportunity.candidates
                            : opportunity.candidates.filter(spell => spell.level === priorTier);
                        const eligible = filterAcquisitionCandidates(candidates, search.value);
                        candidate.replaceChildren(option("", "Select eligible spell"));
                        for (const spell of eligible)
                            candidate.append(option(spell.spellId, name(spell.spellId) + " · " +
                                (spell.level === 0 ? "Cantrip" : "Level " + spell.level)));
                        candidate.value = eligible.some(spell => spell.spellId === selected) ? selected : "";
                        matches.textContent = eligible.length + " of " + opportunity.candidates.length + " eligible spells";
                    };
                    search.addEventListener("input", refreshCandidates);
                    prior.addEventListener("change", refreshCandidates);
                    refreshCandidates();
                    row.append(search, matches, candidate);
                }
                const status = createElement("p", "dd-routine-meta");
                const commit = createButton("Commit selection", "dd-button dd-button--secondary", () => {
                    if ((opportunity.operation !== 0 && !prior.value) || (opportunity.operation !== 2 && !opportunity.candidates.some(spell => spell.spellId === candidate.value))) {
                        status.textContent = "Select the required spell(s)."; return;
                    }
                    commit.disabled = true;
                    status.textContent = "Verifying and saving…";
                    void handlers.acquireVerified!({
                        eventId: "native-acquisition:" + crypto.randomUUID(), opportunityId: opportunity.id,
                        occurrenceId: opportunity.occurrenceId, spellId: opportunity.operation === 2 ? null : candidate.value,
                        priorAcquisitionEventId: opportunity.operation === 0 ? null : prior.value, expectedRevision: revision
                    }).then(ok => {
                        if (card.isConnected) {
                            if (ok) void load();
                            else { status.textContent = "Selection not committed. Reload verified access before retrying."; commit.disabled = false; }
                        }
                    });
                });
                row.append(commit, status); card.append(row);
            }
        } catch {
            if (card.isConnected) card.replaceChildren(createInlineState("Verified spell access could not be loaded.", "error"));
        } finally { loading = false; }
    }
    wrapper.append(trigger, card);
    return wrapper;
}


/** Ordinary accuracy only, independent of casting and payment controls. */
function renderSpellAttack(grant: NativeMagicEntitlementResponse, editable: boolean, revision: number,
    refresh: NonNullable<KnownSpellCharacterHandlers["loadVerifiedAccess"]>, reload: () => void): HTMLElement {
    const root = createElement("div", "dd-spell-detail__facts");
    const attack = grant.attackAccuracy;
    root.dataset.spellAttackGrant = grant.grantId;
    if (!attack || grant.attackProfileStatus !== "attack" ||
        attack.governingAbility !== grant.castingAbility || attack.delivery !== grant.attackDelivery ||
        !Number.isSafeInteger(attack.modifier)) {
        root.append(createInlineState(grant.attackAccuracyReason ?? "Spell attack accuracy unresolved.", "neutral"));
        return root;
    }
    const signed = (n: number) => n >= 0 ? "+" + n : String(n);
    root.append(createElement("strong", undefined, attack.delivery + " spell attack · " + signed(attack.modifier)),
        createElement("p", "dd-routine-meta", "BAB " + signed(attack.baseAttackBonus) +
            " · " + grant.castingAbility + " " + signed(attack.abilityModifier) +
            " · Armor " + signed(attack.armorAdjustment) + " · Conditions " + signed(attack.conditionAdjustment)),
        createElement("p", "dd-routine-meta", "Accuracy only; automatic mode uses known character conditions, not target or range context. No casting, payment, hit or damage is recorded."));
    if (!editable) return root;
    const controls = createElement("div", "dd-contextual-check__actions");
    const outcome = createElement("p", "dd-routine-meta");
    outcome.setAttribute("role", "status");
    outcome.dataset.spellAttackResult = grant.grantId;
    function add(mode: D20RollMode, declared: boolean): void {
        const button = createButton(declared ? rollModeLabel(mode) : "Roll (" + rollModeLabel(mode) + ")",
            "dd-button " + (declared ? "dd-button--secondary" : "dd-button--primary"), async () => {
                if (controls.dataset.checking === "true") return;
                controls.dataset.checking = "true";
                const buttons = [...controls.querySelectorAll("button")];
                buttons.forEach(item => item.disabled = true);
                try {
                    const current = await refresh();
                    if (!root.isConnected || !root.closest(":popover-open")) return;
                    const matching = current.entitlements?.filter(item =>
                        item.grantId === grant.grantId && item.spellId === grant.spellId &&
                        item.occurrenceId === grant.occurrenceId && item.sourceId === grant.sourceId &&
                        item.castingAbility === grant.castingAbility);
                    if (current.status !== "resolved" || current.revision !== revision ||
                        matching?.length !== 1 || matching[0].attackProfileStatus !== "attack" ||
                        matching[0].attackDelivery !== grant.attackDelivery ||
                        JSON.stringify(matching[0].attackAccuracy) !== JSON.stringify(attack)) {
                        outcome.textContent = "Spell accuracy changed or is unavailable. Reload verified access before rolling.";
                        // Keep the old control disabled until the refreshed
                        // entitlement is rendered, rather than rolling stale data.
                        reload();
                        return;
                    }
                    const selection = rollD20(mode);
                    const total = selection.selected + attack!.modifier;
                    if (!Number.isSafeInteger(total)) throw new Error("Attack total is outside the supported range.");
                    outcome.textContent = formatD20Selection(selection) + " " + signed(attack!.modifier) + " = " + total +
                        (declared ? " (player-declared roll mode)" : "");
                } catch (error) {
                    outcome.textContent = error instanceof Error ? error.message : "Attack roll unavailable.";
                } finally {
                    delete controls.dataset.checking;
                    buttons.forEach(item => item.disabled = false);
                }
            });
        button.dataset.spellAttackMode = declared ? mode : "automatic";
        controls.append(button);
    }
    const automatic = attack.rollMode as D20RollMode | undefined;
    if (automatic && D20_ROLL_MODES.includes(automatic)) add(automatic, false);
    else root.append(createInlineState(attack.rollModeReason ?? "Automatic mode unresolved.", "neutral"));
    for (const mode of D20_ROLL_MODES) add(mode, true);
    root.append(controls, outcome);
    return root;
}

function renderTablePayment(access: NativeMagicAccessResponse, revision: number,
    record: NonNullable<KnownSpellCharacterHandlers["recordTableSpellPayment"]>, reload: () => void): HTMLElement | null {
    const grants = (access.entitlements ?? []).filter(grant => grant.level > 0 &&
        grant.compatibleMethods.some(method => method >= 0 && method <= 3) &&
        (grant.paymentRoute === "ordinary" || grant.paymentRoute === "mystic-arcanum" ||
            grant.paymentRoute === "pact-magic" && access.pactPaymentTier != null));
    if (!grants.length) return null;
    const form = createElement("section", "dd-definition-row");
    const select = (label: string): HTMLSelectElement => {
        const input = createElement("select", "dd-sheet-screen__input");
        input.setAttribute("aria-label", label);
        return input;
    };
    const option = (value: string, label: string): HTMLOptionElement => {
        const entry = createElement("option", undefined, label);
        entry.value = value;
        return entry;
    };
    const spell = select("Spell completed at the table");
    const method = select("Casting method");
    const tier = select("Actual spell level");
    grants.forEach((grant, index) => spell.append(option(String(index), name(grant.spellId) + " · " + name(grant.sourceId))));
    const refresh = (): void => {
        const grant = grants[Number(spell.value)];
        method.replaceChildren(...grant.compatibleMethods.filter(value => value >= 0 && value <= 3)
            .map(value => option(String(value), methods[value])));
        const levels = grant.paymentRoute === "pact-magic"
            ? [access.pactPaymentTier!] : grant.paymentRoute === "mystic-arcanum" ? [grant.level] : Array.from({ length: 10 - grant.level }, (_, index) => grant.level + index);
        tier.replaceChildren(...levels.map(level => option(String(level), "Level " + level)));
    };
    spell.addEventListener("change", refresh);
    refresh();
    const status = createElement("p", "dd-routine-meta");
    const submit = createButton("Record completed spell payment", "dd-button dd-button--secondary", () => {
        const grant = grants[Number(spell.value)];
        submit.disabled = true;
        void record({ eventId: "native-table-payment:" + crypto.randomUUID(), grantId: grant.grantId,
            occurrenceId: grant.occurrenceId, spellId: grant.spellId, method: Number(method.value),
            actualTier: Number(tier.value), expectedRevision: revision, completedAtTable: true })
            .then(ok => {
                if (ok) reload();
                else status.textContent = "Payment was not recorded. Reload verified access before retrying.";
            })
            .catch(() => { status.textContent = "Payment was not recorded. Reload verified access before retrying."; });
    });
    form.append(createElement("h4", "dd-spell-detail__title", "Spell completed at the table"),
        createElement("p", "dd-routine-meta", "Record payment after resolving casting and effects at the table."),
        spell, method, tier, submit, status);
    return form;
}
