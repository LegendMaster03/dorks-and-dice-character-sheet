using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;

namespace CharacterSheet.UnitTests;

public sealed class NativeInventoryPresentationTests
{
    private static readonly Guid Id = Guid.Parse("00000000-0000-0000-0000-000000000001");
    private static readonly CharacterInventoryItemOccurrenceView Item =
        new(Id, "baseitem.longsword", DateTimeOffset.UnixEpoch, Quantity: 2);

    [Fact]
    public void ArmorPreviewSendsSavedSizeAndVerifiedWearerSizeWithoutDeclarations()
    {
        var armor = Item with { RuleConceptKey = "baseitem.chain-mail", Quantity = 1, IsEquipped = true,
            ArmorManufacturedSizeIndex = 1 };
        var declaration = NativeInventoryPresentation.CreateArmorPreview([armor], "large");
        Assert.Equal(Id.ToString("D"), declaration.HoldingId);
        Assert.Equal(1, declaration.ManufacturedSizeIndex);
        Assert.Equal(1, declaration.WearerSizeIndex);
        Assert.Null(NativeInventoryPresentation.CreateArmorPreview([armor], null).WearerSizeIndex);
        Assert.Null(NativeInventoryPresentation.CreateArmorPreview([armor with { IsEquipped = false }], "large").HoldingId);
        Assert.Null(NativeInventoryPresentation.CreateArmorPreview([armor, armor with { Id = Guid.NewGuid() }], "large").HoldingId);
        Assert.Equal(12, NativeInventoryPresentation.CreateArmorPreview([armor], "size.index.12").WearerSizeIndex);
        var defaultSize = NativeInventoryPresentation.CreateArmorPreview([armor with { ArmorManufacturedSizeIndex = null }], "medium");
        Assert.Null(defaultSize.HoldingId);
        Assert.Null(defaultSize.ManufacturedSizeIndex);
        Assert.Equal(0, defaultSize.WearerSizeIndex);
    }

    [Fact]
    public void NonMediumArmorReferenceMassIsNotPresentedAsActualMass()
    {
        var armor = Item with { Quantity = 1, RuleConceptKey = "baseitem.chain-mail",
            ArmorManufacturedSizeIndex = 1 };
        var input = Assert.Single(NativeInventoryPresentation.CreateInput([armor]));
        Assert.Equal(1, input.ArmorManufacturedSizeIndex);
        var node = Result();
        node["status"] = "partial";
        node["carriedWeightPounds"] = null;
        var item = node["items"]![0]!.AsObject();
        item["definitionId"] = armor.RuleConceptKey;
        item["equipmentCategory"] = "armor";
        item["inventoryCategory"] = "armor";
        item["equipmentTypeId"] = "equipment.armor.chain-mail";
        item["status"] = "partial";
        item["unitWeightPounds"] = null;
        item["armorReferenceWeightPounds"] = 40;
        // The bridge consumes a parsed native JSON response, not a CLR-backed integer node.
        var result = NativeInventoryPresentation.Read(JsonNode.Parse(node.ToJsonString()), [armor])!;
        Assert.Equal("Unavailable", result.Carrying!.Carried!.Value);
        var facts = Assert.Single(result.ItemOccurrences!).Facts!;
        Assert.DoesNotContain(facts, f => f.Key == "weight");
        Assert.Contains(facts, f => f.Key == "armor-reference-weight" && f.Value == "40 lb");
    }

    [Fact]
    public void ShieldPreviewUsesOnlyAnExactEquippedDeclaredOccurrence()
    {
        var shield = Item with { RuleConceptKey = "baseitem.heavy-shield", Quantity = 1,
            IsEquipped = true, ShieldUsableOrdinaryUnmodified = true };
        var declaration = NativeInventoryPresentation.CreateShieldPreview([shield]);
        Assert.Equal(Id.ToString("D"), declaration.HoldingId);
        Assert.True(declaration.UsableOrdinaryUnmodified);
        Assert.Null(NativeInventoryPresentation.CreateShieldPreview([shield with { IsEquipped = false }]).HoldingId);
        Assert.Null(NativeInventoryPresentation.CreateShieldPreview([shield, shield with { Id = Guid.NewGuid() }]).HoldingId);
    }

