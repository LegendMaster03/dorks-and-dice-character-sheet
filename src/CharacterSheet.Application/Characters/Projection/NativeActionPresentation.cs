using System.Text.Json.Nodes;

namespace CharacterSheet.Application.Characters;

/// <summary>Read the current native action projection, never reconstruct a weapon
/// calculation or turn an unresolved feature into a use authorization.</summary>
public static class NativeActionPresentation
{
    public sealed record Result(string Status, IReadOnlyList<ActionAttackPresentationView> Actions);

    public static Result? Read(JsonNode? node,
        IReadOnlyList<CharacterFeaturePresentationView>? classFeatures,
        InventoryMechanicsPresentationView? inventory, JsonObject? verifiedActions = null, int? verifiedArmorAdjustment = null,
        bool ordinaryAttackSupported = false, IReadOnlyDictionary<string, int>? damageAbilities = null,
        bool knownAttackInputs = false)
    {
        if (node is not JsonObject projection || Text(projection, "status") != "partial" ||
            projection["actions"] is not JsonArray actions ||
            actions.Count > 4096 + 33 * (classFeatures?.Count ?? 0))
            return null;

        // The native inventory is bounded independently of feature grants.
        // Index validated snapshots once instead of scanning for every row.
        var owned = inventory?.Snapshot?.ToLookup(item => item.Id);
        var factsByOccurrence = inventory?.ItemOccurrences?.ToLookup(item => item.OccurrenceId);
        var grants = classFeatures?.ToLookup(feature => feature.Key, StringComparer.Ordinal);
        var verifiedByKey = verifiedActions is not null && Text(verifiedActions, "status") == "partial" &&
            verifiedActions["actions"] is JsonArray verifiedRows && verifiedRows.Count <= 4096 + 33 * (classFeatures?.Count ?? 0)
            ? verifiedRows.OfType<JsonObject>().ToLookup(row => Text(row, "actionKey") ?? "", StringComparer.Ordinal)
            : null;
        var result = new List<ActionAttackPresentationView>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in actions)
        {
            if (entry is not JsonObject action ||
                Text(action, "actionKey") is not { Length: > 0 } key || !seen.Add(key) ||
                Text(action, "displayName") is not { Length: > 0 } name ||
                Text(action, "sourceConceptKey") is not { Length: > 0 } source ||
                Text(action, "kind") is not ("attack" or "activity") ||
                Text(action, "state") != "partial" ||
                Text(action, "unresolvedReason") is not { Length: > 0 } reason ||
                action["limitedUse"] is not JsonValue limitedValue ||
                !limitedValue.TryGetValue<bool>(out var limited))
                return null;
            var occurrence = Text(action, "sourceOccurrenceId");
            string sourceLabel;
            ClassActionGrantPresentationView? featureGrant = null;
            OrdinaryWeaponAccuracyPresentationView? accuracy = null;
            IReadOnlyList<OrdinaryActionDamagePresentationView>? damage = null;
            if (occurrence is not null)
            {
                // Preserve the occurrence boundary. An item definition alone
                // is not proof of ownership or effective equipped state.
                if (!Guid.TryParseExact(occurrence, "D", out var id) ||
                    occurrence != id.ToString("D") || key != "weapon:" + occurrence ||
                    Text(action, "kind") != "attack" || limited || action["featureGrant"] is not null ||
                    owned is null || factsByOccurrence is null)
                    return null;
                var snapshots = owned[id].ToArray();
                var occurrences = factsByOccurrence[id].ToArray();
                if (snapshots.Length != 1 || occurrences.Length != 1)
                    return null;
                var item = snapshots[0];
                var facts = occurrences[0].Facts;
                if (item.RuleConceptKey != source || !item.IsEquipped || !item.IsCarried ||
                    item.Quantity != 1 || item.ContainerOccurrenceId is not null ||
                    facts?.Any(fact => fact.Key == "equipment-category" && fact.Value == "weapon") != true ||
                    facts.Any(fact => fact.Key == "requires-attunement" &&
                        fact.Value == (item.IsAttuned ? "Yes" : "No")) != true)
                    return null;
                sourceLabel = "Native equipped weapon";
                var matches = verifiedByKey?[key].ToArray();
                var types = facts.Where(fact => fact.Key == "equipment-type").ToArray();
                if (matches is { Length: 1 } && types.Length == 1 &&
                    Text(matches[0], "sourceOccurrenceId") == occurrence &&
                    Text(matches[0], "sourceConceptKey") == source &&
                    Text(matches[0], "displayName") == name &&
                    Text(matches[0], "kind") == "attack" && Text(matches[0], "state") == "partial" &&
                    matches[0]["limitedUse"] is JsonValue verifiedLimited &&
                    verifiedLimited.TryGetValue<bool>(out var isLimited) && !isLimited)
                {
                    accuracy = ReadAccuracy(matches[0]["ordinaryAccuracy"], types[0].Value, verifiedArmorAdjustment);
                    if (accuracy is { Status: "resolved", Options: { } options })
                        damage = ReadDamage(matches[0]["ordinaryDamage"], options);
                }
                // The baseline never claims effects beyond the ordinary
                // profile. Match modifier inputs independently of training.
                if (!item.IsAttuned && types.Length == 1 && damageAbilities is not null)
                    damage ??= ReadDamage(action["ordinaryDamage"], null, damageAbilities);
                // A positive known qualification settles the binary attack
                // contribution even if other training sources are incomplete.
                // Never treat absence from the known subset as nonproficiency.
                if (accuracy is null && knownAttackInputs && types.Length == 1)
                    accuracy = ReadAccuracy(action["ordinaryAccuracy"], types[0].Value,
                        verifiedArmorAdjustment, knownSources: true);
                if (ordinaryAttackSupported)
                    accuracy ??= new("unresolved", Reason: verifiedArmorAdjustment is null
                        ? "Resolve armor training to roll accuracy."
                        : Text(action["ordinaryAccuracy"] as JsonObject, "reason") ??
                            "Complete the character’s training and other unresolved rules inputs to roll accuracy.");
            }
            else
            {
                var featureKey = "feature:" + source;
                var single = key == featureKey;
                var multi = key.StartsWith(featureKey + ":", StringComparison.Ordinal) &&
                    key.Length - featureKey.Length is >= 2 and <= 101 &&
                    key[(featureKey.Length + 1)..].All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.');
                var matches = grants?[source].Where(feature => feature.State == "established" &&
                    (!single || feature.Label == name)).ToArray();
                if ((!single && !multi) || matches is not { Length: 1 })
                    return null;
                var earned = matches[0];
                if (earned.SourceConceptKey is { Length: > 0 } classId &&
                    earned.ClassOccurrenceId is { Length: > 0 } classOccurrence &&
                    earned.AcquisitionLevel is int level)
                    featureGrant = new(classId, classOccurrence, level,
                        earned.AcquisitionDecisionId, earned.DecisionAcquisitionLevel);
                if (action["featureGrant"] is JsonNode supplied &&
                    (supplied is not JsonObject grant || featureGrant is null ||
                     Text(grant, "classId") != featureGrant.ClassId ||
                     Text(grant, "classOccurrenceId") != featureGrant.ClassOccurrenceId ||
                     Number(grant, "acquisitionLevel") != featureGrant.AcquisitionLevel ||
                     Text(grant, "acquisitionDecisionId") != featureGrant.AcquisitionDecisionId ||
                     Number(grant, "decisionAcquisitionLevel") != featureGrant.DecisionAcquisitionLevel))
                    return null;
                sourceLabel = "Native Class feature";
                if (featureGrant is not null && action["featureGrant"] is JsonObject &&
                    Text(action, "kind") == "attack" && !limited)
                    damage = ReadDamage(action["ordinaryDamage"], null);
            }
            result.Add(new(key, name, ActionType: Text(action, "actionType"),
                SourceAttributions: [new("native-action:" + key, sourceLabel, Detail: featureGrant is null ? source :
                    source + " · Class level " + featureGrant.AcquisitionLevel +
                    (featureGrant.DecisionAcquisitionLevel is int decisionLevel ? " · Decision level " + decisionLevel : ""))],
                ActionKind: Text(action, "kind"), ActionStatus: "partial", LimitedUse: limited,
                Description: Text(action, "description"), UnresolvedReason: reason,
                SourceOccurrenceId: occurrence, FeatureGrant: featureGrant, OrdinaryAccuracy: accuracy, OrdinaryDamage: damage));
        }
        return new("partial", result.ToArray());
    }

    // A native partial action can authorize a baseline dice roll without authorizing
    // casting, target damage, or a resource mutation. Never accept a preview weapon
    // damage value or borrow a profile's modifier from another attack option.
    private static IReadOnlyList<OrdinaryActionDamagePresentationView>? ReadDamage(JsonNode? node,
        IReadOnlyList<OrdinaryWeaponAttackOptionPresentationView>? weaponOptions,
        IReadOnlyDictionary<string, int>? damageAbilities = null)
    {
        if (node is not JsonArray entries || entries.Count is < 1 or > 64 ||
            (damageAbilities is null && entries.Count != (weaponOptions?.Count ?? 1))) return null;
        var seen = new HashSet<(string, string?)>();
        var results = new List<OrdinaryActionDamagePresentationView>();
        foreach (var entry in entries)
        {
            if (entry is not JsonObject row || Text(row, "profileId") is not { Length: > 0 and <= 100 } id ||
                Text(row, "delivery") is not { Length: > 0 } delivery ||
                Number(row, "count") is not int count || count is < 1 or > 40 ||
                Number(row, "sides") is not int sides || sides is < 2 or > 100 ||
                Number(row, "modifier") is not int modifier || modifier is < -9999 or > 9999 ||
                Text(row, "damageType") is not { Length: > 0 and <= 32 } type ||
                type.Any(c => !char.IsAsciiLetterLower(c) && c != '-'))
                return null;
            var ability = Text(row, "governingAbility");
            if (!seen.Add((id, ability)) || (damageAbilities is not null
                    ? delivery is not ("melee" or "thrown" or "projectile") ||
                        ability is not ("strength" or "dexterity") ||
                        !damageAbilities.TryGetValue(ability, out var verifiedModifier) || modifier != verifiedModifier
                    : weaponOptions is null
                    ? id != "beam" || delivery != "spell" || row["governingAbility"] is not null || modifier != 0
                    : !weaponOptions.Any(option => option.ProfileId == id && option.Delivery == delivery &&
                        option.GoverningAbility == ability && option.AbilityModifier == modifier)))
                return null;
            results.Add(new(id, delivery, ability, count, sides, modifier, type));
        }
        return results;
    }

    private static OrdinaryWeaponAccuracyPresentationView? ReadAccuracy(JsonNode? node, string? type, int? armor, bool knownSources = false)
    {
        if (node is not JsonObject accuracy || Text(accuracy, "scope") != (knownSources ? "preview" : "verified-owner-ordinary") ||
            type is null || Text(accuracy, "equipmentTypeId") != type)
            return null;
        if (!knownSources && Text(accuracy, "status") == "unresolved")
            return new("unresolved", Reason: Text(accuracy, "reason") ?? "Attack accuracy unresolved");
        if (Text(accuracy, "status") != "resolved" || armor is null ||
            accuracy["qualification"] is not JsonObject qualification ||
            Text(qualification, "status") != "resolved" ||
            (knownSources ? Text(qualification, "scope") is not ("known-sources" or "earned-class-features") :
                Text(qualification, "scope") != "composed") ||
            Number(qualification, knownSources ? "establishedTrainingLevel" : "trainingLevel") is not int level ||
            level < (knownSources ? 1 : 0) ||
            qualification["proficient"] is not JsonValue proficient ||
            !proficient.TryGetValue<bool>(out var trained) || trained != (level > 0) ||
            accuracy["options"] is not JsonArray rows || rows.Count is < 1 or > 64)
            return null;
        var options = new List<OrdinaryWeaponAttackOptionPresentationView>();
        var seen = new HashSet<(string, string)>();
        foreach (var row in rows)
        {
            var feat = row is JsonObject obj ? Number(obj, "featAdjustment") ?? 0 : 0;
            if (row is not JsonObject option || feat < 0 ||
                feat != 0 && Text(option, "delivery") != "projectile" ||
                Text(option, "profileId") is not { Length: > 0 } profile ||
                Text(option, "delivery") is not ("melee" or "thrown" or "projectile") ||
                Text(option, "governingAbility") is not ("strength" or "dexterity") ||
                !seen.Add((profile, Text(option, "governingAbility")!)) ||
                Number(option, "modifier") is not int modifier ||
                Number(option, "baseAttackBonus") is not int bab || bab < 0 ||
                Number(option, "proficiencyModifier") is not int pm || pm < 0 ||
                Number(option, "trainingContribution") is not int training ||
                training != (long)bab - (trained ? 0 : pm) ||
                Number(option, "abilityModifier") is not int ability ||
                Number(option, "armorAdjustment") is not int armorAdjustment || armorAdjustment != armor ||
                Number(option, "conditionAdjustment") is not int condition ||
                modifier != (long)training + ability + armorAdjustment + condition + feat)
                return null;
            var mode = Text(option, "rollMode");
            var reason = Text(option, "rollModeReason");
            if (mode is not (null or "normal" or "advantage" or "disadvantage" or "emphasis") ||
                mode is null && string.IsNullOrWhiteSpace(reason))
                return null;
            options.Add(new(profile, Text(option, "delivery")!, Text(option, "governingAbility")!,
                modifier, bab, pm, training, ability, armorAdjustment, condition, mode, reason, feat));
        }
        return new("resolved", level, options, KnownSourcesOnly: knownSources);
    }

    // A basis is not an entitlement. Only the spell-access owner can
    // bind one already-calculated ability row to an earned spell source.
    public static IReadOnlyList<OrdinaryWeaponAttackOptionPresentationView>? ReadSpellBasis(
        JsonNode? node, int? armor)
    {
        if (node is not JsonObject basis || Text(basis, "status") != "resolved" ||
            Text(basis, "scope") != "verified-owner-ordinary" || armor is null ||
            basis["options"] is not JsonArray rows || rows.Count is < 1 or > 6)
            return null;
        var options = new List<OrdinaryWeaponAttackOptionPresentationView>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            if (row is not JsonObject option || Text(option, "profileId") != "spell-attack" ||
                Text(option, "delivery") != "spell" ||
                Text(option, "governingAbility") is not ("strength" or "dexterity" or "constitution" or
                    "intelligence" or "wisdom" or "charisma") ||
                !seen.Add(Text(option, "governingAbility")!) ||
                Number(option, "modifier") is not int modifier ||
                Number(option, "baseAttackBonus") is not int bab || bab < 0 ||
                Number(option, "proficiencyModifier") is not int pm || pm < 0 ||
                Number(option, "trainingContribution") != bab ||
                Number(option, "abilityModifier") is not int ability ||
                Number(option, "armorAdjustment") is not int adjustment || adjustment != armor ||
                Number(option, "conditionAdjustment") is not int condition ||
                modifier != (long)bab + ability + adjustment + condition)
                return null;
            var mode = Text(option, "rollMode");
            var reason = Text(option, "rollModeReason");
            if (mode is not (null or "normal" or "advantage" or "disadvantage" or "emphasis") ||
                mode is null && string.IsNullOrWhiteSpace(reason))
                return null;
            options.Add(new("spell-attack", "spell", Text(option, "governingAbility")!,
                modifier, bab, pm, bab, ability, adjustment, condition, mode, reason));
        }
        return options;
    }

    private static int? Number(JsonObject node, string key) =>
        node[key] is JsonValue value && value.TryGetValue<int>(out var number) ? number : null;

    private static string? Text(JsonObject? node, string key) =>
        node?[key] is JsonValue value && value.TryGetValue<string>(out var text) ? text : null;
}
