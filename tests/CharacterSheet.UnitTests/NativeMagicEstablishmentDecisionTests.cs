using System.Text.Json;
using CharacterSheet.Application.Characters;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.UnitTests;

public sealed class NativeMagicEstablishmentDecisionTests
{
    [Fact]
    public void InitialReceiptPreservesExactResolvedDecisionsAndOriginBinding()
    {
        var character = Guid.NewGuid();
        var occurrence = Guid.NewGuid();
        var fingerprint = new string('a', 64);
        var request = new CharacterEstablishmentRequest(Guid.NewGuid(), 7, 0, 2,
            "first-party-001", fingerprint);
        var decisions = new CharacterEarnedClassDecisions(request.RulesetId, request.ExpectedOriginRevision,
            [new("class-choice", JsonSerializer.SerializeToElement(new { value = "example" }))]);
        var receipt = new CharacterEarnedClassLevelReceipt(NativeMagicEstablishmentPlan.EventId(request.RequestId),
            request.ExpectedCharacterRevision, fingerprint, occurrence, "class.example", 1, decisions);
        var plan = new NativeMagicEstablishmentPlan(character, request.RequestId, receipt, null);
        var restored = NativeMagicEstablishmentPlan.Read(plan.Participant(), character, request);
        Assert.NotNull(restored);
        Assert.Equal(receipt.Encode(), restored!.EarnedLevel.Encode());
        Assert.Null(NativeMagicEstablishmentPlan.Read(plan.Participant(), Guid.NewGuid(), request));
        Assert.Null(NativeMagicEstablishmentPlan.Read(plan.Participant(), character,
            request with { ExpectedOriginRevision = 1 }));
        Assert.Null(NativeMagicEstablishmentPlan.Read(plan.Participant(), character,
            request with { ExpectedCharacterRevision = 8 }));
        Assert.NotNull(NativeMagicEstablishmentPlan.Read((plan with { EarnedLevel = receipt with { Decisions = null } })
            .Participant(), character, request));
    }
}
