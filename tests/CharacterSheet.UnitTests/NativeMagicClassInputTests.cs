using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.UnitTests;

public sealed class NativeMagicClassInputTests
{
    [Fact]
    public void VerifiedMethodSourcesReplayOnlyFromAcceptedMatchingEarnedReceipts()
    {
        var character = Guid.NewGuid();
        var occurrence = Guid.NewGuid();
        var fingerprint = new string('a', 64);
        var state = new CharacterStateView(character, false, 8, new(0, 0), [], [], [],
            RulesInputs: [], MutationRevision: 7);
        var input = new NativeMagicClassInput(JsonSerializer.SerializeToNode(new {
            rulesetId = "first-party-001", fingerprint,
            advancements = new[] { new { classId = "class.example", occurrenceId = occurrence.ToString("D"), level = 2 } }
        })!.AsObject(), null, null);
        var grant = new {
            sourceId = "feature.example", grantOccurrenceId = occurrence.ToString("D") + ":feature:1",
            targetClassId = "class.example", targetOccurrenceId = occurrence.ToString("D"), grantedAtClassLevel = 1
        };
        CharacterEarnedClassLevelReceipt Receipt(object outcome) => new("earned", 3,
            new string('b', 64), occurrence, "class.example", 1,
            new("first-party-001", 1, [new("casting-method-grant", JsonSerializer.SerializeToElement(outcome))]));
        var receipt = Receipt(grant);
        JsonObject? Replay(params CharacterEarnedClassLevelReceipt[] receipts) =>
            input.VerifiedSpellState(state, [], ["earned"], false, receipts);
        var replay = Assert.IsType<JsonObject>(Replay(receipt));
        var method = Assert.Single(replay["methodGrants"]!.AsArray());
        Assert.Equal(grant.sourceId, method!["sourceId"]!.GetValue<string>());
        Assert.Equal(grant.grantOccurrenceId, method["grantOccurrenceId"]!.GetValue<string>());
        Assert.Null(method["methods"]);
        Assert.Empty(Replay()!["methodGrants"]!.AsArray());
        Assert.Null(Replay(receipt with { EventId = "unaccepted" }));
        Assert.Null(Replay(receipt with { ExpectedRevision = 7 }));
        Assert.Null(Replay(receipt with { ClassLevel = 2 }));
        Assert.Null(Replay(receipt with { OccurrenceId = Guid.NewGuid() }));
        Assert.Null(Replay(receipt, receipt));
        Assert.Null(Replay(Receipt(new { grant.sourceId, grant.grantOccurrenceId,
            grant.targetClassId, grant.targetOccurrenceId, grantedAtClassLevel = 3 })));
        Assert.Null(Replay(Receipt(new { grant.sourceId, grant.grantOccurrenceId,
            grant.targetClassId, grant.targetOccurrenceId, grant.grantedAtClassLevel, methods = new[] { 0 } })));
        var before = Replay()!;
        var after = input.WithProspectiveMethodGrants(before, receipt.Decisions!, receipt.ClassId, occurrence, 1);
        Assert.NotNull(after);
        Assert.Single(after!["methodGrants"]!.AsArray());
        Assert.Empty(before["methodGrants"]!.AsArray());
        Assert.Null(input.WithProspectiveMethodGrants(after, receipt.Decisions!, receipt.ClassId, occurrence, 1));
        Assert.Null(input.WithProspectiveMethodGrants(before, receipt.Decisions!, receipt.ClassId, occurrence, 2));
    }
}
