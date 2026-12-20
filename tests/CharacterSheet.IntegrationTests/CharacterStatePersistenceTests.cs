using System.Text.Json;
using CharacterSheet.Application.Characters;
using CharacterSheet.Application.Lifecycle;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Domain.Characters;
using CharacterSheet.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace CharacterSheet.IntegrationTests;

public sealed class CharacterStatePersistenceTests
{
    [Fact]
    public async Task RoutineStatePersistsAcrossDbContextRecreationAndDuplicateItemsRemainDistinct()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var options = database.CreateOptions();
        var characterId = Guid.NewGuid();
        Guid firstItemId;
        Guid secondItemId;
        Guid noteId;

        await using (var firstContext = new CharacterSheetDbContext(options))
        {
            await firstContext.Database.MigrateAsync();
            await new PostgresCharacterSheetStore(firstContext).GetOrCreateAsync(characterId);
            var stateStore = new PostgresCharacterStateStore(firstContext);

            await stateStore.SetCurrentHitPointsAsync(
                characterId,
                -2,
                DateTimeOffset.UtcNow.AddMilliseconds(500));
            await stateStore.SetDeathSavesAsync(
                characterId,
                2,
                1,
                DateTimeOffset.UtcNow.AddMilliseconds(750));
            await stateStore.AddInventoryItemOccurrenceAsync(
                characterId,
                "  ITEM:TORCH  ",
                DateTimeOffset.UtcNow);
            await stateStore.AddInventoryItemOccurrenceAsync(
                characterId,
                "item:torch",
                DateTimeOffset.UtcNow.AddSeconds(1));
            await stateStore.AddNoteAsync(
                characterId,
                "Initial note",
                DateTimeOffset.UtcNow.AddSeconds(2));

            var state = await stateStore.GetAsync(characterId);
            Assert.NotNull(state);
            Assert.Equal(-2, state.CurrentHitPoints);
            Assert.Equal(2, state.DeathSaveSuccesses);
            Assert.Equal(1, state.DeathSaveFailures);
            var items = state.InventoryItemOccurrences.ToArray();
            Assert.Equal(2, items.Length);
            Assert.All(items, value => Assert.Equal("item:torch", value.RuleConceptKey));
            firstItemId = items[0].Id;
            secondItemId = items[1].Id;
            Assert.NotEqual(firstItemId, secondItemId);
            await stateStore.UpdateInventoryItemOccurrenceAsync(
                characterId,
                secondItemId,
                quantity: 4,
                isCarried: true,
                isEquipped: true,
                isAttuned: true,
                containerOccurrenceId: firstItemId,
                DateTimeOffset.UtcNow.AddSeconds(3));
            noteId = Assert.Single(state.Notes).Id;
        }

        await using (var secondContext = new CharacterSheetDbContext(options))
        {
            var stateStore = new PostgresCharacterStateStore(secondContext);
            var state = await stateStore.GetAsync(characterId);
            Assert.NotNull(state);
            Assert.Equal(2, state.DeathSaveSuccesses);
            Assert.Equal(1, state.DeathSaveFailures);
            Assert.Equal(2, state.InventoryItemOccurrences.Count);
            var equipped = Assert.Single(
                state.InventoryItemOccurrences,
                value => value.Id == secondItemId);
            Assert.Equal(4, equipped.Quantity);
            Assert.True(equipped.IsCarried);
            Assert.True(equipped.IsEquipped);
            Assert.True(equipped.IsAttuned);
            Assert.Equal(firstItemId, equipped.ContainerOccurrenceId);
            Assert.Equal("Initial note", Assert.Single(state.Notes).Content);

            await stateStore.RemoveInventoryItemOccurrenceAsync(
                characterId,
                firstItemId,
                DateTimeOffset.UtcNow.AddMinutes(1));
            await stateStore.UpdateNoteAsync(
                characterId,
                noteId,
                "Updated note",
                DateTimeOffset.UtcNow.AddMinutes(2));
        }

