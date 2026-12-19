using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;
using Xunit;

namespace CharacterSheet.UnitTests;

public sealed class NativeActionPresentationTests
{
    [Fact]
    public void ReadsOnlyEarnedPartialFeatureCandidates()
    {
        var node = JsonNode.Parse("""
            {"status":"partial","actions":[{"actionKey":"feature:feature.rite","displayName":"Rite",
            "kind":"activity","state":"partial","sourceConceptKey":"feature.rite","actionType":"other",
            "limitedUse":true,"description":"One minute","unresolvedReason":"Ledger unavailable"}]}
            """);
        CharacterFeaturePresentationView[] grants = [new("feature.rite", "Rite", "classFeature", "established")];
        var result = NativeActionPresentation.Read(node, grants, null);
        var action = Assert.Single(result!.Actions);
        Assert.Equal("partial", result.Status);
        Assert.True(action.LimitedUse);
        Assert.Equal("partial", action.ActionStatus);
        Assert.Null(action.AttackOrCheck);
        Assert.Null(action.Damage);
        Assert.Null(NativeActionPresentation.Read(node, [], null));
    }

    [Fact]
    public void EarnedArtisticExpressionCanProvideMultipleIndependentlyNamedActions()
    {
        var node = JsonNode.Parse("""
            {"status":"partial","actions":[
            {"actionKey":"feature:artistic-expression.test:prepare","displayName":"Prepare","kind":"activity",
            "state":"partial","sourceConceptKey":"artistic-expression.test","limitedUse":true,"unresolvedReason":"Table adjudication"},
            {"actionKey":"feature:artistic-expression.test:serve","displayName":"Serve","kind":"activity",
            "state":"partial","sourceConceptKey":"artistic-expression.test","limitedUse":false,"unresolvedReason":"Table adjudication"}]}
            """)!;
        CharacterFeaturePresentationView[] grants =
            [new("artistic-expression.test", "Test Expression", "artistic-expression", "established")];
        var result = NativeActionPresentation.Read(node, grants, null);
        Assert.Equal(2, result!.Actions.Count);
        Assert.Null(NativeActionPresentation.Read(node, [], null));
        node["actions"]![1]!["actionKey"] = "feature:artistic-expression.test:serve:bad";
        Assert.Null(NativeActionPresentation.Read(node, grants, null));
    }

    [Theory]
    [InlineData("artistic-specialization")]
    [InlineData("artistic-specialization-feature")]
    [InlineData("future-class-feature")]
    public void EarnedFeatureActionsAreNotRestrictedByCategory(string kind)
    {
        var node = JsonNode.Parse("""
            {"status":"partial","actions":[
            {"actionKey":"feature:feature.future:use","displayName":"Use","kind":"activity",
            "state":"partial","sourceConceptKey":"feature.future","limitedUse":false,"unresolvedReason":"Manual"},
            {"actionKey":"feature:feature.rite","displayName":"Rite","kind":"activity",
            "state":"partial","sourceConceptKey":"feature.rite","limitedUse":true,"unresolvedReason":"Ledger unavailable"}]}
            """);
        CharacterFeaturePresentationView[] grants = [
            new("feature.future", "Future", kind, "established"),
            new("feature.rite", "Rite", "classFeature", "established")];
        Assert.Equal(2, NativeActionPresentation.Read(node, grants, null)!.Actions.Count);
        Assert.Null(NativeActionPresentation.Read(node, [grants[1]], null));
        Assert.Null(NativeActionPresentation.Read(node, [grants[0] with { State = "unresolved" }, grants[1]], null));
    }

