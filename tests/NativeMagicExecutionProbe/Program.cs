using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;
using CharacterSheet.Domain.Characters;
using RulesCore.Content;
using RulesCore.Host;
using RulesCore.Mechanics;

// Actual integrated Core implementation and actual Sheet translators.
// Both a synthetic spell fixture and an actual published spell are exercised.
// The ordinary class and gameplay evidence remain synthetic: no production source promotion.
var published = args.Length == 2 && args[1] == "published";
var spellId = published ? "spell.cure-wounds" : "spell.false-life";
var definitionId = published ? "effect.cure-wounds.srd52.v1" : "effect.false-life.srd52.v1";
var page = published ? 121 : 129;
var root = Path.Combine(Path.GetTempPath(), "native-magic-execution-probe-" + Guid.NewGuid().ToString("N"));
try
{
    var package = Path.Combine(root, "first-party-001");
    var native = Path.Combine(package, "native");
    Directory.CreateDirectory(native);
    File.WriteAllText(Path.Combine(package, "manifest.json"), """
        {"id":"first-party-001","kind":"ruleset-package","schemaVersion":1,
         "nativeRoot":"native/","runtimeContentRoot":"native/","workingRoot":"working/"}
        """);
    File.WriteAllText(Path.Combine(native, "fixture.json"), """
        [
          {"id":"class.fixture","name":"Fixture","kind":"class",
           "definition":{"standardCastingContribution":"full",
             "spellcasting":{"ability":"charisma","knowledge":"known","repertoire":"explicit",
               "methods":["component"],"spellIds":["spell.false-life"]},
             "progression":[{"level":1,"proficiencyBonus":2,"featureGrants":[],
               "spellSlotsBySpellLevel":[2],"maximumSpellAccessLevel":1,
               "ordinaryCantripsKnown":0,"ordinarySpellsKnown":1,
               "spellAcquisition":{"acquireSpells":1}}]}},
          {"id":"spell.false-life","name":"Fixture False Life","kind":"spell","level":1,
           "source":{"release":"srd-5.2.1","pages":[129]},
           "components":{"v":true},"time":[{"number":1,"unit":"action"}]}
        ]
        """);
    if (published)
    {
        var path = Path.Combine(args[0], "first-party-001", "native", "spells", "srd-52-051-075.json");
        var spells = JsonNode.Parse(File.ReadAllText(path))!.AsArray();
        var real = spells.Single(x => x?["id"]?.GetValue<string>() == spellId)!;
        var fixturePath = Path.Combine(native, "fixture.json");
        var fixture = JsonNode.Parse(File.ReadAllText(fixturePath))!.AsArray();
        fixture[0]!["definition"]!["spellcasting"]!["spellIds"] = new JsonArray(JsonValue.Create(spellId));
        fixture[1] = real.DeepClone();
        File.WriteAllText(fixturePath, fixture.ToJsonString());
    }
    var catalog = NativeCatalogLoader.Load(NativeRulesetLayout.Resolve(root, "first-party-001"));
    var actor = Guid.NewGuid();
    var owner = actor.ToString("D");
    var characterId = Guid.NewGuid();
    var caster = characterId.ToString("D");
    var occurrenceId = Guid.NewGuid();
    var occurrence = occurrenceId.ToString("D");
    var key = RandomNumberGenerator.GetBytes(32);
    var wire = new JsonSerializerOptions(JsonSerializerDefaults.Web);
    var fingerprint = catalog.Fingerprint;
    var ruleset = catalog.RulesetId;
    const long now = 10000;
    var timestamp = DateTimeOffset.UtcNow;

    JsonNode Node(object value) => JsonSerializer.SerializeToNode(value, value.GetType(), wire)!;
    NativeMagicEvidencePayload Envelope(string eventId, string operation, long revision) =>
        new(SignedNativeMagicAuthority.Purpose, actor, characterId, revision, ruleset, fingerprint,
            eventId, operation, now, now + 120);
    NativeMagicPlanRequest Sign(NativeMagicEvidencePayload evidence)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(evidence, wire);
        return new(characterId, evidence.CharacterRevision, ruleset, fingerprint, evidence.EventId,
            evidence.Operation, new(Convert.ToBase64String(bytes), Convert.ToHexString(HMACSHA256.HashData(key, bytes))));
    }
    T Plan<T>(NativeMagicEvidencePayload evidence) where T : class
    {
        var request = Sign(evidence);
        Check(SignedNativeMagicAuthority.VerifyEvidence(Guid.NewGuid(), request, ruleset, fingerprint, key, now) is null, "wrong actor");
        Check(SignedNativeMagicAuthority.VerifyEvidence(actor, request with { CharacterRevision = evidence.CharacterRevision + 1 },
            ruleset, fingerprint, key, now) is null, "wrong revision");
        var verified = SignedNativeMagicAuthority.VerifyEvidence(actor, request, ruleset, fingerprint, key, now)
            ?? throw new InvalidOperationException("Signed evidence rejected: " + evidence.Operation);
        return SignedNativeMagicAuthority.Resolve(catalog, verified) as T
            ?? throw new InvalidOperationException("Wrong result type: " + evidence.Operation);
    }

    var character = new NativeCharacterRequest(ruleset, fingerprint,
        new Dictionary<string, int> {
            ["strength"] = 10, ["dexterity"] = 10, ["constitution"] = 10,
            ["intelligence"] = 10, ["wisdom"] = 10, ["charisma"] = 16
        }, [new("class.fixture", 1, occurrence)],
        CurrentResources: new Dictionary<string, int> { ["resource.spell-points"] = 4 });
    var current = new NativeSpellAcquisitionContext(owner, 7, character, new([], [], []), caster);
    var ordinaryState = new CharacterOrdinaryCastingState("spell-points", 4, 0);
    CharacterStateView saved = new(characterId, false, 8, new(0, 0), [], [], [],
        RulesInputs: [new(Guid.NewGuid(), CharacterRulesInputKinds.StringFact,
            CharacterOrdinaryCastingState.Key, null, null, ordinaryState.Encode(), timestamp, timestamp)],
        MutationRevision: 7);
    var access = Plan<NativeVerifiedSpellAccessResult>(Envelope("read", "access", 7) with { Acquisition = current });
    Check(access.Status == "resolved", "verified access: " + access.Reason);
    var opportunity = access.Opportunities.Single();
    var acquired = Plan<NativeSpellAcquisitionResult>(Envelope("learn", "acquisition", 7) with {
        Acquisition = current, AcquisitionCommand = new("learn", 7, opportunity.Id, occurrence,
            NativeSpellAcquisitionOperation.Acquire, spellId) });
    Check(acquired.Status == "resolved", "actual acquisition: " + acquired.Reason);
    var receipt = new CharacterSpellAcquisitionReceipt("learn", 7, fingerprint, "class.fixture",
        occurrenceId, opportunity.Id, 1, spellId, GrantSourceId: opportunity.GrantSourceId,
        GrantOccurrenceId: opportunity.GrantOccurrenceId);
    var acquisitionBatch = NativeSpellAcquisitionPlanTranslator.Translate(saved, owner, receipt, [], [], Node(acquired));
    Check(acquisitionBatch?.SpellAcquisition?.Receipt == receipt, "actual A result translation");
    saved = saved with { MutationRevision = 8, RulesInputs = saved.RulesInputs!.Append(
        new CharacterRulesInputStateView(Guid.NewGuid(), CharacterRulesInputKinds.Choice,
            CharacterNativeMagicKeys.Learned(occurrenceId, spellId), null, null,
            "selected", timestamp, timestamp)).ToArray() };
    current = current with { Revision = 8, State = acquired.Next!,
        Character = character with { LearnedSpellSelections = acquired.NextDecisions } };
    var grant = Plan<NativeVerifiedSpellAccessResult>(Envelope("read-next", "access", 8) with
        { Acquisition = current }).Entitlements.Single().Grant!;
    var identity = new NativeCastingIdentity(caster, "cast", ruleset, fingerprint, grant.GrantId,
        occurrence, spellId, "base", NativeCastingMethod.Component, 1, 0, caster, null,
        NativeCastingPaymentRoute.Ordinary);
    var sheetIdentity = Node(identity).Deserialize<CharacterMagicCastIdentity>(wire)!;
    var ordinary = NativeCharacterOrdinaryCasting.Project(catalog, current.Character,
        NativeOrdinaryCastingProfile.SpellPoints, 0).Ordinary!;
    NativeCastingEvidence CastingEvidence(NativeCastingRequest request, NativeCastingEvent? prior = null) =>
        new(request, request.ExpectedRevision, grant,
            new(Action: NativeCastingGate.Allowed, ConditionsAndOtherRequirements: NativeCastingGate.Allowed,
                Target: NativeCastingGate.Allowed, TierAndPaymentRoute: NativeCastingGate.Allowed,
                VocalCapability: NativeCastingGate.Allowed, GestureCapability: NativeCastingGate.Allowed, Completion: NativeCastingGate.Allowed,
                EffectHandoff: NativeCastingGate.Allowed),
            prior, "action", "payment", ordinary,
            ActionBudget: new("action", caster, "cast", null, request.ExpectedRevision, "action", 1),
            Physical: published ? new(GestureManipulatorId: "hand") : null, ConditionIds: []);
    var initiate = new NativeCastingRequest(identity, 8, NativeCastingPhase.Initiate);
    var begun = Plan<NativeLocalMagicCastPlan>(Envelope("cast", "casting", 8) with
        { Acquisition = current, Casting = CastingEvidence(initiate), ReviewedDefinitionId = definitionId });
    Check(begun.Status == "resolved" && begun.Casting is not null, "actual initiation: " + begun.Reason);
    Check(begun.RollPreview is { DiceCount: 2 } roll && roll.Faces == (published ? 8 : 4) &&
        roll.TemporaryHitPoints == !published, "actual Core roll requirements");
    var start = NativeCastingTransitionTranslator.Translate(saved, fingerprint,
        new(sheetIdentity, 8, 1, null), Node(begun.Casting!));
    Check(start.Batch?.MagicCast is not null && start.Batch.OrdinaryCasting is null, "actual B initiation translation");
    var prior = start.Batch!.MagicCast!.Next.Event;
    var complete = new NativeCastingRequest(identity, 9, NativeCastingPhase.Complete);
    current = current with { Revision = 9 };
    saved = saved with { MutationRevision = 9 };
    var target = new NativeMagicTarget(caster, published ? NativeMagicTargetKind.Creature : NativeMagicTargetKind.Self,
        new(caster, 9, 20, 8, null, false, false, []),
        false, null, [], null, null, null, NativeMagicResistance.None,
        new Dictionary<string, IReadOnlyList<int>> { [published ? "heal" : "temporary-hp"] = [2, 3] });
    var effect = new NativeLocalMagicEffectEvidence(definitionId, 5, 13, target);
    var resolved = Plan<NativeLocalMagicCastPlan>(Envelope("cast", "casting", 9) with
        { Acquisition = current, Casting = CastingEvidence(complete, begun.Casting!.NextEvent), Effect = effect,
        ReviewedDefinitionId = effect.DefinitionId });
    Check(resolved.Status == "resolved" && resolved.Casting is not null && resolved.Effect is not null,
        "actual staged completion: " + resolved.Reason);
    var context = Node(resolved.Casting!.Context!).Deserialize<CharacterMagicCastContext>(wire)!;
    var outcome = NativeLocalMagicEffectTranslator.Translate(saved, context, effect.DefinitionId,
        "srd-5.2.1", page, Node(resolved.Effect!), Node(target.Health!));
    Check(outcome is not null, "actual C effect translation");
    var completed = NativeCastingTransitionTranslator.Translate(saved, fingerprint,
        new(sheetIdentity, 9, 2, prior), Node(resolved.Casting!), outcome);
    Check(completed.Batch?.OrdinaryCasting?.Next.Points == 2 &&
        (published ? completed.Batch.Mutations.Single().Amount == 16 :
            completed.Batch.HealthInputs?.Count == 2) && completed.Batch.MagicCast is not null,
        "actual B/C atomic batch: " + completed.Reason);
    Check(NativeCastingTransitionTranslator.Translate(saved, fingerprint,
        new(sheetIdentity, 9, 2, prior), Node(resolved.Casting!), null).Batch is null,
        "payment without outcome rejected");

    // Real D command digest and snapshot translation, not a fabricated wire result.
    var scope = new NativeMagicLifecycleSnapshot(ruleset, fingerprint, caster, 0, 10, [], [], []);
    var lifecycle = new NativeMagicLifecycleEvent("clock-event", 0, NativeMagicLifecycleEventKind.AdvanceTime,
        20, caster, "verified-clock", EvidenceId: "actual-clock-event");
    var lifecycleResult = Plan<NativeMagicLifecycleResult>(Envelope("clock-event", "lifecycle", 9) with {
        Lifecycle = scope, LifecycleCommand = lifecycle });
    Check(lifecycleResult.Status == "resolved", "actual D lifecycle: " + lifecycleResult.Reason);
    var scopeView = Node(scope).Deserialize<CharacterMagicLifecycleState>(wire)!;
    var commandView = Node(lifecycle).Deserialize<VerifiedMagicLifecycleCommand>(wire)!;
    var lifecycleBatch = NativeMagicLifecyclePlanTranslator.Translate(saved, fingerprint, null, scopeView,
        [new(commandView, Node(lifecycleResult))]);
    Check(lifecycleBatch.Batch?.MagicLifecycle?.Next.Tick == 20, "actual D digest/translation: " + lifecycleBatch.Reason);
    Console.WriteLine("PASS: exact signed A acquisition/access, staged B/C payment and " +
        (published ? "published Cure Wounds" : "fixture temporary HP") +
        ", D scope transition; Sheet translators consume actual Core output.");
}
finally { Directory.Delete(root, recursive: true); }

static void Check(bool condition, string message)
{
    if (!condition) throw new InvalidOperationException(message);
}
