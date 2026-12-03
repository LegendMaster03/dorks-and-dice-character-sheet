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
            for (var level = 1; level <= 20; level++)
            {
                var revision = 100L + level;
                var primary = new NativeCharacterRequest(catalog.RulesetId, catalog.Fingerprint, abilities,
                    [new(classId, level, track)], Skills: new Dictionary<string, NativeSkillTraining>
                    {
                        ["skill.arcana"] = new(Proficient: true), ["skill.appraise"] = new(Proficient: true),
                        ["skill.history"] = new(Proficient: true), ["skill.listen"] = new(Proficient: true)
                    }, Competencies: new Dictionary<string, NativeSkillTraining>());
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
                    RulesInputs: [], MutationRevision: revision);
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
                var magicInput = new NativeMagicClassInput(JsonSerializer.SerializeToNode(primary, Wire)!.AsObject(), null, null);
                var spellState = magicInput.VerifiedSpellState(saved with { MutationRevision = revision + 1 }, [], accepted, false, receipts);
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
                var magicBytes = JsonSerializer.SerializeToUtf8Bytes(magic, Wire);
                var magicRequest = new NativeMagicPlanRequest(character, revision + 1, catalog.RulesetId,
                    catalog.Fingerprint, magic.EventId, magic.Operation,
                    new(Convert.ToBase64String(magicBytes), Convert.ToHexString(HMACSHA256.HashData(signingKey, magicBytes))));
                var magicVerified = SignedNativeMagicAuthority.VerifyEvidence(actor, magicRequest, catalog.RulesetId,
                    catalog.Fingerprint, signingKey, now);
                Check(magicVerified is not null, "verified casting access evidence");
                var access = SignedNativeMagicAuthority.Resolve(catalog, magicVerified!) as NativeVerifiedSpellAccessResult;
                Check(access?.Status == "resolved" && access.ClassRepertoires?.SingleOrDefault(r =>
                    r.OccurrenceId == track)?.Status == "resolved", expression + " spell access at " + level + ": " + access?.Reason);
                if (specialization == "patisserie" && level == 3)
                    Check(access!.Opportunities.Count(o => o.GrantSourceId == specializationId) == 2,
                        "Patisserie bonus opportunities");
                Check(NativeCharacterOrdinaryCasting.Project(catalog, primary, NativeOrdinaryCastingProfile.SpellPoints)
                    .EffectiveLevel == (level + 1) / 2, "ordinary casting progression");
            }
            Console.WriteLine("PASS " + expression + "/" + specialization + " signed acquisition, receipt reload and verified spell access levels 1-20");
        }
    }
}