    [Fact]
    public void ArmorHandlingFactsAreDisplayedBeforeEquipping()
    {
        var node = Result();
        var item = node["items"]![0]!.AsObject();
        item["inventoryCategory"] = "armor";
        item["equipmentCategory"] = "armor";
        item["equipmentTypeId"] = "equipment.armor.chain-mail";
        item["armorHandlingReference"] = JsonNode.Parse("""
            {"donning":{"value":4,"unit":"minute"},"assistedDonning":{"value":120,"unit":"second"},
             "removal":{"value":1,"unit":"minute"},"assistedRemoval":{"value":30,"unit":"second"}}
            """);
        var facts = Assert.Single(NativeInventoryPresentation.Read(node, [Item])!.ItemOccurrences!).Facts!;
        Assert.Contains(facts, fact => fact.Key == "armor-donning" && fact.Value == "4 minutes");
        Assert.Contains(facts, fact => fact.Key == "armor-assisted-removal" && fact.Value == "30 seconds");
    }

    [Fact]
    public void NativeWeightAndTypeAreDisplayedWithoutSheetArithmetic()
    {
        var result = NativeInventoryPresentation.Read(Result(), [Item]);
        Assert.NotNull(result);
        Assert.Equal("6 lb", result.Carrying!.Carried!.Value);
        var facts = Assert.Single(result.ItemOccurrences!).Facts!;
        Assert.Contains(facts, fact => fact.Key == "weight" && fact.Value == "3 lb");
        Assert.Contains(facts, fact => fact.Key == "equipment-category" && fact.Value == "weapon");
        Assert.Equal(2, Assert.Single(result.Snapshot!).Quantity);
        var input = Assert.Single(NativeInventoryPresentation.CreateInput([Item]));
        Assert.Equal("baseitem.longsword", input.DefinitionId);
        Assert.Equal(Id.ToString("D"), input.OccurrenceId);
        Assert.Equal(2, input.Quantity);
    }

    [Fact]
    public void EncumbranceConsumesOnlyCoreAssessmentAndSavedOption()
    {
        var input = NativeInventoryPresentation.CreateEncumbranceInput(true, "size.large");
        Assert.True(input.Enabled);
        Assert.Equal(1, input.EffectiveCapacitySizeIndex);
        Assert.Null(NativeInventoryPresentation.CreateEncumbranceInput(true, null).EffectiveCapacitySizeIndex);
        var assessment = JsonNode.Parse("""
            {"status":"heavily-encumbered","carryCapacityPounds":150,"speedReductionFeet":20,
             "disadvantagedAbilityIds":["ability.strength","ability.dexterity","ability.constitution"]}
            """);
        var view = NativeInventoryPresentation.Read(Result(), [Item],
            encumbrance: assessment, encumbranceEnabled: true)!.Carrying!;
        Assert.Equal("150 lb", view.Capacity!.Value);
        Assert.Equal("Heavily encumbered", view.Load!.Value);
        Assert.Equal(20, view.SpeedReductionFeet);
        Assert.Contains("ability.strength", view.DisadvantagedAbilityIds!);
        // The consumer renders Core's result, even if the synthetic fixture
        // total is different; it does not calculate a second threshold.
        var disabled = NativeInventoryPresentation.Read(Result(), [Item],
            encumbrance: assessment)!.Carrying!;
        Assert.False(disabled.EncumbranceEnabled);
        Assert.Equal("Encumbrance disabled", disabled.Load!.Value);
        Assert.Empty(disabled.DisadvantagedAbilityIds!);
        var unresolved = NativeInventoryPresentation.Read(Result(), [Item],
            encumbranceEnabled: true)!.Carrying!;
        Assert.Equal("unavailable", unresolved.EncumbranceStatus);
        Assert.Equal("Load not resolved", unresolved.Load!.Value);
        Assert.Null(unresolved.SpeedReductionFeet);
        var missing = Result();
        missing["carriedWeightPounds"] = null;
        var inconsistent = NativeInventoryPresentation.Read(missing, [Item],
            encumbrance: assessment, encumbranceEnabled: true)!.Carrying!;
        Assert.Equal("unresolved", inconsistent.EncumbranceStatus);
        Assert.Null(inconsistent.SpeedReductionFeet);
        Assert.Empty(inconsistent.DisadvantagedAbilityIds!);
    }

