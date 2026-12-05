using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;

namespace CharacterSheet.UnitTests;

public sealed class NativeClassAdvancementPresentationTests
{
    [Fact]
    public void ConflictingOrMalformedFeatureProvenanceDoesNotAppearInAdvancementPreview()
    {
        var projection = JsonNode.Parse("""
            {"featureIds":["feature.parent","feature.child","feature.foreign","feature.malformed","feature.legacy"],
             "grantedFeatures":[
               {"id":"feature.parent","name":"Parent","kind":"future","sourceId":"class.fixture","acquisitionLevel":1,"classOccurrenceId":"occ"},
               {"id":"feature.parent","name":"Conflicting parent","kind":"future","sourceId":"class.other","acquisitionLevel":1,"classOccurrenceId":"other"},
               {"id":"feature.child","name":"Child","kind":"future","sourceId":"class.fixture","acquisitionLevel":3,"classOccurrenceId":"occ","parentFeatureId":"feature.parent"},
               {"id":"feature.foreign","name":"Foreign","kind":"classFeature","sourceId":"class.other","acquisitionLevel":3},
               {"id":"feature.malformed","name":"Malformed","kind":"classFeature","sourceId":"class.fixture","acquisitionLevel":3,"classOccurrenceId":42},
               {"id":"feature.legacy","name":"Legacy","kind":"classFeature","sourceId":"class.fixture","acquisitionLevel":3}
             ]}
            """)!;
        var changes = NativeClassAdvancementPresentation.ReadChanges(projection, "class.fixture", "occ", 3);
        Assert.Equal("Legacy", Assert.Single(changes).Label);
    }

    [Fact]
    public void EquipmentReplacementRejectsAmbiguousFeatureProvenanceWithoutHidingOtherSources()
    {
        var projection = JsonNode.Parse("""
            {
              "featureIds":["feature.ambiguous","feature.valid"],
              "grantedFeatures":[
                {"id":"feature.ambiguous","sourceId":"class.fixture"},
                {"id":"feature.ambiguous","sourceId":"class.other"},
                {"id":"feature.valid","sourceId":"class.fixture"}
              ],
              "effectiveEquipment":{"duplicateChoiceOptions":[]}
            }
            """)!;
        var options = projection["effectiveEquipment"]!["duplicateChoiceOptions"]!.AsArray();
        void Add(char key, string source, string occurrence) => options.Add(new JsonObject
        {
            ["choiceKey"] = new string(key, 64),
            ["originalQualificationId"] = "equipment.tool.example",
            ["provenance"] = new JsonObject
            {
                ["sourceId"] = source, ["sourceOccurrenceId"] = occurrence, ["grantId"] = "grant"
            },
            ["eligibleQualificationIds"] = new JsonArray(JsonValue.Create("equipment.tool.alternate"))
        });
        Add('a', "feature.ambiguous", "occ:feature.ambiguous:3");
        Add('b', "feature.valid", "occ:feature.valid:3");
        Add('c', "background.fixture", "life:fixture");
        Add('d', "feature.valid", "foreign:feature.valid:3");
        var choices = NativeEquipmentChoicePresentation.ReadChoices(projection,
            [("class.fixture", "occ")], null,
            [new CharacterFeaturePresentationView("feature.valid", "Valid", "classFeature", "established",
                SourceConceptKey: "class.fixture", AcquisitionLevel: 3, ClassOccurrenceId: "occ")]);
        Assert.Equal(new[] { NativeEquipmentChoicePresentation.DuplicatePrefix + new string('b', 64),
            NativeEquipmentChoicePresentation.DuplicatePrefix + new string('c', 64) },
            choices.Select(c => c.ChoiceKey));
        Assert.Equal(new[] { "class.fixture", "background.fixture" }, choices.Select(c => c.SourceConceptKey));
    }

    [Fact]
    public void FinalProjectionShowsNewFeatureAndScopedAssociatedGrantsWithoutRecalculatingThem()
    {
        var projection = JsonNode.Parse("""
            {
              "rulesetId":"first-party-001","fingerprint":"fixture",
              "featureIds":["feature.parent","feature.child","feature.unrelated"],
              "grantedFeatures":[
                {"id":"feature.parent","name":"Parent","kind":"future-parent","sourceId":"class.fixture","acquisitionLevel":1,"classOccurrenceId":"occ"},
                {"id":"feature.child","name":"Improvement","kind":"future-child","sourceId":"class.fixture","acquisitionLevel":3,"parentFeatureId":"feature.parent","classOccurrenceId":"occ"},
                {"id":"feature.unrelated","name":"Unrelated","kind":"future-child","sourceId":"class.other","acquisitionLevel":3,"classOccurrenceId":"other"}
              ],
              "earnedClassEquipment":{"status":"resolved","rulesetId":"first-party-001","fingerprint":"fixture","qualifications":[
                {"qualificationId":"equipment.group.weapon.fixture","provenance":[{"sourceId":"feature.child","sourceOccurrenceId":"occ:feature.child:3"},{"sourceId":"feature.child","sourceOccurrenceId":"other:feature.child:3"}]}
              ]},
              "earnedSpellAcquisitionGrants":[
                {"sourceId":"feature.child","grantOccurrenceId":"occ:bonus:3","targetClassId":"class.fixture","targetOccurrenceId":"occ","grantedAtClassLevel":3},
                {"sourceId":"feature.child","grantOccurrenceId":"other:bonus:3","targetClassId":"class.other","targetOccurrenceId":"other","grantedAtClassLevel":3}
              ],
              "resources":[{"id":"resource.fixture","maximum":2}]
            }
            """)!;
        var changes = NativeClassAdvancementPresentation.ReadChanges(projection, "class.fixture", "occ", 3);
        Assert.Equal(new[] { "resulting-feature", "resulting-equipment-proficiency", "resulting-spell-acquisition", "resulting-resource" },
            changes.Select(c => c.Kind));
        Assert.Equal("Improvement", changes[0].Label);
        Assert.Contains("equipment.group.weapon.fixture", changes[1].Detail);
        projection["grantedFeatures"]![1]!["parentFeatureId"] = "feature.missing";
        Assert.Equal("resulting-resource", Assert.Single(NativeClassAdvancementPresentation.ReadChanges(
            projection, "class.fixture", "occ", 3)).Kind);
    }
}
