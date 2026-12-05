using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;
using CharacterSheet.Domain.Characters;
using RulesCore.Content;
using RulesCore.Host;
using RulesCore.Mechanics;

// A different authored class, not a mocked response or a renamed Bard.
internal static class NativeAutomaticClassDecisionProbe
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    private static void Check(bool condition, string detail)
    {
        if (!condition) throw new InvalidOperationException("Automatic class: " + detail);
    }

    public static void Run()
    {
        var root = Path.Combine(Path.GetTempPath(), "automatic-class-" + Guid.NewGuid().ToString("N"));
        try
        {
            var package = Path.Combine(root, "first-party-001");
            var native = Path.Combine(package, "native");
            Directory.CreateDirectory(native);
            File.WriteAllText(Path.Combine(package, "manifest.json"),
                """{"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,"nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}""");
            File.WriteAllText(Path.Combine(native, "fixture.json"), """
                [
                  {"id":"class.automatic-fixture","name":"Automatic fixture","kind":"class","definition":{
                    "verifiedFeatureAcquisition":"automatic-progression-v1",
                    "standardCastingContribution":"full",
                    "spellcasting":{"ability":"charisma","knowledge":"known","repertoire":"method-compatible","methods":["vocal"]},
                    "progression":[
                      {"level":1,"proficiencyBonus":2,"featureGrants":["feature.automatic.foundation"],"spellSlotsBySpellLevel":[2],
                       "maximumSpellAccessLevel":1,"ordinaryCantripsKnown":1,"ordinarySpellsKnown":1,
                       "spellAcquisition":{"acquireCantrips":1,"acquireSpells":1}},
                      {"level":2,"proficiencyBonus":2,"featureGrants":["feature.automatic.bonus"],"spellSlotsBySpellLevel":[3],
                       "maximumSpellAccessLevel":1,"ordinaryCantripsKnown":1,"ordinarySpellsKnown":1},
                      {"level":3,"proficiencyBonus":2,"featureGrants":["feature.automatic.improvement"],"spellSlotsBySpellLevel":[4,2],
                       "maximumSpellAccessLevel":2,"ordinaryCantripsKnown":1,"ordinarySpellsKnown":1}
                    ]}},
                  {"id":"class.automatic-unknown-grant","name":"Unknown grant","kind":"class","definition":{
                    "verifiedFeatureAcquisition":"automatic-progression-v1",
                    "progression":[{"level":1,"proficiencyBonus":2,"featureGrants":["feature.does-not-exist"]}]}},
                  {"id":"class.automatic-malformed-grant","name":"Malformed grant","kind":"class","definition":{
                    "verifiedFeatureAcquisition":"automatic-progression-v1",
                    "progression":[{"level":1,"proficiencyBonus":2,"featureGrants":[42]}]}},
                  {"id":"class.automatic-unknown-policy","name":"Unknown policy","kind":"class","definition":{
                    "verifiedFeatureAcquisition":"future-version",
                    "progression":[{"level":1,"proficiencyBonus":2,"featureGrants":[]}]}},
                  {"id":"feature.automatic.foundation","name":"Foundation","kind":"future-foundation",
                    "parentClass":"class.automatic-fixture","classLevel":1},
                  {"id":"feature.automatic.bonus","name":"Additional repertoire","kind":"future-grant",
                    "parentClass":"class.automatic-fixture","classLevel":2,"parentFeatureId":"feature.automatic.foundation",
                    "definition":{"mechanics":{"spellAcquisition":{"target":"selected-class-repertoire",
                    "targetClassId":"class.automatic-fixture","acquisitionClassLevel":2,"opportunities":{"acquireSpells":1}}}}},
                  {"id":"feature.automatic.improvement","name":"Improvement","kind":"future-improvement",
                    "parentClass":"class.automatic-fixture","classLevel":3,"parentFeatureId":"feature.automatic.bonus"},
                  {"id":"spell.fixture-a","name":"Fixture A","kind":"spell","level":1,"components":{"v":true},"time":[{"number":1,"unit":"action"}]},
                  {"id":"spell.fixture-b","name":"Fixture B","kind":"spell","level":1,"components":{"v":true},"time":[{"number":1,"unit":"action"}]},
                  {"id":"spell.fixture-cantrip","name":"Fixture Cantrip","kind":"spell","level":0,"components":{"v":true},"time":[{"number":1,"unit":"action"}]}
                ]
                """);
            var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
            var actor = Guid.NewGuid();
            var character = Guid.NewGuid();
            var occurrence = Guid.NewGuid();
            var track = occurrence.ToString("D");
            const string classId = "class.automatic-fixture";
            const string grantSource = "feature.automatic.bonus";
            var signingKey = RandomNumberGenerator.GetBytes(32);
            const long now = 10000;
            foreach (var badClass in new[] { "class.automatic-unknown-grant", "class.automatic-malformed-grant",
                "class.automatic-unknown-policy" })
            {
                var invalidPrimary = new NativeCharacterRequest(catalog.RulesetId, catalog.Fingerprint,
                    new Dictionary<string, int> { ["charisma"] = 16 }, [new(badClass, 1, track)]);
                var evidence = new NativeClassDecisionEvidence(SignedNativeClassDecisionAuthority.Purpose,
                    actor, character, 100, 1, catalog.RulesetId, catalog.Fingerprint,
                    badClass, null, occurrence, 1, new Dictionary<string, string>(), invalidPrimary, [], now, now + 120);
                var bytes = JsonSerializer.SerializeToUtf8Bytes(evidence, Wire);
                var request = new NativeClassDecisionRequest(character, 100, 1, catalog.RulesetId,
                    catalog.Fingerprint, badClass, null, occurrence, 1, new Dictionary<string, string>(),
                    new(Convert.ToBase64String(bytes), Convert.ToHexString(HMACSHA256.HashData(signingKey, bytes))));
                var verified = SignedNativeClassDecisionAuthority.VerifyEvidence(actor, request, catalog.RulesetId,
                    catalog.Fingerprint, signingKey, now);
                Check(verified is not null, "valid signature for invalid authored class");
                var rejected = SignedNativeClassDecisionAuthority.Resolve(catalog, verified!, default);
                Check(rejected.Status != "resolved" && rejected.Plan is null,
                    "must not issue receipt for " + badClass);
                if (badClass != "class.automatic-unknown-grant")
                    Check(new NativeCharacterProjector(catalog).Project(invalidPrimary)
                        .Values.GetValueOrDefault("advancement.total-level")?.Status != "resolved",
                        "unsupported authored policy or malformed grants must withhold progression");
            }
            var receipts = new List<CharacterEarnedClassLevelReceipt>();
            var accepted = new List<string>();
            var spells = new List<CharacterSpellAcquisitionReceipt>();
            var savedInputs = new List<CharacterRulesInputStateView>();
            for (int level = 1; level <= 3; level++)
            {
                long revision = 100 + level * 10;
                var primary = new NativeCharacterRequest(catalog.RulesetId, catalog.Fingerprint,
                    new Dictionary<string, int> { ["charisma"] = 16 }, [new(classId, level, track)],
                    LearnedSpellSelections: CharacterSpellAcquisitionReceipt.Replay(spells)
                        .Select(r => new NativeLearnedSpellSelection(track, r.SpellId!)).ToArray());
                var context = new NativeClassDecisionContext(character, revision, 1, catalog.RulesetId,
                    catalog.Fingerprint, classId, level == 1 ? null : occurrence, occurrence, level,
                    JsonSerializer.SerializeToElement(primary, Wire), new Dictionary<string, string>());
                NativeClassDecisionResult Resolve(NativeClassDecisionContext target)
                {
                    var history = NativeClassDecisionHistoryReader.Read(target, receipts, accepted);
                    Check(history is not null, "receipt history");
                    var evidence = new NativeClassDecisionEvidence(SignedNativeClassDecisionAuthority.Purpose,
                        actor, character, target.CharacterRevision, target.OriginRevision, catalog.RulesetId,
                        catalog.Fingerprint, classId, target.ExistingOccurrenceId, occurrence, target.TargetLevel,
                        target.Selections, primary, history!.Select(h => new NativeEarnedDecisionHistory(h.ClassLevel,
                            h.Decisions.Select(d => new NativeBardAcquisitionDecision(d.DecisionId, d.Outcome)).ToArray())).ToArray(),
                        now, now + 120, target.Operation);
                    var bytes = JsonSerializer.SerializeToUtf8Bytes(evidence, Wire);
                    var request = new NativeClassDecisionRequest(character, target.CharacterRevision, target.OriginRevision,
                        catalog.RulesetId, catalog.Fingerprint, classId, target.ExistingOccurrenceId, occurrence,
                        target.TargetLevel, target.Selections, new(Convert.ToBase64String(bytes),
                            Convert.ToHexString(HMACSHA256.HashData(signingKey, bytes))), target.Operation);
                    var verified = SignedNativeClassDecisionAuthority.VerifyEvidence(actor, request, catalog.RulesetId,
                        catalog.Fingerprint, signingKey, now);
                    Check(verified is not null, "signed evidence");
                    return SignedNativeClassDecisionAuthority.Resolve(catalog, verified!, default);
                }
                Check(Resolve(context with { Selections = new Dictionary<string, string> { ["forged"] = grantSource } })
                    .Status == "invalid-choice", "client choice rejected");
                var result = Resolve(context);
                Check(result.Status == "resolved" && result.Plan is not null && result.Projection is not null,
                    "signed level " + level + " " + result.Status);
                Check(result.Plan!.Decisions.Count == (level == 2 ? 2 : 1), "exact milestone decisions");
                var envelope = JsonSerializer.SerializeToNode(new { contractVersion = 1, catalog.RulesetId,
                    catalog.Fingerprint, characterId = character, committed = false, result }, Wire)!;
                var saved = new CharacterStateView(character, false, 8, new(0, 0), [], [], [],
                    RulesInputs: savedInputs.ToArray(), MutationRevision: revision);
                var review = new CharacterAdvancementPlanView("advance-class", level == 1 ? Guid.Empty : occurrence,
                    classId, "Fixture", true, level - 1, level, level - 1, level, true, 5,
                    "ready", true, [], [], [], [], NativeFingerprint: catalog.Fingerprint,
                    RequiresResolvedDecisions: true, ProposedOccurrenceId: occurrence);
                var decisions = NativeMagicAdvancementTranslator.ReadClassDecisions(envelope, saved, review,
                    occurrence, catalog.Fingerprint);
                Check(decisions is not null, "generic Sheet plan translation");
                var receipt = new CharacterEarnedClassLevelReceipt("automatic:" + level, revision, catalog.Fingerprint,
                    occurrence, classId, level, decisions);
                receipts.Add(CharacterEarnedClassLevelReceipt.Decode(receipt.Encode()));
                accepted.Add(receipt.EventId);
                var restore = context with { CharacterRevision = revision + 1, ExistingOccurrenceId = occurrence, Operation = "project" };
                var restored = Resolve(restore);
                Check(restored.Status == "resolved" && restored.Projection!.GrantedFeatures!.Count == level,
                    "restored earned hierarchy");
                if (level == 2)
                {
                    var original = receipts[^1];
                    receipts[^1] = original with { Decisions = original.Decisions! with {
                        Outcomes = original.Decisions.Outcomes.Where(d => d.DecisionId != "spell-acquisition-grants").ToArray() } };
                    Check(Resolve(restore).Status == "spell-acquisition-history-review-required", "missing grant not reconstructed");
                    receipts[^1] = original;
                }
                saved = saved with { MutationRevision = revision + 1 };
                var input = new NativeMagicClassInput(JsonSerializer.SerializeToNode(primary, Wire)!.AsObject(), null, null);
                var state = input.VerifiedSpellState(saved, spells, accepted, false, receipts);
                Check(state is not null, "generic receipt replay");
                var verifiedState = state!.Deserialize<NativeVerifiedSpellState>(Wire)!;
                Check((verifiedState.AdditionalGrants?.Count ?? 0) == (level >= 2 ? 1 : 0), "grant replay at correct level");
                var magic = new NativeSpellAcquisitionContext(actor.ToString("D"), revision + 1,
                    primary, verifiedState, character.ToString("D"));
                T ResolveMagic<T>(NativeMagicEvidencePayload evidence) where T : class
                {
                    var bytes = JsonSerializer.SerializeToUtf8Bytes(evidence, Wire);
                    var request = new NativeMagicPlanRequest(character, evidence.CharacterRevision, catalog.RulesetId,
                        catalog.Fingerprint, evidence.EventId, evidence.Operation,
                        new(Convert.ToBase64String(bytes), Convert.ToHexString(HMACSHA256.HashData(signingKey, bytes))));
                    var verified = SignedNativeMagicAuthority.VerifyEvidence(actor, request, catalog.RulesetId,
                        catalog.Fingerprint, signingKey, now);
                    Check(verified is not null, "signed magic evidence");
                    return SignedNativeMagicAuthority.Resolve(catalog, verified!) as T
                        ?? throw new InvalidOperationException("Unexpected magic response");
                }
                var magicEvidence = new NativeMagicEvidencePayload(
                    SignedNativeMagicAuthority.Purpose, actor, character, revision + 1, catalog.RulesetId,
                    catalog.Fingerprint, "access:" + level, "access", now, now + 120, Acquisition: magic);
                var access = ResolveMagic<NativeVerifiedSpellAccessResult>(magicEvidence);
                Check(access?.Status == "resolved", "verified magic access " + access?.Reason);
                var offers = access!.Opportunities.Where(o => o.GrantSourceId == grantSource).ToArray();
                if (level == 2)
                {
                    Check(offers.Length == 1, "one actual extra acquisition opportunity");
                    var missing = ResolveMagic<NativeVerifiedSpellAccessResult>(magicEvidence with
                    {
                        Acquisition = magic with { State = verifiedState with { AdditionalGrants = [] } }
                    });
                    Check(missing.Status == "resolved" &&
                        !missing.Opportunities.Any(o => o.GrantSourceId == grantSource),
                        "ordinary progression alone never authorizes receipt-bound opportunity");
                    var offer = offers[0];
                    var spell = access.ClassRepertoires!.Single().EligibleCandidates.First(s => s.Facts!.Level == 1).SpellId;
                    var command = new NativeSpellAcquisitionCommand("automatic-spell", magic.Revision,
                        offer.Id, track, NativeSpellAcquisitionOperation.Acquire, spell);
                    var acquired = ResolveMagic<NativeSpellAcquisitionResult>(magicEvidence with
                    {
                        EventId = command.EventId, Operation = "acquisition", AcquisitionCommand = command
                    });
                    Check(acquired?.Status == "resolved", "actual additional acquisition " + acquired?.Reason);
                    var spellReceipt = new CharacterSpellAcquisitionReceipt(command.EventId, magic.Revision, catalog.Fingerprint,
                        classId, occurrence, offer.Id, level, spell, GrantSourceId: offer.GrantSourceId,
                        GrantOccurrenceId: offer.GrantOccurrenceId);
                    var batch = NativeSpellAcquisitionPlanTranslator.Translate(saved, actor.ToString("D"), spellReceipt,
                        spells, accepted, JsonSerializer.SerializeToNode(acquired, Wire)!);
                    Check(batch?.SpellAcquisition?.Receipt == spellReceipt, "additional receipt translation");
                    spells.Add(CharacterSpellAcquisitionReceipt.Decode(spellReceipt.Encode()));
                    accepted.Add(spellReceipt.EventId);
                    savedInputs.Add(new(Guid.NewGuid(), CharacterRulesInputKinds.KnownSpell,
                        CharacterNativeMagicKeys.Learned(occurrence, spell), null, null, null,
                        DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch));
                }
                else
                    Check(offers.Length == 0, "no premature or consumed extra opportunities");
                if (level == 3)
                    Check(access.Entitlements.Count(e => e.AcquisitionOpportunity?.GrantSourceId == grantSource) == 1,
                        "extra entitlement restored after later advancement");
            }
            Console.WriteLine("PASS future automatic class signed acquisition, generic receipt translation, extra spell acquisition and later restoration");
        }
        finally { Directory.Delete(root, true); }
    }
}
