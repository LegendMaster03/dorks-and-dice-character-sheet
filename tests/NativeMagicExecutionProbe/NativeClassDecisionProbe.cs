using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;
using CharacterSheet.Domain.Characters;
using RulesCore.Content;
using RulesCore.Host;
using RulesCore.Mechanics;

// This is a cross-repository contract probe, not browser acceptance or
// database persistence. The integration suite covers the receipt store.
internal static class NativeClassDecisionProbe
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    private static void Check(bool pass, string message)
    {
        if (!pass) throw new InvalidOperationException(message);
    }

    public static void Run(string root)
    {
        var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
        var signingKey = RandomNumberGenerator.GetBytes(32);
        var actor = Guid.NewGuid();
        const long now = 10000;
        var abilities = new Dictionary<string, int> { ["strength"] = 10, ["dexterity"] = 14,
            ["constitution"] = 14, ["intelligence"] = 12, ["wisdom"] = 12, ["charisma"] = 16 };
        foreach (var (expression, specialization) in new[] {
            ("cooking", "slow-cooking"), ("cooking", "fast-food"), ("cooking", "patisserie"),
            ("painting", "quadratura"), ("painting", "cubism"), ("painting", "futurism"),
            ("painting", "thinner"), ("singing", "chanting"), ("singing", "throat-singing"),
            ("singing", "a-cappella") })

        {
            var character = Guid.NewGuid();
            var occurrence = Guid.NewGuid();
            var track = occurrence.ToString("D");
            var classId = "class.bard";
            var receipts = new List<CharacterEarnedClassLevelReceipt>();
            var accepted = new List<string>();
            var spells = new List<CharacterSpellAcquisitionReceipt>();
            var savedInputs = new List<CharacterRulesInputStateView>();
            CharacterInventoryItemOccurrenceView[] inventoryItems = [
                new(Guid.NewGuid(), "baseitem.chain-mail", DateTimeOffset.UnixEpoch),
                new(Guid.NewGuid(), "baseitem.greataxe", DateTimeOffset.UnixEpoch, IsEquipped: true, IsCarried: true),
                new(Guid.NewGuid(), "baseitem.longbow", DateTimeOffset.UnixEpoch),
                new(Guid.NewGuid(), "baseitem.longsword", DateTimeOffset.UnixEpoch)
            ];
            var upbringing = Guid.NewGuid();
            for (var level = 1; level <= 20; level++)
            {
                var revision = 100L + level * 10;
                var primary = new NativeCharacterRequest(catalog.RulesetId, catalog.Fingerprint, abilities,
                    [new(classId, level, track)], Skills: new Dictionary<string, NativeSkillTraining>
                    {
                        ["skill.arcana"] = new(Proficient: true), ["skill.appraise"] = new(Proficient: true),
                        ["skill.history"] = new(Proficient: true), ["skill.listen"] = new(Proficient: true)
                    }, Competencies: new Dictionary<string, NativeSkillTraining>(),
                    InventoryOccurrences: inventoryItems.Select(item => new NativeInventoryOccurrenceInput(
                        item.Id.ToString("D"), item.RuleConceptKey, item.Quantity, item.IsCarried,
                        item.IsEquipped, item.IsAttuned)).ToArray(),
                    ClassEquipmentSelections: new Dictionary<string, IReadOnlyList<string>> {
                        [track + "/one-martial-weapon"] = ["equipment.weapon.battleaxe"] },
                    SavedLifeExperiences: new(new("upbringing.elf.wood", ""), upbringing, null),
                    LearnedSpellSelections: CharacterSpellAcquisitionReceipt.Replay(spells)
                        .Select(r => new NativeLearnedSpellSelection(track, r.SpellId!)).ToArray());
                var input = JsonSerializer.SerializeToElement(primary, Wire);
                var selections = new Dictionary<string, string>();
                var context = new NativeClassDecisionContext(character, revision, 1, catalog.RulesetId,
                    catalog.Fingerprint, classId, level == 1 ? null : occurrence, occurrence, level, input, selections);
                NativeClassDecisionResult Plan(NativeClassDecisionContext target)
                {
                    var history = NativeClassDecisionHistoryReader.Read(target, receipts, accepted);
                    Check(history is not null, expression + " receipt history " + target.TargetLevel);
                    var evidence = new NativeClassDecisionEvidence(SignedNativeClassDecisionAuthority.Purpose,
                        actor, character, target.CharacterRevision, target.OriginRevision, catalog.RulesetId,
                        catalog.Fingerprint, classId, target.ExistingOccurrenceId, occurrence, target.TargetLevel,
                        target.Selections, primary, history!.Select(h => new NativeEarnedDecisionHistory(h.ClassLevel,
                            h.Decisions.Select(d => new NativeBardAcquisitionDecision(d.DecisionId, d.Outcome)).ToArray())).ToArray(),
                        now, now + 120, target.Operation);
                    var bytes = JsonSerializer.SerializeToUtf8Bytes(evidence, Wire);
                    var request = new NativeClassDecisionRequest(character, target.CharacterRevision,
                        target.OriginRevision, catalog.RulesetId, catalog.Fingerprint, classId, target.ExistingOccurrenceId,
                        occurrence, target.TargetLevel, target.Selections,
                        new(Convert.ToBase64String(bytes), Convert.ToHexString(HMACSHA256.HashData(signingKey, bytes))),
                        target.Operation);
                    var verified = SignedNativeClassDecisionAuthority.VerifyEvidence(actor, request, catalog.RulesetId,
                        catalog.Fingerprint, signingKey, now);
                    Check(verified is not null, "valid signed acquisition evidence");
                    Check(SignedNativeClassDecisionAuthority.VerifyEvidence(actor,
                        request with { CharacterRevision = target.CharacterRevision + 1 }, catalog.RulesetId,
                        catalog.Fingerprint, signingKey, now) is null, "stale signed evidence rejected");
                    return SignedNativeClassDecisionAuthority.Resolve(catalog, verified!, default);
                }
                var result = Plan(context);
                if (level == 3)
                {
                    var wrong = expression == "cooking" ? "quadratura" : "slow-cooking";
                    var rejected = Plan(context with { Selections = new Dictionary<string, string>
                        { ["specialization"] = "artistic-specialization.bard." + wrong } });
                    Check(rejected.Status != "resolved", "cross-expression specialization must be rejected");
                }
                for (var attempt = 0; result.Status == "choice-required" && attempt < 8; attempt++)
                {
                    var group = result.Choices!.First(c => !selections.ContainsKey(c.Key));
                    var choices = NativeClassDecisionPlanning.ReadChoices(classId,
                        JsonSerializer.SerializeToNode(new[] { group }, Wire)!.AsArray(), selections);
                    var option = choices.Single().Options.First(c => c.EligibilityStatus == "eligible" &&
                        !selections.Values.Contains(c.Value) &&
                        (group.Key != "expression" || c.Value == "artistic-expression.bard." + expression) &&
                        (group.Key != "specialization" || c.Value == "artistic-specialization.bard." + specialization));
                    selections[group.Key] = option.Value;
                    result = Plan(context);
                }
                Check(result.Status == "resolved" && result.Plan is not null && result.Projection is not null,
                    expression + " signed plan at level " + level + ": " + result.Status);
                var envelope = JsonSerializer.SerializeToNode(new { contractVersion = 1, catalog.RulesetId,
                    catalog.Fingerprint, characterId = character, committed = false, result }, Wire)!;
                var saved = new CharacterStateView(character, false, 8, new(0, 0), [], [], [],
                    RulesInputs: savedInputs.ToArray(), MutationRevision: revision);
                var review = new CharacterAdvancementPlanView("advance-class", level == 1 ? Guid.Empty : occurrence,
                    classId, "Bard", true, level - 1, level, level - 1, level, true, 5,
                    "ready", true, [], [], [], [], NativeFingerprint: catalog.Fingerprint,
                    RequiresResolvedDecisions: true, ProposedOccurrenceId: occurrence);
                var decisions = NativeMagicAdvancementTranslator.ReadClassDecisions(envelope, saved, review,
                    occurrence, catalog.Fingerprint);
                Check(decisions is not null, "Sheet rejected real Core plan at level " + level);
                var receipt = new CharacterEarnedClassLevelReceipt("earned:" + level, revision, catalog.Fingerprint,
                    occurrence, classId, level, decisions);
                receipts.Add(CharacterEarnedClassLevelReceipt.Decode(receipt.Encode()));
                accepted.Add(receipt.EventId);
                var restored = Plan(context with { CharacterRevision = revision + 1, ExistingOccurrenceId = occurrence,
                    Selections = new Dictionary<string, string>(), Operation = "project" });
                Check(restored.Status == "resolved" && restored.Projection!.FeatureIds.Contains("artistic-expression.bard." + expression),
                    expression + " failed receipt restoration at level " + level);
                if (level == 3 && specialization == "patisserie")
                {
                    var original = receipts[^1];
                    var priorDecisions = original.Decisions!;
                    var projectionContext = context with { CharacterRevision = revision + 1, ExistingOccurrenceId = occurrence,
                        Selections = new Dictionary<string, string>(), Operation = "project" };
                    try
                    {
                        receipts[^1] = original with { Decisions = priorDecisions with {
                            Outcomes = priorDecisions.Outcomes.Where(d => d.DecisionId != "spell-acquisition-grants").ToArray() } };
                        var missing = Plan(projectionContext);
                        Check(missing.Status == "spell-acquisition-history-review-required" && missing.Projection is null,
                            "missing historical additional grant requires review, not reconstruction");
                        receipts[^1] = original with { Decisions = priorDecisions with {
                            Outcomes = priorDecisions.Outcomes.Select(d => d.DecisionId == "spell-acquisition-grants"
                                ? d with { Outcome = JsonSerializer.SerializeToElement(new { grants = Array.Empty<object>() }, Wire) } : d).ToArray() } };
                        var conflict = Plan(projectionContext);
                        Check(conflict.Status == "history-invalid" && conflict.Projection is null,
                            "conflicting historical grant rejected");
                    }
                    finally { receipts[^1] = original; }
                }
                var specializationId = "artistic-specialization.bard." + specialization;
                var expressionId = "artistic-expression.bard." + expression;
                var specializationGrant = restored.Projection!.GrantedFeatures!.SingleOrDefault(f => f.Id == specializationId);
                Check((specializationGrant is not null) == (level >= 3), "specialization acquisition milestone");
                if (specializationGrant is not null)
                    Check(specializationGrant.ParentFeatureId == expressionId &&
                        specializationGrant.ClassOccurrenceId == track && specializationGrant.AcquisitionLevel == 3,
                        "specialization hierarchy and occurrence");
                var improvements = restored.Projection.GrantedFeatures!.Where(f => f.ParentFeatureId == specializationId &&
                    f.AcquisitionLevel == 6).ToArray();
                Check((improvements.Length > 0) == (level >= 6), "specialization automatic improvement milestone");
                Check(improvements.All(f => f.AcquisitionLevel <= level && f.DecisionAcquisitionLevel == 3),
                    "automatic improvement acquisition provenance");
                if (level >= 3 && specialization is "slow-cooking" or "fast-food")
                {
                    var qualification = specialization == "slow-cooking" ? "equipment.group.armor.heavy" : "equipment.group.weapon.martial";
                    Check(restored.Projection.EarnedClassEquipment?.Qualifications.Any(q => q.QualificationId == qualification &&
                        q.Provenance.Any(p => p.SourceId == specializationId)) == true, "earned equipment qualification");
                }
                var preview = NativeClassAdvancementPresentation.ReadChanges(
                    JsonSerializer.SerializeToNode(result.Projection, Wire)!, classId, track, level);
                if (level == 3)
                {
                    Check(preview.Any(change => change.Kind == "resulting-feature" &&
                        change.Label == specializationGrant!.Name), "authoritative specialization advancement preview");
                    Check(preview.Any(change => change.Kind == "resulting-equipment-proficiency") ==
                        (specialization is "slow-cooking" or "fast-food"), "authoritative equipment grant advancement preview");
                    Check(preview.Any(change => change.Kind == "resulting-spell-acquisition") ==
                        (specialization == "patisserie"), "authoritative spell grant advancement preview");
                }
                if (level == 6)
                    Check(improvements.All(f => preview.Any(change => change.Kind == "resulting-feature" &&
                        change.Label == f.Name)), "authoritative improvement advancement preview");
                var inventoryView = NativeInventoryPresentation.Read(
                    JsonSerializer.SerializeToNode(restored.Projection.Inventory, Wire), inventoryItems);
                Check(inventoryView is not null, "real native inventory consumer");
                var items = restored.Projection.Inventory!.Items;
                Check(items[0].EquipmentCoverage?.Proficient == (level >= 3 && specialization == "slow-cooking" ? true : (bool?)null),
                    "heavy armor requires an actually earned qualification");
                Check(items[1].EquipmentCoverage?.Proficient == (level >= 3 && specialization == "fast-food" ? true : (bool?)null),
                    "martial weapon outside starting choices requires earned Fast Food");
                Check(items[2].EquipmentCoverage?.Proficient == true &&
                    items[2].EquipmentCoverage!.Provenance.Any(p => p.SourceId == "upbringing.elf.wood"),
                    "actual saved Life Experience grant composed");
                Check(items[3].EquipmentCoverage?.Proficient == true &&
                    items[3].EquipmentCoverage!.Provenance.Any(p => p.SourceId == classId),
                    "ordinary starting class grant composed");
                Check(restored.Projection.EffectiveEquipment is { CoverageScope: "known-sources", Equipment: null,
                    EstablishedEquipment.Status: "partial" }, "partial source coverage cannot certify complete proficiency");
                if (specialization == "fast-food" && level >= 3)
                    Check(items[2].EquipmentCoverage!.Provenance.Any(p => p.SourceId == specializationId) &&
                        items[3].EquipmentCoverage!.Provenance.Any(p => p.SourceId == specializationId),
                        "overlapping class, life and feature provenance preserved");
                Check(restored.Projection.EffectiveEquipment!.EstablishedEquipment!.Qualifications.Any(q =>
                    q.QualificationId == "equipment.weapon.battleaxe" && q.Provenance.Any(p => p.SourceId == classId)),
                    "selected class entry equipment qualification");
                if (level >= 3 && specialization is "slow-cooking" or "fast-food")
                {
                    var item = inventoryItems[specialization == "slow-cooking" ? 0 : 1];
                    Check(inventoryView!.ItemOccurrences!.Single(i => i.OccurrenceId == item.Id).Facts!
                        .Any(f => f.Key == "equipment-proficiency" && f.Value == "Proficient"),
                        "earned qualification reaches actual item presentation");
                }
                var featureViews = restored.Projection.GrantedFeatures!.Select(f =>
                    new CharacterFeaturePresentationView(f.Id, f.Name, f.Kind, "established",
                        f.SourceId, "Class progression", f.AcquisitionLevel,
                        ClassOccurrenceId: f.ClassOccurrenceId, AcquisitionDecisionId: f.AcquisitionDecisionId,
                        DecisionAcquisitionLevel: f.DecisionAcquisitionLevel)).ToArray();
                var actionView = NativeActionPresentation.Read(
                    JsonSerializer.SerializeToNode(restored.Projection.ActionProjection, Wire), featureViews, inventoryView);
                Check(actionView is not null, "all real specialization actions must be consumable");
                Check(actionView!.Actions.Count == restored.Projection.ActionProjection!.Actions.Count,
                    "no authored earned action lost");
                foreach (var candidate in restored.Projection.ActionProjection.Actions.Where(a => a.FeatureGrant is not null))
                {
                    var displayed = actionView.Actions.Single(a => a.Key == candidate.ActionKey);
                    Check(displayed.FeatureGrant?.ClassOccurrenceId == candidate.FeatureGrant!.ClassOccurrenceId &&
                        displayed.FeatureGrant.AcquisitionLevel == candidate.FeatureGrant.AcquisitionLevel &&
                        displayed.FeatureGrant.AcquisitionDecisionId == candidate.FeatureGrant.AcquisitionDecisionId &&
                        displayed.FeatureGrant.DecisionAcquisitionLevel == candidate.FeatureGrant.DecisionAcquisitionLevel,
                        "action provenance survives actual native consumer");
                }
                if (level >= 6)
                    Check(improvements.All(f => f.ExecutionDependencies is { Count: > 0 }),
                        "automatic improvement explicitly identifies unresolved gameplay execution");
                var magicInput = new NativeMagicClassInput(JsonSerializer.SerializeToNode(primary, Wire)!.AsObject(), null, null);
                var spellState = magicInput.VerifiedSpellState(saved with { MutationRevision = revision + 1 }, spells, accepted, false, receipts);
                Check(spellState is not null, "verified method state");
                var methodState = spellState!.Deserialize<NativeVerifiedSpellState>(Wire)!;
                Check(methodState.MethodGrants is { Count: 1 } && methodState.MethodGrants[0].SourceId ==
                    "artistic-expression.bard." + expression, "wrong method source");
                Check((methodState.AdditionalGrants?.Count ?? 0) ==
                    (specialization == "patisserie" && level >= 3 ? 1 : 0), "additional spell grant receipt replay");
                var magic = new NativeMagicEvidencePayload(SignedNativeMagicAuthority.Purpose, actor, character,
                    revision + 1, catalog.RulesetId, catalog.Fingerprint, "read:" + level, "access", now, now + 120,
                    Acquisition: new NativeSpellAcquisitionContext(actor.ToString("D"), revision + 1,
                        primary, methodState, character.ToString("D")));
                T ResolveMagic<T>(NativeMagicEvidencePayload evidence) where T : class
                {
                    var bytes = JsonSerializer.SerializeToUtf8Bytes(evidence, Wire);
                    var request = new NativeMagicPlanRequest(character, evidence.CharacterRevision, catalog.RulesetId,
                        catalog.Fingerprint, evidence.EventId, evidence.Operation,
                        new(Convert.ToBase64String(bytes), Convert.ToHexString(HMACSHA256.HashData(signingKey, bytes))));
                    var verified = SignedNativeMagicAuthority.VerifyEvidence(actor, request, catalog.RulesetId,
                        catalog.Fingerprint, signingKey, now);
                    Check(verified is not null, "verified magic evidence");
                    return SignedNativeMagicAuthority.Resolve(catalog, verified!) as T
                        ?? throw new InvalidOperationException("Unexpected magic response");
                }
                var access = ResolveMagic<NativeVerifiedSpellAccessResult>(magic);
                Check(access?.Status == "resolved" && access.ClassRepertoires?.SingleOrDefault(r =>
                    r.OccurrenceId == track)?.Status == "resolved", expression + " spell access at " + level + ": " + access?.Reason);
                if (specialization == "patisserie" && level == 3)
                {
                    var opportunities = access.Opportunities.Where(o => o.GrantSourceId == specializationId).ToArray();
                    Check(opportunities.Length == 2, "Patisserie bonus opportunities");
                    var candidates = access.ClassRepertoires!.Single(r => r.OccurrenceId == track)
                        .EligibleCandidates.Where(spell => spell.Facts!.Level == 1).Take(2).ToArray();
                    Check(candidates.Length == 2, "two distinct eligible spells");
                    var acquisition = magic.Acquisition!;
                    var persisted = saved with { MutationRevision = revision + 1 };
                    for (var index = 0; index < opportunities.Length; index++)
                    {
                        var opportunity = opportunities[index];
                        var eventId = "patisserie-spell:" + index;
                        var command = new NativeSpellAcquisitionCommand(eventId, acquisition.Revision,
                            opportunity.Id, track, NativeSpellAcquisitionOperation.Acquire, candidates[index].SpellId);
                        var evidence = magic with { CharacterRevision = acquisition.Revision, EventId = eventId,
                            Operation = "acquisition", Acquisition = acquisition, AcquisitionCommand = command };
                        var acquired = ResolveMagic<NativeSpellAcquisitionResult>(evidence);
                        Check(acquired.Status == "resolved", "Patisserie acquisition: " + acquired.Reason);
                        var spellReceipt = new CharacterSpellAcquisitionReceipt(eventId, acquisition.Revision,
                            catalog.Fingerprint, classId, occurrence, opportunity.Id, 3, candidates[index].SpellId,
                            GrantSourceId: opportunity.GrantSourceId, GrantOccurrenceId: opportunity.GrantOccurrenceId);
                        var batch = NativeSpellAcquisitionPlanTranslator.Translate(persisted, actor.ToString("D"),
                            spellReceipt, spells, accepted, JsonSerializer.SerializeToNode(acquired, Wire)!);
                        Check(batch?.SpellAcquisition?.Receipt == spellReceipt, "external receipt translation");
                        spells.Add(CharacterSpellAcquisitionReceipt.Decode(spellReceipt.Encode()));
                        accepted.Add(eventId);
                        savedInputs.Add(new(Guid.NewGuid(), CharacterRulesInputKinds.KnownSpell,
                            CharacterNativeMagicKeys.Learned(occurrence, spellReceipt.SpellId!), null, null,
                            null, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch));
                        persisted = persisted with { MutationRevision = acquisition.Revision + 1, RulesInputs = savedInputs.ToArray() };
                        acquisition = acquisition with { Revision = acquisition.Revision + 1,
                            Character = acquisition.Character with { LearnedSpellSelections = acquired.NextDecisions },
                            State = acquired.Next! };
                        var reload = new NativeMagicClassInput(JsonSerializer.SerializeToNode(acquisition.Character, Wire)!.AsObject(), null, null);
                        var replay = reload.VerifiedSpellState(persisted, spells, accepted, false, receipts);
                        Check(replay is not null, "external acquisition receipt reload");
                        Check(reload.VerifiedSpellState(persisted, spells, accepted, false,
                            receipts.Where(r => r.ClassLevel != 3).ToArray()) is null,
                            "external spell without its originating grant must fail closed");
                        acquisition = acquisition with { State = replay!.Deserialize<NativeVerifiedSpellState>(Wire)! };
                    }
                    var after = ResolveMagic<NativeVerifiedSpellAccessResult>(magic with {
                        CharacterRevision = acquisition.Revision, EventId = "patisserie-after", Acquisition = acquisition });
                    Check(after.Status == "resolved" && after.Entitlements.Count(e => e.AcquisitionEventId is not null) == 2 &&
                        !after.Opportunities.Any(o => o.GrantSourceId == specializationId), "extra opportunities consumed exactly once");
                }
                if (specialization == "patisserie" && level > 3)
                    Check(access.Entitlements.Count(e => e.AcquisitionOpportunity?.GrantSourceId == specializationId) == 2 &&
                        !access.Opportunities.Any(o => o.GrantSourceId == specializationId),
                        "additional spell entitlement survives later advancement");
                Check(NativeCharacterOrdinaryCasting.Project(catalog, primary, NativeOrdinaryCastingProfile.SpellPoints)
                    .EffectiveLevel == (level + 1) / 2, "ordinary casting progression");
            }
            Console.WriteLine("PASS " + expression + "/" + specialization + " signed acquisition, receipt reload and verified spell access levels 1-20");
        }
        NativeAutomaticClassDecisionProbe.Run();
    }
}
