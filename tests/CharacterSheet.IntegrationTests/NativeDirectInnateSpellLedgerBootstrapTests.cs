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

/// <summary>
/// Exercises the real Character Sheet PostgreSQL source chain and CAS using
/// a test-only native HTTP response. Actual native course calculation is
/// independently verified in Rules Core host tests; this fake is never used
/// as a production evaluator.
/// </summary>
public sealed class NativeDirectInnateSpellLedgerBootstrapTests
{
    private const string Fingerprint = "catalog-1";
    private const string Draft = """
        {"id":"initial","intent":0,
         "method":{"ruleId":"rule.creature-origination","methodId":"biological"},
         "contributors":[],"candidates":[],"manifestations":[],
         "selectedSpeciesId":"species.human"}
        """;
    private const string Profile = """
        {"id":"origin:initial","proposalId":"initial",
         "underlying":{"speciesId":"species.human"},
         "current":{"speciesId":"species.human"}}
        """;
    private const string CourseHash =
        "7E2F9A1E2BF14579B23C95EE88A7A4E3E1E9FD63F3AA2DA37F96F41351BDB82A";
    private static readonly Guid User =
        Guid.Parse("0a0749af-56a3-4df6-bcc9-8a6fb7ced14c");

    private sealed class Site(Guid character) : ISiteCharacterAccessGateway
    {
        public Task<SiteCharacterAccessResult> GetAuthorizedCharacterAsync(
            Guid requested, CancellationToken ct = default) =>
            Task.FromResult(requested == character
                ? SiteCharacterAccessResult.Authorized(new(character,
                    "Verified owner", SiteCharacterLifecycleState.Active, null, []))
                : new SiteCharacterAccessResult(
                    SiteCharacterAccessStatus.NotFoundOrNotOwned));
    }
    private sealed class Actor : ICharacterInnateSpellActorSource
    {
        public Guid? GetActorUserId() => User;
    }

    private sealed class Native : INativeRulesCoreGateway
    {
        public int Calls { get; private set; }
        public JsonElement? LastRequest { get; private set; }
        public string SourceFingerprint { get; set; } = Fingerprint;
        public bool ValidResult { get; set; } = true;
        public bool MatchCurrentFingerprint { get; set; }
        public bool MatchCommittedProfile { get; set; } = true;
        public Func<Task>? DuringPreviewAsync { get; set; }
        public Task<JsonNode> GetNativeRulesetAsync(CancellationToken ct) =>
            Task.FromResult(JsonNode.Parse(JsonSerializer.Serialize(new
            {
                contractVersion = 1,
                rulesetId = "first-party-001",
                fingerprint = SourceFingerprint,
                capabilities = new { innateSpellLedgerBootstrap = "source-matched-preview" }
            }))!);
        public async Task<JsonNode> PreviewDirectInnateSpellLedgerBootstrapAsync(
            JsonElement request, CancellationToken ct)
        {
            Calls++;
            LastRequest = request.Clone();
            if (DuringPreviewAsync is not null)
                await DuringPreviewAsync();
            var resultFingerprint = MatchCurrentFingerprint ? SourceFingerprint : Fingerprint;
            return JsonNode.Parse(JsonSerializer.Serialize(new
            {
                contractVersion = 1,
                rulesetId = "first-party-001",
                fingerprint = resultFingerprint,
                previewOnly = true,
                committedOriginMatched = MatchCommittedProfile,
                result = new
                {
                    status = "resolved", previewOnly = true,
                    state = new
                    {
                        rulesetId = "first-party-001",
                        catalogFingerprint = resultFingerprint,
                        originProfileId = ValidResult ? "origin:initial" : "origin:forged",
                        proposalId = "initial",
                        characterLevel = 1,
                        projectionFingerprint = CourseHash,
                        revision = 0,
                        remainingFreeCasts = new Dictionary<string, int>
                        {
                            ["native:grant"] = 1
                        }
                    }
                }
            }))!;
        }
        public Task<JsonNode> SearchNativeOptionsAsync(string fingerprint,
            string category, string? query, int limit, int offset,
            CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonNode> EvaluateNativeAdvancementAsync(JsonElement request,
            CancellationToken ct) => throw new NotSupportedException();
        public Task<JsonNode> ProjectNativeCharacterAsync(JsonElement request,
            CancellationToken ct) => throw new NotSupportedException();
    }

