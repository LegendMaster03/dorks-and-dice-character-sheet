using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;
using CharacterSheet.Application.RulesCore;
#if NATIVE_LONG_REST
using CharacterSheet.Domain.Characters;
#endif
using RulesCore.Content;
using RulesCore.Mechanics;

if (args.Length != 1) throw new ArgumentException("Supply Rules Core data/rulesets path.");
var catalog = NativeCatalogLoader.Load(
    NativeRulesetLayout.Resolve(args[0], "first-party-001"));
var gateway = new RealEngineGateway(catalog);
var now = DateTimeOffset.UtcNow;
var occurrence = Guid.NewGuid();
var abilities = new Dictionary<string, int>(StringComparer.Ordinal) {
    ["strength"] = 14, ["dexterity"] = 12, ["constitution"] = 14,
    ["intelligence"] = 10, ["wisdom"] = 12, ["charisma"] = 16
};
var knownOptions = new[] {
    "patron.warlock.fiend", "pact.warlock.blade", "invocation.eldritch-sight"
};
foreach (var id in new[] { "class.warlock" }.Concat(knownOptions))
    Ensure(catalog.TryGetById(id, out _), "Missing native catalog entry " + id);

var request = new NativeCharacterRequest(catalog.RulesetId, catalog.Fingerprint,
    abilities, [new NativeAdvancement("class.warlock", 1, occurrence.ToString("D"))],
    SelectedOptions: knownOptions);
var projection = new NativeCharacterProjector(catalog).Project(request);
Ensure(projection.Status != "invalid", "Real native projection rejected Warlock.");
Ensure(projection.Values.TryGetValue("ability.strength.score", out var strength)
    && strength.Status == "resolved" && strength.Value == 14,
    "Core did not resolve the native Strength score.");
Ensure(projection.Values.TryGetValue("proficiency.bonus", out var proficiency)
    && proficiency.Status == "resolved" && proficiency.Value == 2,
    "Core did not resolve Warlock level-one proficiency.");
Ensure(projection.RequiredChoices.Count == 0,
    "Valid Patron, Pact, and Invocation selections did not satisfy choices.");
Ensure(projection.Resources.Any(item => item.Id == "resource.pact-magic" && item.Maximum == 1),
    "Pact Magic tracker was not projected from the native class.");
var pact = projection.Resources.Single(item => item.Id == "resource.pact-magic");
var spent = NativeResourceResolution.Spend(pact, 1, 1);
Ensure(spent.Status == "resolved" && spent.Current == 0,
    "Native Pact Magic expenditure was not resolved.");
var recovered = NativeResourceResolution.Recover(
    pact, spent.Current!.Value, NativeRecoveryEvent.ShortRest);
Ensure(recovered.Status == "resolved" && recovered.Current == pact.Maximum,
    "Native Pact Magic Short Rest recovery was not resolved.");
var insufficient = NativeResourceResolution.Spend(pact, 1, 2);
Ensure(insufficient.Status == "insufficient-resource" &&
    insufficient.Current == 1,
    "Native Pact Magic overdraft was not rejected.");
var unknownSlots = new NativeResource(
    "resource.spell-slot.1", 2, 0, "unsupported", 1);
var unsupportedRecovery = NativeResourceResolution.Recover(
    unknownSlots, 0, NativeRecoveryEvent.LongRest);
Ensure(unsupportedRecovery.Status == "unsupported",
    "Unsupported spell-slot recovery must remain unavailable.");

#if NATIVE_LONG_REST
var restOwner = Guid.NewGuid();
var restWire = new JsonSerializerOptions(JsonSerializerDefaults.Web);
var restProjection = new NativeCharacterProjector(catalog).Project(request with
{
    HitPointGains = new Dictionary<string, int> { ["level-1"] = 8 },
    CurrentResources = new Dictionary<string, int> { [pact.Id] = 0 }
});
var restMaxHp = restProjection.Values["hit-points.maximum"].Value!.Value;
var restState = new CharacterStateView(restOwner, false, 1, new(0, 0), [], [], [],
    RulesInputs: [
        new(Guid.NewGuid(), CharacterRulesInputKinds.Resource, CharacterNativeHealthKeys.HitDie(occurrence), 0, null, null, now, now),
        new(Guid.NewGuid(), CharacterRulesInputKinds.Resource, pact.Id, 0, null, null, now, now)
    ], MutationRevision: 7);
var restPrimary = new VerifiedNativeRestPrimarySnapshot(restOwner, 7, 1, catalog.Fingerprint,
    JsonSerializer.SerializeToNode(restProjection, restWire)!);
var restId = Guid.NewGuid();
var restPrepared = NativeOwnerShortRestPreparationBuilder.PrepareLong(restState, restPrimary, new(restId, 7, true, true));
Ensure(restPrepared.Completed is not null, "Sheet did not prepare native Long Rest: " + restPrepared.Reason);
var restEvent = restPrepared.Completed!;
var restContext = restEvent.Context.Deserialize<NativeRestContext>(restWire)!;
var restCommand = restEvent.Command.Deserialize<NativeRestCommand>(restWire)!;
var restResult = NativeRestResolution.Resolve(restContext, restCommand, new ExactLongRestFixture(restContext, restCommand));
Ensure(restResult.Status == "resolved" && restResult.Health?.CurrentHitPoints == restMaxHp &&
    restResult.Health.HitDice.Single().Remaining == 1, "Core did not restore full HP and the level-one minimum Hit Die.");
var restResponse = JsonSerializer.SerializeToNode(new { contractVersion = 1, rulesetId = catalog.RulesetId,
    fingerprint = catalog.Fingerprint, characterId = restOwner, characterRevision = 7, restEventId = restEvent.RestEventId,
    committed = false, supportedScope = "verified-class-health-rest", eventIds = new[] { restEvent.RestEventId },
    previousHealth = restContext.Health, previousResources = restProjection.Resources,
    rest = restContext.Rest, result = restResult }, restWire)!;
var restCommit = NativeCharacterRestPlanTranslator.Translate(restState, catalog.Fingerprint, restEvent.RestEventId, restResponse);
Ensure(restCommit.Batch is not null && restCommit.Batch.ExpectedRevision == 7 &&
    restCommit.Batch.HealthInputs?.Single().Next?.IntegerValue == 1,
    "Sheet could not translate Core’s exact Long Rest plan: " + restCommit.Reason);
Console.WriteLine("NATIVE_LONG_REST_CORE_SHEET_CONTRACT=passed");
#endif

// Recover the previously approved Loot Tavern manufacturing outcome using
// actual native Core code and the active immutable ruleset snapshot.
var manufacturing = new NativeCraftingResolver(catalog).ResolveManufacturing(
    new NativeManufacturingRequest(catalog.RulesetId, catalog.Fingerprint,
        new NativeCraftingManualCompetency("Blacksmithing", 3, true),
        D20Roll: 15, TargetDc: 20, ManualAbilityModifier: 2));
Ensure(manufacturing.Status == "resolved" &&
    manufacturing.Outcome == "completed" && manufacturing.Total == 20 &&
    manufacturing.Margin == 0 && manufacturing.InputsConsumed,
    "Real Core manufacturing failed to preserve the existing success formula.");
var manufacturingFailure = new NativeCraftingResolver(catalog).ResolveManufacturing(
    new NativeManufacturingRequest(catalog.RulesetId, catalog.Fingerprint,
        new NativeCraftingManualCompetency("Blacksmithing", 3, false),
        D20Roll: 5, TargetDc: 20, ManualAbilityModifier: 2));
Ensure(manufacturingFailure.Outcome == "failed" &&
    manufacturingFailure.RollMode == "disadvantage" &&
    manufacturingFailure.Total == 10 &&
    !manufacturingFailure.ProducesFunctionalOutput,
    "Real Core manufacturing lost failure or disadvantage behavior.");


// Harvesting uses editable native content rather than a hard-coded parallel
// table collection. Verify a real first-party type and a real bestiary monster.
var harvesting = new NativeHarvestingResolver(catalog);
var harvestingCatalog = harvesting.GetCatalog(catalog.Fingerprint);
Ensure(harvestingCatalog.Source.Provider == "Loot Tavern",
    "Native Loot Tavern attribution was not retained.");
var beast = harvestingCatalog.CreatureTypes.Single(t => t.Key == "beast");
foreach (var creatureType in harvestingCatalog.CreatureTypes)
    Ensure(catalog.TryGetById(creatureType.SkillKey, out var skill) &&
        skill?.Category == "skill" && skill.Name == creatureType.SkillDisplayName,
        "Harvesting must reference the canonical native Skill: " + creatureType.Key);
Ensure(beast.DefaultComponents.Any(c => c.Key == "pelt"),
    "The real native Harvesting table is incomplete.");
var harvestTable = harvesting.Resolve(new NativeHarvestingTableRequest(
    catalog.RulesetId, catalog.Fingerprint, CreatureType: "beast",
    ManualEdits: new(UpsertComponents: [
        new("pelt", Quantity: 2)
    ])));
Ensure(harvestTable.Components.Single(c => c.Key == "pelt").Quantity == 2,
    "The real native Harvesting component edits were not applied.");
var harvestOutcome = harvesting.Evaluate(new NativeHarvestingOutcomeRequest(
    new NativeHarvestingTableRequest(
        catalog.RulesetId, catalog.Fingerprint, CreatureType: "beast",
        ManualEdits: new(UpsertComponents: [new("pelt", Quantity: 2)])),
    12, 14, false, ["pelt"], "Medium"));
Ensure(harvestOutcome.Components[0].Quantity == 2 &&
    harvestOutcome.Components[0].HarvestDc > 0,
    "Real native Harvesting outcome did not use authored component values.");
var dragonHarvest = harvesting.Resolve(new NativeHarvestingTableRequest(
    catalog.RulesetId, catalog.Fingerprint,
    CreatureConceptKey: "monster.ancient-red-dragon"));
Ensure(dragonHarvest.CreatureType == "dragon" && dragonHarvest.CreatureSize == "Gargantuan",
    "Real native bestiary type and size were not resolved for Harvesting.");

var eligibility = new NativeAdvancementEligibility(catalog).Evaluate(
    new NativeEligibilityRequest(catalog.RulesetId, catalog.Fingerprint,
        "class.warlock", request, HitDieValue: 5));
Ensure(eligibility.Eligible == true, "Native class hit-die eligibility failed.");
var optionRequest = request with {
    SelectedOptions = ["patron.warlock.fiend", "pact.warlock.blade"]
};
var invocationEligibility = new NativeAdvancementEligibility(catalog).Evaluate(
    new NativeEligibilityRequest(catalog.RulesetId, catalog.Fingerprint,
        "invocation.eldritch-sight", optionRequest));
Ensure(invocationEligibility.Eligible == true,
    "Native Invocation prerequisite evaluation failed.");

var entry = new CharacterAdvancementEntryView(
    occurrence, 0, "class", "class.warlock", null, now, now, 1);
var build = new CharacterBuildView(Guid.NewGuid(), "in-progress", false, [],
    abilities.Select(pair => new BaseAbilityScoreInputView(
        Guid.NewGuid(), pair.Key, pair.Value, now, now)).ToArray(), [entry]);
var sheet = await NativeCharacterPresentationBridge.ProjectAsync(
    gateway, build, null, CancellationToken.None);
Ensure(sheet.Mechanics?.AbilityValues?.Any(value =>
    value.Key == "strength" && value.EffectiveValue is int n && n == 14) == true,
    "Character Sheet did not consume actual native ability result.");
Ensure(sheet.Mechanics?.Training?.Any(value =>
    value.Key == "proficiency.bonus" && value.EffectiveValue is int n && n == 2) == true,
    "Character Sheet did not consume actual native proficiency.");

var state = new CharacterStateView(Guid.NewGuid(), false, null,
    new CharacterDeathSavesView(0, 0), [], [], [],
    RulesInputs: knownOptions.Select((id, index) => new CharacterRulesInputStateView(
        Guid.NewGuid(), CharacterRulesInputKinds.Choice,
        index switch {
            0 => "native-option.class.warlock.patron",
            1 => "native-option.class.warlock.pact",
            _ => "native-option.class.warlock.invocation.1"
        }, null, null, id, now, now)).ToArray());
var withOptions = await NativeCharacterPresentationBridge.ProjectAsync(
    gateway, build, state, CancellationToken.None);
Ensure(withOptions.Status != "unavailable", "Character Sheet rejected native choices.");
Ensure(gateway.LastSelectedOptions.SequenceEqual(knownOptions),
    "Character Sheet omitted native options from the real Core request.");

#if MAGIC_SHARED_FOUNDATION
// Exercise the actual selected class against the extracted shared candidate,
// not a simulated response or an activated draft caster.
var magicState = state with { RulesInputs = state.RulesInputs!.Append(
    new CharacterRulesInputStateView(Guid.NewGuid(), CharacterRulesInputKinds.Resource,
        "resource.pact-magic", 0, null, null, now, now)).ToArray() };
