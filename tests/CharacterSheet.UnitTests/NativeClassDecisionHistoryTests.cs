using System.Text.Json;
using CharacterSheet.Application.Characters;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.UnitTests;

public sealed class NativeClassDecisionHistoryTests
{
    [Fact]
    public void ReadsOnlyCompleteAcceptedHistoryForExactOccurrence()
    {
        var id = Guid.NewGuid();
        var fingerprint = new string('a', 64);
        var context = new NativeClassDecisionContext(Guid.NewGuid(), 7, 3, "first-party-001",
            fingerprint, "class.example", id, id, 3, JsonSerializer.SerializeToElement(new { }),
            new Dictionary<string, string>());
        CharacterEarnedClassLevelReceipt Row(int level) => new("earned:" + level, level,
            fingerprint, id, "class.example", level, new("first-party-001", 1,
                [new("choice", JsonSerializer.SerializeToElement(new { level }))]));
        var first = Row(1);
        var second = Row(2);
        var accepted = new[] { first.EventId, second.EventId };
        IReadOnlyList<NativeClassDecisionHistory>? Read(params CharacterEarnedClassLevelReceipt[] rows) =>
            NativeClassDecisionHistoryReader.Read(context, rows, accepted);
        Assert.Equal(new[] { 1, 2 }, Read(second, first)!.Select(r => r.ClassLevel));
        Assert.Null(Read(first));
        Assert.Null(Read(first, first));
        Assert.Null(Read(first, second with { EventId = "not-accepted" }));
        Assert.Null(Read(first, second with { ExpectedRevision = 7 }));
        Assert.Null(Read(first, second with { OccurrenceId = Guid.NewGuid() }));
        Assert.Null(Read(first, second with { Decisions = null }));
        Assert.Null(Read(first, second with { ClassId = "class.other" }));
        Assert.Null(Read(first, second with { Decisions = second.Decisions! with { ExpectedOriginRevision = 4 } }));
        Assert.NotNull(NativeClassDecisionHistoryReader.Read(context with { TargetLevel = 2, Operation = "project" },
            [first, second], accepted));
        Assert.Null(NativeClassDecisionHistoryReader.Read(context with { TargetLevel = 3, Operation = "project" },
            [first, second], accepted));
    }
}
