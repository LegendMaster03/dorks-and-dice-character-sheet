using CharacterSheet.Application.Characters;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Application.Site;
using CharacterSheet.Infrastructure.Persistence;
using CharacterSheet.Domain.Characters;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace CharacterSheet.IntegrationTests;

public sealed class CharacterEstablishmentPersistenceTests
{
    private const string Ruleset = "first-party-001";
    private const string Fingerprint = "fixture-native-catalog";
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 22, 0, 0, TimeSpan.Zero);

    // Controlled persistence fixture, NOT a native mechanical evaluation.
    private static VerifiedCharacterEstablishmentPlan Plan(Guid id, long revision,
        IReadOnlyList<VerifiedEstablishmentParticipantPlan>? participants = null)
    {
        var request = new CharacterEstablishmentRequest(Guid.NewGuid(), revision, 0, 1, Ruleset, Fingerprint);
        return new(id, request, new VerifiedOriginPersistenceCommand(
            id, Ruleset, Fingerprint, "{}", 0, 1, "construction:fixture",
            "rule.native-origination", "biological", "first-party",
            "fixture:verified", Now, ExpectedCharacterRevision: revision),
            participants ?? [], ["unpublished-equipment"]);
    }

    private static async Task<long> PrepareAsync(CharacterSheetDbContext db, Guid id)
    {
        await db.Database.MigrateAsync();
        await new PostgresCharacterSheetStore(db).GetOrCreateAsync(id);
        await new PostgresCharacterOriginDraftStore(db).SaveAsync(id, Ruleset,
            Fingerprint, "{}", 0, Now);
        return await Revision(db, id);
    }

    private static Task<long> Revision(CharacterSheetDbContext db, Guid id) =>
        db.CharacterSheets.AsNoTracking().Where(x => x.CharacterId == id)
            .Select(x => x.MutationRevision).SingleAsync();

    [Fact]
    public async Task EstablishOnceAndReplayExactReceiptAfterReload()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var id = Guid.NewGuid();
        VerifiedCharacterEstablishmentPlan plan;
        CharacterEstablishmentView receipt;
        await using (var db = new CharacterSheetDbContext(database.CreateOptions()))
        {
            await PrepareAsync(db, id);
            var state = new PostgresCharacterStateStore(db);
            await state.AddCustomInventoryItemOccurrenceAsync(id, "Existing item", 2, Now);
            await state.AddNoteAsync(id, "Existing note", Now);
            await state.SetAdvancementProgressAsync(id, 17, Now);
            db.ChangeTracker.Clear();
            plan = Plan(id, await Revision(db, id));
            var store = new PostgresCharacterEstablishmentStore(db, []);
            var result = await store.CommitVerifiedAsync(plan, Now);
            Assert.Equal(CharacterEstablishmentStatus.Applied, result.Status);
            receipt = result.Receipt!;
            Assert.True(receipt.CommittedCharacterRevision > plan.Request.ExpectedCharacterRevision);
            Assert.Equal(1, receipt.CommittedOriginRevision);
            Assert.Equal("unpublished-equipment", Assert.Single(receipt.DeferredContent));
        }

        await using var reload = new CharacterSheetDbContext(database.CreateOptions());
        var reopened = new PostgresCharacterEstablishmentStore(reload, []);
        var retry = await reopened.CommitVerifiedAsync(plan, Now.AddMinutes(1));
        Assert.Equal(CharacterEstablishmentStatus.AlreadyApplied, retry.Status);
        Assert.Equal(receipt.RequestId, retry.Receipt!.RequestId);
        Assert.Equal(receipt.EstablishedAt, retry.Receipt.EstablishedAt);
        Assert.Equal(receipt.CommittedCharacterRevision, retry.Receipt.CommittedCharacterRevision);
        Assert.Equal(CharacterEstablishmentStatus.Conflict,
            (await reopened.CommitVerifiedAsync(plan with
            { Request = plan.Request with { ExpectedOriginRevision = 1 }, InitialOrigin = null }, Now)).Status);
        Assert.Equal(CharacterEstablishmentStatus.AlreadyEstablished,
            (await reopened.CommitVerifiedAsync(plan with
            { Request = plan.Request with { RequestId = Guid.NewGuid() } }, Now)).Status);
        Assert.Single(await reload.OriginEventReceipts.ToArrayAsync());
        Assert.Single(await reload.EstablishmentReceipts.ToArrayAsync());
        var saved = await new PostgresCharacterStateStore(reload).GetAsync(id);
        Assert.NotNull(saved);
        Assert.Equal(17, saved.AdvancementProgress);
        Assert.Equal("Existing note", Assert.Single(saved.Notes).Content);
        var item = Assert.Single(saved.InventoryItemOccurrences);
        Assert.Equal("Existing item", item.CustomName);
        Assert.Equal(2, item.Quantity);
        Assert.Equal(receipt.CommittedCharacterRevision, await Revision(reload, id));
    }

    [Fact]
    public async Task ExistingOriginIsNotReissued()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var id = Guid.NewGuid();
        await using var db = new CharacterSheetDbContext(database.CreateOptions());
        var initial = Plan(id, await PrepareAsync(db, id));
        var origin = await new PostgresCharacterAuthorizedOriginStore(db)
            .CommitVerifiedAsync(initial.InitialOrigin!);
        Assert.Equal(AuthorizedOriginStoreStatus.Applied, origin.Status);
        var plan = initial with
        {
            Request = initial.Request with
            {
                ExpectedOriginRevision = 1,
                ExpectedCharacterRevision = await Revision(db, id)
            },
            InitialOrigin = null
        };
        Assert.Equal(CharacterEstablishmentStatus.Applied,
            (await new PostgresCharacterEstablishmentStore(db, []).CommitVerifiedAsync(plan, Now)).Status);
        Assert.Single(await db.OriginEventReceipts.ToArrayAsync());
        Assert.Equal(1, (await new PostgresCharacterAuthorizedOriginStore(db).GetAsync(id))!.Revision);
    }

    [Fact]
    public async Task StartingClassCanEarnItsReceiptWithoutClaimingWholeCharacterEstablishment()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var id = Guid.NewGuid();
        await using var db = new CharacterSheetDbContext(database.CreateOptions());
        var plan = Plan(id, await PrepareAsync(db, id));
        Assert.Equal(AuthorizedOriginStoreStatus.Applied,
            (await new PostgresCharacterAuthorizedOriginStore(db).CommitVerifiedAsync(plan.InitialOrigin!)).Status);
        var builds = new PostgresCharacterBuildStore(db);
        var root = (await builds.SetStartingClassAsync(id, "class.example", Now))!;
        var track = root.AdvancementEntries.Single().Id;
        var state = new PostgresCharacterStateStore(db);
        await state.SetHitPointGainAsync(id, track, 1, 8, Now);
        root = (await state.GetAsync(id))!;
        var decisions = new CharacterEarnedClassDecisions(Ruleset, 1,
            [new("example-choice", System.Text.Json.JsonSerializer.SerializeToElement(new { value = "example" }))]);
        var change = new CharacterVerifiedAdvancementChange("native-initial-class:fixture", track,
            "class.example", 0, 1, 8, new Dictionary<string, string>(), null, new string('a', 64),
            decisions, FinalizeStartingLevel: true);
        var casting = new CharacterOrdinaryCastingState("spell-points", 4, 0);
        var batch = new CharacterVerifiedIntegerBatch(root.MutationRevision, [change.EventId], [],
            ExpectedOriginRevision: 1, OrdinaryCasting: new(null, casting), Advancement: change);
        await Assert.ThrowsAsync<InvalidOperationException>(() => state.CommitVerifiedIntegerBatchAsync(id,
            batch with { ExpectedRevision = root.MutationRevision - 1 }, Now));
        Assert.Empty(await state.GetEarnedClassLevelReceiptsAsync(id));
        root = (await state.CommitVerifiedIntegerBatchAsync(id, batch, Now))!;
        Assert.Equal(1, Assert.Single(root.AdvancementEntries).Level);
        Assert.Equal(8, Assert.Single(root.HitPointGains).HitDieValue);
        Assert.Equal(casting.Encode(), Assert.Single(root.RulesInputs).TextValue);
        Assert.Empty(await db.EstablishmentReceipts.ToArrayAsync());
        Assert.Equal(change.Receipt(batch.ExpectedRevision).Encode(),
            Assert.Single(await state.GetEarnedClassLevelReceiptsAsync(id)).Encode());
        await Assert.ThrowsAsync<InvalidOperationException>(() => state.CommitVerifiedIntegerBatchAsync(id,
            batch with { ExpectedRevision = root.MutationRevision }, Now));
        await Assert.ThrowsAsync<InvalidOperationException>(() => builds.ClearStartingClassAsync(id, Now));
    }

    [Fact]
    public async Task StaleDraftFingerprintAndCharacterRevisionNeverPublishGrants()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var id = Guid.NewGuid();
        await using var db = new CharacterSheetDbContext(database.CreateOptions());
        var plan = Plan(id, await PrepareAsync(db, id));
        var store = new PostgresCharacterEstablishmentStore(db, []);
        await new PostgresCharacterOriginDraftStore(db).SaveAsync(id, Ruleset, "changed-catalog", "{}", 1, Now);
        Assert.Equal(CharacterEstablishmentStatus.Conflict, (await store.CommitVerifiedAsync(plan, Now)).Status);
        var changed = plan with
        {
            Request = plan.Request with { ExpectedDraftRevision = 2 },
            InitialOrigin = plan.InitialOrigin! with { ExpectedDraftRevision = 2 }
        };
        Assert.Equal(CharacterEstablishmentStatus.Conflict, (await store.CommitVerifiedAsync(changed, Now)).Status);
        await new PostgresCharacterOriginDraftStore(db).SaveAsync(id, Ruleset, Fingerprint, "{}", 2, Now);
        await new PostgresCharacterStateStore(db).SetAdvancementProgressAsync(id, 18, Now.AddMinutes(1));
        var stale = plan with
        {
            Request = plan.Request with { ExpectedDraftRevision = 3 },
            InitialOrigin = plan.InitialOrigin! with { ExpectedDraftRevision = 3 }
        };
        Assert.Equal(CharacterEstablishmentStatus.Conflict, (await store.CommitVerifiedAsync(stale, Now)).Status);
        Assert.Empty(await db.AuthorizedOrigins.ToArrayAsync());
        Assert.Empty(await db.OriginEventReceipts.ToArrayAsync());
        Assert.Empty(await db.EstablishmentReceipts.ToArrayAsync());
    }

    [Fact]
    public async Task ParticipantFailureRollsBackOriginEventAndParticipantWrites()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var id = Guid.NewGuid();
        await using var db = new CharacterSheetDbContext(database.CreateOptions());
        var revision = await PrepareAsync(db, id);
        var plan = Plan(id, revision, [new("fixture", "revision-1", "{}")]);
        var missing = new PostgresCharacterEstablishmentStore(db, []);
        Assert.Equal(CharacterEstablishmentStatus.VerificationUnavailable,
            (await missing.CommitVerifiedAsync(plan, Now)).Status);
        var failing = new PostgresCharacterEstablishmentStore(db, [new Participant(false)]);
        Assert.Equal(CharacterEstablishmentStatus.Conflict,
            (await failing.CommitVerifiedAsync(plan, Now)).Status);
        Assert.Empty(await db.AuthorizedOrigins.ToArrayAsync());
        Assert.Empty(await db.OriginEventReceipts.ToArrayAsync());
        Assert.Empty(await db.EstablishmentReceipts.ToArrayAsync());
        Assert.Equal(revision, await Revision(db, id));
        var success = new PostgresCharacterEstablishmentStore(db, [new Participant(true)]);
        Assert.Equal(CharacterEstablishmentStatus.Applied,
            (await success.CommitVerifiedAsync(plan, Now)).Status);
        Assert.Single(await db.OriginEventReceipts.ToArrayAsync());
        Assert.Contains("revision-1", (await success.GetAsync(id))!.ParticipantEvidenceJson);
    }

    [Fact]
    public async Task NoProviderAndUnauthorizedRequestsFailClosed()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var id = Guid.NewGuid();
        await using var db = new CharacterSheetDbContext(database.CreateOptions());
        var plan = Plan(id, await PrepareAsync(db, id));
        var store = new PostgresCharacterEstablishmentStore(db, []);
        var service = new CharacterEstablishmentService(new Access(id, SiteCharacterAccessStatus.Authorized),
            store, [], TimeProvider.System);
        Assert.Equal(CharacterEstablishmentStatus.NotRecorded, (await service.GetAsync(id)).Status);
        Assert.Equal(CharacterEstablishmentStatus.VerificationUnavailable,
            (await service.EstablishAsync(id, plan.Request)).Status);
        var denied = new CharacterEstablishmentService(new Access(id, SiteCharacterAccessStatus.NotFoundOrNotOwned),
            store, [], TimeProvider.System);
        Assert.Equal(CharacterEstablishmentStatus.NotFoundOrNotOwned,
            (await denied.EstablishAsync(id, plan.Request)).Status);
        Assert.Empty(await db.AuthorizedOrigins.ToArrayAsync());
    }

    private sealed class Participant(bool succeeds) : ICharacterEstablishmentParticipantWriter
    {
        public string ParticipantId => "fixture";
        public async Task<bool> StageAsync(CharacterSheetDbContext db, Guid characterId,
            CharacterEstablishmentRequest request, VerifiedEstablishmentParticipantPlan plan,
            CancellationToken cancellationToken)
        {
            // Exercise a real database write inside the encompassing transaction.
            await db.CharacterSheets.Where(x => x.CharacterId == characterId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.UpdatedAt, Now.AddMinutes(1)), cancellationToken);
            return succeeds;
        }
    }

    private sealed class Access(Guid id, SiteCharacterAccessStatus status) : ISiteCharacterAccessGateway
    {
        public Task<SiteCharacterAccessResult> GetAuthorizedCharacterAsync(Guid characterId,
            CancellationToken cancellationToken = default) =>
            Task.FromResult(status == SiteCharacterAccessStatus.Authorized
                ? SiteCharacterAccessResult.Authorized(
                    new SiteCharacterProjection(id, "Tester", SiteCharacterLifecycleState.Active, null, []))
                : new SiteCharacterAccessResult(status));
    }
}