    [Fact]
    public void UnavailableMassAndMismatchedIdentityStayUnavailable()
    {
        var node = Result();
        node["carriedWeightPounds"] = null;
        var result = NativeInventoryPresentation.Read(node, [Item]);
        Assert.Equal("Unavailable", result!.Carrying!.Carried!.Value);
        Assert.Null(NativeInventoryPresentation.Read(node, [Item with { RuleConceptKey = "item.other" }]));
        Assert.Null(NativeInventoryPresentation.Read(node, []));
        node["status"] = "invalid";
        Assert.Null(NativeInventoryPresentation.Read(node, [Item]));
    }

    [Fact]
    public void ItemClassificationDoesNotClaimEquipmentQualification()
    {
        var node = Result();
        var projected = node["items"]![0]!.AsObject();
        projected.Remove("equipmentTypeId");
        projected.Remove("equipmentCategory");
        projected["inventoryCategory"] = "weapon";
        var facts = Assert.Single(NativeInventoryPresentation.Read(node, [Item])!.ItemOccurrences!).Facts!;
        Assert.Contains(facts, fact => fact.Key == "item-type" && fact.Value == "weapon");
        Assert.DoesNotContain(facts, fact => fact.Key is "equipment-type" or "equipment-category");
    }

    [Theory]
    [InlineData("harvest-component")]
    [InlineData("essence")]
    [InlineData("material")]
    public void CraftingInventoryCategoryDoesNotImplyEquipmentQualification(string category)
    {
        var node = Result();
        var projected = node["items"]![0]!.AsObject();
        projected.Remove("equipmentTypeId");
        projected.Remove("equipmentCategory");
        projected.Remove("unitWeightPounds");
        projected["inventoryCategory"] = category;
        node["carriedWeightPounds"] = null;
        var result = NativeInventoryPresentation.Read(node, [Item])!;
        var facts = Assert.Single(result.ItemOccurrences!).Facts!;
        Assert.Contains(facts, fact => fact.Key == "item-type" && fact.Value == category);
        Assert.DoesNotContain(facts, fact => fact.Key is "equipment-type" or "equipment-category" or "weight");
        Assert.Equal("Unavailable", result.Carrying!.Carried!.Value);
    }

    [Fact]
    public void EquipmentCoverageConsumesOnlyAuthoritativeBinaryResult()
    {
        var node = Result();
        var item = node["items"]![0]!.AsObject();
        item["equipmentCoverage"] = JsonNode.Parse("""
            {"scope":"earned-class-features","status":"resolved","proficient":true,
             "provenance":[{"sourceId":"feature.future","sourceOccurrenceId":"class:feature:3","grantId":"weapon"}]}
            """);
        var view = Assert.Single(NativeInventoryPresentation.Read(node, [Item])!.ItemOccurrences!);
        Assert.Contains(view.Facts!, f => f.Key == "equipment-proficiency" && f.Value == "Proficient");
        Assert.Contains(view.SourceAttributions!, a => a.Label == "feature.future");
        item["equipmentCoverage"]!["proficient"] = false;
        item["equipmentCoverage"]!["provenance"] = new JsonArray();
        Assert.DoesNotContain(Assert.Single(NativeInventoryPresentation.Read(node, [Item])!.ItemOccurrences!).Facts!,
            f => f.Key == "equipment-proficiency");
        item["equipmentCoverage"]!["scope"] = "composed";
        Assert.Contains(Assert.Single(NativeInventoryPresentation.Read(node, [Item])!.ItemOccurrences!).Facts!,
            f => f.Key == "equipment-proficiency" && f.Value == "Not proficient");
        item["equipmentCoverage"]!["scope"] = "earned-class-features";
        item["equipmentCoverage"]!["status"] = "unresolved";
        item["equipmentCoverage"]!["proficient"] = null;
        Assert.Contains(Assert.Single(NativeInventoryPresentation.Read(node, [Item])!.ItemOccurrences!).Facts!,
            f => f.Key == "equipment-proficiency" && f.Value == "Unresolved");
    }

    private static JsonObject Result() => JsonNode.Parse("""
        {"status":"resolved","carriedWeightPounds":6,"items":[
          {"occurrenceId":"00000000-0000-0000-0000-000000000001",
           "definitionId":"baseitem.longsword","equipmentTypeId":"equipment.weapon.longsword",
           "equipmentCategory":"weapon","unitWeightPounds":3,"requiresAttunement":false,
           "effectiveCarried":true,"status":"resolved"}],"issues":[]}
        """)!.AsObject();
}
