using CharacterSheet.Domain.Characters;

namespace CharacterSheet.UnitTests;

public sealed class CharacterEarnedFeatReceiptTests
{
    [Fact]
    public void RoundTripsTheChoiceWithoutConflatingRepeatableOccurrences()
    {
        var first = Receipt();
        var second = first with { EventId = "evt-8", ExpectedRevision = 7, AdvancementEntryId = Guid.NewGuid(),
            OpportunityId = "general-feat:character-level:8", AbilityAllocation = "dexterity,strength" };
        Assert.Equal(first, CharacterEarnedFeatReceipt.Decode(first.Encode()));
        Assert.Equal(second, CharacterEarnedFeatReceipt.Decode(second.Encode()));
        Assert.Equal(first.FeatId, second.FeatId);
        Assert.NotEqual(first.AdvancementEntryId, second.AdvancementEntryId);
    }

    [Fact]
    public void RoundTripsSkilledTrainingAllocationsAsSeparateReceiptData()
    {
        var receipt = Receipt() with { FeatId = "feat.skilled", AbilityAllocation = null,
            TrainingAllocation = "skill.spot,competency.cooking,competency.brewing" };
        Assert.Equal(receipt, CharacterEarnedFeatReceipt.Decode(receipt.Encode()));
        Assert.Throws<InvalidOperationException>(() => (receipt with { TrainingAllocation = new string('x', 483) }).Encode());
    }

    [Fact]
    public void RejectsAnUnscopedOrMalformedReceipt()
    {
        var valid = Receipt();
        Assert.Throws<InvalidOperationException>(() => (valid with { CharacterId = Guid.Empty }).Encode());
        Assert.Throws<InvalidOperationException>(() => (valid with { SourceOccurrenceId = "class.warlock" }).Encode());
        Assert.Throws<InvalidOperationException>(() => (valid with { OpportunityId = "general-feat:character-level:04" }).Encode());
        Assert.Throws<InvalidOperationException>(() => (valid with { OpportunityId = "manual" }).Encode());
        Assert.Throws<InvalidOperationException>(() => CharacterEarnedFeatReceipt.Decode("{}"));
    }

    private static CharacterEarnedFeatReceipt Receipt() => new("evt-4", Guid.NewGuid(), Guid.NewGuid(), 3,
        new string('a', 64), "feat.ability-score-improvement", "general-feat:character-level:4",
        CharacterEarnedFeatReceipt.GeneralSource, "strength,strength");
}