    [Fact]
    public void FeatureActionProvenanceMustMatchTheEarnedDecisionAndOccurrence()
    {
        var node = JsonNode.Parse("""
            {"status":"partial","actions":[
            {"actionKey":"feature:feature.fixture:use","displayName":"Use","kind":"activity",
            "state":"partial","sourceConceptKey":"feature.fixture","limitedUse":false,"unresolvedReason":"Pending",
            "featureGrant":{"classId":"class.fixture","classOccurrenceId":"occ","acquisitionLevel":6,
            "acquisitionDecisionId":"choice","decisionAcquisitionLevel":3}}]}
            """)!;
        CharacterFeaturePresentationView[] earned = [new("feature.fixture", "Feature", "future", "established",
            "class.fixture", AcquisitionLevel: 6, ClassOccurrenceId: "occ",
            AcquisitionDecisionId: "choice", DecisionAcquisitionLevel: 3)];
        var result = NativeActionPresentation.Read(node, earned, null);
        var action = Assert.Single(result!.Actions);
        Assert.Equal(new ClassActionGrantPresentationView("class.fixture", "occ", 6, "choice", 3),
            action.FeatureGrant);
        Assert.Null(action.SourceOccurrenceId);
        node["actions"]![0]!["featureGrant"]!["decisionAcquisitionLevel"] = 6;
        Assert.Null(NativeActionPresentation.Read(node, earned, null));
        node["actions"]![0]!["featureGrant"]!["decisionAcquisitionLevel"] = 3;
        node["actions"]![0]!["featureGrant"]!["classOccurrenceId"] = "other";
        Assert.Null(NativeActionPresentation.Read(node, earned, null));
    }

    [Fact]
    public void WeaponCandidatesMustMatchSavedOccurrenceAndVerifiedClassification()
    {
        var id = Guid.NewGuid();
        var node = JsonNode.Parse("""
            {"status":"partial","actions":[{"displayName":"Sword","kind":"attack","state":"partial",
            "sourceConceptKey":"item.sword","limitedUse":false,"unresolvedReason":"Attack unavailable"}]}
            """)!;
        node["actions"]![0]!["actionKey"] = "weapon:" + id.ToString("D");
        node["actions"]![0]!["sourceOccurrenceId"] = id.ToString("D");
        var inventory = new InventoryMechanicsPresentationView(
            ItemOccurrences: [new(id, Facts: [new("equipment-category", "Equipment category", "weapon"),
                new("requires-attunement", "Requires attunement", "No")])],
            Snapshot: [new(id, "item.sword", 1, true, true, false, null)]);
        var result = NativeActionPresentation.Read(node, null, inventory);
        Assert.Equal(id.ToString("D"), Assert.Single(result!.Actions).SourceOccurrenceId);
        Assert.Null(NativeActionPresentation.Read(node, null, inventory with { Snapshot = [] }));
        Assert.Null(NativeActionPresentation.Read(node, null, inventory with { ItemOccurrences = [] }));
        Assert.Null(NativeActionPresentation.Read(node, null, inventory with {
            Snapshot = [inventory.Snapshot![0] with { IsAttuned = true }]
        }));
        Assert.Null(NativeActionPresentation.Read(node, null, inventory with {
            ItemOccurrences = [new(id, Facts: [new("equipment-category", "Equipment category", "weapon")])]
        }));
        Assert.Null(NativeActionPresentation.Read(node, null, inventory with {
            Snapshot = [inventory.Snapshot![0], inventory.Snapshot[0]]
        }));
        Assert.Null(NativeActionPresentation.Read(node, null, null));
    }