var magicSheet = await NativeCharacterPresentationBridge.ProjectAsync(
    gateway, build, magicState, CancellationToken.None);
var magicProfiles = magicSheet.Mechanics?.SpellcastingProfiles;
Ensure(magicProfiles is not null, "Real Core spellcasting preview did not reach the Sheet.");
Ensure(magicProfiles!.Any(p => p.Key == "native.pact-magic" &&
    p.Resources?.Single().Current == 0), "Independent saved Pact balance was lost.");
Ensure(magicProfiles!.All(p => p.Key is not ("native.spell-slots" or "native.resource.spell-points")),
    "Pact Magic created an unauthorized ordinary pool.");
Ensure(magicProfiles!.Any(p => p.Key == "native.casting-source." + occurrence.ToString("D") &&
    p.CastingAbility == "charisma" && p.Metadata?.Any(f => f.Key == "fixed:spell.eldritch-blast") == true),
    "Canonical fixed cantrip did not reach the exact class source profile.");
var actualDice = projection.HitDieEntitlements;
Ensure(actualDice?.Status == "resolved" && actualDice.Pools.Single().OccurrenceId == occurrence.ToString("D") &&
    actualDice.Pools.Single().Faces == 8, "Shared class Hit Die projection is unavailable.");
Console.WriteLine("Exact shared magic/health candidate passed real Core and Sheet projection checks.");
#endif

#if GENERIC_CLASS_PROJECTION
// Exercise the same actual native and Sheet contracts on the existing
// approved comparison class through every progression row.
Ensure(catalog.TryGetById("class.warlock", out var warlockDefinition), "Warlock unavailable");
var warlockRows = warlockDefinition!.Definition.GetProperty("definition").GetProperty("progression")
    .EnumerateArray().ToArray();
for (var level = 1; level <= 20; level++)
{
    var row = warlockRows.Single(r => r.GetProperty("level").GetInt32() == level);
    var expected = warlockRows.Where(r => r.GetProperty("level").GetInt32() <= level)
        .SelectMany(r => r.GetProperty("featureGrants").EnumerateArray().Select(f => f.GetString()!))
        .Distinct(StringComparer.Ordinal).ToArray();
    var advanced = request with {
        Advancements = [new("class.warlock", level, occurrence.ToString("D"))],
        CurrentResources = new Dictionary<string, int> { ["resource.pact-magic"] = 0 }
    };
    var actual = new NativeCharacterProjector(catalog).Project(advanced);
    Ensure(expected.All(actual.FeatureIds.Contains), "Warlock feature progression changed at " + level);
    Ensure(expected.All(id => actual.GrantedFeatures!.Any(f => f.Id == id &&
        f.ClassOccurrenceId == occurrence.ToString("D"))), "Warlock feature provenance changed at " + level);
    var groups = actual.ClassOptionGroups!;
    Ensure(groups.Single(g => g.GroupKey == "patron").SelectedValues.SequenceEqual(knownOptions.Take(1)) &&
        groups.Single(g => g.GroupKey == "pact").SelectedValues.SequenceEqual(knownOptions.Skip(1).Take(1)) &&
        groups.Single(g => g.GroupKey == "invocation").SelectedValues.SequenceEqual(knownOptions.Skip(2)),
        "Warlock modular selections lost at " + level);
    var resource = actual.Resources.Single(r => r.Id == "resource.pact-magic");
    Ensure(resource.Maximum == row.GetProperty("pactSlots").GetInt32() &&
        resource.SpellLevel == row.GetProperty("pactSlotLevel").GetInt32() &&
        resource.Current == 0 && resource.Recovery == "short-or-long-rest",
        "Warlock Pact resource changed at " + level);
    var access = NativeCharacterSpellAccess.Project(catalog, advanced);
    var profile = access.ClassProfiles.Single(p => p.OccurrenceId == occurrence.ToString("D"));
    Ensure(profile.OrdinaryCantripsKnown == row.GetProperty("ordinaryCantripsKnown").GetInt32() &&
        profile.OrdinarySpellsKnown == row.GetProperty("ordinarySpellsKnown").GetInt32() &&
        profile.ResourceId == resource.Id && access.FixedClassSpells.Any(spell =>
            spell.SpellId == "spell.eldritch-blast" && spell.Status == "eligible"),
        "Warlock casting preview changed at " + level);
    var advancedBuild = build with { ProgressionEntries = [entry with { Level = level }] };
    var advancedState = state with { RulesInputs = state.RulesInputs!.Append(
        new CharacterRulesInputStateView(Guid.NewGuid(), CharacterRulesInputKinds.Resource,
            "resource.pact-magic", 0, null, null, now, now)).ToArray() };
    var advancedSheet = await NativeCharacterPresentationBridge.ProjectAsync(gateway, advancedBuild,
        advancedState, CancellationToken.None);
    Ensure(expected.All(id => advancedSheet.Mechanics?.Features?.Any(f => f.Key == id &&
        f.ClassOccurrenceId == occurrence.ToString("D")) == true), "Sheet lost Warlock feature at " + level);
}
Console.WriteLine("PASS Warlock modular selection, earned features, spell access and Pact resource levels 1-20");

