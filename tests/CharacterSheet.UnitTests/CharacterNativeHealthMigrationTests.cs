using CharacterSheet.Domain.Characters;

namespace CharacterSheet.UnitTests;

public sealed class CharacterNativeHealthMigrationTests
{
    [Fact]
    public void AggregateRequiresExplicitConservingAllocationForMixedPools()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        CharacterHealthPoolEntitlement[] pools = [new(first, "class.warlock", 8, 3),
            new(second, "class.other", 10, 2)];
        CharacterHealthStoredInput[] saved = [new(CharacterNativeHealthKeys.LegacyAggregate, new(2))];
        Assert.Equal("allocation-required", CharacterNativeHealthMigration.PlanDice(saved, pools).Status);
        Assert.Equal("unresolved", CharacterNativeHealthMigration.PlanDice(saved, pools,
            [new(first, 3), new(second, 2)]).Status);
        var result = CharacterNativeHealthMigration.PlanDice(saved, pools, [new(first, 0), new(second, 2)]);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(3, result.Changes.Count);
        Assert.Null(result.Changes[0].Next);
        Assert.Equal(0, result.Changes.Single(x => x.Key == CharacterNativeHealthKeys.HitDie(first)).Next!.IntegerValue);
        Assert.Equal("unresolved", CharacterNativeHealthMigration.PlanDice([], pools).Status);
    }

    [Fact]
    public void ClassKeyedDiceMapToExactOccurrencesAndDoNotReinitialize()
    {
        var id = Guid.NewGuid();
        CharacterHealthPoolEntitlement[] pools = [new(id, "class.warlock", 8, 5)];
        var result = CharacterNativeHealthMigration.PlanDice([new("resource.hit-die.class.warlock", new(1))], pools);
        Assert.Equal("resolved", result.Status);
        Assert.Equal(1, result.Changes.Single(x => x.Key == CharacterNativeHealthKeys.HitDie(id)).Next!.IntegerValue);
        Assert.Equal("already-migrated", CharacterNativeHealthMigration.PlanDice(
            [new(CharacterNativeHealthKeys.HitDie(id), new(1))], pools).Status);
        Assert.Equal("unresolved", CharacterNativeHealthMigration.PlanDice(
            [new(CharacterNativeHealthKeys.HitDie(id), new(1)), new(CharacterNativeHealthKeys.LegacyAggregate, new(1))], pools).Status);
    }

    [Fact]
    public void PositiveTemporaryHitPointsRequireExactSourceAndPreserveAmount()
    {
        CharacterHealthStoredInput[] saved = [new(CharacterNativeHealthKeys.LegacyTemporary, new(7))];
        Assert.Equal("unresolved", CharacterNativeHealthMigration.PlanTemporary(saved, null).Status);
        var result = CharacterNativeHealthMigration.PlanTemporary(saved, "grant");
        Assert.Equal("resolved", result.Status);
        Assert.Equal(7, result.Changes.Single(x => x.Key == CharacterNativeHealthKeys.TemporaryHitPoints).Next!.IntegerValue);
        Assert.Equal("grant", result.Changes.Single(x => x.Key == CharacterNativeHealthKeys.TemporaryGrant).Next!.TextValue);
    }
}