    [Fact]
    public void OrdinaryAccuracyRequiresBoundOwnerResultAndMatchingArmor()
    {
        var id = Guid.NewGuid();
        var node = JsonNode.Parse("""
            {"status":"partial","actions":[{"displayName":"Club","kind":"attack","state":"partial",
            "sourceConceptKey":"item.club","limitedUse":false,"unresolvedReason":"Execution pending",
            "ordinaryAccuracy":{"status":"resolved","scope":"verified-owner-ordinary","equipmentTypeId":"equipment.club",
            "qualification":{"scope":"composed","status":"resolved","trainingLevel":0,"proficient":false},
            "options":[{"profileId":"melee","delivery":"melee","governingAbility":"strength","modifier":-1,
            "baseAttackBonus":0,"proficiencyModifier":2,"trainingContribution":-2,"abilityModifier":3,
            "armorAdjustment":-2,"conditionAdjustment":0,"rollMode":"normal"}]}}]}
            """)!.AsObject();
        node["actions"]![0]!["actionKey"] = "weapon:" + id.ToString("D");
        node["actions"]![0]!["sourceOccurrenceId"] = id.ToString("D");
        node["actions"]![0]!["ordinaryDamage"] = JsonNode.Parse("""
            [{"profileId":"melee","delivery":"melee","governingAbility":"strength",
              "count":1,"sides":4,"modifier":3,"damageType":"bludgeoning"}]
            """);
        var inventory = new InventoryMechanicsPresentationView(
            ItemOccurrences: [new(id, Facts: [new("equipment-category", "Equipment category", "weapon"),
                new("equipment-type", "Equipment type", "equipment.club"),
                new("requires-attunement", "Requires attunement", "No")])],
            Snapshot: [new(id, "item.club", 1, true, true, false, null)]);
        Assert.Null(Assert.Single(NativeActionPresentation.Read(node, null, inventory)!.Actions).OrdinaryAccuracy);
        var withheld = Assert.Single(NativeActionPresentation.Read(node, null, inventory,
            ordinaryAttackSupported: true)!.Actions).OrdinaryAccuracy;
        Assert.Equal("unresolved", withheld!.Status);
        Assert.Null(withheld.Options);
        var contradictory = Assert.Single(NativeActionPresentation.Read(node, null, inventory, node, 0,
            ordinaryAttackSupported: true)!.Actions).OrdinaryAccuracy;
        Assert.Equal("unresolved", contradictory!.Status);
        Assert.Null(contradictory.Options);
        var result = Assert.Single(NativeActionPresentation.Read(node, null, inventory, node, -2)!.Actions);
        Assert.Equal("partial", result.ActionStatus);
        Assert.Equal(-1, Assert.Single(result.OrdinaryAccuracy!.Options!).Modifier);
        Assert.Equal(new OrdinaryActionDamagePresentationView("melee", "melee", "strength", 1, 4, 3, "bludgeoning"),
            Assert.Single(result.OrdinaryDamage!));
        Assert.Null(Assert.Single(NativeActionPresentation.Read(node, null, inventory)!.Actions).OrdinaryDamage);
        node["actions"]![0]!["ordinaryDamage"]![0]!["modifier"] = -1;
        Assert.Null(Assert.Single(NativeActionPresentation.Read(node, null, inventory, node, -2)!.Actions).OrdinaryDamage);
        Assert.Null(Assert.Single(NativeActionPresentation.Read(node, null, inventory, node, 0)!.Actions).OrdinaryAccuracy);
        node["actions"]![0]!["ordinaryAccuracy"]!["scope"] = "preview";
        Assert.Null(Assert.Single(NativeActionPresentation.Read(node, null, inventory, node, -2)!.Actions).OrdinaryAccuracy);
    }

    [Fact]
    public void SpellBasisRejectsPreviewAndConflictingArmorOrTraining()
    {
        var node = JsonNode.Parse("""
            {"status":"resolved","scope":"verified-owner-ordinary","options":[
            {"profileId":"spell-attack","delivery":"spell","governingAbility":"charisma","modifier":2,
            "baseAttackBonus":1,"proficiencyModifier":2,"trainingContribution":1,"abilityModifier":3,
            "armorAdjustment":-2,"conditionAdjustment":0,"rollMode":"normal"}]}
            """)!.AsObject();
        Assert.Equal(2, Assert.Single(NativeActionPresentation.ReadSpellBasis(node, -2)!).Modifier);
        Assert.Null(NativeActionPresentation.ReadSpellBasis(node, 0));
        node["options"]![0]!["trainingContribution"] = -1;
        Assert.Null(NativeActionPresentation.ReadSpellBasis(node, -2));
        node["options"]![0]!["trainingContribution"] = 1;
        node["scope"] = "preview";
        Assert.Null(NativeActionPresentation.ReadSpellBasis(node, -2));
    }

    [Fact]
    public void MissingProjectionIsNotAnEmptyProjection()
    {
        Assert.Null(NativeActionPresentation.Read(null, null, null));
        var result = NativeActionPresentation.Read(JsonNode.Parse("""{"status":"partial","actions":[]}"""), null, null);
        Assert.Empty(result!.Actions);
        Assert.Equal("partial", result.Status);
    }
}
