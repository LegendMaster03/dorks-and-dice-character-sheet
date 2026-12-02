using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.UnitTests;

public sealed class NativeSpellAcquisitionPlanTranslatorTests
{
    [Fact]
    public void PlanRequiresExactIdentityHistoryAndScopedDecisions()
    {
        var id = Guid.NewGuid();
        var owner = Guid.NewGuid().ToString("D");
        var occurrence = Guid.NewGuid();
        var fingerprint = new string('a', 64);
        var now = DateTimeOffset.UtcNow;
        var saved = new CharacterStateView(id, false, 10, new(0, 0), [], [], [],
            RulesInputs: [], MutationRevision: 7);
        var receipt = new CharacterSpellAcquisitionReceipt("learn", 7, fingerprint,
            "class.example", occurrence, "op", 1, "spell.light", GrantSourceId: "class.example");
        var plan = JsonNode.Parse("""
            {"status":"resolved","committed":false,"rulesetId":"first-party-001",
             "eventId":"learn","expectedRevision":7,
             "previous":{"acquired":[],"consumedOpportunityIds":[],"acceptedEventIds":["rest"],"openSpellAccess":false},
             "next":{"acquired":[{"acquisitionEventId":"learn","classId":"class.example","spellId":"spell.light","opportunityId":"op"}],
                "consumedOpportunityIds":["op"],"acceptedEventIds":["rest","learn"],"openSpellAccess":false},
             "previousDecisions":[],"nextDecisions":[{"spellId":"spell.light"}],
             "opportunity":{"id":"op","classId":"class.example","classLevel":1,"operation":0,"grantSourceId":"class.example"}}
            """)!;
        plan["ownerId"] = owner;
        plan["characterId"] = id.ToString("D");
        plan["fingerprint"] = fingerprint;
        plan["next"]!["acquired"]![0]!["occurrenceId"] = occurrence.ToString("D");
        plan["opportunity"]!["occurrenceId"] = occurrence.ToString("D");
        plan["nextDecisions"]![0]!["occurrenceId"] = occurrence.ToString("D");
        var batch = Assert.IsType<CharacterVerifiedIntegerBatch>(
            NativeSpellAcquisitionPlanTranslator.Translate(saved, owner, receipt, [], ["rest"], plan));
        Assert.Equal(receipt, batch.SpellAcquisition!.Receipt);
        plan["next"]!["methodGrants"] = new JsonArray(new JsonObject { ["sourceId"] = "feat.unapproved" });
        Assert.Null(NativeSpellAcquisitionPlanTranslator.Translate(saved, owner, receipt, [], ["rest"], plan));
        plan["next"]!.AsObject().Remove("methodGrants");
        var unmatched = saved with { RulesInputs = [
            new(Guid.NewGuid(), CharacterRulesInputKinds.KnownSpell,
                CharacterNativeMagicKeys.Learned(occurrence, "spell.light"), null, null,
                null, now, now)] };
        Assert.Null(NativeSpellAcquisitionPlanTranslator.Translate(unmatched, owner, receipt, [], ["rest"], plan));
        plan["previousDecisions"] = plan["nextDecisions"]!.DeepClone();
        Assert.Null(NativeSpellAcquisitionPlanTranslator.Translate(unmatched, owner, receipt, [], ["rest"], plan));
        plan["previousDecisions"] = new JsonArray();
        Assert.Null(NativeSpellAcquisitionPlanTranslator.Translate(unmatched with { RulesInputs = [
            new(Guid.NewGuid(), CharacterRulesInputKinds.Choice,
                CharacterNativeMagicKeys.Learned(occurrence, "spell.light"), null, null, "selected", now, now)] },
            owner, receipt, [], ["rest"], plan));
        Assert.Null(NativeSpellAcquisitionPlanTranslator.Translate(saved, Guid.NewGuid().ToString("D"),
            receipt, [], ["rest"], plan));
        Assert.Null(NativeSpellAcquisitionPlanTranslator.Translate(saved, owner, receipt, [], [], plan));
        Assert.Null(NativeSpellAcquisitionPlanTranslator.Translate(saved with { MutationRevision = 8 },
            owner, receipt, [], ["rest"], plan));
        plan["next"]!["acquired"]![0]!["spellId"] = "spell.darkness";
        Assert.Null(NativeSpellAcquisitionPlanTranslator.Translate(saved, owner, receipt, [], ["rest"], plan));
    }
}