// A genuinely new category, authored hierarchy and automatic progression,
// with no new class-specific consumer mapping or synthetic response.
var futureRoot = Path.Combine(Path.GetTempPath(), "future-class-" + Guid.NewGuid().ToString("N"));
try
{
    var package = Path.Combine(futureRoot, "first-party-001");
    var native = Path.Combine(package, "native");
    Directory.CreateDirectory(native);
    File.WriteAllText(Path.Combine(package, "manifest.json"),
        """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
    File.WriteAllText(Path.Combine(native, "class.json"), """
        [
          {"id":"class.future","name":"Future","kind":"class","definition":{"hitDie":{"number":1,"faces":8},
           "progression":[{"level":1,"proficiencyBonus":2,"featureGrants":["feature.future.parent"]},
            {"level":2,"proficiencyBonus":2,"featureGrants":[]},
            {"level":3,"proficiencyBonus":2,"featureGrants":["feature.future.child","feature.future.grandchild"]}]}},
          {"id":"feature.future.parent","name":"Parent","kind":"future-base","parentClass":"class.future","classLevel":1},
          {"id":"feature.future.child","name":"Child","kind":"future-choice","parentClass":"class.future","classLevel":3,"parentFeatureId":"feature.future.parent"},
          {"id":"feature.future.grandchild","name":"Improvement","kind":"future-improvement","parentClass":"class.future","classLevel":3,"parentFeatureId":"feature.future.child",
           "definition":{"equipmentTrainingGrants":{"fixed":[{"id":"weapon","targetId":"equipment.weapon.future","minimumLevel":1}],
            "choices":[{"id":"choice","count":1,"fromCategory":"weapon","fromTypeIds":["equipment.weapon.choice"]}]},
            "mechanics":{"spellAcquisition":{"target":"selected-class-repertoire","targetClassId":"class.future","acquisitionClassLevel":3,"grantOccurrenceKey":"future-bonus","opportunities":{"acquireSpells":1}}},
            "actionPresentation":{"kind":"activity","limitedUse":false,"unresolvedReason":"Manual"},
            "executionDependencies":[{"key":"shared-fixture","reason":"Verified fixture execution required."}] }},
          {"id":"equipment.weapon.future","name":"Future weapon","kind":"equipment-type","equipmentCategory":"weapon","groupIds":[]},
          {"id":"item.future","name":"Future weapon","kind":"item","equipmentTypeId":"equipment.weapon.future","inventoryCategory":"weapon","weight":3,"weightUnit":"lb","requiresAttunement":false},
          {"id":"equipment.weapon.choice","name":"Choice weapon","kind":"equipment-type","equipmentCategory":"weapon","groupIds":[]},
          {"id":"item.choice","name":"Choice weapon","kind":"item","equipmentTypeId":"equipment.weapon.choice","inventoryCategory":"weapon","weight":3,"weightUnit":"lb","requiresAttunement":false}
        ]
        """);
    var futureCatalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(futureRoot, "first-party-001"));
    var futureGateway = new RealEngineGateway(futureCatalog);
    var futureOccurrence = Guid.NewGuid();
    var futureItem = Guid.NewGuid();
    var futureCharacter = Guid.NewGuid();
    var futureBuild = build with { CharacterId = futureCharacter, ProgressionEntries = [
        entry with { Id = futureOccurrence, RuleConceptKey = "class.future", Level = 1 }] };
    var futureState = state with { CharacterId = futureCharacter, RulesInputs = [],
        InventoryItemOccurrences = [new(futureItem, "item.future", now, IsEquipped: true, IsCarried: true)] };
    var early = await NativeCharacterPresentationBridge.ProjectAsync(futureGateway, futureBuild, futureState, CancellationToken.None);
    Ensure(early.Mechanics?.Features?.Single().Key == "feature.future.parent", "Future feature granted prematurely");
    var later = await NativeCharacterPresentationBridge.ProjectAsync(futureGateway,
        futureBuild with { ProgressionEntries = [futureBuild.ProgressionEntries[0] with { Level = 3 }] },
        futureState, CancellationToken.None);
    var futureFeatures = later.Mechanics?.Features;
    Ensure(futureFeatures?.Count == 3 && futureFeatures.Single(f => f.Key == "feature.future.child").ParentFeatureId ==
        "feature.future.parent" && futureFeatures.Single(f => f.Key == "feature.future.grandchild").ParentFeatureId ==
        "feature.future.child", "Future nested hierarchy was discarded");
    Ensure(later.Mechanics?.Inventory?.ItemOccurrences?.Single().Facts?.Any(f =>
        f.Key == "equipment-proficiency" && f.Value == "Proficient") == true, "Future equipment qualification was discarded");
    Ensure(later.Mechanics?.Actions?.Any(a => a.Key == "feature:feature.future.grandchild" &&
        a.FeatureGrant?.ClassOccurrenceId == futureOccurrence.ToString("D") &&
        a.FeatureGrant.AcquisitionLevel == 3) == true, "Future authored action or provenance was discarded");
    Ensure(futureFeatures!.Single(f => f.Key == "feature.future.grandchild").Effects?.Any(e =>
        e.Key == "execution-dependency.shared-fixture" && e.Value == "Verified fixture execution required.") == true,
        "Future execution dependency was discarded");
    var featureChoiceKey = futureOccurrence.ToString("D") + ":feature.future.grandchild:3/choice";
    var savedChoiceKey = NativeEquipmentChoicePresentation.Prefix + featureChoiceKey + "/1";
    Ensure(later.Mechanics?.RuleChoices?.Any(c => c.ChoiceKey == savedChoiceKey &&
        c.State == "incomplete") == true, "Earned feature equipment choice not exposed");
    var chosenItem = Guid.NewGuid();
    var chosenState = futureState with {
        RulesInputs = [new CharacterRulesInputStateView(Guid.NewGuid(), CharacterRulesInputKinds.Choice,
            savedChoiceKey, null, null, "equipment.weapon.choice", now, now)],
        InventoryItemOccurrences = [new(chosenItem, "item.choice", now, IsEquipped: true, IsCarried: true)]
    };
    var laterBuild = futureBuild with { ProgressionEntries = [futureBuild.ProgressionEntries[0] with { Level = 3 }] };
    var chosen = await NativeCharacterPresentationBridge.ProjectAsync(futureGateway, laterBuild,
        chosenState, CancellationToken.None);
    Ensure(chosen.Mechanics?.RuleChoices?.Any(c => c.ChoiceKey == savedChoiceKey &&
        c.State == "resolved") == true &&
        chosen.Mechanics?.Inventory?.ItemOccurrences?.Single().Facts?.Any(f =>
            f.Key == "equipment-proficiency" && f.Value == "Proficient") == true,
        "Selected feature equipment choice was not resolved");
    var invalidState = chosenState with { RulesInputs = [chosenState.RulesInputs![0] with {
        TextValue = "equipment.weapon.future" }] };
    var invalid = await NativeCharacterPresentationBridge.ProjectAsync(futureGateway, laterBuild,
        invalidState, CancellationToken.None);
    Ensure(invalid.Mechanics?.RuleChoices?.Any(c => c.ChoiceKey == savedChoiceKey &&
        c.State == "invalid") == true &&
        invalid.Mechanics?.Inventory?.ItemOccurrences?.Single().Facts?.Any(f =>
            f.Key == "equipment-proficiency" && f.Value == "Proficient") != true,
        "Invalid feature choice established proficiency");
    var futureProjection = new NativeCharacterProjector(futureCatalog).Project(new(futureCatalog.RulesetId,
        futureCatalog.Fingerprint, abilities, [new("class.future", 3, futureOccurrence.ToString("D"))]));
    Ensure(futureProjection.EarnedSpellAcquisitionGrants?.Single().SourceId == "feature.future.grandchild",
        "Future additional spell grant was not derived");
    Console.WriteLine("PASS future class hierarchy, automatic improvement, equipment, actions, additional acquisition grant");
}
finally { Directory.Delete(futureRoot, true); }
#endif

// Test the current native action contract when supplied by the checked-out
// kernel. Historical pinned Core revisions legitimately omit it.
if (Environment.GetEnvironmentVariable("REQUIRE_NATIVE_ACTION_PROJECTION") == "1")
    Ensure(typeof(NativeCharacterProjection).GetProperty("ActionProjection") is not null,
        "The exact action candidate must expose the new native projection.");
if (typeof(NativeCharacterProjection).GetProperty("ActionProjection") is not null)
{
    var actionSword = Guid.NewGuid();
    var secondSword = Guid.NewGuid();
    var stowedSword = Guid.NewGuid();
    var actionState = state with { InventoryItemOccurrences = [
        new(actionSword, "baseitem.longsword", now, IsEquipped: true),
        new(secondSword, "baseitem.longsword", now, IsEquipped: true),
        new(stowedSword, "baseitem.longsword", now)
    ] };
    var actionSheet = await NativeCharacterPresentationBridge.ProjectAsync(
        gateway, build, actionState, CancellationToken.None);
    var actions = actionSheet.Mechanics?.Actions;
    Ensure(actionSheet.Mechanics?.ActionProjectionStatus == "partial" && actions is not null,
        "Native action projection did not reach the active Sheet bridge.");
    Ensure(actions!.Any(action => action.Key == "feature:class-feature.warlock.eldritch-blast"
        && action.ActionKind == "attack" && action.ActionStatus == "partial"),
        "Earned Eldritch Blast was not exposed as an unresolved native attack candidate.");
    Ensure(actions!.Count(action => action.SourceOccurrenceId is not null) == 2 &&
        actions.Any(action => action.SourceOccurrenceId == actionSword.ToString("D")) &&
        actions.Any(action => action.SourceOccurrenceId == secondSword.ToString("D")) &&
        !actions.Any(action => action.SourceOccurrenceId == stowedSword.ToString("D")),
        "Weapon candidates did not preserve equipped occurrence identity.");
    Ensure(actions!.All(action => action.AttackOrCheck is null && action.Damage is null),
        "Missing native weapon or spell mechanics must not become fabricated attack values.");
    var unequippedState = actionState with { InventoryItemOccurrences = actionState.InventoryItemOccurrences
        .Select(item => item with { IsEquipped = false }).ToArray() };
    var unequipped = await NativeCharacterPresentationBridge.ProjectAsync(
        gateway, build, unequippedState, CancellationToken.None);
    Ensure(unequipped.Mechanics?.Actions?.All(action => action.SourceOccurrenceId is null) == true,
        "Unequipped weapons remained in the projected action list.");
    Console.WriteLine("Native action projection reached the active Sheet bridge.");
}

#if ENCUMBRANCE_PROJECTION
// Exercise the real wire against the exact encumbrance candidate.
var loadOrigin = new VerifiedOriginProjectionContext(catalog.RulesetId, catalog.Fingerprint,
    new VerifiedOriginIntrinsics("humanoid", "medium", 30),
    CommittedRevision: 1, NumericCoverage: new(true, true, true, true, true, true));
var loadBuild = build with { MutationRevision = 1 };
var loadBag = Guid.NewGuid();
var loadState = state with { CharacterId = build.CharacterId, MutationRevision = 1,
    InventoryItemOccurrences = [
        new(loadBag, "item.backpack", now),
        new(Guid.NewGuid(), "item.backpack", now, Quantity: 30, IsCarried: false, ContainerOccurrenceId: loadBag)],
    RulesInputs = state.RulesInputs!.Append(new CharacterRulesInputStateView(Guid.NewGuid(),
        CharacterRulesInputKinds.BooleanFact, NativeInventoryPresentation.EncumbranceOptionKey,
        null, true, null, now, now)).ToArray() };
async Task<CharacterMechanicsPresentationView> LoadSheet(CharacterStateView current)
{
    var result = await NativeCharacterPresentationBridge.ProjectAsync(gateway, loadBuild, current,
        CancellationToken.None, hasCommittedOrigin: true, originProjection: loadOrigin,
        committedOriginRevision: 1, verifiedInputs: new(loadBuild, current, catalog.RulesetId,
            catalog.Fingerprint, 1, EffectiveAbilityScores: abilities));
    return result.Mechanics ?? throw new InvalidOperationException("Missing encumbrance presentation.");
}
var heavyLoad = await LoadSheet(loadState);
Ensure(heavyLoad.Inventory?.Carrying is { EncumbranceEnabled: true, EncumbranceStatus: "heavily-encumbered",
    SpeedReductionFeet: 20 } heavyCarrying && heavyCarrying.Carried?.Value == "155 lb" &&
    heavyCarrying.Capacity?.Value == "210 lb" &&
    heavyCarrying.DisadvantagedAbilityIds?.Contains("ability.strength") == true,
    "Core encumbrance assessment or nested mass did not reach the Sheet.");
Ensure(heavyLoad.Movement?.Any(m => m.Key == "movement.walk" && m.EffectiveValue is int n && n == 10) == true,
    "Core walking speed adjustment did not reach the Sheet.");
var unloaded = await LoadSheet(loadState with { InventoryItemOccurrences = loadState.InventoryItemOccurrences
    .Select(i => i.Id == loadBag ? i with { IsCarried = false } : i).ToArray() });
Ensure(unloaded.Inventory?.Carrying is { EncumbranceStatus: "unencumbered" } emptyLoad &&
    emptyLoad.Carried?.Value == "0 lb" &&
    unloaded.Movement?.Any(m => m.Key == "movement.walk" && m.EffectiveValue is int n && n == 30) == true,
    "Stored container did not remove carried load.");
var off = await LoadSheet(loadState with { RulesInputs = loadState.RulesInputs!
    .Where(i => i.Key != NativeInventoryPresentation.EncumbranceOptionKey).ToArray() });
Ensure(off.Inventory?.Carrying?.EncumbranceEnabled == false &&
    off.Movement?.Any(m => m.Key == "movement.walk" && m.EffectiveValue is int n && n == 30) == true,
    "Default-disabled encumbrance changed movement.");
Console.WriteLine("Exact native optional encumbrance and nested inventory contract passed.");
#endif

#if INVENTORY_PROJECTION
// Exercise the actual Core request/response wire through the Sheet bridge,
// not a simulated weight response or UI-only arithmetic.
var swordId = Guid.NewGuid();
var shieldId = Guid.NewGuid();
var storedId = Guid.NewGuid();
var itemState = state with { InventoryItemOccurrences = [
    new(swordId, "baseitem.longsword", now, Quantity: 2),
    new(shieldId, "baseitem.shield", now, IsEquipped: true),
    new(storedId, null, now, IsCarried: false, CustomName: "Stored custom item")
] };
var loaded = await NativeCharacterPresentationBridge.ProjectAsync(
    gateway, build, itemState, CancellationToken.None);
var inventory = loaded.Mechanics?.Inventory;
Ensure(inventory?.Carrying?.Carried?.Value == "12 lb",
    "Native inventory mass did not reach the Character Sheet.");
Ensure(inventory?.ItemOccurrences?.Single(item => item.OccurrenceId == shieldId)
    .Facts?.Any(fact => fact.Key == "equipment-category" && fact.Value == "shield") == true,
    "Explicit native equipment type did not reach the owned occurrence.");
Ensure(inventory?.Snapshot?.Count == 3, "Inventory snapshot omitted an occurrence.");
var changed = itemState with { InventoryItemOccurrences = itemState.InventoryItemOccurrences
    .Select(item => item.Id == swordId ? item with { Quantity = 1 } : item).ToArray() };
var refreshed = await NativeCharacterPresentationBridge.ProjectAsync(
    gateway, build, changed, CancellationToken.None);
Ensure(refreshed.Mechanics?.Inventory?.Carrying?.Carried?.Value == "9 lb",
    "Native inventory projection did not reflect quantity changes.");
var unknown = changed with { InventoryItemOccurrences = changed.InventoryItemOccurrences
    .Select(item => item.Id == storedId ? item with { IsCarried = true } : item).ToArray() };
var unavailable = await NativeCharacterPresentationBridge.ProjectAsync(
    gateway, build, unknown, CancellationToken.None);
Ensure(unavailable.Mechanics?.Inventory?.Carrying?.Carried?.Value == "Unavailable",
    "Unknown carried item mass was silently treated as zero.");
var plateId = Guid.NewGuid();
var expanded = itemState with { InventoryItemOccurrences = [
    new(plateId, "baseitem.plate-armor", now),
    new(Guid.NewGuid(), "item.backpack", now),
    new(Guid.NewGuid(), "baseitem.arrow", now, Quantity: 3)
] };
var expandedProjection = await NativeCharacterPresentationBridge.ProjectAsync(
    gateway, build, expanded, CancellationToken.None);
Ensure(expandedProjection.Mechanics?.Inventory?.Carrying?.Carried?.Value == "70.15 lb",
    "Expanded native SRD inventory did not preserve fractional ammunition weight.");
var plateFacts = expandedProjection.Mechanics?.Inventory?.ItemOccurrences
    ?.Single(item => item.OccurrenceId == plateId).Facts;
Ensure(plateFacts?.Any(fact => fact.Key == "item-type" && fact.Value == "armor") == true &&
    plateFacts?.Any(fact => fact.Key == "equipment-type") == false,
    "Physical armor classification must not assert an unreviewed qualification link.");
var rawComponentId = Guid.NewGuid();
var essenceId = Guid.NewGuid();
var ingredientId = Guid.NewGuid();
var craftingInventory = itemState with { InventoryItemOccurrences = [
    new(rawComponentId, "item.harvest-component.breath-sac", now),
    new(essenceId, "item.crafting-essence.potent", now),
    new(ingredientId, "crafting-material.alchemical-reagent", now)
] };
var craftingProjection = await NativeCharacterPresentationBridge.ProjectAsync(
    gateway, build, craftingInventory, CancellationToken.None);
var craftingFacts = craftingProjection.Mechanics?.Inventory?.ItemOccurrences;
Ensure(craftingFacts?.Single(item => item.OccurrenceId == rawComponentId).Facts
    ?.Any(fact => fact.Key == "item-type" && fact.Value == "harvest-component") == true,
    "Existing harvest component identity did not reach Sheet.");
Ensure(craftingFacts?.Single(item => item.OccurrenceId == essenceId).Facts
    ?.Any(fact => fact.Key == "item-type" && fact.Value == "essence") == true,
    "Essence identity did not reach Sheet.");
Ensure(craftingFacts?.Single(item => item.OccurrenceId == ingredientId).Facts
    ?.Any(fact => fact.Key == "item-type" && fact.Value == "material") == true,
    "Existing crafting ingredient identity did not reach Sheet.");
Ensure(craftingProjection.Mechanics?.Inventory?.Carrying?.Carried?.Value == "Unavailable",
    "Crafting occurrence mass was invented.");
Console.WriteLine("Exact native inventory occurrence and carrying contract passed.");
#endif

// The real native catalog must reach the existing family/composite renderer
// as structure, even when individual numerical totals remain unresolved.
var training = withOptions.Mechanics!.Competencies!;
// Compare the consumer against the actual authoritative catalog, not a
// fixed inventory of Skill names or a specific revision's family structure.
var nativeCompetencies = new List<NativeRuleEntity>();
for (var offset = 0; ; offset += 100)
{
    var page = catalog.Search(category: "competency", offset: offset, limit: 100);
    nativeCompetencies.AddRange(page.Items);
    if (offset + page.Items.Length >= page.Total) break;
}
var projectedCompetencies = training.Entries.Where(item => item.PresentationCategory == "competency").ToArray();
Ensure(nativeCompetencies.Count > 0 && projectedCompetencies.Select(item => item.Key).Order()
    .SequenceEqual(nativeCompetencies.Select(item => item.Id).Order()),
    "The Sheet Competency inventory differs from the authoritative native catalog.");
foreach (var source in nativeCompetencies)
{
    var row = projectedCompetencies.Single(item => item.Key == source.Id);
    Ensure(row.Training is null, "Native Competency exposed retired proficiency: " + source.Id);
    if (source.Definition.TryGetProperty("associatedAbilities", out var associatedAbilities))
    {
        Ensure((row.AssociatedAbilities ?? []).SequenceEqual(associatedAbilities.EnumerateArray().Select(item => item.GetString())) &&
            row.GoverningAbility is null,
            "Competency task associations were lost or converted into a fixed ability: " + source.Id);
        if (source.Definition.TryGetProperty("associatedTools", out var tools))
            Ensure((row.AssociatedTools ?? []).SequenceEqual(tools.EnumerateArray().Select(item => item.GetString())),
                "Competency equipment associations were lost: " + source.Id);
    }
}
var nativeSkills = new List<NativeRuleEntity>();
foreach (var category in new[] { "skill", "skill-family" })
{
    for (var offset = 0; offset < catalog.CountByCategory(category); offset += 100)
        nativeSkills.AddRange(catalog.Search(category: category, offset: offset, limit: 100).Items);
}
var projectedSkills = training.Entries.Where(item => item.PresentationCategory == "skill").ToArray();
Ensure(nativeSkills.Count > 0 && projectedSkills.Select(item => item.Key).Order()
    .SequenceEqual(nativeSkills.Select(item => item.Id).Order()),
    "The Sheet Skill inventory differs from the authoritative native catalog.");
foreach (var sourceSkill in nativeSkills)
{
    var row = projectedSkills.Single(item => item.Key == sourceSkill.Id);
    var definition = sourceSkill.Definition;
    Ensure(row.Label == sourceSkill.Name, "Skill display name did not survive projection: " + sourceSkill.Id);
    if (sourceSkill.Category == "skill-family")
    {
        var members = nativeSkills.Where(item =>
            item.Definition.TryGetProperty("family", out var familyRef) &&
            familyRef.ValueKind == JsonValueKind.String && familyRef.GetString() == sourceSkill.Id)
            .Select(item => item.Id).Order().ToArray();
        Ensure(row.IsFamily && row.RankInputKey is null &&
            (row.ChildCompetencyKeys ?? []).Order().SequenceEqual(members) &&
            projectedSkills.Where(item => item.Family == sourceSkill.Id && !item.IsFamily)
                .Select(item => item.Key).Order().SequenceEqual(members),
            "Native Skill family structure did not survive projection: " + sourceSkill.Id);
        continue;
    }
    Ensure(!row.IsFamily, "A native Skill was projected as a taxonomy family: " + sourceSkill.Id);
    if (definition.TryGetProperty("defaultAbility", out var ability))
        Ensure(row.GoverningAbility == ability.GetString(),
            "Native Skill governing ability did not survive projection: " + sourceSkill.Id);
    if (definition.TryGetProperty("childSkills", out var children))
    {
        var expected = children.EnumerateArray().Select(child => child.GetString()!).ToArray();
        var relationship = training.Relationships!.Single(item => item.ParentKey == sourceSkill.Id);
        Ensure(row.SupportsRanks == false && relationship.ComponentKeys.SequenceEqual(expected) &&
            relationship.Composition == definition.GetProperty("composition").GetProperty("operation").GetString(),
            "Native composite relationship did not survive projection: " + sourceSkill.Id);
        Ensure(expected.All(id => projectedSkills.Single(item => item.Key == id).SupportsRanks == false),
            "Native composite children exposed retired Skill ranks: " + sourceSkill.Id);
    }
    else
        Ensure(row.SupportsRanks == false && row.Ranks is null && row.RankInputKey is null &&
            row.AllocatedRanks is null, "Native independent Skill exposed retired rank controls: " + sourceSkill.Id);
}

#if PILLAR2_PHASE5_ORIGIN
// This job must use the *Phase 5* Rules Core branch, not the currently
// deployed main Core. Validate the actual catalog-backed Origin evaluator
// before treating a mocked HTTP response as evidence of executable content.
var firstPartyMethod = new NativeOriginMethodReference(
    "rule.creature-origination", "biological");
Ensure(catalog.TryGetById("species.orc", out _),
    "Selected native Orc is unavailable.");
var nativeDirectOrigin = new NativeOriginProposal(
    "cross-repo-orc", NativeOriginIntent.Direct, firstPartyMethod,
    [], [], [], SelectedSpeciesId: "species.orc");
var orcOrigin = new NativeOriginConstructionEngine(catalog).Evaluate(
    new NativeOriginConstructionRequest(nativeDirectOrigin));
Ensure(orcOrigin.Status == NativeOriginConstructionStatus.Authorized &&
    orcOrigin.Profile is not null &&
    orcOrigin.Profile.Underlying.SpeciesId == "species.orc" &&
    orcOrigin.Profile.Current.SpeciesId == "species.orc" &&
    orcOrigin.Profile.IndependentGrants.Count == 0 &&
    orcOrigin.Profile.History.Count == 1 &&
    orcOrigin.Profile.History[0].Stage == NativeOriginEventStage.Completed &&
    orcOrigin.Profile.Adjudication.Adjudication == NativeOriginAdjudication.Supported,
    "Real Orc native direct-Origin construction was not authorized without DM claims: " +
    string.Join("; ", orcOrigin.Issues.Select(issue => issue.Code + "=" + issue.Path)));

// The Phase 5 Core branch must derive intrinsic slots from the *granted*
// Orc source occurrences. Sheet may pass these scalars to the ordinary
// native character kernel only after the server has matched a committed
// profile against a fresh authoritative Origin evaluation.
var orcIntrinsics = NativeOriginIntrinsicProjector.Project(orcOrigin);
Ensure(orcIntrinsics.Status == "resolved" && orcIntrinsics.PreviewOnly &&
    orcIntrinsics.Size?.Value == "medium" &&
    orcIntrinsics.CreatureType?.Value == "humanoid" &&
    orcIntrinsics.WalkingSpeedFeet?.Value == 30 &&
    orcIntrinsics.WalkingSpeedFeet.SourceId == "species.orc" &&
    orcIntrinsics.WalkingSpeedFeet.OccurrencePath == "/walkingSpeedFeet",
    "Orc intrinsic slots were not derived from authorized source occurrences.");
// The native trait must be actually granted and match the authored rule.
// This test serializes the *real* Core objects using the same web JSON
// shape as the server contract, then asks Sheet to verify provenance.
var nativeOrcVision = NativeOriginVisionProjector.Project(catalog, orcOrigin);
Ensure(nativeOrcVision.Status == "resolved" &&
    nativeOrcVision.LowLightVision?.RuleId == "rule.low-light-vision" &&
    nativeOrcVision.LowLightVision.ActualLightLevel == "dim" &&
    nativeOrcVision.LowLightVision.PerceivedLightLevel == "bright" &&
    NativeOriginVisionProjector.Perceive(nativeOrcVision, "dim").PerceivedLightLevel == "bright" &&
    NativeOriginVisionProjector.Perceive(nativeOrcVision, "darkness").PerceivedLightLevel == "darkness",
    "Core must apply only granted Orc low-light vision to Dim Light, not Darkness.");

var visionJsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);
var activeOrcVision = VerifiedOriginVisionReader.Read(
    JsonSerializer.SerializeToElement(nativeOrcVision, visionJsonOptions),
    JsonSerializer.Serialize(orcOrigin.Profile!, visionJsonOptions));
Ensure(activeOrcVision is not null &&
    activeOrcVision.SourceId == "species.orc" &&
    activeOrcVision.OccurrencePath.StartsWith("/traits/", StringComparison.Ordinal),
    "Sheet could not reconcile the Core low-light effect with its exact Origin grant.");

var nativeWithOrc = new NativeCharacterProjector(catalog).Project(
    request with { BaseWalkSpeed = orcIntrinsics.WalkingSpeedFeet.Value });
Ensure(nativeWithOrc.Values.TryGetValue("movement.walk", out var realWalk) &&
    realWalk.Status == "resolved" && realWalk.Value == 30,
    "The native character kernel did not resolve verified Orc base movement.");

var grapplingProjection = new NativeCharacterProjector(catalog).Project(
    request with {
        BaseWalkSpeed = orcIntrinsics.WalkingSpeedFeet.Value,
        ConditionIds = ["condition.grappled"]
    });
Ensure(grapplingProjection.Values.TryGetValue("movement.walk", out var grappledSpeed) &&
    grappledSpeed.Status == "resolved" && grappledSpeed.Value == 0,
    "A verified Orc baseline must still be overridden by an authored native Grappled condition.");

var classlessOrcProjection = new NativeCharacterProjector(catalog).Project(
    request with {
        AbilityScores = new Dictionary<string, int>(),
        Advancements = [],
        SelectedOptions = [],
        BaseWalkSpeed = orcIntrinsics.WalkingSpeedFeet.Value
    });
Ensure(classlessOrcProjection.Values.TryGetValue("movement.walk", out var classlessWalk) &&
    classlessWalk.Status == "resolved" && classlessWalk.Value == 30 &&
    classlessOrcProjection.Status != "invalid",
    "Native Core must resolve verified base movement without inventing Class or ability inputs.");

var sheetWithOrc = await NativeCharacterPresentationBridge.ProjectAsync(
    gateway, build, state, CancellationToken.None,
    hasCommittedOrigin: true,
    originProjection: new VerifiedOriginProjectionContext(
        catalog.RulesetId, catalog.Fingerprint,
        new VerifiedOriginIntrinsics(
            orcIntrinsics.CreatureType.Value,
            orcIntrinsics.Size.Value, orcIntrinsics.WalkingSpeedFeet.Value),
        activeOrcVision, CommittedRevision: 1),
    committedOriginRevision: 1);
Ensure(sheetWithOrc.Status == "partial" &&
    sheetWithOrc.Mechanics?.Movement?.Any(value =>
        value.Key == "movement.walk" &&
        value.EffectiveValue is int feet && feet == 30) == true &&
    sheetWithOrc.Mechanics.CharacterMetadata?.Any(value =>
        value.Key == "origin.base-size" &&
        value.EffectiveValue is string size && size == "medium") == true &&
    sheetWithOrc.Mechanics.Senses?.Any(value =>
        value.Key == "sense.low-light-vision" &&
        value.EffectiveValue is string rule &&
        rule.Contains("Dim Light", StringComparison.Ordinal) &&
        rule.Contains("Darkness unchanged", StringComparison.Ordinal)) == true &&
    sheetWithOrc.Mechanics.AbilityValues is null,
    "Character Sheet did not preserve the verified Orc baseline as partial mechanics.");

var grappledSheetState = state with
{
    Conditions = [new CharacterConditionOccurrenceView(
        Guid.NewGuid(), "condition.grappled",
        null, null, null, null, null, null, now, now)]
};
var grappledSheet = await NativeCharacterPresentationBridge.ProjectAsync(
    gateway, build, grappledSheetState, CancellationToken.None,
    hasCommittedOrigin: true,
    originProjection: new VerifiedOriginProjectionContext(
        catalog.RulesetId, catalog.Fingerprint,
        new VerifiedOriginIntrinsics(
            orcIntrinsics.CreatureType.Value,
            orcIntrinsics.Size.Value, orcIntrinsics.WalkingSpeedFeet.Value),
        activeOrcVision, CommittedRevision: 1),
    committedOriginRevision: 1);
Ensure(grappledSheet.Status == "partial" &&
    grappledSheet.Mechanics?.Movement?.Any(value =>
        value.Key == "movement.walk" &&
        value.EffectiveValue is int effective && effective == 0) == true &&
    grappledSheet.Mechanics.CharacterMetadata?.Any(value =>
        value.Key == "origin.base-walk-speed" &&
        value.EffectiveValue is int baseline && baseline == 30) == true,
    "Character Sheet must show Core-computed Grappled movement 0 while retaining native Orc base speed 30.");




// Human's mandatory native Origin choices are not invented or bypassed. A
// profile object in an incomplete result is not an authorized active Origin.
var humanOrigin = new NativeOriginConstructionEngine(catalog).Evaluate(
    new NativeOriginConstructionRequest(nativeDirectOrigin with
    {
        Id = "cross-repo-human",
        SelectedSpeciesId = "species.human"
    }));
Ensure(humanOrigin.Status != NativeOriginConstructionStatus.Authorized &&
    humanOrigin.Issues.Any(issue =>
        issue.Code == "required-origin-selection-missing") &&
    NativeOriginIntrinsicProjector.Project(humanOrigin).WalkingSpeedFeet is null,
    "Incomplete Human Origin was silently treated as a complete active intrinsic baseline.");
// Validate the new first-party choice adapter across the actual Rules Core
// branch, without relying on a mock "Authorized" response. It is safe to
// grant a native Skill choice only when current source identity and membership
// are independently verified. Origin feats remain unresolved until their
// native category/prerequisite contract is completed.
var humanProposal = nativeDirectOrigin with
{
    Id = "human-choice-check",
    SelectedSpeciesId = "species.human"
};
var discoveredHuman = new NativeOriginSourceDeconstructor(catalog)
    .Deconstruct(humanProposal).Proposal.Candidates;
var sizeCandidate = discoveredHuman.Single(candidate =>
    candidate.Identity.IntrinsicSlotId == "size" &&
    candidate.RequiredChoices?.Any(choice => choice.Id == "size") == true);
var skillCandidate = discoveredHuman.Single(candidate =>
    candidate.RequiredChoices?.Any(choice =>
        choice.OptionCatalogId == "any-native-skill") == true);
var sizeSelected = new NativeOriginManifestation("size", sizeCandidate.Id,
    Choices: [new NativeOriginChoiceSelection("size", ["medium"])]);
var skillSelected = new NativeOriginManifestation("skill", skillCandidate.Id,
    Choices: [new NativeOriginChoiceSelection("selection", ["skill.intimidation"])]);
var skillReviewed = new NativeOriginFirstPartyChoiceEvaluator(catalog).Evaluate(
    humanProposal with { Manifestations = [sizeSelected, skillSelected] });
Ensure(skillReviewed.Status != NativeOriginConstructionStatus.Authorized &&
    skillReviewed.Issues.Any(issue =>
        issue.Code == "required-origin-selection-missing") &&
    !skillReviewed.Issues.Any(issue =>
        issue.Code == "choice-authorization-unresolved") &&
    skillReviewed.Profile!.Underlying.InherentGrants.Any(grant =>
        grant.Identity.Occurrence.OccurrencePath == "/traits/0" &&
        grant.ResolvedChoices?.Any(choice =>
            choice.SelectedOptionIds.Contains("skill.intimidation")) == true),
    "Selected native Human Skill was not independently verified, or an unimplemented feat was approved.");
var categoryForgery = new NativeOriginFirstPartyChoiceEvaluator(catalog).Evaluate(
    humanProposal with
    {
        Manifestations = [sizeSelected, skillSelected with
        {
            Choices = [new("selection", ["competency.alchemy"])]
        }]
    });
Ensure(categoryForgery.Issues.Any(issue =>
        issue.Code == "choice-authorization-unresolved") &&
    !categoryForgery.Profile!.Underlying.InherentGrants.Any(grant =>
        grant.Identity.Occurrence.OccurrencePath == "/traits/0"),
    "A different native category was incorrectly accepted as a Human Skill choice.");
// A Human–Elf mixed draft supplies native *source references* only. The
// deconstructor can inspect each authored occurrence, but no inheritance
// rule, biological compatibility, DM ruling, or effective grants are inferred.
var mixedHumanElf = new NativeOriginProposal(
    "mixed-human-elf-evidence", NativeOriginIntent.Mixed, firstPartyMethod,
    [
        new NativeOriginContributor("parent-one",
            new(NativeOriginInputKind.BiologicalParent),
            new(NativeOriginSourceKind.Native, "species.human")),
        new NativeOriginContributor("parent-two",
            new(NativeOriginInputKind.BiologicalParent),
            new(NativeOriginSourceKind.Native, "species.elf"))
    ], [], []);
var mixedReviewed = new NativeOriginFirstPartyChoiceEvaluator(catalog)
    .Evaluate(mixedHumanElf);
Ensure(NativeOriginIntrinsicProjector.Project(mixedReviewed).WalkingSpeedFeet is null &&
    mixedReviewed.Status != NativeOriginConstructionStatus.Authorized &&
    mixedReviewed.Profile is not null &&
    mixedReviewed.Profile.Underlying.SpeciesId is null &&
    mixedReviewed.Profile.Underlying.AncestryId is null &&
    mixedReviewed.Profile.Underlying.InherentGrants.Count == 0 &&
    mixedReviewed.EvaluatedProposal.Candidates.Any(candidate =>
        candidate.ContributorId == "parent-one" &&
        candidate.Identity.Occurrence.Source.Id == "species.human") &&
    mixedReviewed.EvaluatedProposal.Candidates.Any(candidate =>
        candidate.ContributorId == "parent-two" &&
        candidate.Identity.Occurrence.Source.Id == "species.elf"),
    "Human–Elf native source evidence must remain inspectable but not automatically authorized.");

Console.WriteLine("Phase 5 Origin native-contract checks passed: Orc authorized; " +
    "Orc size/speed projected; Human native Skill verified; Human-Elf unresolved; " +
    "Origin feat remains incomplete.");

#endif

#if ARMOR_PROJECTION || ORDINARY_ATTACK_PROJECTION
// Same Character Sheet bridge, real published catalog, real Core calculation.
// The fixture supplies already-verified primary/Origin facts, not browser authority.
var lightShield = catalog.Search("Light Shield", "item").Items.Single();
Ensure(lightShield.Id == "baseitem.shield" && lightShield.Name == "Light Shield" &&
    catalog.Search("Shield", "item", limit: 100).Items.Count(item => item.Id == lightShield.Id) == 1,
    "Both approved and legacy Shield queries must find the same inventory item.");
var armorOrigin = new VerifiedOriginProjectionContext(catalog.RulesetId, catalog.Fingerprint,
    new VerifiedOriginIntrinsics("humanoid", "medium", 30),
    CommittedRevision: 1, NumericCoverage: new(true, true, true, true, true, true));
var armorId = Guid.NewGuid();
var heavyShieldId = Guid.NewGuid();
var armorBuild = build with { MutationRevision = 1 };
var armorBaselineState = state with { CharacterId = build.CharacterId, MutationRevision = 1, InventoryItemOccurrences = [
    new(armorId, "baseitem.chain-mail", now, ArmorManufacturedSizeIndex: 0),
    new(heavyShieldId, "baseitem.heavy-shield", now, ShieldUsableOrdinaryUnmodified: true)
] };
async Task<CharacterMechanicsPresentationView> ArmorSheet(CharacterStateView current)
{
    var result = await NativeCharacterPresentationBridge.ProjectAsync(gateway, armorBuild, current,
        CancellationToken.None, hasCommittedOrigin: true, originProjection: armorOrigin,
        committedOriginRevision: 1, verifiedInputs: new(armorBuild, current, catalog.RulesetId,
            catalog.Fingerprint, 1, DefenseContributions: new Dictionary<string, int> { ["size"] = 0 },
            EffectiveAbilityScores: abilities));
    return result.Mechanics ?? throw new InvalidOperationException("Armor projection absent: " + result.Status);
}
int Defense(CharacterMechanicsPresentationView mechanics, string key) =>
    (int)mechanics.Defenses!.Values.Single(d => d.Key == key).EffectiveValue;
var naked = await ArmorSheet(armorBaselineState);
var equippedArmorState = armorBaselineState with { InventoryItemOccurrences = armorBaselineState.InventoryItemOccurrences
    .Select(i => i.Id == armorId ? i with { IsEquipped = true } : i).ToArray() };
var mailSheet = await ArmorSheet(equippedArmorState);
foreach (var (key, delta) in new[] { ("ac.base", 0), ("ac.normal", 4), ("ac.flat-footed", 6),
    ("ac.touch", -2), ("ac.touch-flat-footed", -2) })
    Ensure(Defense(mailSheet, key) == Defense(naked, key) + delta, "Sheet armor AC delta: " + key);
var bothState = equippedArmorState with { InventoryItemOccurrences = equippedArmorState.InventoryItemOccurrences
    .Select(i => i.Id == heavyShieldId ? i with { IsEquipped = true } : i).ToArray() };
var both = await ArmorSheet(bothState);
foreach (var (key, delta) in new[] { ("ac.base", 0), ("ac.normal", 7), ("ac.flat-footed", 9),
    ("ac.touch", -2), ("ac.touch-flat-footed", -2) })
    Ensure(Defense(both, key) == Defense(naked, key) + delta, "Sheet combined AC delta: " + key);
Ensure(both.Movement?.Any(m => m.Key == "movement.walk" && m.EffectiveValue is int feet && feet == 20) == true,
    "Combined movement adjustment did not reach Sheet.");
Ensure(both.Inventory?.ItemOccurrences?.Single(i => i.OccurrenceId == armorId).Facts?
    .Any(f => f.Key == "armor-check-penalty" && f.Value == "-3") == true,
    "Authored ACP did not reach Sheet.");
Ensure(naked.Inventory?.ItemOccurrences?.Single(i => i.OccurrenceId == armorId).Facts?
    .Any(f => f.Key == "armor-donning" && f.Value == "4 minutes") == true,
    "Reference duration missing before donning.");
Ensure(both.Inventory?.ItemOccurrences?.Single(i => i.OccurrenceId == heavyShieldId).Facts?
    .Any(f => f.Key == "shield-contribution" && f.Value == "+3") == true,
    "Shield contribution did not reach Sheet.");
var shieldOnly = await ArmorSheet(bothState with { InventoryItemOccurrences = bothState.InventoryItemOccurrences
    .Select(i => i.Id == armorId ? i with { IsEquipped = false } : i).ToArray() });
Ensure(Defense(shieldOnly, "ac.normal") == Defense(naked, "ac.normal") + 3 &&
    shieldOnly.Movement?.Any(m => m.Key == "movement.walk" && m.EffectiveValue is int feet && feet == 25) == true,
    "Removing armor alone must preserve the shield contribution.");
var plate = await ArmorSheet(equippedArmorState with { InventoryItemOccurrences = equippedArmorState.InventoryItemOccurrences
    .Select(i => i.Id == armorId ? i with { RuleConceptKey = "baseitem.plate-armor" } : i).ToArray() });
foreach (var (key, delta) in new[] { ("ac.base", 0), ("ac.normal", 7), ("ac.flat-footed", 9),
    ("ac.touch", -2), ("ac.touch-flat-footed", -2) })
    Ensure(Defense(plate, key) == Defense(naked, key) + delta, "Sheet Full Plate AC delta: " + key);
Ensure(plate.Movement?.Any(m => m.Key == "movement.walk" && m.EffectiveValue is int feet && feet == 20) == true,
    "Full Plate speed adjustment did not reach Sheet.");
foreach (var size in new[] { -1, 1 })
{
    var resized = await ArmorSheet(equippedArmorState with { InventoryItemOccurrences = equippedArmorState.InventoryItemOccurrences
        .Select(i => i.Id == armorId ? i with { ArmorManufacturedSizeIndex = size } : i).ToArray() });
    Ensure(Defense(resized, "ac.normal") == Defense(mailSheet, "ac.normal"),
        "Compatible adjacent sizes must not change armor protection.");
    var facts = resized.Inventory!.ItemOccurrences!.Single(i => i.OccurrenceId == armorId).Facts!;
    Ensure(facts.Any(f => f.Key == "armor-reference-weight" && f.Value == "40 lb") &&
        !facts.Any(f => f.Key == "weight") && resized.Inventory.Carrying?.Carried?.Value == "Unavailable",
        "Non-Medium armor must retain its reference mass without inventing carried mass.");
}
var removedArmor = await ArmorSheet(armorBaselineState);
Ensure(Defense(removedArmor, "ac.normal") == Defense(naked, "ac.normal"),
    "Removal failed to restore base defense projection.");
var invalidFit = await ArmorSheet(bothState with { InventoryItemOccurrences = bothState.InventoryItemOccurrences
    .Select(i => i.Id == armorId ? i with { ArmorManufacturedSizeIndex = 2 } : i).ToArray() });
Ensure(invalidFit.Defenses?.Values.Any(d => d.Key == "ac.normal") != true &&
    Defense(invalidFit, "ac.base") == Defense(naked, "ac.base"),
    "Invalid armor fit must withhold derived AC without losing intrinsic Base AC.");
Ensure(mailSheet.ArmorRolls is { TrainingResolved: false, AttackAdjustment: null },
    "A missing known grant must not establish nonproficiency.");
var boundRevision = 0;
var contradictoryTraining = false;
// Model the existing verified endpoint's return after an owner authority has
// independently supplied a complete (empty) qualification set for the fixture.
gateway.ArmorTrainingResponse = primary =>
{
    var qualifications = new NativeEquipmentQualifications(catalog).Resolve(
        new(catalog.RulesetId, catalog.Fingerprint, []));
    var verified = NativeInventoryResolver.WithVerifiedCharacterEquipmentCoverage(catalog,
        new NativeCharacterProjector(catalog).Project(primary), qualifications);
    return new
    {
        contractVersion = 1, catalog.RulesetId, catalog.Fingerprint,
        characterId = armorBuild.CharacterId, originRevision = 1, characterRevision = boundRevision,
        committed = false, effectiveMechanicsReady = false, supportedScope = "verified-primary-training",
        lifeExperiences = new { },
        result = new
        {
            status = "resolved",
            composedPrimary = new
            {
                primary.RulesetId, primary.Fingerprint, primary.AbilityScores, primary.Advancements,
                primary.SelectedOptions, primary.ArmorPreview, primary.InventoryOccurrences,
                skills = new { }, competencies = new { }
            },
            projection = verified with
            {
                EffectiveEquipment = verified.EffectiveEquipment! with { CoverageScope = "composed" },
                ArmorPreview = contradictoryTraining ? verified.ArmorPreview! with { Proficient = true } : verified.ArmorPreview
            }
        }
    };
};
var staleTraining = await ArmorSheet(equippedArmorState);
Ensure(staleTraining.ArmorRolls is { TrainingResolved: false, AttackAdjustment: null },
    "Training from an earlier character revision must not reach roll controls.");
boundRevision = 1;
var untrainedArmor = await ArmorSheet(equippedArmorState);
Ensure(untrainedArmor.ArmorRolls is { TrainingResolved: true, AttackAdjustment: -3 } restrictions &&
    restrictions.AffectedSkills.Contains("skill.climb") && !restrictions.AffectedSkills.Contains("skill.hide") &&
    Defense(untrainedArmor, "ac.normal") == Defense(mailSheet, "ac.normal"),
    "Verified zero must enable attack ACP and disadvantage on affected Skills without changing physical effects.");
contradictoryTraining = true;
var contradictoryArmor = await ArmorSheet(equippedArmorState);
Ensure(contradictoryArmor.ArmorRolls is { TrainingResolved: false, AttackAdjustment: null },
    "Contradictory proficiency and numerical training must not reach roll controls.");
gateway.ArmorTrainingResponse = null;

// Real Core source composition through the normal Sheet owner path. Only
// transport is in-process; no invented qualification total or grant list.
var ownerOrigin = new NativeOriginConstructionEngine(catalog).Evaluate(new(
    new NativeOriginProposal("armor-owner-probe", NativeOriginIntent.Direct,
        new("rule.creature-origination", "biological"), [], [], [], SelectedSpeciesId: "species.orc")));
Ensure(ownerOrigin.Status == NativeOriginConstructionStatus.Authorized, "Fixture Origin must be authorized.");
var ownerBackground = Guid.NewGuid();
var ownerUpbringing = Guid.NewGuid();
var ownerBuild = armorBuild with { UpbringingId = "upbringing.street-raised", FoundationalSelections =
    [new(ownerBackground, "background", "background.explorer", now, now)] };
var ownerWire = new JsonSerializerOptions(JsonSerializerDefaults.Web);
var ownerLife = new NativeSavedLifeExperienceInput(new("upbringing.street-raised", "background.explorer",
    new Dictionary<string, IReadOnlyList<string>>
    {
        ["upbringing.street-raised/street-raised-community-competency"] = ["cooking"],
        ["background.explorer/explorer-field-competency"] = ["inscription"]
    }), ownerUpbringing, ownerBackground);
gateway.SavedSourcesCapability = true;
var ownerTrack = ownerBuild.ProgressionEntries.Single();
var savedTrainingSources = new NativeSavedTrainingSnapshot(ownerBuild.CharacterId,
    ownerBuild.MutationRevision!.Value, 1, catalog.RulesetId, ownerTrack.Id,
    ownerTrack.RuleConceptKey, ownerTrack.Level!.Value, ownerUpbringing, ownerBackground,
    JsonSerializer.SerializeToElement(ownerLife.Proposal, ownerWire),
    JsonSerializer.SerializeToElement(ownerOrigin.Profile, ownerWire), [], [], null);
async Task<CharacterMechanicsPresentationView> OwnerArmorSheet(NativeSavedLifeExperienceInput life,
    CharacterStateView? current = null, bool includeSavedSources = true)
{
    var saved = JsonSerializer.SerializeToNode(new { catalog.RulesetId, catalog.Fingerprint,
        result = NativeSavedLifeExperienceSources.Resolve(catalog, life), ownerSavedLifeExperiences = life }, ownerWire)!.AsObject();
    var outcome = await NativeCharacterPresentationBridge.ProjectAsync(gateway, ownerBuild, current ?? equippedArmorState,
        CancellationToken.None, hasCommittedOrigin: true, originProjection: armorOrigin, committedOriginRevision: 1,
        savedLifeTraining: saved, savedTrainingSources: includeSavedSources ? savedTrainingSources : null);
    return outcome.Mechanics ?? throw new InvalidOperationException("Owner armor presentation unavailable.");
}
var ownerUntrained = await OwnerArmorSheet(ownerLife);
Ensure(ownerUntrained.ArmorRolls is { TrainingResolved: true, AttackAdjustment: -3 } &&
    gateway.SavedSourceCalls == 1, "Normal owner path must resolve actual complete Warlock nonproficiency.");
var incompleteOwnerArmor = await OwnerArmorSheet(ownerLife with { Proposal = ownerLife.Proposal with { Selections = null } });
Ensure(incompleteOwnerArmor.ArmorRolls is { TrainingResolved: false, AttackAdjustment: null },
    "Incomplete source choices must not become a verified zero.");
#if ORDINARY_ATTACK_PROJECTION
var attackClub = Guid.NewGuid();
var attackSword = Guid.NewGuid();
var attackState = equippedArmorState with { InventoryItemOccurrences = equippedArmorState.InventoryItemOccurrences.Concat(
    new CharacterInventoryItemOccurrenceView[] {
        new(attackClub, "baseitem.club", now, IsEquipped: true),
        new(attackSword, "baseitem.longsword", now, IsEquipped: true)
    }).ToArray() };
OrdinaryWeaponAttackOptionPresentationView ReadAttack(CharacterMechanicsPresentationView mechanics, Guid id)
{
    var action = mechanics.Actions!.Single(a => a.SourceOccurrenceId == id.ToString("D"));
    Ensure(action.ActionStatus == "partial" && action.OrdinaryAccuracy?.Status == "resolved",
        "Independent verified attack accuracy missing for " + id);
    return action.OrdinaryAccuracy!.Options!.Single();
}
var untrainedMail = await OwnerArmorSheet(ownerLife, attackState);
Ensure(ReadAttack(untrainedMail, attackClub).Modifier == -1 &&
    ReadAttack(untrainedMail, attackSword).Modifier == -3,
    "Actual Warlock weapon and armor nonproficiency contributions were not composed exactly once.");
Ensure(untrainedMail.OrdinarySpellAccuracy?.Single(a => a.GoverningAbility == "charisma").Modifier == 0,
    "Verified Warlock spell accuracy must include the actual untrained armor penalty.");
var noSuitState = attackState with { InventoryItemOccurrences = attackState.InventoryItemOccurrences
    .Select(i => i.Id == armorId ? i with { IsEquipped = false } : i).ToArray() };
var noSuit = await OwnerArmorSheet(ownerLife, noSuitState);
Ensure(ReadAttack(noSuit, attackClub).Modifier == 2 && ReadAttack(noSuit, attackSword).Modifier == 0 &&
    noSuit.OrdinarySpellAccuracy?.Single(a => a.GoverningAbility == "charisma").Modifier == 3,
    "Removing armor must restore the unaffected weapon and spell accuracy.");
#if ORDINARY_DAMAGE_PROJECTION
var daggerId = Guid.NewGuid();
var equippedDagger = noSuitState with { InventoryItemOccurrences = noSuitState.InventoryItemOccurrences
    .Append(new(daggerId, "baseitem.dagger", now, IsEquipped: true)).ToArray() };
var damageSheet = await OwnerArmorSheet(ownerLife, equippedDagger);
var daggerRow = damageSheet.Actions!.Single(action => action.SourceOccurrenceId == daggerId.ToString("D"));
Ensure(daggerRow.ActionStatus == "partial" && daggerRow.OrdinaryDamage is { Count: 4 } &&
    daggerRow.OrdinaryDamage.All(option => option.Count == 1 && option.Sides == 4 && option.DamageType == "piercing"),
    "Dagger damage must survive the verified owner bridge for both deliveries and both Finesse options.");
var blastRow = damageSheet.Actions!.Single(action => action.Key == "feature:class-feature.warlock.eldritch-blast");
Ensure(blastRow.ActionStatus == "partial" && blastRow.OrdinaryDamage?.Single() ==
    new OrdinaryActionDamagePresentationView("beam", "spell", null, 1, 10, 0, "force"),
    "The actual earned Eldritch Blast action must expose its authored base dice for one beam.");
#if SAVED_SHEET_BASELINES
var incompleteBuildSheet = await OwnerArmorSheet(ownerLife, equippedDagger, includeSavedSources: false);
var baselineDagger = incompleteBuildSheet.Actions!.Single(action => action.SourceOccurrenceId == daggerId.ToString("D"));
Ensure(baselineDagger.OrdinaryDamage is { Count: 4 },
    "Independently calculable Dagger damage must survive incomplete attack authority.");
Ensure(baselineDagger.OrdinaryAccuracy is { Status: "resolved", KnownSourcesOnly: true },
    "A positively established Dagger qualification should allow a marked baseline to-hit roll.");
var unknownSword = incompleteBuildSheet.Actions!.Single(action => action.SourceOccurrenceId == attackSword.ToString("D"));
Ensure(unknownSword.OrdinaryAccuracy is not { Status: "resolved" },
    "Unknown weapon training must not be interpreted as nonproficiency.");
Ensure(incompleteBuildSheet.Training?.Any(row => row.Key.StartsWith("training.weapon.")) == true,
    "The normal saved projection must expose Core’s known weapon qualifications independently of the full owner read.");
#endif
var stowedDagger = await OwnerArmorSheet(ownerLife, equippedDagger with {
    InventoryItemOccurrences = equippedDagger.InventoryItemOccurrences
        .Select(item => item.Id == daggerId ? item with { IsEquipped = false } : item).ToArray()
});
Ensure(stowedDagger.Actions?.All(action => action.SourceOccurrenceId != daggerId.ToString("D")) == true,
    "Unequipping a dagger must remove its damage option from the owner's Actions.");
#endif
var trainedSuit = await OwnerArmorSheet(ownerLife, attackState with { InventoryItemOccurrences =
    attackState.InventoryItemOccurrences.Select(i => i.Id == armorId
        ? i with { RuleConceptKey = "baseitem.leather-armor" } : i).ToArray() });
Ensure(ReadAttack(trainedSuit, attackClub).Modifier == 2 &&
    trainedSuit.OrdinarySpellAccuracy?.Single(a => a.GoverningAbility == "charisma").Modifier == 3,
    "Proficient armor must not penalize weapon or spell attacks.");
var missingTraining = await OwnerArmorSheet(ownerLife with { Proposal = ownerLife.Proposal with { Selections = null } }, attackState);
Ensure(missingTraining.Actions?.All(a => a.OrdinaryAccuracy?.Status != "resolved") == true &&
    missingTraining.OrdinarySpellAccuracy is null,
    "Incomplete authority must not establish an executable attack or spell basis.");
Console.WriteLine("PASS actual native Warlock weapon qualification, armor removal and source-ability spell accuracy through Sheet");
#endif
gateway.SavedSourcesCapability = false;
Console.WriteLine("PASS exact ordinary armor + shield Sheet bridge, handling references, removal, invalid fit and owner composition");
#endif

#if FUNCTIONAL_A_PROJECTION
// Ordinary training uses the actual native catalog and real native source
// resolver. No complete Character authority map, mock training totals or
// invented source grants are supplied.
if (typeof(NativeLifeExperienceResult).GetProperty("UnresolvedAppliedTrainingTargetIds") is not null)
{
    var trainingWire = new JsonSerializerOptions(JsonSerializerDefaults.Web);
    var trainingEngine = new NativeLifeExperienceResolver(catalog);
    foreach (var (upbringingId, backgroundId) in new[]
    {
        ("", ""), ("upbringing.aristocratic", ""), ("", "background.soldier"),
        ("upbringing.aristocratic", "background.soldier")
    })
    foreach (var classState in new[] { "absent", "partial", "complete" })
    {
        var hasSource = upbringingId.Length > 0 || backgroundId.Length > 0;
        JsonObject? saved = null;
        if (hasSource)
        {
            var choices = new Dictionary<string, IReadOnlyList<string>>();
            if (upbringingId.Length > 0)
            {
                choices["upbringing.aristocratic/aristocratic-formative-skill"] = ["skill.history"];
                choices["upbringing.aristocratic/aristocratic-formative-competency"] = ["cooking"];
            }
            var sourceProposal = new NativeLifeExperienceProposal(upbringingId, backgroundId, choices);
            var discovery = trainingEngine.Resolve(sourceProposal, resolveIndependentTraining: true);
            var auth = new NativeLifeExperienceAuthorization(discovery.Sources.ToDictionary(
                source => source.SourceId, source => source.OccurrenceId), new OrdinarySourceContext());
            var resolved = trainingEngine.Resolve(sourceProposal, auth, resolveIndependentTraining: true);
            Ensure(resolved.ResolvedTrainingGrants is not null, "Saved source training unavailable");
            saved = JsonSerializer.SerializeToNode(new { rulesetId = catalog.RulesetId,
                fingerprint = catalog.Fingerprint, result = resolved }, trainingWire)!.AsObject();
        }
        var matrixBuild = build with
        {
            UpbringingId = upbringingId.Length == 0 ? null : upbringingId,
            FoundationalSelections = backgroundId.Length == 0 ? [] :
                [new(Guid.NewGuid(), "background", backgroundId, now, now)],
            ProgressionEntries = classState == "absent" ? [] : [entry]
        };
        var rulesInputs = new List<CharacterRulesInputStateView> {
            new(Guid.NewGuid(), CharacterRulesInputKinds.CompetencyRank, "competency.cooking", 2, null, null, now, now),
            new(Guid.NewGuid(), CharacterRulesInputKinds.CompetencyRank, "skill.hide", 1, null, null, now, now)
        };
        if (classState == "complete")
        {
            rulesInputs.Add(new(Guid.NewGuid(), CharacterRulesInputKinds.Choice,
                "native-class-skill." + entry.Id.ToString("D") + ":1", null, null, "skill.arcana", now, now));
            rulesInputs.Add(new(Guid.NewGuid(), CharacterRulesInputKinds.Choice,
                "native-class-skill." + entry.Id.ToString("D") + ":2", null, null, "skill.religion", now, now));
            rulesInputs.AddRange(state.RulesInputs!);
        }
        var matrixState = state with { CharacterId = matrixBuild.CharacterId, RulesInputs = rulesInputs.ToArray() };
        var outcome = await NativeCharacterPresentationBridge.ProjectAsync(
            gateway, matrixBuild, matrixState, CancellationToken.None, savedLifeTraining: saved);
        var rows = outcome.Mechanics!.Competencies!.Entries;
        var cooking = rows.Single(x => x.Key == "competency.cooking");
        var expectedCooking = upbringingId.Length > 0 ? 3 : 2;
        Ensure(Equals(cooking.EffectiveValue, expectedCooking) &&
            cooking.FormattedValue == expectedCooking.ToString() && cooking.Training is null,
            "Cooking must combine its explicit source level and allocation, without proficiency");
#if COMPETENCY_LEVEL_PROGRESSION
        Ensure(cooking.LevelName == (upbringingId.Length > 0 ? "Expert" : "Journeyman") && cooking.MaximumLevel == 6 &&
            cooking.AllocatedRanks == 2 && cooking.Ranks == null && cooking.MaximumAllocatedRanks == (upbringingId.Length > 0 ? 5 : 6),
            "Core's named level, cap, and independent rank allocation did not reach Sheet");
        var cappedState = matrixState with { RulesInputs = rulesInputs.Select(input =>
            input.Key == "competency.cooking" ? input with { IntegerValue = 9 } : input).ToArray() };
        var cappedProjection = await NativeCharacterPresentationBridge.ProjectAsync(
            gateway, matrixBuild, cappedState, CancellationToken.None, savedLifeTraining: saved);
        var cappedCooking = cappedProjection.Mechanics!.Competencies!.Entries.Single(x => x.Key == "competency.cooking");
        Ensure(Equals(cappedCooking.EffectiveValue, 6) && cappedCooking.LevelName == "Grandmaster" &&
            cappedCooking.AllocatedRanks == 9 && cappedCooking.MaximumAllocatedRanks == (upbringingId.Length > 0 ? 5 : 6) &&
            cappedCooking.Training == cooking.Training,
            "Core did not cap effective competency state independently of saved allocation and proficiency");
#endif
        Ensure(rows.Single(x => x.Key == "skill.hide").FormattedValue == "+1",
            "A retired saved Skill rank changed the current Hide total");
        Ensure(rows.Single(x => x.Key == "skill.arcana").FormattedValue ==
            (classState == "complete" ? "+2" : "0"),
            "Pending Class choices changed the current Arcana total");
        if (classState != "absent")
        {
            if (upbringingId.Length > 0)
                Ensure(rows.Single(x => x.Key == "skill.history").Training == "proficient", "Upbringing proficiency lost");
            if (backgroundId.Length > 0)
                Ensure(rows.Single(x => x.Key == "skill.athletics").Training == "proficient", "Background proficiency lost");
        }
        Console.WriteLine($"Ordinary training matrix passed: {upbringingId}/{backgroundId}, Class {classState}.");
    }
}
// Workstream A uses the actual current native Core implementation, not
// a fixture that returns preselected numeric totals. The authorization
// context is explicitly a test fixture; production providers are not faked.
var wire = new JsonSerializerOptions(JsonSerializerDefaults.Web);
var method = new NativeOriginMethodReference("rule.creature-origination", "biological");
var orc = new NativeOriginFirstPartyChoiceEvaluator(catalog).Evaluate(
    new NativeOriginProposal("workstream-a-orc", NativeOriginIntent.Direct, method, [], [], [],
        SelectedSpeciesId: "species.orc"));
NativeOriginConstructionResult Tiefling(string ancestry)
{
    var proposal = new NativeOriginProposal("workstream-a-" + ancestry, NativeOriginIntent.Direct,
        method, [], [], [], SelectedAncestryId: "ancestry.tiefling." + ancestry);
    var engine = new NativeOriginConstructionEngine(catalog);
    var offers = engine.Evaluate(new(proposal, AutoManifestDirectDefaults: true)).EvaluatedProposal.Candidates;
    var choices = offers.Where(x => x.Identity.IntrinsicSlotId is "size" or "spellcastingAbility" &&
            x.RequiredChoices is { Count: > 0 })
        .Select(x => new NativeOriginManifestation("selected-" + x.Identity.IntrinsicSlotId, x.Id,
            Choices: [new(x.RequiredChoices!.Single().Id,
                [x.Identity.IntrinsicSlotId == "size" ? "medium" : "charisma"])]))
        .ToArray();
    return engine.Evaluate(new(proposal with { Manifestations = choices }, AutoManifestDirectDefaults: true));
}
var infernal = Tiefling("infernal");
var abyssal = Tiefling("abyssal");
var chthonic = Tiefling("chthonic");
var dwarf = new NativeOriginFirstPartyChoiceEvaluator(catalog).Evaluate(
    new NativeOriginProposal("workstream-a-dwarf", NativeOriginIntent.Direct, method, [], [], [],
        SelectedSpeciesId: "species.dwarf"));
// Current direct small-character presets must retain their independently
// resolved static scores and native fixed bonuses. Size-related AC remains
// unresolved without a supported size contribution.
foreach (var species in new[] { "species.halfling", "species.gnome" })
{
    var origin = new NativeOriginFirstPartyChoiceEvaluator(catalog).Evaluate(
        new NativeOriginProposal("ordinary-" + species, NativeOriginIntent.Direct, method, [], [], [],
            SelectedSpeciesId: species));
    Ensure(origin.Status == NativeOriginConstructionStatus.Authorized, "Current small Origin unavailable");
    var scalars = VerifiedOriginIntrinsicReader.Read(
        JsonSerializer.SerializeToElement(NativeOriginIntrinsicProjector.Project(origin), wire),
        JsonSerializer.Serialize(origin.Profile, wire));
    var numeric = VerifiedOriginNumericCoverage.Read(JsonSerializer.SerializeToElement(
        NativeOriginPrimaryProjectionCoverage.Project(catalog, origin), wire));
    var modifiers = VerifiedOriginSkillModifier.Read(JsonSerializer.SerializeToElement(
        NativeOriginPassiveEntitlementProjector.Project(catalog, origin), wire));
    Ensure(scalars is not null && numeric?.TrainingTotals == true && modifiers is not null,
        "Small Origin static coverage or typed passives unavailable");
    var originContext = new VerifiedOriginProjectionContext(catalog.RulesetId, catalog.Fingerprint,
        scalars!, CommittedRevision: 1, NumericCoverage: numeric, SkillModifiers: modifiers);
    var configured = state with { CharacterId = build.CharacterId };
    var result = await NativeCharacterPresentationBridge.ProjectAsync(
        gateway, build, configured, CancellationToken.None, true, originContext, 1);
    Ensure(result.Mechanics?.AbilityValues?.Any(x => x.Key == "strength" && Equals(x.EffectiveValue, 14)) == true,
        "Scoped Origin effect suppressed Strength");
    var listen = result.Mechanics!.Competencies!.Entries.Single(x => x.Key == "skill.listen");
    Ensure(listen.FormattedValue == (species == "species.halfling" ? "+3" : "+1") &&
        listen.TrainingDependency is null, "Scoped Origin effects suppressed or qualified current Listen");
    Ensure(result.Mechanics.Defenses is null, "Small creature defense modifier was invented");
    Console.WriteLine("Ordinary static Origin projection passed: " + species);
}
// The active catalog determines which classes can participate in the native
// projection. Preserve the Infernal Origin coverage when Rogue is legacy.
var nativeRogueAvailable = catalog.TryGetById("class.rogue", out var rogueDefinition) &&
    rogueDefinition?.Category == "class";
if (!nativeRogueAvailable)
{
    var legacyRogue = build with
    {
        ProgressionEntries = [entry with { RuleConceptKey = "class.rogue", Level = 1 }]
    };
    var unsupportedRogue = await NativeCharacterPresentationBridge.ProjectAsync(
        gateway, legacyRogue, null, CancellationToken.None);
    Ensure(unsupportedRogue.Status == "unavailable" && unsupportedRogue.Mechanics is null,
        "A non-native Rogue must not receive a fabricated native projection.");
}
foreach (var (origin, classId, level, expectedHp, expectedProf) in new[]
{
    (orc, "class.warlock", 1, 10, (int?)2),
    (orc, "class.warlock", 5, 34, (int?)3),
    (dwarf, "class.warlock", 1, 11, (int?)2),
    (dwarf, "class.warlock", 5, 39, (int?)3),
    (abyssal, "class.warlock", 1, 11, (int?)2),
    (abyssal, "class.warlock", 5, 36, (int?)3),
    (chthonic, "class.warlock", 1, 10, (int?)2),
    (infernal, nativeRogueAvailable ? "class.rogue" : "class.warlock", 1, 10,
        nativeRogueAvailable ? (int?)null : 2)
})
{
    Ensure(origin.Status == NativeOriginConstructionStatus.Authorized, "Origin fixture not authorized");
    var profile = JsonSerializer.Serialize(origin.Profile, wire);
    var intrinsics = VerifiedOriginIntrinsicReader.Read(
        JsonSerializer.SerializeToElement(NativeOriginIntrinsicProjector.Project(origin), wire), profile);
    var coverage = VerifiedOriginNumericCoverage.Read(JsonSerializer.SerializeToElement(
        NativeOriginPrimaryProjectionCoverage.Project(catalog, origin), wire));
    Ensure(intrinsics is not null && coverage?.AbilityScores == true && coverage.MaximumHitPoints,
        "Exact real Origin profile did not yield independent primary coverage");
    var originHp = NativeOriginHitPointProgressionProjector.Describe(catalog, origin);
    var context = new VerifiedOriginProjectionContext(catalog.RulesetId, catalog.Fingerprint,
        intrinsics!, CommittedRevision: 1, NumericCoverage: coverage,
        HitPointContribution: VerifiedOriginHitPointContribution.Read(JsonSerializer.SerializeToElement(originHp, wire)));
    var primary = build with
    {
        ProgressionEntries = [entry with { RuleConceptKey = classId, Level = level }],
        UpbringingId = "upbringing.street-raised",
        FoundationalSelections = [new(Guid.NewGuid(), "background", "background.sage", now, now)]
    };
    var routine = new CharacterStateView(primary.CharacterId, false, 5,
        new CharacterDeathSavesView(0, 0), [], [], [],
        HitPointGains: Enumerable.Range(1, level).Select(i =>
            new CharacterHitPointGainStateView(Guid.NewGuid(), entry.Id, i, i == 1 ? 8 : 4, now, now)).ToArray());
    var sheetResult = await NativeCharacterPresentationBridge.ProjectAsync(
        gateway, primary, routine, CancellationToken.None, true, context, 1);
    var rawImprovementUnresolved = classId == "class.warlock" && level == 5;
    // Older historical smoke pins still use the original response contract.
    var hasProvisionalContract = typeof(NativeCharacterRequest).GetProperty("IncludeProvisionalAbilityValues") is not null;
    var withholdsAllocation = rawImprovementUnresolved && !hasProvisionalContract;
    Ensure(withholdsAllocation
        ? sheetResult.Mechanics?.AbilityValues is null &&
            sheetResult.Diagnostics?.Contains("unverified-authority:class-ability-allocation") == true
        : sheetResult.Mechanics?.AbilityValues?.Any(v => v.Key == "strength" && Equals(v.EffectiveValue, 14)) == true &&
            (!rawImprovementUnresolved || sheetResult.Diagnostics?.Contains("provisional:class-ability-allocation") == true),
        "Raw creation scores were not distinguished from composed effective values");
    Ensure(withholdsAllocation
        ? sheetResult.Mechanics?.HealthTracks?.Single().Maximum is null
        : Equals(sheetResult.Mechanics?.HealthTracks?.Single().Maximum, expectedHp),
        "Native primary maximum HP did not respect ability allocation coverage");
    Ensure(Equals(sheetResult.Mechanics?.HealthTracks?.Single().Current, 5), "Persisted current HP was lost");
    Ensure(Equals(sheetResult.Mechanics?.Training?.SingleOrDefault(value => value.Key == "proficiency.bonus")?.EffectiveValue, expectedProf),
        "Sheet fabricated or lost native proficiency");
    Ensure(sheetResult.Mechanics?.Competencies?.Entries.All(x =>
        x.Kind == "skill-family" || x.FormattedValue == "Unresolved" || x.FormattedValue?.EndsWith(" (baseline)", StringComparison.Ordinal) == true) == true,
        "Incomplete Life Experiences must not be converted into authoritative training totals");
    var badRoutine = routine with
    {
        HitPointGains = routine.HitPointGains!.Select((g, i) =>
            i == 0 ? g with { AdvancementOccurrenceId = Guid.NewGuid() } : g).ToArray()
    };
    var bad = await NativeCharacterPresentationBridge.ProjectAsync(
        gateway, primary, badRoutine, CancellationToken.None, true, context, 1);
    Ensure(bad.Mechanics?.HealthTracks?.Single().Maximum is null &&
        Equals(bad.Mechanics?.HealthTracks?.Single().Current, 5) &&
        (withholdsAllocation || bad.Mechanics?.AbilityValues is not null),
        "Invalid die occurrence erased unrelated values or exposed HP");
    var wetState = routine with { Conditions = [new(Guid.NewGuid(), "condition.wet", null, null, null, null, null, null, now, now)] };
    var wet = await NativeCharacterPresentationBridge.ProjectAsync(gateway, primary, wetState, CancellationToken.None, true, context, 1);
    Ensure(withholdsAllocation
        ? wet.Mechanics?.CombatFundamentals is null
        : Equals(wet.Mechanics?.CombatFundamentals?.Single().EffectiveValue, 1),
        "Wet erased independent initiative or hid an unresolved ability allocation");
    var stale = await NativeCharacterPresentationBridge.ProjectAsync(gateway, primary, routine,
        CancellationToken.None, true, context with { Fingerprint = new string('0', 64) }, 1);
    Ensure(stale.Mechanics?.AbilityValues is null && stale.Mechanics?.Movement is null,
        "Stale Origin fingerprint remained effective");
    // A verified primary training/defense fixture supplies actual typed
    // inputs to Core; no source grants or armor definitions are invented.
    var verified = new VerifiedPrimaryProjectionInputs(primary, routine,
        catalog.RulesetId, catalog.Fingerprint, 1,
        new Dictionary<string, VerifiedPrimaryTrainingInput> { ["skill.arcana"] = new(1, false) },
        new Dictionary<string, VerifiedPrimaryTrainingInput> { ["competency.alchemy"] = new(2, false, Ability: "intelligence") },
        new Dictionary<string, int> { ["dexterity"] = 1, ["size"] = 0 },
        EffectiveAbilityScores: new Dictionary<string, int>(abilities, StringComparer.Ordinal)
        {
            ["charisma"] = rawImprovementUnresolved ? 18 : 16
        });
    var composed = await NativeCharacterPresentationBridge.ProjectAsync(gateway, primary, routine,
        CancellationToken.None, true, context, 1, verifiedInputs: verified);
    var defenseKeys = composed.Mechanics?.Defenses?.Values.Select(v => v.Key).ToHashSet(StringComparer.Ordinal);
    Ensure(defenseKeys is not null && new[] { "ac.normal", "ac.touch", "ac.flat-footed", "ac.touch-flat-footed" }
        .All(defenseKeys.Contains), "Four native attack-targeting AC profiles did not reach the Sheet");
    // The current Core additionally exposes Base AC, an intrinsic subtotal,
    // not another attack-targeting profile.
    if (typeof(NativeInventoryEquipmentCoverage).GetProperty("TrainingLevel") is not null)
        Ensure(defenseKeys!.SetEquals(new[] { "ac.base", "ac.normal", "ac.touch", "ac.flat-footed", "ac.touch-flat-footed" }),
            "Current native Core must supply Base AC and all four attack-targeting profiles");
    else
        Ensure(defenseKeys!.Count is 4 or 5, "Unexpected historical native AC projection");
    Ensure(Equals(composed.Mechanics?.HealthTracks?.Single().Maximum, expectedHp),
        "Verified effective score fixture did not restore the supported HP calculation");
    Ensure(Equals(composed.Mechanics?.AbilityValues?.Single(x => x.Key == "charisma").EffectiveValue,
        rawImprovementUnresolved ? 18 : 16), "Composed effective scores did not reach the Sheet");
    Ensure(Equals(composed.Mechanics?.Competencies?.Entries.Single(x => x.Key == "skill.arcana").EffectiveValue, 0),
        "A retired verified Skill rank affected the Sheet total");
    Ensure(Equals(composed.Mechanics?.Competencies?.Entries.Single(x => x.Key == "competency.alchemy").EffectiveValue, 2),
        "Actual native competency level did not reach the Sheet");
    Console.WriteLine($"Functional A native primary fixture passed: {classId} level {level}, HP {expectedHp}.");
}
#endif

Console.WriteLine(
    $"Cross-repository mechanics contract passed: {catalog.RulesetId}, fingerprint {catalog.Fingerprint}, " +
    "Warlock projection, class eligibility, options, skill families/composites, and Sheet presentation.");
return;

static void Ensure(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}

#if FUNCTIONAL_A_PROJECTION
sealed class OrdinarySourceContext : INativeLifeExperienceContextAuthority
{
    public bool AuthorizesChoice(NativeLifeExperienceSource source, NativeLifeExperienceChoice choice, string optionId) => false;
    public NativeLifeExperienceItemProof? VerifyItem(NativeLifeExperienceSource source, NativeLifeExperienceItemIntent intent) => null;
}
#endif

sealed class RealEngineGateway(NativeCatalogSnapshot catalog) : INativeRulesCoreGateway
{
    private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web);
    public IReadOnlyList<string> LastSelectedOptions { get; private set; } = [];
#if ARMOR_PROJECTION || ORDINARY_ATTACK_PROJECTION
    public Func<NativeCharacterRequest, object>? ArmorTrainingResponse { get; set; }
    public bool SavedSourcesCapability { get; set; }
    private NativeCharacterRequest? lastCharacterRequest;

    public int SavedSourceCalls { get; private set; }
    public Task<JsonNode> ResolveNativeCharacterTrainingAsync(JsonElement request, CancellationToken ct)
    {
        if (!request.TryGetProperty("savedSources", out var source))
            return Task.FromResult(JsonSerializer.SerializeToNode(ArmorTrainingResponse!(lastCharacterRequest!), Options)!);
        SavedSourceCalls++;
        var primary = source.GetProperty("primary").Deserialize<NativeCharacterRequest>(Options)!;
        var projection = NativeOrdinaryArmorOwnerProjection.Complete(catalog, primary,
            new NativeCharacterProjector(catalog).Project(primary, ct), source.GetProperty("originProfile")
#if ORDINARY_ATTACK_PROJECTION
            , source.GetProperty("attackInputsComplete").GetBoolean()
#endif
            );
        return Task.FromResult(projection is null ? (JsonNode)new JsonObject { ["error"] = "ordinary_armor_sources_unresolved" } :
            JsonSerializer.SerializeToNode(new
            {
                contractVersion = 1, catalog.RulesetId, catalog.Fingerprint,
                characterId = request.GetProperty("characterId").GetGuid(),
                originRevision = request.GetProperty("originRevision").GetInt64(),
                characterRevision = request.GetProperty("characterRevision").GetInt64(),
                committed = false, effectiveMechanicsReady = false,
                supportedScope = "verified-ordinary-armor-training",
                result = new { status = "resolved", composedPrimary = primary, projection }
            }, Options)!);
    }
#endif

    public Task<JsonNode> GetNativeRulesetAsync(CancellationToken ct) =>
        Task.FromResult(JsonSerializer.SerializeToNode(new {
            contractVersion = 1, rulesetId = catalog.RulesetId,
            fingerprint = catalog.Fingerprint,
            capabilities = new { characterProjection = true,
                advancementEligibility = "supported-subset", conditionValueIsolation = true,
                nativeSkillSourceComposition = typeof(NativeCharacterRequest).GetProperty("EarnedSkillProficiencies") is not null,
                nativeCompetencySourceComposition = typeof(NativeCharacterRequest).GetProperty("EarnedCompetencyTraining") is not null,
                nativeSkillModifierComposition = typeof(NativeCharacterRequest).GetProperty("EarnedSkillModifiers") is not null,
                nativeOriginHitPointComposition = typeof(NativeCharacterRequest).GetProperty("OriginHitPointContribution") is not null,
                inventoryProjection = typeof(NativeCharacterRequest).GetProperty("InventoryOccurrences") is not null
                    ? "occurrence-mass-v1" : null,
                optionalEncumbrance = typeof(NativeCharacterRequest).GetProperty("Encumbrance") is not null
                    ? "capacity-load-v1" : null,
                ordinaryArmorPreview = typeof(NativeCharacterRequest).GetProperty("ArmorPreview") is not null
                    ? (typeof(NativeCharacterRequest).GetProperty("ArmorPreview")!.PropertyType.GetProperty("Fits") is null
                        ? "size-only-v2" : "declared-fit-v1") : null,
#if ARMOR_PROJECTION || ORDINARY_ATTACK_PROJECTION
                verifiedOrdinaryArmorTraining = SavedSourcesCapability ? "owner-sources-v1" :
                    ArmorTrainingResponse is null ? "unavailable" : "owner-revision-v1",
#endif
#if ORDINARY_ATTACK_PROJECTION
                ordinaryAttackAccuracy = "owner-source-spell-basis-v1",
#endif
                ordinaryShieldPreview = typeof(NativeCharacterRequest).GetProperty("ShieldPreview") is not null
                    ? "declared-single-shield-v1" : null,
#if MAGIC_SHARED_FOUNDATION
                spellcastingPreview = "read-only-source-scoped-subset"
#else
                spellcastingPreview = (string?)null
#endif
            }
        }, Options)!);

    public Task<JsonNode> SearchNativeOptionsAsync(
        string fingerprint, string category, string? query, int limit,
        int offset, CancellationToken ct)
    {
        if (fingerprint != catalog.Fingerprint)
            throw new InvalidOperationException("Catalog fingerprint mismatch.");
        var page = catalog.Search(query, category, offset, limit);
        return Task.FromResult(JsonSerializer.SerializeToNode(new {
            contractVersion = 1, rulesetId = catalog.RulesetId,
            fingerprint = catalog.Fingerprint, category,
            options = page.Items.Select(item => new {
                id = item.Id, name = item.Name, kind = item.Category,
                hitDieFaces = item.Category == "class" && item.Definition.TryGetProperty("definition", out var definition) &&
                    definition.TryGetProperty("hitDie", out var die) && die.TryGetProperty("faces", out var faces) &&
                    faces.TryGetInt32(out var maximum) ? (int?)maximum : null
            }).ToArray()
        }, Options)!);
    }

    public Task<JsonNode> EvaluateNativeAdvancementAsync(
        JsonElement json, CancellationToken ct)
    {
        var request = json.Deserialize<NativeEligibilityRequest>(Options)
            ?? throw new InvalidOperationException("Invalid eligibility request.");
        return Task.FromResult(JsonSerializer.SerializeToNode(
            new NativeAdvancementEligibility(catalog).Evaluate(request), Options)!);
    }

#if MAGIC_SHARED_FOUNDATION
    public Task<JsonNode> PreviewNativeSpellcastingAsync(JsonElement json, CancellationToken ct)
    {
        var character = json.GetProperty("character").Deserialize<NativeCharacterRequest>(Options)
            ?? throw new InvalidOperationException("Invalid spellcasting request.");
        NativeOrdinaryCastingProfile? profile = json.GetProperty("ordinaryProfile").GetString() switch
        {
            "spell-points" => NativeOrdinaryCastingProfile.SpellPoints,
            "spell-slots" => NativeOrdinaryCastingProfile.SpellSlots,
            _ => null
        };
        int? mask = json.TryGetProperty("highTierMask", out var history) &&
            history.ValueKind == JsonValueKind.Number ? history.GetInt32() : null;
        var result = NativeCharacterSpellAccess.ProjectCasting(catalog, character, profile, mask,
            cancellationToken: ct);
        return Task.FromResult(JsonSerializer.SerializeToNode(new
        {
            contractVersion = 1, rulesetId = catalog.RulesetId, fingerprint = catalog.Fingerprint,
            committed = false, effectiveMechanicsReady = false, result
        }, Options)!);
    }
#endif

    public Task<JsonNode> ProjectNativeCharacterAsync(
        JsonElement json, CancellationToken ct)
    {
        var request = json.Deserialize<NativeCharacterRequest>(Options)
            ?? throw new InvalidOperationException("Invalid character projection request.");
        LastSelectedOptions = request.SelectedOptions ?? [];
#if ARMOR_PROJECTION || ORDINARY_ATTACK_PROJECTION
        lastCharacterRequest = request;
#endif
        return Task.FromResult(JsonSerializer.SerializeToNode(
            new NativeCharacterProjector(catalog).Project(request, ct), Options)!);
    }
}


#if NATIVE_LONG_REST
sealed class ExactLongRestFixture(NativeRestContext expected, NativeRestCommand command) : INativeRestAuthority
{
    public bool Authorizes(NativeRestContext actual, NativeRestCommand requested) =>
        ReferenceEquals(expected, actual) && ReferenceEquals(command, requested);
}
#endif
