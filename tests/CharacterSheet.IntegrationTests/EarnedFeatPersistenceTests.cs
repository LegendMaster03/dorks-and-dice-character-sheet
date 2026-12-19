using CharacterSheet.Domain.Characters;
using CharacterSheet.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CharacterSheet.IntegrationTests;

public sealed class EarnedFeatPersistenceTests
{
    [Fact]
    public async Task CommitReloadRejectsDuplicateOpportunityAndManualRemoval()
    {
        await using var db = await PostgresTestDatabase.CreateAsync();
        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        CharacterEarnedFeatReceipt receipt;
        await using (var context = new CharacterSheetDbContext(db.CreateOptions()))
        {
            await context.Database.MigrateAsync();
            await new PostgresCharacterSheetStore(context).GetOrCreateAsync(id);
            var store = new PostgresCharacterStateStore(context);
            var root = await store.GetAsync(id);
            Assert.NotNull(root);
            receipt = new("feat-event-4", id, Guid.NewGuid(), root.MutationRevision, new string('a', 64),
                "feat.ability-score-improvement", "general-feat:character-level:4",
                CharacterEarnedFeatReceipt.GeneralSource, "strength,strength");
            Assert.NotNull(await store.CommitVerifiedIntegerBatchAsync(id, Batch(receipt), now));
        }
        await using (var context = new CharacterSheetDbContext(db.CreateOptions()))
        {
            var store = new PostgresCharacterStateStore(context);
            var root = await store.GetAsync(id);
            Assert.NotNull(root);
            Assert.Equal(receipt, Assert.Single(await store.GetEarnedFeatReceiptsAsync(id)));
            var occurrence = Assert.Single(root.AdvancementEntries, e => e.Kind == CharacterAdvancementKind.Feat);
            Assert.Equal(receipt.AdvancementEntryId, occurrence.Id);
            Assert.Equal(receipt.FeatId, occurrence.RuleConceptKey);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                store.CommitVerifiedIntegerBatchAsync(id, Batch(receipt), now.AddMinutes(1)));
            var duplicate = receipt with { EventId = "different-event", ExpectedRevision = root.MutationRevision,
                AdvancementEntryId = Guid.NewGuid() };
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                store.CommitVerifiedIntegerBatchAsync(id, Batch(duplicate), now.AddMinutes(2)));
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                new PostgresCharacterBuildStore(context).RemoveFeatOccurrenceAsync(id, occurrence.Id, now.AddMinutes(3)));
            Assert.Equal(receipt, Assert.Single(await store.GetEarnedFeatReceiptsAsync(id)));
        }
    }

    private static CharacterVerifiedIntegerBatch Batch(CharacterEarnedFeatReceipt receipt) =>
        new(receipt.ExpectedRevision, [receipt.EventId], [], ExpectedOriginRevision: 0, EarnedFeat: receipt);
}