    private static async Task PrepareAsync(CharacterSheetDbContext db, Guid id,
        bool withScores = true, string draftFingerprint = Fingerprint)
    {
        await db.Database.MigrateAsync();
        await new PostgresCharacterSheetStore(db).GetOrCreateAsync(id);
        var drafts = new PostgresCharacterOriginDraftStore(db);
        Assert.NotNull(await drafts.SaveAsync(id, "first-party-001",
            draftFingerprint, Draft, 0, DateTimeOffset.UtcNow));
        var origin = await new PostgresCharacterAuthorizedOriginStore(db)
            .CommitVerifiedAsync(new(id, "first-party-001", Fingerprint,
                Profile, 0, 1, "origin:initial", "rule.creature-origination",
                "biological", "first-party", "catalog:1", DateTimeOffset.UtcNow));
        Assert.Equal(AuthorizedOriginStoreStatus.Applied, origin.Status);

        var builds = new PostgresCharacterBuildStore(db);
        if (withScores)
        {
            foreach (var ability in new[]
                { "strength", "dexterity", "constitution", "intelligence", "wisdom", "charisma" })
                Assert.NotNull(await builds.SetBaseAbilityScoreInputAsync(
                    id, ability, 12, DateTimeOffset.UtcNow));
        }
        Assert.NotNull(await builds.ApplyClassAdvancementAsync(
            id, null, "class.warlock", 5, null, DateTimeOffset.UtcNow));
    }

    private static CharacterInnateSpellLedgerService Service(
        CharacterSheetDbContext db, Guid id, Native gateway)
    {
        var site = new Site(id);
        var origin = new PostgresCharacterAuthorizedOriginStore(db);
        var ledger = new PostgresCharacterInnateSpellLedgerStore(db);
        var evaluator = new NativeDirectInnateSpellLedgerEvaluator(
            new PostgresCharacterOriginDraftStore(db),
            new CharacterBuildService(site, new PostgresCharacterBuildStore(db),
                TimeProvider.System),
            new CharacterStateService(site, new PostgresCharacterStateStore(db),
                TimeProvider.System),
            gateway,
            new PostgresCharacterMutationRevisionReader(db));
        return new CharacterInnateSpellLedgerService(site, new Actor(),
            origin, ledger, evaluator, TimeProvider.System);
    }

    [Fact]
    public async Task TrustedDirectBootstrapFromSavedSourceCommitsOnceWithNativeEnvelope()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var id = Guid.NewGuid();
        await using var db = new CharacterSheetDbContext(database.CreateOptions());
        await PrepareAsync(db, id);
        // The adapter must not impose a 30-point gameplay ceiling that the
        // native calculation contract has not established.
        Assert.NotNull(await new PostgresCharacterBuildStore(db)
            .SetBaseAbilityScoreInputAsync(id, "strength", 35, DateTimeOffset.UtcNow));
        var gateway = new Native();
        var service = Service(db, id, gateway);

        var initialized = await service.ApplyAsync(id,
            CharacterInnateSpellLedgerAction.Initialize, null, null);
        Assert.Equal(CharacterInnateSpellLedgerStatus.Applied, initialized.Status);
        Assert.Equal(0, initialized.Revision);
        Assert.Equal(1, gateway.Calls);
        var sent = gateway.LastRequest!.Value;
        Assert.Equal("initial", sent.GetProperty("proposal").GetProperty("id").GetString());
        Assert.Equal("origin:initial",
            sent.GetProperty("committedProfile").GetProperty("id").GetString());
        Assert.Equal(6, sent.GetProperty("character").GetProperty("abilityScores")
            .EnumerateObject().Count());
        Assert.Equal(35, sent.GetProperty("character").GetProperty("abilityScores")
            .GetProperty("strength").GetInt32());
        Assert.Equal("class.warlock", sent.GetProperty("character")
            .GetProperty("advancements")[0].GetProperty("classId").GetString());
        Assert.Equal(Fingerprint, sent.GetProperty("fingerprint").GetString());

        var stored = await new PostgresCharacterInnateSpellLedgerStore(db).GetAsync(id);
        Assert.Equal(0, stored!.LedgerRevision);
        Assert.Equal(1, JsonDocument.Parse(stored.LedgerJson).RootElement
            .GetProperty("remainingFreeCasts").GetProperty("native:grant").GetInt32());
        Assert.Single(await new PostgresCharacterInnateSpellLedgerStore(db)
            .GetEventsAsync(id));
        var duplicate = await service.ApplyAsync(id,
            CharacterInnateSpellLedgerAction.Initialize, null, null);
        Assert.Equal(CharacterInnateSpellLedgerStatus.LedgerAlreadyInitialized,
            duplicate.Status);
        Assert.Equal(1, gateway.Calls);
        var noSpending = await service.ApplyAsync(id,
            CharacterInnateSpellLedgerAction.SpendFreeCast, "native:grant", 0);
        Assert.Equal(CharacterInnateSpellLedgerStatus.NativeUnresolved,
            noSpending.Status);
        Assert.Equal(1, gateway.Calls);
        Assert.Single(await new PostgresCharacterInnateSpellLedgerStore(db)
            .GetEventsAsync(id));
    }

