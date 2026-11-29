using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Application.RulesCore;
using CharacterSheet.Application.Site;
using CharacterSheet.Domain.Characters;
using CharacterSheet.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace CharacterSheet.IntegrationTests;

public sealed class LifeExperiencePersistenceTests
{
    private const string Ruleset = "first-party-001";
    private const string Fingerprint = "fixture-content";
    private const string SkillChoice = "upbringing.street-raised/street-raised-formative-skill";
    private const string LanguageChoice = "background.sage/sage-learned-language";
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);
    private static LifeExperienceDraftProposal Proposal(string background = "background.sage") =>
        new("upbringing.street-raised", background,
            new Dictionary<string, string[]> { [SkillChoice] = ["skill.perception"] },
            new Dictionary<string, string>());
    private static string Evidence(LifeExperienceDraftProposal proposal) =>
        JsonSerializer.Serialize(new LifeExperienceChoiceEvidence(Ruleset, Fingerprint, proposal.Selections), Wire);

    [Fact]
    public async Task SourceChoicesPersistAndRacingSavesDoNotReplaceTheWinningDraft()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var options = database.CreateOptions();
        var id = Guid.NewGuid();
        await using (var setup = new CharacterSheetDbContext(options))
        {
            await setup.Database.MigrateAsync();
            await new PostgresCharacterSheetStore(setup).GetOrCreateAsync(id);
        }
        long revision;
        await using (var first = new CharacterSheetDbContext(options))
        {
            var store = new PostgresCharacterLifeExperienceDraftStore(first);
            var root = (await store.GetAsync(id, default))!;
            var proposal = Proposal();
            var saved = await store.SaveAsync(id, root.MutationRevision, proposal.UpbringingId,
                proposal.BackgroundId, Evidence(proposal), DateTimeOffset.UtcNow, default);
            Assert.NotNull(saved);
            revision = saved.MutationRevision;
            Assert.True(revision > root.MutationRevision);
        }
        await using (var second = new CharacterSheetDbContext(options))
        {
            var store = new PostgresCharacterLifeExperienceDraftStore(second);
            var view = CharacterLifeExperienceDraftService.View((await store.GetAsync(id, default))!, false);
            Assert.Equal(revision, view.Revision);
            Assert.Equal("upbringing.street-raised", view.Proposal.UpbringingId);
            Assert.Equal("background.sage", view.Proposal.BackgroundId);
            Assert.Equal("skill.perception", Assert.Single(view.Proposal.Selections[SkillChoice]));
            Assert.False(view.Committed);
            Assert.Null(await store.SaveAsync(id, revision - 1, "upbringing.street-raised",
                "background.criminal", Evidence(Proposal()), DateTimeOffset.UtcNow, default));
        }
        await using var writerA = new CharacterSheetDbContext(options);
        await using var writerB = new CharacterSheetDbContext(options);
        var criminal = Proposal("background.criminal");
        var sage = Proposal() with { Selections = new Dictionary<string, string[]>
            { [SkillChoice] = ["skill.perception"], [LanguageChoice] = ["language.common"] } };
        var winners = await Task.WhenAll(
            new PostgresCharacterLifeExperienceDraftStore(writerA).SaveAsync(id, revision, criminal.UpbringingId,
                criminal.BackgroundId, Evidence(criminal), DateTimeOffset.UtcNow, default),
            new PostgresCharacterLifeExperienceDraftStore(writerB).SaveAsync(id, revision, sage.UpbringingId,
                sage.BackgroundId, Evidence(sage), DateTimeOffset.UtcNow, default));
        Assert.Single(winners.Where(root => root is not null));
        await using var check = new CharacterSheetDbContext(options);
        var final = CharacterLifeExperienceDraftService.View(
            (await new PostgresCharacterLifeExperienceDraftStore(check).GetAsync(id, default))!, false);
        Assert.Equal("skill.perception", Assert.Single(final.Proposal.Selections[SkillChoice]));
        Assert.Equal(final.Proposal.BackgroundId == "background.sage", final.Proposal.Selections.ContainsKey(LanguageChoice));
    }

    [Fact]
    public async Task CachedTrackedRootDoesNotBypassDatabaseRevisionCheck()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var options = database.CreateOptions();
        var id = Guid.NewGuid();
        await using var stale = new CharacterSheetDbContext(options);
        await stale.Database.MigrateAsync();
        await new PostgresCharacterSheetStore(stale).GetOrCreateAsync(id);
        var cached = await stale.CharacterSheets.SingleAsync(value => value.CharacterId == id);
        var revision = cached.MutationRevision;
        await using (var winner = new CharacterSheetDbContext(options))
        {
            var proposal = Proposal("background.criminal");
            Assert.NotNull(await new PostgresCharacterLifeExperienceDraftStore(winner)
                .SaveAsync(id, revision, proposal.UpbringingId, proposal.BackgroundId,
                    Evidence(proposal), DateTimeOffset.UtcNow, default));
        }
        var losing = Proposal();
        Assert.Null(await new PostgresCharacterLifeExperienceDraftStore(stale)
            .SaveAsync(id, revision, losing.UpbringingId, losing.BackgroundId,
                Evidence(losing), DateTimeOffset.UtcNow, default));
        var stored = (await new PostgresCharacterLifeExperienceDraftStore(stale).GetAsync(id, default))!;
        Assert.Equal("background.criminal", CharacterLifeExperienceDraftService.View(stored, false).Proposal.BackgroundId);
    }

    [Fact]
    public async Task DraftServiceRejectsUnownedArchivedAndUnauthorizedInventoryWithoutLosingSavedChoices()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var options = database.CreateOptions();
        var id = Guid.NewGuid();
        await using var db = new CharacterSheetDbContext(options);
        await db.Database.MigrateAsync();
        await new PostgresCharacterSheetStore(db).GetOrCreateAsync(id);
        var store = new PostgresCharacterLifeExperienceDraftStore(db);
        var current = (await store.GetAsync(id, default))!;
        var gateway = new CatalogGateway();
        CharacterLifeExperienceDraftService Service(SiteCharacterAccessStatus status, bool archived = false) =>
            new(new Access(id, status, archived), store, gateway, TimeProvider.System);
        var proposal = Proposal();
        var unauthorized = await Service(SiteCharacterAccessStatus.NotFoundOrNotOwned)
            .SaveAsync(id, current.MutationRevision, Ruleset, Fingerprint, proposal, default);
        Assert.Equal(LifeExperienceDraftStatus.NotFound, unauthorized.Status);
        var archived = await Service(SiteCharacterAccessStatus.Authorized, true)
            .SaveAsync(id, current.MutationRevision, Ruleset, Fingerprint, proposal, default);
        Assert.Equal(LifeExperienceDraftStatus.ReadOnly, archived.Status);
        var saved = await Service(SiteCharacterAccessStatus.Authorized)
            .SaveAsync(id, current.MutationRevision, Ruleset, Fingerprint, proposal, default);
        Assert.Equal(LifeExperienceDraftStatus.Ready, saved.Status);
        var forged = proposal with { StartingItemIds = new Dictionary<string, string>
            { ["background.sage/item/0"] = "item.unverified" } };
        var rejected = await Service(SiteCharacterAccessStatus.Authorized)
            .SaveAsync(id, saved.Draft!.Revision, Ruleset, Fingerprint, forged, default);
        Assert.Equal(LifeExperienceDraftStatus.InventoryVerificationUnavailable, rejected.Status);
        var changed = await Service(SiteCharacterAccessStatus.Authorized)
            .SaveAsync(id, saved.Draft.Revision, Ruleset, "stale", proposal, default);
        Assert.Equal(LifeExperienceDraftStatus.Conflict, changed.Status);
        var reloaded = await Service(SiteCharacterAccessStatus.Authorized).GetAsync(id, default);
        Assert.Equal(saved.Draft.Revision, reloaded.Draft!.Revision);
        Assert.Equal("skill.perception", Assert.Single(reloaded.Draft.Proposal.Selections[SkillChoice]));
        Assert.Empty(reloaded.Draft.Proposal.StartingItemIds);
    }

    [Fact]
    public async Task VerifiedParticipantStagesOnceRollsBackAndPreservesEarnedSourcesAcrossAdvancement()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var options = database.CreateOptions();
        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        var proposal = Proposal();
        await using (var setup = new CharacterSheetDbContext(options))
        {
            await setup.Database.MigrateAsync();
            await new PostgresCharacterSheetStore(setup).GetOrCreateAsync(id);
        }
        await using (var setup = new CharacterSheetDbContext(options))
        {
            var store = new PostgresCharacterLifeExperienceDraftStore(setup);
            var root = (await store.GetAsync(id, default))!;
            Assert.NotNull(await store.SaveAsync(id, root.MutationRevision, proposal.UpbringingId,
                proposal.BackgroundId, Evidence(proposal), now, default));
        }
        await using (var setup = new CharacterSheetDbContext(options))
        {
            // Fixture-only committed Origin; this test exercises the local
            // transaction participant, not native grant authorization.
            var origin = await new PostgresCharacterAuthorizedOriginStore(setup).CommitVerifiedAsync(
                new VerifiedOriginPersistenceCommand(id, Ruleset, Fingerprint,
                    """{"id":"origin:fixture","underlying":{},"current":{}}""", 0, null,
                    "test:origin", "rule.creature-origination", "biological", "fixture", "fixture:origin", now));
            Assert.Equal(AuthorizedOriginStoreStatus.Applied, origin.Status);
        }
        VerifiedLifeExperienceGrantPlan plan;
        await using (var load = new CharacterSheetDbContext(options))
        {
            var root = (await new PostgresCharacterLifeExperienceDraftStore(load).GetAsync(id, default))!;
            var sources = root.FoundationalSelections.Select(selection => new
            {
                sourceId = selection.RuleConceptKey,
                occurrenceId = VerifiedLifeExperienceGrantPlan.Occurrence(selection.Id, selection.RuleConceptKey),
                inherited = false
            }).ToArray();
            var source = sources.Single(s => s.sourceId == proposal.BackgroundId);
            // Synthetic VERIFIED response solely for the persistence fixture.
            // No test item is published or substituted into the native package.
            var native = JsonSerializer.SerializeToElement(new
            {
                status = "resolved", sources, selectedPaths = Array.Empty<object>(),
                earnedProjection = new
                {
                    grants = new[] { new { source.sourceId, source.occurrenceId,
                        benefitId = "sage-history", kind = "skill-training", targetId = "skill.history",
                        ranks = 0, proficient = true } },
                    competencyGrants = Array.Empty<object>(), equipmentReplacements = Array.Empty<object>(),
                    equipment = new { status = "resolved", qualifications = Array.Empty<object>() },
                    startingItems = new[] { new { key = "background.sage/item/0", verifiedItemId = "item.fixture", quantity = 2 } },
                    currency = new[] { new { source.sourceId, source.occurrenceId, currency = "gp", quantity = 10 } }
                }
            }, Wire);
            plan = new(id, root.MutationRevision, 1, Ruleset, Fingerprint, proposal, native);
        }
        var requestId = Guid.NewGuid();
        await using (var transactionDb = new CharacterSheetDbContext(options))
        {
            await Assert.ThrowsAsync<InvalidOperationException>(() => PostgresCharacterLifeExperienceGrantStager
                .StageAsync(transactionDb, requestId, plan, now));
            await using var transaction = await transactionDb.Database.BeginTransactionAsync();
            Assert.False(await PostgresCharacterLifeExperienceGrantStager.StageAsync(transactionDb,
                requestId, plan with { CharacterRevision = plan.CharacterRevision + 1 }, now));
            Assert.True(await PostgresCharacterLifeExperienceGrantStager.StageAsync(transactionDb, requestId, plan, now));
            await transactionDb.SaveChangesAsync();
            await transaction.RollbackAsync();
        }
        await using (var verify = new CharacterSheetDbContext(options))
        {
            var root = await verify.CharacterSheets.Include(r => r.InventoryItemOccurrences)
                .Include(r => r.CurrencyBalances).SingleAsync(r => r.CharacterId == id);
            Assert.Null(root.LifeExperienceGrantReceiptJson);
            Assert.Empty(root.InventoryItemOccurrences);
            Assert.Empty(root.CurrencyBalances);
        }
        await using (var transactionDb = new CharacterSheetDbContext(options))
        {
            // Exercise the actual B/C adapter in the aggregate transaction,
            // still using a controlled verified-plan fixture, not a production grant.
            var request = new CharacterEstablishmentRequest(requestId, plan.CharacterRevision,
                plan.OriginRevision, null, Ruleset, Fingerprint);
            var participant = NativeLifeExperienceEstablishmentVerifier.CreateParticipant(plan);
            var aggregate = new VerifiedCharacterEstablishmentPlan(id, request, null, [participant], []);
            var store = new PostgresCharacterEstablishmentStore(transactionDb,
                [new PostgresLifeExperienceEstablishmentWriter(TimeProvider.System)]);
            Assert.Equal(CharacterEstablishmentStatus.Conflict,
                (await store.CommitVerifiedAsync(aggregate with
                {
                    Participants = [participant with { SourceRevision = "stale" }]
                }, now)).Status);
            Assert.Equal(CharacterEstablishmentStatus.Applied,
                (await store.CommitVerifiedAsync(aggregate, now)).Status);
            Assert.Equal(CharacterEstablishmentStatus.AlreadyApplied,
                (await store.CommitVerifiedAsync(aggregate, now.AddSeconds(1))).Status);
        }
        await using (var verify = new CharacterSheetDbContext(options))
        {
            var root = await verify.CharacterSheets.Include(r => r.InventoryItemOccurrences)
                .Include(r => r.CurrencyBalances).SingleAsync(r => r.CharacterId == id);
            var receipt = JsonSerializer.Deserialize<LifeExperienceGrantReceipt>(root.LifeExperienceGrantReceiptJson!, Wire)!;
            Assert.Equal(requestId, receipt.EstablishmentRequestId);
            Assert.Equal(2, Assert.Single(root.InventoryItemOccurrences).Quantity);
            Assert.Equal(10L, Assert.Single(root.CurrencyBalances).Amount);
            Assert.Equal(Assert.Single(root.InventoryItemOccurrences).Id,
                receipt.AwardedInventoryOccurrences["background.sage/item/0"]);
            var build = new PostgresCharacterBuildStore(verify);
            Assert.NotNull(await build.SetStartingClassAsync(id, "class.warlock", now.AddSeconds(1)));
        }
        await using (var verify = new CharacterSheetDbContext(options))
        {
            var root = (await new PostgresCharacterLifeExperienceDraftStore(verify).GetAsync(id, default))!;
            Assert.True(CharacterLifeExperienceDraftService.View(root, false).ReadOnly);
            Assert.NotNull(root.LifeExperienceGrantReceiptJson);
            Assert.Null(await new PostgresCharacterLifeExperienceDraftStore(verify).SaveAsync(id,
                root.MutationRevision, proposal.UpbringingId, "background.criminal", Evidence(proposal), now, default));
        }
    }

    [Fact]
    public async Task HistoricalFoundationalSelectionWithoutDraftEvidenceUsesActiveNativeCatalog()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        await using var db = new CharacterSheetDbContext(database.CreateOptions());
        await db.Database.MigrateAsync();
        var id = Guid.NewGuid();
        await new PostgresCharacterSheetStore(db).GetOrCreateAsync(id);
        var saved = await new PostgresCharacterBuildStore(db).SetFoundationalSelectionAsync(
            id, CharacterFoundationalSelectionCategory.Background, "background.sage", DateTimeOffset.UtcNow);
        Assert.NotNull(saved);
        var store = new PostgresCharacterLifeExperienceDraftStore(db);
        var before = (await store.GetAsync(id, default))!;
        Assert.Null(before.LifeExperienceDraftJson);
        var selection = Assert.Single(before.FoundationalSelections);
        var gateway = new CatalogGateway();
        var service = new CharacterLifeExperienceDraftService(
            new Access(id, SiteCharacterAccessStatus.Authorized, false), store, gateway, TimeProvider.System);
        var result = await service.ReadSavedTrainingAsync(id, before.MutationRevision, 0, default);
        Assert.NotNull(result);
        var request = gateway.LastTrainingRequest!.Value;
        Assert.Equal(Ruleset, request.GetProperty("rulesetId").GetString());
        Assert.Equal(Fingerprint, request.GetProperty("fingerprint").GetString());
        Assert.Equal("background.sage", request.GetProperty("proposal").GetProperty("backgroundId").GetString());
        Assert.Equal("", request.GetProperty("proposal").GetProperty("upbringingId").GetString());
        Assert.Empty(request.GetProperty("proposal").GetProperty("selections").EnumerateObject());
        Assert.Equal(selection.Id, request.GetProperty("savedSources").GetProperty("backgroundSelectionId").GetGuid());
        Assert.Equal("skill.history", result!["result"]!["resolvedTrainingGrants"]![0]!["targetId"]!.GetValue<string>());
        var after = (await store.GetAsync(id, default))!;
        Assert.Equal(before.MutationRevision, after.MutationRevision);
        Assert.Null(after.LifeExperienceDraftJson);
        Assert.Null(after.LifeExperienceGrantReceiptJson);
    }

    private sealed class Access(Guid id, SiteCharacterAccessStatus status, bool archived) : ISiteCharacterAccessGateway
    {
        public Task<SiteCharacterAccessResult> GetAuthorizedCharacterAsync(Guid characterId, CancellationToken token = default) =>
            Task.FromResult(status == SiteCharacterAccessStatus.Authorized && id == characterId
                ? SiteCharacterAccessResult.Authorized(new SiteCharacterProjection(id, "Fixture",
                    archived ? SiteCharacterLifecycleState.Archived : SiteCharacterLifecycleState.Active,
                    archived ? DateTimeOffset.UtcNow : null, []))
                : new SiteCharacterAccessResult(status));
    }

    private sealed class CatalogGateway : INativeRulesCoreGateway
    {
        public JsonElement? LastTrainingRequest { get; private set; }

        // A transport fixture: the native grant is supplied by the gateway,
        // not calculated in Sheet. Real native resolution is covered separately.
        public Task<JsonNode> VerifyNativeLifeExperiencePlanAsync(JsonElement request, CancellationToken token)
        {
            LastTrainingRequest = request.Clone();
            return Task.FromResult(JsonSerializer.SerializeToNode(new
            {
                contractVersion = 1, rulesetId = Ruleset, fingerprint = Fingerprint,
                characterId = request.GetProperty("characterId"),
                characterRevision = request.GetProperty("characterRevision"),
                originRevision = request.GetProperty("originRevision"),
                committed = false, previewOnly = true, supportedScope = "saved-source-training",
                result = new
                {
                    resolvedTrainingGrants = new[] { new { targetId = "skill.history", kind = "skill-training", proficient = true } }
                }
            }, Wire)!);
        }

        public Task<JsonNode> GetNativeRulesetAsync(CancellationToken token) =>
            Task.FromResult(JsonSerializer.SerializeToNode(new { rulesetId = Ruleset, fingerprint = Fingerprint }, Wire)!);
        public Task<JsonNode> SearchNativeOptionsAsync(string fingerprint, string category, string? query, int limit, int offset, CancellationToken token) =>
            Task.FromResult(JsonSerializer.SerializeToNode(new
            {
                rulesetId = Ruleset, fingerprint = Fingerprint, category, includesLifeExperienceHierarchy = true,
                options = new[] { new { id = query, kind = category, lifeExperience = new { selectable = true } } }
            }, Wire)!);
        public Task<JsonNode> EvaluateNativeAdvancementAsync(JsonElement request, CancellationToken token) =>
            throw new NotSupportedException();
        public Task<JsonNode> ProjectNativeCharacterAsync(JsonElement request, CancellationToken token) =>
            throw new NotSupportedException();
    }
}