        await using (var thirdContext = new CharacterSheetDbContext(options))
        {
            var state = await new PostgresCharacterStateStore(thirdContext).GetAsync(characterId);
            Assert.NotNull(state);
            Assert.Equal(-2, state.CurrentHitPoints);
            Assert.Equal(2, state.DeathSaveSuccesses);
            Assert.Equal(1, state.DeathSaveFailures);
            var item = Assert.Single(state.InventoryItemOccurrences);
            Assert.Equal(secondItemId, item.Id);
            Assert.Equal(4, item.Quantity);
            Assert.True(item.IsEquipped);
            Assert.True(item.IsAttuned);
            Assert.Null(item.ContainerOccurrenceId);
            var note = Assert.Single(state.Notes);
            Assert.Equal(noteId, note.Id);
            Assert.Equal("Updated note", note.Content);
        }
    }

    [Fact]
    public async Task AdvancementProgressPersistsWithoutAssumingXpSemantics()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var options = database.CreateOptions();
        var characterId = Guid.NewGuid();

        await using (var firstContext = new CharacterSheetDbContext(options))
        {
            await firstContext.Database.MigrateAsync();
            await new PostgresCharacterSheetStore(firstContext).GetOrCreateAsync(characterId);
            await new PostgresCharacterStateStore(firstContext).SetAdvancementProgressAsync(
                characterId,
                1450,
                DateTimeOffset.UtcNow);
        }

        await using (var secondContext = new CharacterSheetDbContext(options))
        {
            var store = new PostgresCharacterStateStore(secondContext);
            var state = await store.GetAsync(characterId);
            Assert.NotNull(state);
            Assert.Equal(1450, state.AdvancementProgress);

            await store.SetAdvancementProgressAsync(
                characterId,
                null,
                DateTimeOffset.UtcNow.AddMinutes(1));
        }

        await using (var thirdContext = new CharacterSheetDbContext(options))
        {
            var state = await new PostgresCharacterStateStore(thirdContext).GetAsync(characterId);
            Assert.NotNull(state);
            Assert.Null(state.AdvancementProgress);
        }
    }

    [Fact]
    public async Task CurrencyBalancesPersistWithoutApplyingConversionRules()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var options = database.CreateOptions();
        var characterId = Guid.NewGuid();

        await using (var firstContext = new CharacterSheetDbContext(options))
        {
            await firstContext.Database.MigrateAsync();
            await new PostgresCharacterSheetStore(firstContext).GetOrCreateAsync(characterId);
            var stateStore = new PostgresCharacterStateStore(firstContext);
            await stateStore.SetCurrencyBalanceAsync(
                characterId,
                "GP",
                125,
                DateTimeOffset.UtcNow);
            await stateStore.SetCurrencyBalanceAsync(
                characterId,
                "third-party-scrip",
                -4,
                DateTimeOffset.UtcNow.AddSeconds(1));
        }

        await using (var secondContext = new CharacterSheetDbContext(options))
        {
            var stateStore = new PostgresCharacterStateStore(secondContext);
            var state = await stateStore.GetAsync(characterId);
            Assert.NotNull(state);
            Assert.Equal(2, state.CurrencyBalances.Count);
            Assert.Contains(state.CurrencyBalances, value =>
                value.CurrencyKey == "gp" && value.Amount == 125);
            Assert.Contains(state.CurrencyBalances, value =>
                value.CurrencyKey == "third-party-scrip" && value.Amount == -4);

            await stateStore.RemoveCurrencyBalanceAsync(
                characterId,
                "gp",
                DateTimeOffset.UtcNow.AddMinutes(1));
        }

        await using (var thirdContext = new CharacterSheetDbContext(options))
        {
            var state = await new PostgresCharacterStateStore(thirdContext).GetAsync(characterId);
            Assert.NotNull(state);
            var remaining = Assert.Single(state.CurrencyBalances);
            Assert.Equal("third-party-scrip", remaining.CurrencyKey);
            Assert.Equal(-4, remaining.Amount);
        }
    }

    [Fact]
    public async Task CharacterProfilePersistsAndCascadesWithCharacterRoot()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var options = database.CreateOptions();
        var characterId = Guid.NewGuid();

        await using (var firstContext = new CharacterSheetDbContext(options))
        {
            await firstContext.Database.MigrateAsync();
            await new PostgresCharacterSheetStore(firstContext).GetOrCreateAsync(characterId);
            await new PostgresCharacterStateStore(firstContext).SetProfileAsync(
                characterId,
                "Chaotic good",
                "The Traveler",
                "34",
                "5 ft. 11 in.",
                "180 lb.",
                "Scar over the left eyebrow.",
                "Curious",
                "Freedom",
                "Old adventuring company",
                "Impatient",
                "A long-form history.",
                "The Cartographers Guild",
                "Silver compass rose",
                DateTimeOffset.UtcNow);
        }

        await using (var secondContext = new CharacterSheetDbContext(options))
        {
            var state = await new PostgresCharacterStateStore(secondContext).GetAsync(characterId);
            Assert.NotNull(state?.Profile);
            Assert.Equal("Chaotic good", state.Profile.Alignment);
            Assert.Equal("The Traveler", state.Profile.Deity);
            Assert.Equal("A long-form history.", state.Profile.Backstory);

            await secondContext.CharacterSheets
                .Where(value => value.CharacterId == characterId)
                .ExecuteDeleteAsync();
        }

        await using (var thirdContext = new CharacterSheetDbContext(options))
        {
            Assert.Equal(0, await thirdContext.CharacterProfiles.CountAsync());
        }
    }

    [Fact]
    public async Task RulesInputsAndHitPointGainsPersistAcrossDbContextRecreation()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var options = database.CreateOptions();
        var characterId = Guid.NewGuid();
        Guid classId;

        await using (var firstContext = new CharacterSheetDbContext(options))
        {
            await firstContext.Database.MigrateAsync();
            await new PostgresCharacterSheetStore(firstContext).GetOrCreateAsync(characterId);

            var buildStore = new PostgresCharacterBuildStore(firstContext);
            var build = await buildStore.SetStartingClassAsync(
                characterId,
                "class:fighter",
                DateTimeOffset.UtcNow);
            Assert.NotNull(build);
            classId = Assert.Single(build.AdvancementEntries).Id;
            await buildStore.SetAdvancementLevelAsync(
                characterId,
                classId,
                2,
                DateTimeOffset.UtcNow.AddSeconds(1));

            var stateStore = new PostgresCharacterStateStore(firstContext);
            await stateStore.SetRulesInputAsync(
                characterId,
                CharacterRulesInputKind.Choice,
                "spellcasting.resource-system",
                null,
                null,
                "spell-points",
                DateTimeOffset.UtcNow.AddSeconds(2));
            await stateStore.SetRulesInputAsync(
                characterId,
                CharacterRulesInputKind.Resource,
                "resource.spell-points",
                11,
                null,
                null,
                DateTimeOffset.UtcNow.AddSeconds(3));
            await Assert.ThrowsAsync<InvalidOperationException>(() => stateStore.SetRulesInputAsync(
                characterId, CharacterRulesInputKind.KnownSpell, "spell.magic-missile",
                null, null, null, DateTimeOffset.UtcNow.AddSeconds(4)));
            await stateStore.SetHitPointGainAsync(
                characterId,
                classId,
                1,
                10,
                DateTimeOffset.UtcNow.AddSeconds(5));
            await stateStore.SetHitPointGainAsync(
                characterId,
                classId,
                2,
                7,
                DateTimeOffset.UtcNow.AddSeconds(6));
        }

        await using (var secondContext = new CharacterSheetDbContext(options))
        {
            var state = await new PostgresCharacterStateStore(secondContext).GetAsync(characterId);
            Assert.NotNull(state);
            Assert.Equal(2, state.RulesInputs.Count);
            Assert.Contains(
                state.RulesInputs,
                value => value.Kind == CharacterRulesInputKind.Choice
                    && value.Key == "spellcasting.resource-system"
                    && value.TextValue == "spell-points");
            Assert.Contains(
                state.RulesInputs,
                value => value.Kind == CharacterRulesInputKind.Resource
                    && value.Key == "resource.spell-points"
                    && value.IntegerValue == 11);
            Assert.DoesNotContain(state.RulesInputs, value => value.Kind == CharacterRulesInputKind.KnownSpell);
            Assert.Collection(
                state.HitPointGains.OrderBy(value => value.ClassLevel),
                value =>
                {
                    Assert.Equal(classId, value.AdvancementOccurrenceId);
                    Assert.Equal(1, value.ClassLevel);
                    Assert.Equal(10, value.HitDieValue);
                },
                value =>
                {
                    Assert.Equal(classId, value.AdvancementOccurrenceId);
                    Assert.Equal(2, value.ClassLevel);
                    Assert.Equal(7, value.HitDieValue);
                });

            await new PostgresCharacterBuildStore(secondContext).SetAdvancementLevelAsync(
                characterId,
                classId,
                1,
                DateTimeOffset.UtcNow.AddMinutes(1));
        }

        await using (var thirdContext = new CharacterSheetDbContext(options))
        {
            var state = await new PostgresCharacterStateStore(thirdContext).GetAsync(characterId);
            Assert.NotNull(state);
            var remainingGain = Assert.Single(state.HitPointGains);
            Assert.Equal(classId, remainingGain.AdvancementOccurrenceId);
            Assert.Equal(1, remainingGain.ClassLevel);
            Assert.Equal(10, remainingGain.HitDieValue);
        }
    }

    [Fact]
    public async Task RoutineStateForeignKeysRequireAnExistingCharacterRoot()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var options = database.CreateOptions();

        await using var db = new CharacterSheetDbContext(options);
        await db.Database.MigrateAsync();
        var missingCharacterId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;

        await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO character_inventory_item_occurrences
                ("Id", "CharacterId", "RuleConceptKey", "CreatedAt")
            VALUES
                ({Guid.NewGuid()}, {missingCharacterId}, {"item:torch"}, {now});
            """));

        await Assert.ThrowsAsync<PostgresException>(() => db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO character_notes
                ("Id", "CharacterId", "Content", "CreatedAt", "UpdatedAt")
            VALUES
                ({Guid.NewGuid()}, {missingCharacterId}, {"orphan"}, {now}, {now});
            """));
    }

    [Fact]
    public async Task NativeResourceConditionalUpdateRejectsSecondConcurrentSpend()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var options = database.CreateOptions();
        var characterId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        await using (var setup = new CharacterSheetDbContext(options))
        {
            await setup.Database.MigrateAsync();
            await new PostgresCharacterSheetStore(setup).GetOrCreateAsync(characterId);
            await new PostgresCharacterStateStore(setup).SetRulesInputAsync(
                characterId, CharacterRulesInputKind.Resource,
                "resource.pact-magic", 2, null, null, now);
        }

        var update = new CharacterIntegerStateMutation(
            CharacterIntegerStateMutationTarget.Resource,
            CharacterIntegerStateMutationOperation.Set, 1,
            "resource.pact-magic", ExpectedValue: 2);
        async Task<bool> SpendAsync()
        {
            await using var context = new CharacterSheetDbContext(options);
            try
            {
                var state = await new PostgresCharacterStateStore(context)
                    .ApplyIntegerStateMutationsAsync(characterId,
                        [update], now.AddSeconds(1));
                Assert.Equal(1, Assert.Single(state!.RulesInputs, input =>
                    input.Kind == CharacterRulesInputKind.Resource &&
                    input.Key == "resource.pact-magic").IntegerValue);
                return true;
            }
            catch (InvalidOperationException exception) when (
                exception.Message.Contains("changed since", StringComparison.Ordinal))
            {
                return false;
            }
        }
        var results = await Task.WhenAll(SpendAsync(), SpendAsync());
        Assert.Equal(1, results.Count(value => value));
        Assert.Equal(1, results.Count(value => !value));

        await using var verify = new CharacterSheetDbContext(options);
        var saved = await new PostgresCharacterStateStore(verify).GetAsync(characterId);
        Assert.Equal(1, Assert.Single(saved!.RulesInputs, input =>
            input.Kind == CharacterRulesInputKind.Resource &&
            input.Key == "resource.pact-magic").IntegerValue);
    }

    [Fact]
    public async Task NativeResourceConditionalUpdatePreservesOtherStateOnConflict()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var options = database.CreateOptions();
        var characterId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        await using (var setup = new CharacterSheetDbContext(options))
        {
            await setup.Database.MigrateAsync();
            await new PostgresCharacterSheetStore(setup).GetOrCreateAsync(characterId);
            var state = new PostgresCharacterStateStore(setup);
            await state.SetCurrentHitPointsAsync(characterId, 17, now);
            await state.SetRulesInputAsync(characterId, CharacterRulesInputKind.Resource,
                "resource.sorcery-points", 3, null, null, now);
        }

        await using var context = new CharacterSheetDbContext(options);
        var store = new PostgresCharacterStateStore(context);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.ApplyIntegerStateMutationsAsync(characterId,
                [new CharacterIntegerStateMutation(
                    CharacterIntegerStateMutationTarget.Resource,
                    CharacterIntegerStateMutationOperation.Set, 1,
                    "resource.sorcery-points", ExpectedValue: 2)],
                now.AddSeconds(1)));
        var after = await store.GetAsync(characterId);
        Assert.NotNull(after);
        Assert.Equal(17, after.CurrentHitPoints);
        Assert.Equal(3, Assert.Single(after.RulesInputs, value =>
            value.Kind == CharacterRulesInputKind.Resource &&
            value.Key == "resource.sorcery-points").IntegerValue);
    }

    [Fact]
    public async Task AdjudicatedStabilityAtZeroSurvivesReloadAndCanBeClearedByDamage()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var options = database.CreateOptions();
        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        CharacterIntegerStateMutation Set(CharacterIntegerStateMutationTarget target, int old, int value) =>
            new(target, CharacterIntegerStateMutationOperation.Set, value, ExpectedValue: old);

        await using (var db = new CharacterSheetDbContext(options))
        {
            await db.Database.MigrateAsync();
            await new PostgresCharacterSheetStore(db).GetOrCreateAsync(id);
            var store = new PostgresCharacterStateStore(db);
            await store.SetCurrentHitPointsAsync(id, 0, now);
            var state = (await store.GetAsync(id))!;
            await store.CommitVerifiedIntegerBatchAsync(id, new(state.MutationRevision, ["first-aid"],
                [Set(CharacterIntegerStateMutationTarget.CurrentHitPoints, 0, 0),
                 Set(CharacterIntegerStateMutationTarget.DeathSaveSuccesses, 0, 3),
                 Set(CharacterIntegerStateMutationTarget.DeathSaveFailures, 0, 0)]), now);
        }

        await using (var db = new CharacterSheetDbContext(options))
        {
            var store = new PostgresCharacterStateStore(db);
            var stable = (await store.GetAsync(id))!;
            Assert.Equal(0, stable.CurrentHitPoints);
            Assert.Equal(3, stable.DeathSaveSuccesses);
            Assert.Equal(0, stable.DeathSaveFailures);
            await store.CommitVerifiedIntegerBatchAsync(id, new(stable.MutationRevision, ["ordinary-hit"],
                [Set(CharacterIntegerStateMutationTarget.CurrentHitPoints, 0, 0),
                 Set(CharacterIntegerStateMutationTarget.DeathSaveSuccesses, 3, 0),
                 Set(CharacterIntegerStateMutationTarget.DeathSaveFailures, 0, 1)]), now.AddSeconds(1));
        }

        await using var reloaded = new CharacterSheetDbContext(options);
        var after = (await new PostgresCharacterStateStore(reloaded).GetAsync(id))!;
        Assert.Equal(0, after.CurrentHitPoints);
        Assert.Equal(0, after.DeathSaveSuccesses);
        Assert.Equal(1, after.DeathSaveFailures);
    }

    [Fact]
    public async Task VerifiedRecoveryBatchCommitsOnceAndRejectsChildReplayAcrossRootEvents()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var options = database.CreateOptions();
        var characterId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        long revision;
        await using (var setup = new CharacterSheetDbContext(options))
        {
            await setup.Database.MigrateAsync();
            await new PostgresCharacterSheetStore(setup).GetOrCreateAsync(characterId);
            var store = new PostgresCharacterStateStore(setup);
            await store.SetCurrentHitPointsAsync(characterId, 8, now);
            await store.SetRulesInputAsync(characterId, CharacterRulesInputKind.Resource,
                "resource.pact-magic", 0, null, null, now);
            await store.SetRulesInputAsync(characterId, CharacterRulesInputKind.Resource,
                "resource.example", 3, null, null, now);
            revision = (await store.GetAsync(characterId))!.MutationRevision;
        }

        var batch = new CharacterVerifiedIntegerBatch(revision, ["rest", "die", "art"],
            [new(CharacterIntegerStateMutationTarget.CurrentHitPoints,
                CharacterIntegerStateMutationOperation.Set, 20, ExpectedValue: 8),
             new(CharacterIntegerStateMutationTarget.Resource,
                CharacterIntegerStateMutationOperation.Set, 2, "resource.example", 3),
             new(CharacterIntegerStateMutationTarget.Resource,
                CharacterIntegerStateMutationOperation.Set, 2, "resource.pact-magic", 0)]);
        async Task<bool> Commit()
        {
            await using var db = new CharacterSheetDbContext(options);
            try
            {
                var saved = await new PostgresCharacterStateStore(db)
                    .CommitVerifiedIntegerBatchAsync(characterId, batch, now);
                Assert.Equal(20, saved!.CurrentHitPoints);
                return true;
            }
            catch (InvalidOperationException e) when (
                e.Message.Contains("already committed", StringComparison.Ordinal) ||
                e.Message.Contains("changed since", StringComparison.Ordinal))
            {
                return false;
            }
        }

        var outcomes = await Task.WhenAll(Commit(), Commit());
        Assert.Single(outcomes.Where(x => x));
        await using var verify = new CharacterSheetDbContext(options);
        var verifier = new PostgresCharacterStateStore(verify);
        var root = (await verifier.GetAsync(characterId))!;
        Assert.Equal(revision + 1, root.MutationRevision);
        Assert.Equal(20, root.CurrentHitPoints);
        Assert.Equal(2, root.RulesInputs.Single(x => x.Key == "resource.example").IntegerValue);
        Assert.Equal(2, root.RulesInputs.Single(x => x.Key == "resource.pact-magic").IntegerValue);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            verifier.CommitVerifiedIntegerBatchAsync(characterId,
                new(root.MutationRevision, ["another-rest", "art"],
                    [new(CharacterIntegerStateMutationTarget.CurrentHitPoints,
                        CharacterIntegerStateMutationOperation.Set, 25, ExpectedValue: 20)]), now));
        Assert.Equal(20, (await verifier.GetAsync(characterId))!.CurrentHitPoints);
    }

    [Fact]
    public async Task EarnedOrdinaryAdvancementCommitsOccurrenceAndResourceStateTogether()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var options = database.CreateOptions();
        var characterId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        await using var db = new CharacterSheetDbContext(options);
        await db.Database.MigrateAsync();
        await new PostgresCharacterSheetStore(db).GetOrCreateAsync(characterId);
        var builds = new PostgresCharacterBuildStore(db);
        var root = (await builds.SetStartingClassAsync(characterId, "class.example", now))!;
        var classId = root.AdvancementEntries.Single().Id;
        var states = new PostgresCharacterStateStore(db);
        root = (await states.GetAsync(characterId))!;
        var next = new CharacterOrdinaryCastingState("spell-points", 4, 0);
        var outcome = System.Text.Json.JsonSerializer.SerializeToElement(new { featureId = "feature.example", selected = "option.example" });
        var decisions = new CharacterEarnedClassDecisions("first-party-001", 0,
            [new("example-selection", outcome)]);
        var change = new CharacterVerifiedAdvancementChange("earned-2", classId, "class.example",
            1, 2, 5, new Dictionary<string, string>(), null, new string('a', 64), decisions);
        var batch = new CharacterVerifiedIntegerBatch(root.MutationRevision, [change.EventId], [],
            ExpectedOriginRevision: 0, OrdinaryCasting: new(null, next), Advancement: change);
        await Assert.ThrowsAsync<ArgumentException>(() => states.CommitVerifiedIntegerBatchAsync(characterId,
            batch with { ExpectedOriginRevision = null }, now));
        Assert.Empty(await states.GetEarnedClassLevelReceiptsAsync(characterId));
        await Assert.ThrowsAsync<InvalidOperationException>(() => states.CommitVerifiedIntegerBatchAsync(characterId,
            batch with { ExpectedRevision = root.MutationRevision - 1 }, now));
        var unchanged = (await states.GetAsync(characterId))!;
        Assert.Equal(1, unchanged.AdvancementEntries.Single().Level);
        Assert.Empty(unchanged.RulesInputs);
        root = (await states.CommitVerifiedIntegerBatchAsync(characterId, batch, now))!;
        Assert.Equal(2, root.AdvancementEntries.Single().Level);
        Assert.Equal(5, Assert.Single(root.HitPointGains).HitDieValue);
        Assert.Equal(next.Encode(), Assert.Single(root.RulesInputs).TextValue);
        await Assert.ThrowsAsync<InvalidOperationException>(() => builds.SetAdvancementLevelAsync(characterId, classId, 3, now));
        await Assert.ThrowsAsync<InvalidOperationException>(() => builds.ApplyProgressionAdvancementAsync(
            characterId, classId, CharacterAdvancementKind.Class, "class.example", 5, null, now));
        var second = Guid.NewGuid();
        var advance = new CharacterVerifiedAdvancementChange("earned-multiclass", second, "class.other",
            0, 1, 4, new Dictionary<string, string>(), next, new string('a', 64));
        var after = next with { Points = 6 };
        var multiclass = new CharacterVerifiedIntegerBatch(root.MutationRevision, [advance.EventId], [],
            OrdinaryCasting: new(next, after), Advancement: advance);
        root = (await states.CommitVerifiedIntegerBatchAsync(characterId, multiclass, now))!;
        Assert.Equal(1, root.AdvancementEntries.Single(e => e.Id == second).Level);
        Assert.Equal(after.Encode(), Assert.Single(root.RulesInputs).TextValue);
        await Assert.ThrowsAsync<InvalidOperationException>(() => states.CommitVerifiedIntegerBatchAsync(characterId,
            multiclass with { ExpectedRevision = root.MutationRevision }, now));
        await using var freshDb = new CharacterSheetDbContext(options);
        var freshStore = new PostgresCharacterStateStore(freshDb);
        var fresh = (await freshStore.GetAsync(characterId))!;
        Assert.Equal(2, fresh.AdvancementEntries.Count);
        Assert.Equal(2, fresh.HitPointGains.Count);
        Assert.Contains(advance.EventId, await freshStore.GetVerifiedEventIdsAsync(characterId));
        var earned = await freshStore.GetEarnedClassLevelReceiptsAsync(characterId);
        Assert.Equal(2, earned.Count);
        var firstReceipt = Assert.Single(earned.Where(e => e.OccurrenceId == classId && e.ClassLevel == 2 && e.EventId == change.EventId));
        Assert.Equal("first-party-001", firstReceipt.Decisions!.RulesetId);
        Assert.Equal(0L, firstReceipt.Decisions.ExpectedOriginRevision);
        var savedDecision = Assert.Single(firstReceipt.Decisions.Outcomes);
        Assert.Equal("example-selection", savedDecision.DecisionId);
        Assert.Equal("option.example", savedDecision.Outcome.GetProperty("selected").GetString());
        var legacyReceipt = Assert.Single(earned.Where(e => e.OccurrenceId == second && e.ClassLevel == 1 && e.EventId == advance.EventId));
        Assert.Null(legacyReceipt.Decisions);
        Assert.DoesNotContain("\"decisions\"", legacyReceipt.Encode());
    }

    [Fact]
    public async Task PersistentPayloadCommitsWithCastAndSurvivesTermination()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var options = database.CreateOptions();
        var characterId = Guid.NewGuid();
        var owner = characterId.ToString("D");
        var now = DateTimeOffset.UtcNow;
        await using var db = new CharacterSheetDbContext(options);
        await db.Database.MigrateAsync();
        await new PostgresCharacterSheetStore(db).GetOrCreateAsync(characterId);
        var store = new PostgresCharacterStateStore(db);
        var root = (await store.GetAsync(characterId))!;
        var fingerprint = new string('a', 64);
        var identity = new CharacterMagicCastIdentity(owner, "cast", "first-party-001", fingerprint,
            "grant", "class-occurrence", "spell.bless", "base", 0, 1, 0, owner, null, 0);
        var context = new CharacterMagicCastContext(identity, "class.example", "wisdom", 1, 1, new("action", 1, 0));
        var initial = new CharacterOrdinaryCastingState("spell-points", 7, 0);
        root = (await store.CommitVerifiedIntegerBatchAsync(characterId, new(root.MutationRevision,
            ["initial"], [], OrdinaryCasting: new(null, initial)), now))!;
        var begun = new CharacterMagicCastEvent(context, CharacterMagicCastState.Initiated,
            root.MutationRevision, "action", "payment");
        var start = new CharacterMagicCastReceipt(root.MutationRevision, begun);
        root = (await store.CommitVerifiedIntegerBatchAsync(characterId, new(root.MutationRevision,
            [start.ReceiptId], [], MagicCast: new(null, start)), now))!;
        var complete = new CharacterMagicCastReceipt(root.MutationRevision, begun with { State = CharacterMagicCastState.Completed });
        var scope = new CharacterMagicLifecycleState("first-party-001", fingerprint, owner, 0, 10, [], [], []);
        var occurrence = new CharacterMagicOccurrence("effect", "effect.bless", "class.example", "class-occurrence",
            "establish", owner, [owner], 1, 1, CharacterMagicEffectPhase.Active, 10, 70,
            [new("concentration", 0, owner, "policy")], null, null, []);
        var payload = new CharacterMagicPersistentPayload(occurrence.Id, "grant", "class.example", "srd", 113, "base",
            new("cast", "effect.bless", "spell.bless", "class-occurrence", owner, owner, 1, 1, 60, true,
                [new("attack-bonus", 5, 1, 0, new(new(1), 4, new(0)), "attack-roll", 0)]));
        var receipt = new CharacterMagicLifecycleReceipt("establish", new string('A', 64), null);
        var active = scope with { Revision = 1, Occurrences = [occurrence], Receipts = [receipt],
            PersistentPayloads = [payload] };
        var batch = new CharacterVerifiedIntegerBatch(root.MutationRevision,
            [complete.ReceiptId, CharacterMagicLifecycleState.ReceiptId(receipt.EventId)], [],
            OrdinaryCasting: new(initial, initial with { Points = 5 }), MagicCast: new(begun, complete),
            MagicLifecycle: new(null, scope, active));
        await Assert.ThrowsAsync<ArgumentException>(() => store.CommitVerifiedIntegerBatchAsync(characterId,
            batch with { MagicLifecycle = new(null, scope, active with {
                PersistentPayloads = [payload with { GrantId = "different" }] }) }, now));
        Assert.Null(await store.GetMagicLifecycleAsync(characterId));
        Assert.Equal(begun, await store.GetMagicCastAsync(characterId, "cast"));
        root = (await store.CommitVerifiedIntegerBatchAsync(characterId, batch, now))!;
        var display = (await store.GetMagicDisplayAsync(characterId, root.MutationRevision))!;
        Assert.Equal(active.EncodeStored(), display.Lifecycle!.EncodeStored());
        Assert.Null(await store.GetMagicDisplayAsync(characterId, root.MutationRevision - 1));
        var end = new CharacterMagicLifecycleReceipt("expire", new string('B', 64), null);
        var ended = active with { Tick = 70, Revision = 2, Receipts = [receipt, end],
            Occurrences = [occurrence with { Phase = CharacterMagicEffectPhase.Terminated, EndReason = "duration-expired" }] };
        var expiration = new CharacterVerifiedIntegerBatch(root.MutationRevision,
            [CharacterMagicLifecycleState.ReceiptId(end.EventId)], [], MagicLifecycle: new(active, active, ended));
        await Assert.ThrowsAsync<ArgumentException>(() => store.CommitVerifiedIntegerBatchAsync(characterId,
            expiration with { MagicLifecycle = new(active, active, ended with { PersistentPayloads = [] }) }, now));
        await store.CommitVerifiedIntegerBatchAsync(characterId, expiration, now);
        await using var freshDb = new CharacterSheetDbContext(options);
        var fresh = (await new PostgresCharacterStateStore(freshDb).GetMagicLifecycleAsync(characterId))!;
        Assert.Equal(ended.EncodeStored(), fresh.EncodeStored());
        Assert.Equal("attack-bonus", Assert.Single(Assert.Single(fresh.PersistentPayloads).Plan.Components).Id);
    }

    [Fact]
    public async Task MagicalLifecycleScopePersistsWithRootCasAndRetainsTombstones()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var options = database.CreateOptions();
        var characterId = Guid.NewGuid();
        var owner = characterId.ToString("D");
        var now = DateTimeOffset.UtcNow;
        await using var db = new CharacterSheetDbContext(options);
        await db.Database.MigrateAsync();
        await new PostgresCharacterSheetStore(db).GetOrCreateAsync(characterId);
        var store = new PostgresCharacterStateStore(db);
        var root = (await store.GetAsync(characterId))!;
        Assert.Null(await store.GetMagicLifecycleAsync(characterId));
        var initial = new CharacterMagicLifecycleState("first-party-001", new string('a', 64),
            owner, 0, 42, [], [], []);
        var occurrence = new CharacterMagicOccurrence("effect-1", "effect.example", "class.example",
            "source-occurrence", "establish", owner, [owner], 1, 1,
            CharacterMagicEffectPhase.Active, 42, 52, [], null, null, []);
        var receipt = new CharacterMagicLifecycleReceipt("establish", new string('A', 64), null);
        var active = initial with { Revision = 1, Occurrences = [occurrence], Receipts = [receipt] };
        var start = new CharacterVerifiedIntegerBatch(root.MutationRevision,
            [CharacterMagicLifecycleState.ReceiptId(receipt.EventId)], [],
            MagicLifecycle: new(null, initial, active));
        var before = root.MutationRevision;
        root = (await store.CommitVerifiedIntegerBatchAsync(characterId, start, now))!;
        Assert.Equal(before + 1, root.MutationRevision);
        Assert.Equal(active.Encode(), (await store.GetMagicLifecycleAsync(characterId))!.Encode());
        root = (await store.SetCurrentHitPointsAsync(characterId, 8, now))!;
        var rest = new CharacterVerifiedIntegerBatch(root.MutationRevision, ["rest-fixture"],
            [new(CharacterIntegerStateMutationTarget.CurrentHitPoints, CharacterIntegerStateMutationOperation.Set, 12, ExpectedValue: 8)],
            RequireNoLiveMagicEffects: true);
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.CommitVerifiedIntegerBatchAsync(characterId, rest, now));
        Assert.Equal(root.MutationRevision, (await store.GetAsync(characterId))!.MutationRevision);
        Assert.DoesNotContain("rest-fixture", await store.GetVerifiedEventIdsAsync(characterId));
        var end = new CharacterMagicLifecycleReceipt("expire", new string('B', 64), null);
        var expired = active with { Revision = 2, Tick = 52, Receipts = [receipt, end],
            Occurrences = [occurrence with { Phase = CharacterMagicEffectPhase.Terminated, EndReason = "duration-expired" }] };
        var finish = new CharacterVerifiedIntegerBatch(root.MutationRevision,
            [CharacterMagicLifecycleState.ReceiptId(end.EventId)], [],
            MagicLifecycle: new(active, active, expired));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.CommitVerifiedIntegerBatchAsync(characterId,
            finish with { ExpectedRevision = before }, now));
        Assert.Equal(active.Encode(), (await store.GetMagicLifecycleAsync(characterId))!.Encode());
        root = (await store.CommitVerifiedIntegerBatchAsync(characterId, finish, now))!;
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.CommitVerifiedIntegerBatchAsync(characterId,
            finish with { ExpectedRevision = root.MutationRevision }, now));
        await using var freshDb = new CharacterSheetDbContext(options);
        var fresh = new PostgresCharacterStateStore(freshDb);
        var reloaded = (await fresh.GetMagicLifecycleAsync(characterId))!;
        Assert.Equal(expired.Encode(), reloaded.Encode());
        Assert.Equal(CharacterMagicEffectPhase.Terminated, Assert.Single(reloaded.Occurrences).Phase);
        Assert.Equal(2, reloaded.Receipts.Length);
        Assert.Contains(CharacterMagicLifecycleState.ReceiptId(end.EventId), await fresh.GetVerifiedEventIdsAsync(characterId));
        var recovered = await fresh.CommitVerifiedIntegerBatchAsync(characterId,
            rest with { ExpectedRevision = root.MutationRevision }, now);
        Assert.Equal(12, recovered!.CurrentHitPoints);
        Assert.Contains("rest-fixture", await fresh.GetVerifiedEventIdsAsync(characterId));
        Assert.Equal(expired.Encode(), (await fresh.GetMagicLifecycleAsync(characterId))!.Encode());
    }

    [Fact]
    public async Task CastingPhasesShareRootRevisionPaymentAndMaterialTransaction()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var options = database.CreateOptions();
        var characterId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        await using var db = new CharacterSheetDbContext(options);
        await db.Database.MigrateAsync();
        await new PostgresCharacterSheetStore(db).GetOrCreateAsync(characterId);
        var store = new PostgresCharacterStateStore(db);
        await store.SetCurrentHitPointsAsync(characterId, 10, now);
        await store.AddCustomInventoryItemOccurrenceAsync(characterId, "Material", 2, now);
        var root = (await store.GetAsync(characterId))!;
        var materialId = root.InventoryItemOccurrences.Single().Id;
        var initial = new CharacterOrdinaryCastingState("spell-points", 7, 0);
        root = (await store.CommitVerifiedIntegerBatchAsync(characterId,
            new(root.MutationRevision, ["magic-init"], [], OrdinaryCasting: new(null, initial)), now))!;
        var identity = new CharacterMagicCastIdentity(characterId.ToString("D"), "cast-1",
            "first-party-001", new string('a', 64), "grant", Guid.NewGuid().ToString("D"),
            "spell.example", "base", 0, 1, 0, characterId.ToString("D"), null, 0);
        var context = new CharacterMagicCastContext(identity, "class.example", "wisdom", 1, 1,
            new("action", 1, 0));
        var initiated = new CharacterMagicCastEvent(context, CharacterMagicCastState.Initiated,
            root.MutationRevision, "action-claim", "payment-claim");
        var start = new CharacterMagicCastReceipt(root.MutationRevision, initiated);
        var before = root.MutationRevision;
        root = (await store.CommitVerifiedIntegerBatchAsync(characterId,
            new(before, [start.ReceiptId], [], MagicCast: new(null, start)), now))!;
        Assert.Equal(before + 1, root.MutationRevision);
        Assert.Equal(initiated, await store.GetMagicCastAsync(characterId, identity.EventId));
        Assert.Equal(initial.Encode(), root.RulesInputs.Single(x => x.Key == CharacterOrdinaryCastingState.Key).TextValue);
        var completed = initiated with { State = CharacterMagicCastState.Completed };
        var finish = new CharacterMagicCastReceipt(root.MutationRevision, completed);
        var after = initial with { Points = 5 };
        var batch = new CharacterVerifiedIntegerBatch(root.MutationRevision, [finish.ReceiptId, "effect-1"],
            [new(CharacterIntegerStateMutationTarget.CurrentHitPoints, CharacterIntegerStateMutationOperation.Set,
                12, ExpectedValue: 10)], OrdinaryCasting: new(initial, after),
            MagicCast: new(initiated, finish, [new(materialId, 3, 1)]));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.CommitVerifiedIntegerBatchAsync(characterId, batch, now));
        var unchanged = (await store.GetAsync(characterId))!;
        Assert.Equal(root.MutationRevision, unchanged.MutationRevision);
        Assert.Equal(10, unchanged.CurrentHitPoints);
        Assert.Equal(initiated, await store.GetMagicCastAsync(characterId, identity.EventId));
        var committed = (await store.CommitVerifiedIntegerBatchAsync(characterId,
            batch with { MagicCast = new(initiated, finish, [new(materialId, 2, 1)]) }, now))!;
        Assert.Equal(12, committed.CurrentHitPoints);
        Assert.Equal(1, committed.InventoryItemOccurrences.Single().Quantity);
        Assert.Equal(after.Encode(), committed.RulesInputs.Single(x => x.Key == CharacterOrdinaryCastingState.Key).TextValue);
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.CommitVerifiedIntegerBatchAsync(characterId,
            batch with { ExpectedRevision = committed.MutationRevision,
                MagicCast = new(initiated, finish with { ExpectedRevision = committed.MutationRevision },
                    [new(materialId, 1, 0)]) }, now));
        await using var freshDb = new CharacterSheetDbContext(options);
        var fresh = new PostgresCharacterStateStore(freshDb);
        Assert.Equal(completed, await fresh.GetMagicCastAsync(characterId, identity.EventId));
        Assert.Contains("effect-1", await fresh.GetVerifiedEventIdsAsync(characterId));
    }

    [Fact]
    public async Task LocalTableCastRetainsRollAndActorEvidenceAndCannotBeCompletedWithoutIt()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var options = database.CreateOptions();
        var id = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var fp = new string('a', 64);
        await using var db = new CharacterSheetDbContext(options);
        await db.Database.MigrateAsync();
        await new PostgresCharacterSheetStore(db).GetOrCreateAsync(id);
        await new PostgresCharacterOriginDraftStore(db).SaveAsync(id, "first-party-001", fp, "{}", 0, now);
        var origin = await new PostgresCharacterAuthorizedOriginStore(db).CommitVerifiedAsync(
            new(id, "first-party-001", fp, "{}", 0, 1, "origin-fixture",
                "rule.native-origination", "biological", "first-party", "fixture:verified", now));
        Assert.Equal(AuthorizedOriginStoreStatus.Applied, origin.Status);
        var store = new PostgresCharacterStateStore(db);
        await store.SetCurrentHitPointsAsync(id, 8, now);
        var initial = new CharacterOrdinaryCastingState("spell-points", 7, 0);
        var root = (await store.GetAsync(id))!;
        root = (await store.CommitVerifiedIntegerBatchAsync(id,
            new(root.MutationRevision, ["initial"], [], OrdinaryCasting: new(null, initial)), now))!;
        var identity = new CharacterMagicCastIdentity(id.ToString("D"), "cast",
            "first-party-001", fp, "grant", Guid.NewGuid().ToString("D"),
            "spell.cure-wounds", "base", 0, 1, 0, id.ToString("D"), null, 0);
        var context = new CharacterMagicCastContext(identity, "class.fixture", "wisdom", 1, 1, new("action", 1, 0));
        var begun = new CharacterMagicCastEvent(context, CharacterMagicCastState.Initiated,
            root.MutationRevision, "table-action", "table-payment");
        var spec = new CharacterMagicRollRequirement("effect.cure-wounds.srd52.v1", "srd-5.2.1", 121, "heal", 2, 8, false);
        var facts = new CharacterMagicTableFacts(true, true, true, true, true, "hand");
        var table = new CharacterMagicTableCastEvidence(actor, 1, CharacterMagicTableCastEvidence.LocalPolicy, spec, facts);
        var start = new CharacterMagicCastReceipt(root.MutationRevision, begun, table);
        root = (await store.CommitVerifiedIntegerBatchAsync(id,
            new(root.MutationRevision, [start.ReceiptId], [], ExpectedOriginRevision: 1,
                RequireNoInnateSpellLedger: true, MagicCast: new(null, start)), now))!;
        var revision = root.MutationRevision;
        await using var freshDb = new CharacterSheetDbContext(options);
        var fresh = new PostgresCharacterStateStore(freshDb);
        var pending = Assert.Single(await fresh.GetPendingTableCastsAsync(id));
        Assert.Equal(start.Encode(), pending.Encode());
        Assert.Equal(initial.Encode(), (await fresh.GetAsync(id))!.RulesInputs
            .Single(x => x.Key == CharacterOrdinaryCastingState.Key).TextValue);
        var secondIdentity = identity with { EventId = "another-cast" };
        var second = new CharacterMagicCastReceipt(revision, begun with {
            Context = context with { Identity = secondIdentity }, InitiatedRevision = revision }, table);
        await Assert.ThrowsAsync<InvalidOperationException>(() => fresh.CommitVerifiedIntegerBatchAsync(id,
            new(revision, [second.ReceiptId], [], ExpectedOriginRevision: 1, RequireNoInnateSpellLedger: true,
                MagicCast: new(null, second)), now));
        var completed = begun with { State = CharacterMagicCastState.Completed };
        var terminalTable = table with { Facts = facts with { ProcedureCompleted = true, Rolls = [2, 3] } };
        var finish = new CharacterMagicCastReceipt(revision, completed, terminalTable);
        var next = initial with { Points = 5 };
        var batch = new CharacterVerifiedIntegerBatch(revision, [finish.ReceiptId, "effect"],
            [new(CharacterIntegerStateMutationTarget.CurrentHitPoints, CharacterIntegerStateMutationOperation.Set, 15, ExpectedValue: 8)],
            ExpectedOriginRevision: 1, RequireNoInnateSpellLedger: true,
            OrdinaryCasting: new(initial, next), MagicCast: new(begun, finish));
        await Assert.ThrowsAsync<InvalidOperationException>(() => fresh.CommitVerifiedIntegerBatchAsync(id,
            batch with { MagicCast = new(begun, finish with { TableEvidence = null }) }, now));
        await Assert.ThrowsAsync<InvalidOperationException>(() => fresh.CommitVerifiedIntegerBatchAsync(id,
            batch with { MagicCast = new(begun, finish with { TableEvidence = terminalTable with { ActorId = Guid.NewGuid() } }) }, now));
        await Assert.ThrowsAsync<InvalidOperationException>(() => fresh.CommitVerifiedIntegerBatchAsync(id,
            batch with { MagicCast = new(begun, finish with { TableEvidence = terminalTable with {
                RollRequirement = spec with { Faces = 10 } } }) }, now));
        Assert.Equal(revision, (await fresh.GetAsync(id))!.MutationRevision);
        Assert.Single(await fresh.GetPendingTableCastsAsync(id));
        var applied = (await fresh.CommitVerifiedIntegerBatchAsync(id, batch, now))!;
        Assert.Equal(15, applied.CurrentHitPoints);
        Assert.Empty(await fresh.GetPendingTableCastsAsync(id));
        Assert.Equal(completed, await fresh.GetMagicCastAsync(id, identity.EventId));
        Assert.Equal(next.Encode(), applied.RulesInputs.Single(x => x.Key == CharacterOrdinaryCastingState.Key).TextValue);
        await Assert.ThrowsAsync<InvalidOperationException>(() => fresh.CommitVerifiedIntegerBatchAsync(id,
            batch with { ExpectedRevision = applied.MutationRevision,
                MagicCast = new(begun, finish with { ExpectedRevision = applied.MutationRevision }) }, now));
    }

    [Fact]
    public async Task SpellAcquisitionPersistsScopedDecisionsAndReceiptHistoryAtomically()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var options = database.CreateOptions();
        var characterId = Guid.NewGuid();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        await using var db = new CharacterSheetDbContext(options);
        await db.Database.MigrateAsync();
        await new PostgresCharacterSheetStore(db).GetOrCreateAsync(characterId);
        var store = new PostgresCharacterStateStore(db);
        await store.SetCurrentHitPointsAsync(characterId, 10, now);
        var root = (await store.GetAsync(characterId))!;
        var fingerprint = new string('a', 64);
        CharacterSpellAcquisitionReceipt Receipt(string eventId, long revision, Guid occurrence,
            string opportunity, string? spell, string? prior = null) =>
            new(eventId, revision, fingerprint, "class.example", occurrence, opportunity, 1, spell, prior);
        var a = Receipt("learn-a", root.MutationRevision, first, "op-a", "spell.darkness");
        var acquired = (await store.CommitVerifiedIntegerBatchAsync(characterId,
            new(root.MutationRevision, [a.EventId], [], SpellAcquisition: new(a)), now))!;
        Assert.True(acquired.MutationRevision > root.MutationRevision);
        var b = Receipt("learn-b", acquired.MutationRevision, second, "op-b", "spell.darkness");
        var both = (await store.CommitVerifiedIntegerBatchAsync(characterId,
            new(acquired.MutationRevision, [b.EventId], [], SpellAcquisition: new(b)), now))!;
        var learned = both.RulesInputs.Where(x => CharacterNativeMagicKeys.IsLearned(x.Key)).ToArray();
        Assert.Equal(2, learned.Length);
        Assert.All(learned, row =>
        {
            Assert.Equal(CharacterRulesInputKind.KnownSpell, row.Kind);
            Assert.Null(row.TextValue);
            Assert.Null(row.IntegerValue);
            Assert.Null(row.BooleanValue);
        });
        var key = CharacterNativeMagicKeys.Learned(first, "spell.darkness");
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.RemoveRulesInputAsync(characterId,
            CharacterRulesInputKind.KnownSpell, key, now));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.SetRulesInputAsync(characterId,
            CharacterRulesInputKind.KnownSpell, CharacterNativeMagicKeys.Learned(first, "spell.light"),
            null, null, null, now));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.SetRulesInputAsync(characterId,
            CharacterRulesInputKind.Choice, key, null, null, "selected", now));
        var replacement = Receipt("replace-a", both.MutationRevision, first, "op-c", "spell.light", a.EventId);
        var plan = new CharacterVerifiedIntegerBatch(both.MutationRevision, [replacement.EventId],
            [new(CharacterIntegerStateMutationTarget.CurrentHitPoints, CharacterIntegerStateMutationOperation.Set,
                11, ExpectedValue: 9)], SpellAcquisition: new(replacement));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.CommitVerifiedIntegerBatchAsync(characterId, plan, now));
        Assert.Equal(2, (await store.GetSpellAcquisitionReceiptsAsync(characterId)).Count);
        var replaced = (await store.CommitVerifiedIntegerBatchAsync(characterId,
            plan with { Mutations = [plan.Mutations[0] with { ExpectedValue = 10 }] }, now))!;
        Assert.Equal(11, replaced.CurrentHitPoints);
        Assert.DoesNotContain(replaced.RulesInputs, x => x.Key == CharacterNativeMagicKeys.Learned(first, "spell.darkness"));
        Assert.Contains(replaced.RulesInputs, x => x.Key == CharacterNativeMagicKeys.Learned(first, "spell.light"));
        Assert.Contains(replaced.RulesInputs, x => x.Key == CharacterNativeMagicKeys.Learned(second, "spell.darkness"));
        var duplicate = Receipt("learn-again", replaced.MutationRevision, first, "op-a", "spell.darkness");
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.CommitVerifiedIntegerBatchAsync(characterId,
            new(replaced.MutationRevision, [duplicate.EventId], [], SpellAcquisition: new(duplicate)), now));
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.CommitVerifiedIntegerBatchAsync(characterId,
            new(replaced.MutationRevision, [replacement.EventId], [],
                SpellAcquisition: new(replacement with { ExpectedRevision = replaced.MutationRevision })), now));
        await using var freshDb = new CharacterSheetDbContext(options);
        var freshStore = new PostgresCharacterStateStore(freshDb);
        var history = await freshStore.GetSpellAcquisitionReceiptsAsync(characterId);
        Assert.Equal(3, history.Count);
        Assert.Equal(2, CharacterSpellAcquisitionReceipt.Replay(history).Count);
        Assert.Equal(replaced.MutationRevision, (await freshStore.GetAsync(characterId))!.MutationRevision);
    }

    [Fact]
    public async Task AdditionalSpellGrantAndEquipmentChoicesSurviveDatabaseReload()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var options = database.CreateOptions();
        var characterId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        const string classId = "class.bard";
        const string sourceId = "artistic-specialization.bard.patisserie";
        var fingerprint = new string('a', 64);
        var duplicateKey = new string('b', 64);
        Guid occurrence;
        string grant;
        string selectionKey;
        long finalRevision;
        // Storage-level fixture for independently authorized outcomes. The
        // cross-repository probe separately exercises actual Core authorization.
        await using (var db = new CharacterSheetDbContext(options))
        {
            await db.Database.MigrateAsync();
            await new PostgresCharacterSheetStore(db).GetOrCreateAsync(characterId);
            var builds = new PostgresCharacterBuildStore(db);
            var started = (await builds.SetStartingClassAsync(characterId, classId, now))!;
            occurrence = started.AdvancementEntries.Single().Id;
            await builds.SetAdvancementLevelAsync(characterId, occurrence, 2, now);
            var store = new PostgresCharacterStateStore(db);
            grant = occurrence.ToString("D") + ":artistic-specialization:3";
            selectionKey = occurrence.ToString("D") + "/one-martial-weapon";
            await store.SetRulesInputAsync(characterId, CharacterRulesInputKind.Choice,
                NativeEquipmentChoicePresentation.Prefix + selectionKey + "/1",
                null, null, "equipment.weapon.battleaxe", now);
            await store.SetRulesInputAsync(characterId, CharacterRulesInputKind.Choice,
                NativeEquipmentChoicePresentation.DuplicatePrefix + duplicateKey,
                null, null, "equipment.tool.example", now);
            var root = (await store.GetAsync(characterId))!;
            var outcome = JsonSerializer.SerializeToElement(new { grants = new[] {
                new { sourceId, grantOccurrenceId = grant, targetClassId = classId,
                    targetOccurrenceId = occurrence.ToString("D"), grantedAtClassLevel = 3 }
            } });
            var decisions = new CharacterEarnedClassDecisions("first-party-001", 0,
                [new("spell-acquisition-grants", outcome)]);
            var advance = new CharacterVerifiedAdvancementChange("earned-specialization", occurrence,
                classId, 2, 3, 5, new Dictionary<string, string>(), null, fingerprint, decisions);
            var batch = new CharacterVerifiedIntegerBatch(root.MutationRevision, [advance.EventId], [],
                ExpectedOriginRevision: 0, OrdinaryCasting: new(null, new("spell-points", 4, 0)),
                Advancement: advance);
            var earned = (await store.CommitVerifiedIntegerBatchAsync(characterId, batch, now))!;
            var first = new CharacterSpellAcquisitionReceipt("learn-extra-1", earned.MutationRevision,
                fingerprint, classId, occurrence, "extra-1", 3, "spell.darkness",
                GrantSourceId: sourceId, GrantOccurrenceId: grant);
            var one = (await store.CommitVerifiedIntegerBatchAsync(characterId,
                new(earned.MutationRevision, [first.EventId], [], SpellAcquisition: new(first)), now))!;
            var second = first with { EventId = "learn-extra-2", ExpectedRevision = one.MutationRevision,
                OpportunityId = "extra-2", SpellId = "spell.light" };
            var two = (await store.CommitVerifiedIntegerBatchAsync(characterId,
                new(one.MutationRevision, [second.EventId], [], SpellAcquisition: new(second)), now))!;
            finalRevision = two.MutationRevision;
            var duplicate = first with { EventId = "learn-replay", ExpectedRevision = finalRevision,
                SpellId = "spell.fly" };
            await Assert.ThrowsAsync<InvalidOperationException>(() => store.CommitVerifiedIntegerBatchAsync(
                characterId, new(finalRevision, [duplicate.EventId], [], SpellAcquisition: new(duplicate)), now));
        }

        await using var reloadedDb = new CharacterSheetDbContext(options);
        var reloaded = new PostgresCharacterStateStore(reloadedDb);
        var fresh = (await reloaded.GetAsync(characterId))!;
        Assert.Equal(finalRevision, fresh.MutationRevision);
        Assert.Equal(3, fresh.AdvancementEntries.Single().Level);
        var history = await reloaded.GetSpellAcquisitionReceiptsAsync(characterId);
        Assert.Equal(2, history.Count);
        Assert.All(history, receipt => Assert.Equal(grant, receipt.GrantOccurrenceId));
        var accepted = await reloaded.GetVerifiedEventIdsAsync(characterId);
        var receipts = await reloaded.GetEarnedClassLevelReceiptsAsync(characterId);
        var saved = new CharacterStateView(characterId, false, null, new(0, 0), [], [], [],
            RulesInputs: fresh.RulesInputs.Where(x => x.Kind is CharacterRulesInputKind.Choice or CharacterRulesInputKind.KnownSpell)
                .Select(x => new CharacterRulesInputStateView(x.Id,
                    x.Kind == CharacterRulesInputKind.KnownSpell ? CharacterRulesInputKinds.KnownSpell : CharacterRulesInputKinds.Choice,
                    x.Key, x.IntegerValue, x.BooleanValue, x.TextValue, x.CreatedAt, x.UpdatedAt)).ToArray(),
            MutationRevision: fresh.MutationRevision);
        Assert.Equal("equipment.weapon.battleaxe", Assert.Single(NativeEquipmentChoicePresentation.ReadSelections(saved)[selectionKey]));
        Assert.Equal("equipment.tool.example", NativeEquipmentChoicePresentation.ReadDuplicateSelections(saved)[duplicateKey]);
        var input = new NativeMagicClassInput(JsonSerializer.SerializeToNode(new {
            rulesetId = "first-party-001", fingerprint, advancements = new[] {
                new { classId, occurrenceId = occurrence.ToString("D"), level = 3 }
            }
        })!.AsObject(), null, null);
        var verified = input.VerifiedSpellState(saved, history, accepted, false, receipts);
        Assert.NotNull(verified);
        Assert.Single(verified!["additionalGrants"]!.AsArray());
        Assert.Equal(2, verified["consumedOpportunityIds"]!.AsArray().Count);
        Assert.Null(input.VerifiedSpellState(saved, history, accepted, false, []));
    }

    [Fact]
    public async Task OrdinaryCastingStateSharesVerifiedBatchAndReplayBoundary()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var options = database.CreateOptions();
        var characterId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        await using var db = new CharacterSheetDbContext(options);
        await db.Database.MigrateAsync();
        await new PostgresCharacterSheetStore(db).GetOrCreateAsync(characterId);
        var store = new PostgresCharacterStateStore(db);
        await store.SetCurrentHitPointsAsync(characterId, 10, now);
        await store.SetRulesInputAsync(characterId, CharacterRulesInputKind.Resource,
            "resource.pact-magic", 0, null, null, now);
        var root = (await store.GetAsync(characterId))!;
        var initial = new CharacterOrdinaryCastingState("spell-points", 30, 0);
        var initialized = (await store.CommitVerifiedIntegerBatchAsync(characterId,
            new(root.MutationRevision, ["magic-init"], [], OrdinaryCasting: new(null, initial)), now))!;
        var spent = initial with { Points = 21, HighTierMask = 1 };
        var spend = new CharacterVerifiedIntegerBatch(initialized.MutationRevision,
            ["cast", "payment"], [], OrdinaryCasting: new(initial, spent));
        var committed = (await store.CommitVerifiedIntegerBatchAsync(characterId, spend, now))!;
        Assert.Equal(spent.Encode(), committed.RulesInputs.Single(
            x => x.Key == CharacterOrdinaryCastingState.Key).TextValue);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.CommitVerifiedIntegerBatchAsync(characterId,
                spend with { ExpectedRevision = committed.MutationRevision }, now));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.SetRulesInputAsync(characterId, CharacterRulesInputKind.StringFact,
                CharacterOrdinaryCastingState.Key, null, null, initial.Encode(), now));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.SetRulesInputAsync(characterId, CharacterRulesInputKind.Resource,
                "resource.spell-points", 133, null, null, now));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.SetRulesInputAsync(characterId, CharacterRulesInputKind.Choice,
                "spellcasting.resource-system", null, null, "spell-slots", now));

        var recovered = spent with { Points = 133, HighTierMask = 0 };
        var rest = new CharacterVerifiedIntegerBatch(committed.MutationRevision,
            ["long-rest", "ordinary-recovery", "pact-recovery"],
            [new(CharacterIntegerStateMutationTarget.CurrentHitPoints,
                CharacterIntegerStateMutationOperation.Set, 20, ExpectedValue: 10),
             new(CharacterIntegerStateMutationTarget.Resource,
                CharacterIntegerStateMutationOperation.Set, 2, "resource.pact-magic", 1)],
            OrdinaryCasting: new(spent, recovered));
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.CommitVerifiedIntegerBatchAsync(characterId, rest, now));
        var unchanged = (await store.GetAsync(characterId))!;
        Assert.Equal(10, unchanged.CurrentHitPoints);
        Assert.Equal(spent.Encode(), unchanged.RulesInputs.Single(
            x => x.Key == CharacterOrdinaryCastingState.Key).TextValue);
        // Correcting the rejected plan must not encounter a consumed receipt.
        var fixedRest = rest with { Mutations =
            [rest.Mutations[0], rest.Mutations[1] with { ExpectedValue = 0 }] };
        var rested = (await store.CommitVerifiedIntegerBatchAsync(characterId, fixedRest, now))!;
        Assert.Equal(20, rested.CurrentHitPoints);
        Assert.Equal(2, rested.RulesInputs.Single(x => x.Key == "resource.pact-magic").IntegerValue);
        await using var freshDb = new CharacterSheetDbContext(options);
        var fresh = (await new PostgresCharacterStateStore(freshDb).GetAsync(characterId))!;
        Assert.Equal(recovered.Encode(), fresh.RulesInputs.Single(
            x => x.Key == CharacterOrdinaryCastingState.Key).TextValue);
        Assert.DoesNotContain(fresh.RulesInputs, x => CharacterOrdinaryCastingState.IsLegacyOrdinary(x.Key));
    }

    [Fact]
    public async Task OrdinaryCastingInitializationRefusesExistingLegacyBalance()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var options = database.CreateOptions();
        var characterId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        await using var db = new CharacterSheetDbContext(options);
        await db.Database.MigrateAsync();
        await new PostgresCharacterSheetStore(db).GetOrCreateAsync(characterId);
        var store = new PostgresCharacterStateStore(db);
        await store.SetRulesInputAsync(characterId, CharacterRulesInputKind.Resource,
            "resource.spell-points", 1, null, null, now);
        var root = (await store.GetAsync(characterId))!;
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.CommitVerifiedIntegerBatchAsync(characterId,
                new(root.MutationRevision, ["magic-init"], [], OrdinaryCasting:
                    new(null, new CharacterOrdinaryCastingState("spell-points", 27, 0))), now));
        var saved = (await store.GetAsync(characterId))!;
        Assert.Equal(1, saved.RulesInputs.Single(x => x.Key == "resource.spell-points").IntegerValue);
        Assert.DoesNotContain(saved.RulesInputs, x => x.Key == CharacterOrdinaryCastingState.Key);
    }

    [Fact]
    public async Task VerifiedRecoveryBatchRejectsChangedValueWithoutRecordingEvents()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var options = database.CreateOptions();
        var characterId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        await using var db = new CharacterSheetDbContext(options);
        await db.Database.MigrateAsync();
        await new PostgresCharacterSheetStore(db).GetOrCreateAsync(characterId);
        var store = new PostgresCharacterStateStore(db);
        await store.SetCurrentHitPointsAsync(characterId, 10, now);
        await store.SetRulesInputAsync(characterId, CharacterRulesInputKind.Resource,
            "resource.pact-magic", 1, null, null, now);
        var revision = (await store.GetAsync(characterId))!.MutationRevision;
        var batch = new CharacterVerifiedIntegerBatch(revision, ["rest"],
            [new(CharacterIntegerStateMutationTarget.CurrentHitPoints,
                CharacterIntegerStateMutationOperation.Set, 18, ExpectedValue: 10),
             new(CharacterIntegerStateMutationTarget.Resource,
                CharacterIntegerStateMutationOperation.Set, 2, "resource.pact-magic", 0)]);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.CommitVerifiedIntegerBatchAsync(characterId, batch, now));
        var after = (await store.GetAsync(characterId))!;
        Assert.Equal(revision, after.MutationRevision);
        Assert.Equal(10, after.CurrentHitPoints);
        Assert.Equal(1, after.RulesInputs.Single(x => x.Key == "resource.pact-magic").IntegerValue);
        // Same event remains available after the rejected candidate.
        var corrected = batch with { Mutations =
            [batch.Mutations[0], batch.Mutations[1] with { ExpectedValue = 1 }] };
        Assert.Equal(18, (await store.CommitVerifiedIntegerBatchAsync(characterId, corrected, now))!.CurrentHitPoints);
    }

    [Fact]
    public async Task NativeHealthMigrationConservesBalancesAndPersistsGrantAtomically()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var options = database.CreateOptions();
        var characterId = Guid.NewGuid();
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        await using var db = new CharacterSheetDbContext(options);
        await db.Database.MigrateAsync();
        await new PostgresCharacterSheetStore(db).GetOrCreateAsync(characterId);
        var store = new PostgresCharacterStateStore(db);
        await store.SetRulesInputAsync(characterId, CharacterRulesInputKind.Resource,
            CharacterNativeHealthKeys.LegacyAggregate, 3, null, null, now);
        await store.SetRulesInputAsync(characterId, CharacterRulesInputKind.Resource,
            CharacterNativeHealthKeys.LegacyTemporary, 4, null, null, now);
        var root = (await store.GetAsync(characterId))!;
        CharacterHealthStoredInput[] saved =
        [
            new(CharacterNativeHealthKeys.LegacyAggregate, new(3)),
            new(CharacterNativeHealthKeys.LegacyTemporary, new(4))
        ];
        CharacterHealthPoolEntitlement[] pools =
        [
            new(first, "class.warlock", 8, 3),
            new(second, "class.other", 10, 2)
        ];
        var dice = CharacterNativeHealthMigration.PlanDice(saved, pools, [new(first, 2), new(second, 1)]);
        var temp = CharacterNativeHealthMigration.PlanTemporary(saved, "blessing-event");
        Assert.Equal("resolved", dice.Status);
        Assert.Equal("resolved", temp.Status);
        var batch = new CharacterVerifiedIntegerBatch(root.MutationRevision, ["migration"], [],
            dice.Changes.Concat(temp.Changes).ToArray());
        var migrated = (await store.CommitVerifiedIntegerBatchAsync(characterId, batch, now))!;
        Assert.DoesNotContain(migrated.RulesInputs, x => x.Key == CharacterNativeHealthKeys.LegacyAggregate ||
            x.Key == CharacterNativeHealthKeys.LegacyTemporary);
        Assert.Equal(2, migrated.RulesInputs.Single(x => x.Key == CharacterNativeHealthKeys.HitDie(first)).IntegerValue);
        Assert.Equal(1, migrated.RulesInputs.Single(x => x.Key == CharacterNativeHealthKeys.HitDie(second)).IntegerValue);
        Assert.Equal(4, migrated.RulesInputs.Single(x => x.Key == CharacterNativeHealthKeys.TemporaryHitPoints).IntegerValue);
        Assert.Equal("blessing-event", migrated.RulesInputs.Single(x => x.Key == CharacterNativeHealthKeys.TemporaryGrant).TextValue);
        await Assert.ThrowsAsync<InvalidOperationException>(() => store.SetRulesInputAsync(characterId,
            CharacterRulesInputKind.Resource, CharacterNativeHealthKeys.HitDie(first), 3, null, null, now));
        var invalid = new CharacterVerifiedIntegerBatch(migrated.MutationRevision, ["bad-expiry"], [],
            [new(CharacterNativeHealthKeys.TemporaryHitPoints, new(4), new(0))]);
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.CommitVerifiedIntegerBatchAsync(characterId, invalid, now));
        var expiry = invalid with { HealthInputs =
            [invalid.HealthInputs![0], new(CharacterNativeHealthKeys.TemporaryGrant, new(TextValue: "blessing-event"), null)] };
        var expired = (await store.CommitVerifiedIntegerBatchAsync(characterId, expiry, now))!;
        Assert.Equal(0, expired.RulesInputs.Single(x => x.Key == CharacterNativeHealthKeys.TemporaryHitPoints).IntegerValue);
        Assert.DoesNotContain(expired.RulesInputs, x => x.Key == CharacterNativeHealthKeys.TemporaryGrant);
    }

    [Fact]
    public async Task CharacterDeletionCascadesRoutineStateWhileCampaignDeletionDoesNot()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var options = database.CreateOptions();
        var characterId = Guid.NewGuid();

        await using (var setup = new CharacterSheetDbContext(options))
        {
            await setup.Database.MigrateAsync();
            await new PostgresCharacterSheetStore(setup).GetOrCreateAsync(characterId);
            var stateStore = new PostgresCharacterStateStore(setup);
            await stateStore.AddInventoryItemOccurrenceAsync(
                characterId,
                "item:rope",
                DateTimeOffset.UtcNow);
            await stateStore.AddNoteAsync(
                characterId,
                "Keep this through Campaign deletion.",
                DateTimeOffset.UtcNow.AddSeconds(1));

            var processor = new CharacterSheetLifecycleProcessor(setup, TimeProvider.System);
            Assert.Equal(
                LifecycleProcessingStatus.Processed,
                await processor.ProcessAsync(new ToolLifecycleContext(
                    1,
                    "character-sheet",
                    Guid.NewGuid(),
                    ToolLifecycleEventTypes.CampaignDeleted,
                    Guid.NewGuid(),
                    DateTimeOffset.UtcNow)));

            Assert.Equal(1, await setup.InventoryItemOccurrences.CountAsync());
            Assert.Equal(1, await setup.CharacterNotes.CountAsync());
        }

        await using (var deletion = new CharacterSheetDbContext(options))
        {
            var processor = new CharacterSheetLifecycleProcessor(deletion, TimeProvider.System);
            Assert.Equal(
                LifecycleProcessingStatus.Processed,
                await processor.ProcessAsync(new ToolLifecycleContext(
                    1,
                    "character-sheet",
                    Guid.NewGuid(),
                    ToolLifecycleEventTypes.CharacterDeleted,
                    characterId,
                    DateTimeOffset.UtcNow)));

            Assert.Equal(0, await deletion.CharacterSheets.CountAsync());
            Assert.Equal(0, await deletion.InventoryItemOccurrences.CountAsync());
            Assert.Equal(0, await deletion.CharacterNotes.CountAsync());
        }
    }
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ConcurrentOrdinaryEquipmentUpdatesCannotEquipTwoOfSameKind(bool shield)
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var options = database.CreateOptions();
        var characterId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        Guid first, second;
        await using (var setup = new CharacterSheetDbContext(options))
        {
            await setup.Database.MigrateAsync();
            await new PostgresCharacterSheetStore(setup).GetOrCreateAsync(characterId);
            var store = new PostgresCharacterStateStore(setup);
            await store.AddInventoryItemOccurrenceAsync(characterId,
                shield ? "baseitem.shield" : "baseitem.chain-mail", now);
            await store.AddInventoryItemOccurrenceAsync(characterId,
                shield ? "baseitem.heavy-shield" : "baseitem.plate-armor", now);
            var root = (await store.GetAsync(characterId))!;
            first = root.InventoryItemOccurrences.First().Id;
            second = root.InventoryItemOccurrences.Last().Id;
        }

        async Task<bool> Equip(Guid occurrence)
        {
            await using var context = new CharacterSheetDbContext(options);
            var store = new PostgresCharacterStateStore(context);
            try
            {
                return await store.UpdateInventoryItemOccurrenceAsync(characterId, occurrence, 1,
                    true, true, false, null, now.AddSeconds(1), armorManufacturedSizeIndex: shield ? null : 0,
                    shieldUsableOrdinaryUnmodified: shield ? true : null) is not null;
            }
            catch (ArgumentException error) when (error.Message.StartsWith("Remove the equipped", StringComparison.Ordinal))
            { return false; }
        }

        var results = await Task.WhenAll(Equip(first), Equip(second));
        Assert.Single(results.Where(result => result));
        await using var verify = new CharacterSheetDbContext(options);
        var saved = (await new PostgresCharacterStateStore(verify).GetAsync(characterId))!;
        Assert.Equal(2, saved.InventoryItemOccurrences.Count);
        Assert.Single(saved.InventoryItemOccurrences.Where(item => item.IsEquipped));
    }

    [Fact]
    public async Task InventoryTransactionReceiptSurvivesRetryAndRemoval()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var options = database.CreateOptions();
        var characterId = Guid.NewGuid();
        var operationId = Guid.NewGuid();
        var additions = new[] {
            new CharacterInventoryAddition(null, "Antenna", 1),
            new CharacterInventoryAddition(null, "Hide", 2)
        };
        await using (var setup = new CharacterSheetDbContext(options))
        {
            await setup.Database.MigrateAsync();
            await new PostgresCharacterSheetStore(setup).GetOrCreateAsync(characterId);
        }

        async Task Apply()
        {
            await using var context = new CharacterSheetDbContext(options);
            await new PostgresCharacterStateStore(context).ApplyInventoryTransactionAsync(
                characterId, [], additions, DateTimeOffset.UtcNow, operationId: operationId);
        }

        // Concurrent identical submissions and a subsequent fresh context
        // must observe one logical award, not three independent additions.
        await Task.WhenAll(Apply(), Apply());
        await Apply();
        await using (var check = new CharacterSheetDbContext(options))
        {
            var state = new PostgresCharacterStateStore(check);
            var saved = (await state.GetAsync(characterId))!;
            Assert.Equal(2, saved.InventoryItemOccurrences.Count);
            var antenna = Assert.Single(saved.InventoryItemOccurrences, x => x.CustomName == "Antenna");
            Assert.Equal(1, antenna.Quantity);
            Assert.Equal(2, Assert.Single(saved.InventoryItemOccurrences, x => x.CustomName == "Hide").Quantity);
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                state.ApplyInventoryTransactionAsync(characterId, [],
                    [new CharacterInventoryAddition(null, "Antenna", 2)],
                    DateTimeOffset.UtcNow, operationId: operationId));
            await state.RemoveInventoryItemOccurrenceAsync(characterId, antenna.Id, DateTimeOffset.UtcNow);
        }
        await Apply();
        await using var final = new CharacterSheetDbContext(options);
        var remaining = (await new PostgresCharacterStateStore(final).GetAsync(characterId))!;
        Assert.Equal("Hide", Assert.Single(remaining.InventoryItemOccurrences).CustomName);
    }

}
