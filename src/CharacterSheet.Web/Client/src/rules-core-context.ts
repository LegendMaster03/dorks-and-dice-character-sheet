/**
 * Manages the ruleset context for requests and display without interpreting identifiers or
 * treating a changing fingerprint as a distribution policy.
 */
import type { CharacterMechanicsView } from "./ui/character-mechanics.js";

export interface RulesCoreContextualHelpView {
    topicKey: string;
    displayName: string;
    shortText: string;
    fullText?: string | null;
    prominence: string;
}

export interface RulesCoreCharacterAttackResolutionView {
    targetDefenseKey?: string | null;
    rollMode: string;
    targetStateKeys: readonly string[];
    sourceKind?: "weapon" | "spell" | "unarmed" | "natural" | null;
}

export interface RulesCoreCharacterMechanicContributionContextView {
    contributionKey: string;
    label: string;
    numericValue?: number | null;
    textValue?: string | null;
}

export interface RulesCoreCharacterResolvedMechanicContextView {
    mechanicKey: string;
    kind?: string;
    displayName: string;
    state?: string;
    numericValue?: number | null;
    textValue?: string | null;
    unit?: string | null;
    requiredRolls?: readonly string[];
    contributions?: readonly RulesCoreCharacterMechanicContributionContextView[];
    help?: RulesCoreContextualHelpView | null;
}

export interface RulesCoreCharacterActionContextView {
    actionKey: string;
    attackMechanicKey?: string | null;
    state?: string;
    resourceKey?: string | null;
    resourceCost?: number | null;
    attackResolution?: RulesCoreCharacterAttackResolutionView | null;
}

export interface RulesCoreCharacterResourceContextView {
    resourceKey: string;
    displayName: string;
    state: string;
    currentValue?: number | null;
    maximumValue?: number | null;
    recoveryProcedureKey?: string | null;
}

export interface RulesCoreCharacterGrantContextView {
    grantKey: string;
    kind: string;
    targetKey: string;
    displayName: string;
    sourceConceptKey?: string | null;
}

export interface RulesCoreCharacterProjectionContextView {
    mechanics?: readonly RulesCoreCharacterResolvedMechanicContextView[];
    actions?: readonly RulesCoreCharacterActionContextView[];
    resources?: readonly RulesCoreCharacterResourceContextView[];
    grants?: readonly RulesCoreCharacterGrantContextView[];
    helpTopics?: readonly RulesCoreContextualHelpView[] | null;
}

const rulesCoreContext = new WeakMap<
    CharacterMechanicsView,
    RulesCoreCharacterProjectionContextView
>();

export function attachRulesCoreContext(
    mechanics: CharacterMechanicsView | null,
    projection: RulesCoreCharacterProjectionContextView | null | undefined
): CharacterMechanicsView | null {
    if (mechanics === null) return null;
    if (projection === null || projection === undefined) {
        rulesCoreContext.delete(mechanics);
        return mechanics;
    }

    rulesCoreContext.set(mechanics, projection);
    return mechanics;
}

export function getRulesCoreContext(
    mechanics: CharacterMechanicsView | null
): RulesCoreCharacterProjectionContextView | undefined {
    return mechanics === null ? undefined : rulesCoreContext.get(mechanics);
}