    [Fact]
    public async Task OutdatedDraftFingerprintDoesNotInvalidateReevaluatedCommittedOrigin()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var id = Guid.NewGuid();
        await using var db = new CharacterSheetDbContext(database.CreateOptions());
        // Initial direct activation is allowed to re-evaluate an older draft
        // against current first-party native content. Its committed Origin
        // fingerprint, not the old draft hint, is the new bootstrap authority.
        await PrepareAsync(db, id, draftFingerprint: "historical-catalog");
        var gateway = new Native();
        var result = await Service(db, id, gateway).ApplyAsync(id,
            CharacterInnateSpellLedgerAction.Initialize, null, null);
        Assert.Equal(CharacterInnateSpellLedgerStatus.Applied, result.Status);
        Assert.Equal(1, gateway.Calls);
        Assert.Equal(Fingerprint, gateway.LastRequest!.Value
            .GetProperty("fingerprint").GetString());
        Assert.Equal(Fingerprint, (await new
            PostgresCharacterInnateSpellLedgerStore(db).GetAsync(id))!.Fingerprint);
    }

    [Fact]
    public async Task ChangedSourceDraftDisablesBootstrapRatherThanTrustingNewSelection()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var id = Guid.NewGuid();
        await using var db = new CharacterSheetDbContext(database.CreateOptions());
        await PrepareAsync(db, id);
        // Ordinary draft edits are already blocked after Origin activation.
        var attempted = await new PostgresCharacterOriginDraftStore(db).SaveAsync(
            id, "first-party-001", Fingerprint,
            Draft.Replace("species.human", "species.elf", StringComparison.Ordinal),
            1, DateTimeOffset.UtcNow);
        Assert.Null(attempted);

        // Simulate a legacy/out-of-band database modification to verify that
        // the evaluator does not treat a changed proposal as the committed
        // Origin's source. This is not a supported application write path.
        var changed = await db.CharacterOriginDrafts
            .Where(x => x.CharacterId == id)
            .ExecuteUpdateAsync(update => update
                .SetProperty(x => x.ProposalJson, Draft.Replace(
                    "species.human", "species.elf", StringComparison.Ordinal))
                .SetProperty(x => x.Revision, 2));
        Assert.Equal(1, changed);
        var gateway = new Native();
        var result = await Service(db, id, gateway).ApplyAsync(id,
            CharacterInnateSpellLedgerAction.Initialize, null, null);
        Assert.Equal(CharacterInnateSpellLedgerStatus.NativeUnresolved, result.Status);
        Assert.Equal(0, gateway.Calls);
        Assert.Null(await new PostgresCharacterInnateSpellLedgerStore(db).GetAsync(id));
    }

    [Theory]
    [InlineData("score")]
    [InlineData("class")]
    public async Task ConcurrentAggregateMutationDuringNativePreviewCannotBootstrapStaleCourse(
        string mutation)
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var id = Guid.NewGuid();
        await using (var setup = new CharacterSheetDbContext(database.CreateOptions()))
            await PrepareAsync(setup, id);
        await using var db = new CharacterSheetDbContext(database.CreateOptions());
        var revisionAtStart = (await new
            PostgresCharacterMutationRevisionReader(db).GetRevisionAsync(id))!.Value;
        var native = new Native
        {
            DuringPreviewAsync = async () =>
            {
                // Emulate a real independent writer racing the delegated
                // HTTP native calculation: there is no open ledger transaction
                // to hold the network request or obstruct editing.
                await using var writer = new CharacterSheetDbContext(
                    database.CreateOptions());
                var builds = new PostgresCharacterBuildStore(writer);
                if (mutation == "score")
                    Assert.NotNull(await builds.SetBaseAbilityScoreInputAsync(
                        id, "strength", 17, DateTimeOffset.UnixEpoch));
                else
                {
                    var current = await builds.GetAsync(id);
                    Assert.NotNull(current);
                    var warlock = Assert.Single(current!.AdvancementEntries,
                        entry => entry.Kind == CharacterAdvancementKind.Class);
                    Assert.NotNull(await builds.SetAdvancementLevelAsync(
                        id, warlock.Id, 2, DateTimeOffset.UnixEpoch));
                }
            }
        };
        var attempted = await Service(db, id, native).ApplyAsync(id,
            CharacterInnateSpellLedgerAction.Initialize, null, null);
        Assert.Equal(CharacterInnateSpellLedgerStatus.CharacterChanged,
            attempted.Status);
        Assert.Equal(1, native.Calls);
        Assert.Null(await new PostgresCharacterInnateSpellLedgerStore(db)
            .GetAsync(id));
        Assert.Empty(await new PostgresCharacterInnateSpellLedgerStore(db)
            .GetEventsAsync(id));
        Assert.True((await new PostgresCharacterMutationRevisionReader(db)
            .GetRevisionAsync(id)) > revisionAtStart);
    }

    [Fact]
    public async Task IncompleteAbilityInputsDoNotPreventNativeFixedPoolInitialization()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var id = Guid.NewGuid();
        await using var db = new CharacterSheetDbContext(database.CreateOptions());
        await PrepareAsync(db, id, withScores: false);
        var gateway = new Native();
        var result = await Service(db, id, gateway).ApplyAsync(id,
            CharacterInnateSpellLedgerAction.Initialize, null, null);
        Assert.Equal(CharacterInnateSpellLedgerStatus.Applied, result.Status);
        Assert.Equal(1, gateway.Calls);
        Assert.Empty(gateway.LastRequest!.Value.GetProperty("character")
            .GetProperty("abilityScores").EnumerateObject());
    }

    [Fact]
    public async Task HistoricalCommittedOriginCanInitializeAgainstMatchingCurrentReconstruction()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var id = Guid.NewGuid();
        await using var db = new CharacterSheetDbContext(database.CreateOptions());
        await PrepareAsync(db, id);
        var gateway = new Native { SourceFingerprint = "changed-catalog", MatchCurrentFingerprint = true };
        var service = Service(db, id, gateway);
        var result = await service.ApplyAsync(id, CharacterInnateSpellLedgerAction.Initialize, null, null);
        Assert.Equal(CharacterInnateSpellLedgerStatus.Applied, result.Status);
        Assert.Equal("changed-catalog", gateway.LastRequest!.Value.GetProperty("fingerprint").GetString());
        Assert.Equal("changed-catalog", gateway.LastRequest.Value.GetProperty("character").GetProperty("fingerprint").GetString());
        Assert.Equal(Fingerprint, (await new PostgresCharacterAuthorizedOriginStore(db).GetAsync(id))!.Fingerprint);
        var read = await service.GetAsync(id);
        Assert.Equal(CharacterInnateSpellLedgerStatus.Ready, read.Status);
        Assert.Equal("changed-catalog", read.Ledger!.Fingerprint);
        Assert.Equal(0, read.Ledger.LedgerRevision);
        // A subsequent catalog change must not reset the existing balance.
        gateway.SourceFingerprint = "later-catalog";
        var rejected = await service.ApplyAsync(id, CharacterInnateSpellLedgerAction.LongRest, null, 0);
        Assert.Equal(CharacterInnateSpellLedgerStatus.NativeUnresolved, rejected.Status);
        Assert.Equal("initialized-ledger-catalog-changed", rejected.Reason);
        Assert.Equal(read.Ledger.LedgerJson, (await service.GetAsync(id)).Ledger!.LedgerJson);
        Assert.Single(await new PostgresCharacterInnateSpellLedgerStore(db).GetEventsAsync(id));
    }

    [Fact]
    public async Task MismatchedNativeResultOrProfileCannotCreatePool()
    {
        await using var database = await PostgresTestDatabase.CreateAsync();
        var id = Guid.NewGuid();
        await using var db = new CharacterSheetDbContext(database.CreateOptions());
        await PrepareAsync(db, id, withScores: false);
        var gateway = new Native { SourceFingerprint = "changed-catalog" };
        var service = Service(db, id, gateway);
        Assert.Equal(CharacterInnateSpellLedgerStatus.NativeUnresolved,
            (await service.ApplyAsync(id, CharacterInnateSpellLedgerAction.Initialize,
                null, null)).Status);
        Assert.Equal(1, gateway.Calls);
        gateway.MatchCurrentFingerprint = true;
        gateway.MatchCommittedProfile = false;
        Assert.Equal(CharacterInnateSpellLedgerStatus.NativeUnresolved,
            (await service.ApplyAsync(id, CharacterInnateSpellLedgerAction.Initialize,
                null, null)).Status);
        Assert.Equal(2, gateway.Calls);
        gateway.MatchCommittedProfile = true;
        gateway.ValidResult = false;
        Assert.Equal(CharacterInnateSpellLedgerStatus.NativeUnresolved,
            (await service.ApplyAsync(id, CharacterInnateSpellLedgerAction.Initialize,
                null, null)).Status);
        Assert.Equal(3, gateway.Calls);
        Assert.Null(await new PostgresCharacterInnateSpellLedgerStore(db).GetAsync(id));
    }
}
