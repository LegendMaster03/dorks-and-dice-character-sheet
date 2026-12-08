using CharacterSheet.Application.Characters;
using CharacterSheet.Application.Hosting;
using CharacterSheet.Application.Lifecycle;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Application.RulesCore;
using CharacterSheet.Application.Site;
using CharacterSheet.Infrastructure.Hosting;
using CharacterSheet.Infrastructure.Persistence;
using CharacterSheet.Infrastructure.Storage;
using CharacterSheet.Web;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

var toolHostBaseUrl = builder.Configuration["ToolHost:BaseUrl"];
Uri? toolHostBaseUri = null;
if (!string.IsNullOrWhiteSpace(toolHostBaseUrl))
{
    if (!Uri.TryCreate(toolHostBaseUrl, UriKind.Absolute, out toolHostBaseUri)
        || (toolHostBaseUri.Scheme != Uri.UriSchemeHttp
            && toolHostBaseUri.Scheme != Uri.UriSchemeHttps))
    {
        throw new InvalidOperationException("ToolHost:BaseUrl must be an absolute HTTP or HTTPS URL.");
    }
}

// Upstream HTTP clients do not follow redirects or retain cookies. Tool
// authentication and delegated Rules Core requests use explicit capabilities.
builder.Services
    .AddHttpClient<IToolHostAuthenticationClient, DorksAndDiceToolHostAuthenticationClient>(client =>
    {
        client.Timeout = TimeSpan.FromSeconds(3);
        client.BaseAddress = toolHostBaseUri;
    })
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false
    });
builder.Services
    .AddHttpClient<IRulesCoreGateway, DelegatedRulesCoreGateway>(client =>
    {
        client.Timeout = TimeSpan.FromSeconds(10);
        client.BaseAddress = toolHostBaseUri;
    })
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false
    });
builder.Services
    .AddHttpClient<INativeRulesCoreGateway, DelegatedRulesCoreGateway>(client =>
    {
        client.Timeout = TimeSpan.FromSeconds(10);
        client.BaseAddress = toolHostBaseUri;
    })
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false
    });
builder.Services
    .AddHttpClient<IToolLifecycleIntrospectionClient, DorksAndDiceToolLifecycleIntrospectionClient>(client =>
    {
        client.Timeout = TimeSpan.FromSeconds(3);
        client.BaseAddress = toolHostBaseUri;
    })
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false
    });

var characterSheetConnectionString = builder.Configuration.GetConnectionString("CharacterSheet");
if (string.IsNullOrWhiteSpace(characterSheetConnectionString))
{
    throw new InvalidOperationException(
        "ConnectionStrings:CharacterSheet must be configured with the Character Sheet PostgreSQL connection string.");
}

builder.Services.AddDbContext<CharacterSheetDbContext>(options =>
    options.UseNpgsql(characterSheetConnectionString));
var characterArtStoragePath = builder.Configuration["CharacterArt:StoragePath"];
if (string.IsNullOrWhiteSpace(characterArtStoragePath))
{
    characterArtStoragePath = Path.Combine(Path.GetTempPath(), "dorks-and-dice-character-sheet-art");
}

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<ICharacterArtStorage>(new FileSystemCharacterArtStorage(characterArtStoragePath));
builder.Services.AddScoped<ICharacterSheetStore, PostgresCharacterSheetStore>();
builder.Services.AddScoped<ICharacterBuildStore, PostgresCharacterBuildStore>();
builder.Services.AddScoped<ICharacterLifeExperienceDraftStore, PostgresCharacterLifeExperienceDraftStore>();
builder.Services.AddScoped<CharacterLifeExperienceDraftService>();
builder.Services.AddScoped<CharacterLifeExperienceNativePlans>();
builder.Services.AddScoped<ILifeExperiencePlanEvidenceIssuer, SiteLifeExperiencePlanEvidenceIssuer>();
builder.Services.AddScoped<ICharacterOriginDraftStore, PostgresCharacterOriginDraftStore>();
// Internal-only authorized Origin storage; there is deliberately no direct
// controller or browser endpoint capable of calling CommitVerifiedAsync.
builder.Services.AddScoped<ICharacterAuthorizedOriginStore, PostgresCharacterAuthorizedOriginStore>();
// Establishment composes independently verified source plans; unresolved
// prospective whole-character training continues to fail closed.
builder.Services.AddScoped<ICharacterEstablishmentStore, PostgresCharacterEstablishmentStore>();
builder.Services.AddScoped<CharacterEstablishmentService>();
builder.Services.AddScoped<ICharacterEstablishmentPlanProvider, NativeCharacterEstablishmentPlanProvider>();
builder.Services.AddScoped<IEstablishmentLifeExperienceVerifier, NativeLifeExperienceEstablishmentVerifier>();
builder.Services.AddScoped<ICharacterEstablishmentParticipantWriter, PostgresLifeExperienceEstablishmentWriter>();
// No public write endpoint: a later trusted character application operation
 // must verify native entitlement and actor authority before using this store.
builder.Services.AddScoped<ICharacterInnateSpellLedgerStore, PostgresCharacterInnateSpellLedgerStore>();
builder.Services.AddScoped<ICharacterMutationRevisionReader, PostgresCharacterMutationRevisionReader>();
// Only the direct, still-current committed Source Draft supports a verified
// native bootstrap candidate. Casting, resting, mixed-origin construction and
// advancement remain unresolved in the evaluator. No ledger HTTP mutation
// route is mapped; native preview cannot publish a resource without CAS.
builder.Services.AddScoped<ICharacterInnateSpellActorSource, SiteInnateSpellActorSource>();
builder.Services.AddScoped<ITrustedInnateSpellLedgerEvaluator, NativeDirectInnateSpellLedgerEvaluator>();
builder.Services.AddScoped<CharacterInnateSpellLedgerService>();
builder.Services.AddScoped<ICharacterStateStore, PostgresCharacterStateStore>();
builder.Services.AddScoped<ICharacterStartingEquipmentInventoryStore, PostgresCharacterStartingEquipmentInventoryStore>();
builder.Services.AddScoped<ICharacterArtStore, PostgresCharacterArtStore>();
builder.Services.AddScoped<ICharacterSheetLifecycleProcessor, CharacterSheetLifecycleProcessor>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ISiteCharacterAccessGateway, ToolHostSiteCharacterAccessGateway>();
builder.Services.AddScoped<CharacterSheetBootstrapService>();
builder.Services.AddScoped<CharacterBuildService>();
builder.Services.AddScoped<CharacterOriginDraftService>();
builder.Services.AddScoped<CharacterOriginStateService>();
builder.Services.AddScoped<CharacterOriginParentSnapshotService>();
builder.Services.AddScoped<CharacterOriginParentNativeReviewService>();
builder.Services.AddScoped<CharacterOriginParentSourceAlignmentService>();
builder.Services.AddScoped<CharacterOriginInitialActivationService>();
builder.Services.AddScoped<CustomOriginEstablishmentService>();
builder.Services.AddScoped<IConstructOperatingStore, PostgresConstructOperatingStore>();
builder.Services.AddScoped<CharacterConstructOperatingService>();
builder.Services.AddScoped<IBiologicalCreationEvidenceIssuer, BiologicalCreationEvidenceIssuer>();
builder.Services.AddScoped<CharacterAdvancementService>();
builder.Services.AddScoped<CharacterStateService>();
builder.Services.AddScoped<CharacterStartingEquipmentService>();
builder.Services.AddScoped<CharacterArtService>();
builder.Services.AddScoped<CharacterRecoveryService>();
builder.Services.AddScoped<NativeCharacterResourceService>();
builder.Services.AddScoped<ICompletedRestEvidenceIssuer, SiteCompletedRestEvidenceIssuer>();
builder.Services.AddScoped<NativeCharacterRestService>();
builder.Services.AddScoped<INativeRestMagicComposer, SiteNativeRestMagicComposer>();
builder.Services.AddScoped<SiteNativeMagicPlanClient>();
builder.Services.AddScoped<INativeClassDecisionAuthority, SiteNativeClassDecisionAuthority>();
builder.Services.AddScoped<INativeOrdinaryArmorAuthority, SiteNativeOrdinaryArmorAuthority>();
builder.Services.AddScoped<SiteNativeMagicRollService>();
builder.Services.AddScoped<SiteNativeClassMagicEvidenceSource>();
builder.Services.AddScoped<INativeMagicVerifiedEvidenceSource>(services => services.GetRequiredService<SiteNativeClassMagicEvidenceSource>());
builder.Services.AddScoped<INativeMagicEstablishmentVerifier>(services => services.GetRequiredService<SiteNativeClassMagicEvidenceSource>());
builder.Services.AddScoped<ICharacterEstablishmentParticipantWriter, PostgresNativeMagicEstablishmentWriter>();
builder.Services.AddScoped<SiteNativeMagicAuthority>();
builder.Services.AddScoped<INativeMagicOwnerAuthority>(services => services.GetRequiredService<SiteNativeMagicAuthority>());
builder.Services.AddScoped<NativeMagicOwnerService>();
// The existing non-managed advancement flow must remain usable when no
// independently trusted gameplay evidence source is installed.
builder.Services.AddScoped<INativeMagicAdvancementAuthority>(services =>
    services.GetRequiredService<SiteNativeMagicAuthority>());
// Explicit table-adjudication option, not a selected global healing policy.
builder.Services.AddSingleton(new NativeOwnerShortRestPolicy(
    string.Equals(builder.Configuration["CharacterAuthority:AllowOwnerShortRestDeclaration"],
        "true", StringComparison.OrdinalIgnoreCase),
    int.TryParse(builder.Configuration["CharacterAuthority:ShortRestMinimumDieHealing"], out var restMinimumHealing)
        ? restMinimumHealing : null));
builder.Services.AddScoped<NativeOwnerShortRestService>();
builder.Services.AddScoped<CharacterCraftingService>();
builder.Services.AddScoped<CharacterPresentationService>();
builder.Services.AddHealthChecks();

var app = builder.Build();

// Apply local schema migrations before accepting Character Sheet requests.
await using (var scope = app.Services.CreateAsyncScope())
{
    var dbContext = scope.ServiceProvider.GetRequiredService<CharacterSheetDbContext>();
    await dbContext.Database.MigrateAsync();
}

// The Site-owned tool-host identity must be established before the character
// endpoints, including when the frontend is mounted in standalone mode.
app.UseMiddleware<HostedToolAuthenticationMiddleware>();
app.UseStaticFiles();

app.MapHealthChecks("/health");

app.MapGet("/ready", async (CharacterSheetDbContext dbContext, CancellationToken cancellationToken) =>
{
    try
    {
        if (!await dbContext.Database.CanConnectAsync(cancellationToken))
        {
            return Results.Json(new
            {
                status = "not-ready",
                persistence = "postgresql-unavailable",
                characterAuthorization = "tool-host-owner-projection"
            }, statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }
    catch
    {
        return Results.Json(new
        {
            status = "not-ready",
            persistence = "postgresql-unavailable",
            characterAuthorization = "tool-host-owner-projection"
        }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }

    return Results.Ok(new
    {
        status = "ready",
        persistence = "postgresql-ready",
        characterAuthorization = "tool-host-owner-projection"
    });
});

app.MapGet("/api", () => Results.Ok(new
{
    service = "Dorks & Dice Character Sheet",
    version = "0.3-dev",
    status = "rules-core-builder-foundation"
}));

app.MapPost("/api/lifecycle/events", ReceiveLifecycleEventAsync);
app.MapCharacterStateEndpoints();
app.MapCharacterStartingEquipmentEndpoints();
app.MapCharacterArtEndpoints();
app.MapCharacterPresentationEndpoints();
app.MapCharacterCraftingEndpoints();
app.MapNativeRulesCoreEndpoints();
app.MapCharacterOriginDraftEndpoints();
app.MapCharacterEstablishmentEndpoints();
app.MapCustomOriginEstablishmentEndpoints();
app.MapCharacterLifeExperienceDraftEndpoints();
app.MapNativeCharacterResourceEndpoints();
app.MapNativeOwnerShortRestEndpoints();
app.MapNativeMagicOwnerEndpoints();
app.MapInnateSpellLedgerEndpoints();

app.MapGet("/api/characters/{characterId:guid}/sheet", async (
    Guid characterId,
    CharacterSheetBootstrapService service,
    CancellationToken cancellationToken) =>
    ToApiResult(await service.GetAsync(characterId, cancellationToken), initializing: false));

app.MapPost("/api/characters/{characterId:guid}/sheet", async (
    Guid characterId,
    CharacterSheetBootstrapService service,
    CancellationToken cancellationToken) =>
    ToApiResult(await service.InitializeAsync(characterId, cancellationToken), initializing: true));

app.MapGet("/api/characters/{characterId:guid}/build", async (
    Guid characterId,
    CharacterBuildService service,
    CancellationToken cancellationToken) =>
    ToBuildApiResult(await service.GetAsync(characterId, cancellationToken), mutating: false));

app.MapPost("/api/characters/{characterId:guid}/advancement/preview", async (
    Guid characterId,
    CharacterClassAdvancementRequest request,
    CharacterAdvancementService service,
    CancellationToken cancellationToken) =>
    ToAdvancementPreviewApiResult(await service.PreviewAsync(characterId, request, cancellationToken)));

app.MapPost("/api/characters/{characterId:guid}/advancement/apply", async (
    Guid characterId,
    CharacterClassAdvancementRequest request,
    CharacterAdvancementService service,
    CancellationToken cancellationToken) =>
    ToAdvancementApplyApiResult(await service.ApplyAsync(characterId, request, cancellationToken)));

app.MapPut("/api/characters/{characterId:guid}/build/species", async (
    Guid characterId,
    RuleConceptSelectionRequest request,
    CharacterBuildService service,
    CancellationToken cancellationToken) =>
{
    try
    {
        return ToBuildApiResult(await service.SetSpeciesAsync(characterId, request.ConceptKey, cancellationToken), mutating: true);
    }
    catch (ArgumentException exception)
    {
        return Results.BadRequest(new { error = exception.Message });
    }
});

app.MapDelete("/api/characters/{characterId:guid}/build/species", async (
    Guid characterId,
    CharacterBuildService service,
    CancellationToken cancellationToken) =>
    ToBuildApiResult(await service.ClearSpeciesAsync(characterId, cancellationToken), mutating: true));

app.MapPut("/api/characters/{characterId:guid}/build/subspecies", async (
    Guid characterId,
    RuleConceptSelectionRequest request,
    CharacterBuildService service,
    CancellationToken cancellationToken) =>
{
    try
    {
        return ToBuildApiResult(await service.SetSubspeciesAsync(characterId, request.ConceptKey, cancellationToken), mutating: true);
    }
    catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
    {
        return Results.BadRequest(new { error = exception.Message });
    }
});

app.MapDelete("/api/characters/{characterId:guid}/build/subspecies", async (
    Guid characterId,
    CharacterBuildService service,
    CancellationToken cancellationToken) =>
    ToBuildApiResult(await service.ClearSubspeciesAsync(characterId, cancellationToken), mutating: true));

app.MapPut("/api/characters/{characterId:guid}/build/background", async (
    Guid characterId,
    RuleConceptSelectionRequest request,
    CharacterBuildService service,
    CancellationToken cancellationToken) =>
{
    try
    {
        return ToBuildApiResult(await service.SetBackgroundAsync(characterId, request.ConceptKey, cancellationToken), mutating: true);
    }
    catch (ArgumentException exception)
    {
        return Results.BadRequest(new { error = exception.Message });
    }
});

app.MapDelete("/api/characters/{characterId:guid}/build/background", async (
    Guid characterId,
    CharacterBuildService service,
    CancellationToken cancellationToken) =>
    ToBuildApiResult(await service.ClearBackgroundAsync(characterId, cancellationToken), mutating: true));

app.MapPut("/api/characters/{characterId:guid}/build/upbringing", async (
    Guid characterId,
    RuleConceptSelectionRequest request,
    CharacterBuildService service,
    CancellationToken cancellationToken) =>
    ToBuildApiResult(await service.SetUpbringingAsync(characterId, request.ConceptKey, cancellationToken), mutating: true));

app.MapDelete("/api/characters/{characterId:guid}/build/upbringing", async (
    Guid characterId,
    CharacterBuildService service,
    CancellationToken cancellationToken) =>
    ToBuildApiResult(await service.ClearUpbringingAsync(characterId, cancellationToken), mutating: true));

app.MapPut("/api/characters/{characterId:guid}/build/deity", async (
    Guid characterId,
    RuleConceptSelectionRequest request,
    CharacterBuildService service,
    CancellationToken cancellationToken) =>
{
    try
    {
        return ToBuildApiResult(await service.SetDeityAsync(characterId, request.ConceptKey, cancellationToken), mutating: true);
    }
    catch (ArgumentException exception)
    {
        return Results.BadRequest(new { error = exception.Message });
    }
});

app.MapDelete("/api/characters/{characterId:guid}/build/deity", async (
    Guid characterId,
    CharacterBuildService service,
    CancellationToken cancellationToken) =>
    ToBuildApiResult(await service.ClearDeityAsync(characterId, cancellationToken), mutating: true));

app.MapPut("/api/characters/{characterId:guid}/build/ability-scores/{abilityKey}", async (
    Guid characterId,
    string abilityKey,
    BaseAbilityScoreInputRequest request,
    CharacterBuildService service,
    CancellationToken cancellationToken) =>
{
    try
    {
        return ToBuildApiResult(await service.SetBaseAbilityScoreInputAsync(characterId, abilityKey, request.Score, cancellationToken), mutating: true);
    }
    catch (ArgumentException exception)
    {
        return Results.BadRequest(new { error = exception.Message });
    }
});

app.MapDelete("/api/characters/{characterId:guid}/build/ability-scores/{abilityKey}", async (
    Guid characterId,
    string abilityKey,
    CharacterBuildService service,
    CancellationToken cancellationToken) =>
{
    try
    {
        return ToBuildApiResult(await service.ClearBaseAbilityScoreInputAsync(characterId, abilityKey, cancellationToken), mutating: true);
    }
    catch (ArgumentException exception)
    {
        return Results.BadRequest(new { error = exception.Message });
    }
});

app.MapPut("/api/characters/{characterId:guid}/build/starting-class", async (
    Guid characterId,
    RuleConceptSelectionRequest request,
    CharacterBuildService service,
    CancellationToken cancellationToken) =>
{
    try
    {
        return ToBuildApiResult(await service.SetStartingClassAsync(characterId, request.ConceptKey, cancellationToken), mutating: true);
    }
    catch (ArgumentException exception)
    {
        return Results.BadRequest(new { error = exception.Message });
    }
});

app.MapDelete("/api/characters/{characterId:guid}/build/starting-class", async (
    Guid characterId,
    CharacterBuildService service,
    CancellationToken cancellationToken) =>
    ToBuildApiResult(await service.ClearStartingClassAsync(characterId, cancellationToken), mutating: true));

app.MapPut("/api/characters/{characterId:guid}/build/classes/{classAdvancementEntryId:guid}/subclass", async (
    Guid characterId,
    Guid classAdvancementEntryId,
    RuleConceptSelectionRequest request,
    CharacterBuildService service,
    CancellationToken cancellationToken) =>
{
    try
    {
        return ToBuildApiResult(
            await service.SetSubclassAsync(characterId, classAdvancementEntryId, request.ConceptKey, cancellationToken),
            mutating: true);
    }
    catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
    {
        return Results.BadRequest(new { error = exception.Message });
    }
});

app.MapDelete("/api/characters/{characterId:guid}/build/classes/{classAdvancementEntryId:guid}/subclass", async (
    Guid characterId,
    Guid classAdvancementEntryId,
    CharacterBuildService service,
    CancellationToken cancellationToken) =>
{
    try
    {
        return ToBuildApiResult(await service.ClearSubclassAsync(characterId, classAdvancementEntryId, cancellationToken), mutating: true);
    }
    catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
    {
        return Results.BadRequest(new { error = exception.Message });
    }
});

app.MapPut("/api/characters/{characterId:guid}/build/advancements/{advancementEntryId:guid}/level", async (
    Guid characterId,
    Guid advancementEntryId,
    AdvancementLevelRequest request,
    CharacterBuildService service,
    CancellationToken cancellationToken) =>
{
    try
    {
        return ToBuildApiResult(
            await service.SetAdvancementLevelAsync(characterId, advancementEntryId, request.Level, cancellationToken),
            mutating: true);
    }
    catch (Exception exception) when (exception is ArgumentException or InvalidOperationException or KeyNotFoundException)
    {
        return Results.BadRequest(new { error = exception.Message });
    }
});

app.MapPost("/api/characters/{characterId:guid}/build/feats", async (
    Guid characterId,
    RuleConceptSelectionRequest request,
    CharacterBuildService service,
    CancellationToken cancellationToken) =>
{
    try
    {
        return ToBuildApiResult(await service.AddFeatOccurrenceAsync(characterId, request.ConceptKey, cancellationToken), mutating: true);
    }
    catch (ArgumentException exception)
    {
        return Results.BadRequest(new { error = exception.Message });
    }
});

app.MapDelete("/api/characters/{characterId:guid}/build/feats/{featAdvancementEntryId:guid}", async (
    Guid characterId,
    Guid featAdvancementEntryId,
    CharacterBuildService service,
    CancellationToken cancellationToken) =>
{
    try
    {
        return ToBuildApiResult(await service.RemoveFeatOccurrenceAsync(characterId, featAdvancementEntryId, cancellationToken), mutating: true);
    }
    catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
    {
        return Results.BadRequest(new { error = exception.Message });
    }
});

var standaloneDevelopmentAttributes = app.Environment.IsDevelopment()
    ? " data-standalone-development=\"true\""
    : string.Empty;
var standaloneShell = $$"""
<!doctype html>
<html lang="en">
<head>
    <meta charset="utf-8">
    <meta name="viewport" content="width=device-width, initial-scale=1">
    <title>Character Sheet</title>
</head>
<body>
    <main id="tool-root"{{standaloneDevelopmentAttributes}}></main>
    <script type="module" src="/app.js"></script>
</body>
</html>
""";

IResult StandaloneShell() => Results.Content(standaloneShell, "text/html; charset=utf-8");

app.MapGet("/", StandaloneShell);
app.MapGet("/new", StandaloneShell);
app.MapGet("/characters/{**route}", StandaloneShell);

app.Run();

static async Task<IResult> ReceiveLifecycleEventAsync(
    HttpContext httpContext,
    IToolLifecycleIntrospectionClient introspectionClient,
    ICharacterSheetLifecycleProcessor processor,
    CancellationToken cancellationToken)
{
    httpContext.Response.Headers.CacheControl = "no-store";
    var tickets = httpContext.Request.Headers[ToolLifecycleHeaders.Ticket];
    var introspectionPaths = httpContext.Request.Headers[ToolLifecycleHeaders.IntrospectionPath];
    if (tickets.Count != 1 || introspectionPaths.Count != 1 || string.IsNullOrWhiteSpace(tickets[0]) || string.IsNullOrWhiteSpace(introspectionPaths[0])
        || !string.Equals(introspectionPaths[0], DorksAndDiceToolLifecycleIntrospectionClient.ExpectedIntrospectionPath, StringComparison.Ordinal))
    {
        return Results.Unauthorized();
    }

    ToolLifecycleContext? lifecycleContext;
    try
    {
        lifecycleContext = await introspectionClient.RedeemAsync(tickets[0]!, introspectionPaths[0]!, cancellationToken);
    }
    catch (InvalidOperationException) { return Results.StatusCode(StatusCodes.Status503ServiceUnavailable); }
    catch (InvalidDataException exception) { return Results.Json(new { error = exception.Message }, statusCode: StatusCodes.Status422UnprocessableEntity); }
    catch (ArgumentException) { return Results.Unauthorized(); }
    catch (HttpRequestException) { return Results.StatusCode(StatusCodes.Status502BadGateway); }
    catch (OperationCanceledException) when (!httpContext.RequestAborted.IsCancellationRequested) { return Results.StatusCode(StatusCodes.Status504GatewayTimeout); }

    if (lifecycleContext is null) return Results.Unauthorized();
    var processingStatus = await processor.ProcessAsync(lifecycleContext, cancellationToken);
    return processingStatus switch
    {
        LifecycleProcessingStatus.Processed => Results.NoContent(),
        LifecycleProcessingStatus.AlreadyProcessed => Results.NoContent(),
        LifecycleProcessingStatus.Unsupported => Results.Json(new { error = $"Unsupported lifecycle event type '{lifecycleContext.EventType}'." }, statusCode: StatusCodes.Status422UnprocessableEntity),
        _ => Results.StatusCode(StatusCodes.Status500InternalServerError)
    };
}

static IResult ToApiResult(CharacterSheetBootstrapResult result, bool initializing) => result.Status switch
{
    CharacterSheetBootstrapStatus.Ready => Results.Ok(result.View),
    CharacterSheetBootstrapStatus.NotFoundOrNotOwned => Results.NotFound(new { error = "Character unavailable." }),
    CharacterSheetBootstrapStatus.ProjectionUnavailable => Results.Json(new { error = "Site Character authorization is unavailable for this request." }, statusCode: StatusCodes.Status503ServiceUnavailable),
    CharacterSheetBootstrapStatus.Unauthenticated => Results.Unauthorized(),
    CharacterSheetBootstrapStatus.Archived when initializing => Results.Conflict(new { error = "Archived Characters can not initialize or edit a digital Character Sheet. Restore the Character through the Site first.", character = result.View }),
    _ => Results.StatusCode(StatusCodes.Status500InternalServerError)
};

static IResult ToBuildApiResult(CharacterBuildResult result, bool mutating) => result.Status switch
{
    CharacterBuildAccessStatus.Ready => Results.Ok(result.View),
    CharacterBuildAccessStatus.NotFoundOrNotOwned => Results.NotFound(new { error = "Character unavailable." }),
    CharacterBuildAccessStatus.ProjectionUnavailable => Results.Json(new { error = "Site Character authorization is unavailable for this request." }, statusCode: StatusCodes.Status503ServiceUnavailable),
    CharacterBuildAccessStatus.Unauthenticated => Results.Unauthorized(),
    CharacterBuildAccessStatus.SheetNotInitialized => Results.NotFound(new { error = "Digital Character Sheet is not initialized." }),
    CharacterBuildAccessStatus.InvalidUpbringing => Results.BadRequest(new { error = "Choose a selectable Upbringing." }),
    CharacterBuildAccessStatus.UpbringingCatalogUnavailable => Results.Json(
        new { error = "The Upbringing catalog is unavailable." }, statusCode: StatusCodes.Status503ServiceUnavailable),
    CharacterBuildAccessStatus.LifeExperiencesManaged =>
        Results.Conflict(new { error = "life_experiences_already_earned" }),
    CharacterBuildAccessStatus.OriginManaged =>
        Results.Json(new { error = "origin_is_managed_by_authorized_profile",
            detail = "Use the Origin builder and validated transition to change Species or Ancestry." },
            statusCode: StatusCodes.Status409Conflict),
    CharacterBuildAccessStatus.ArchivedReadOnly when mutating => Results.Conflict(new { error = "Archived Characters are read-only. Restore the Character through the Site before editing its build." }),
    _ => Results.StatusCode(StatusCodes.Status500InternalServerError)
};

static IResult ToAdvancementPreviewApiResult(CharacterAdvancementPreviewResult result) => result.Status switch
{
    CharacterAdvancementAccessStatus.Ready => Results.Ok(result.Plan),
    CharacterAdvancementAccessStatus.NotFoundOrNotOwned => Results.NotFound(new { error = "Character unavailable." }),
    CharacterAdvancementAccessStatus.ProjectionUnavailable => Results.Json(new { error = result.Message ?? "Character advancement rules are unavailable for this request." }, statusCode: StatusCodes.Status503ServiceUnavailable),
    CharacterAdvancementAccessStatus.Unauthenticated => Results.Unauthorized(),
    CharacterAdvancementAccessStatus.SheetNotInitialized => Results.NotFound(new { error = "Digital Character Sheet is not initialized." }),
    CharacterAdvancementAccessStatus.ArchivedReadOnly => Results.Conflict(new { error = "Archived Characters are read-only." }),
    CharacterAdvancementAccessStatus.EntryNotFound => Results.NotFound(new { error = result.Message ?? "Advancement entry was not found." }),
    CharacterAdvancementAccessStatus.InvalidRequest => Results.BadRequest(new { error = result.Message, plan = result.Plan }),
    _ => Results.StatusCode(StatusCodes.Status500InternalServerError)
};

static IResult ToAdvancementApplyApiResult(CharacterAdvancementApplyResult result) => result.Status switch
{
    CharacterAdvancementAccessStatus.Ready => Results.Ok(new { plan = result.Plan, build = result.Build }),
    CharacterAdvancementAccessStatus.NotFoundOrNotOwned => Results.NotFound(new { error = "Character unavailable." }),
    CharacterAdvancementAccessStatus.ProjectionUnavailable => Results.Json(new { error = result.Message ?? "Character advancement rules are unavailable for this request." }, statusCode: StatusCodes.Status503ServiceUnavailable),
    CharacterAdvancementAccessStatus.Unauthenticated => Results.Unauthorized(),
    CharacterAdvancementAccessStatus.SheetNotInitialized => Results.NotFound(new { error = "Digital Character Sheet is not initialized." }),
    CharacterAdvancementAccessStatus.ArchivedReadOnly => Results.Conflict(new { error = "Archived Characters are read-only." }),
    CharacterAdvancementAccessStatus.EntryNotFound => Results.NotFound(new { error = result.Message ?? "Advancement entry was not found." }),
    CharacterAdvancementAccessStatus.InvalidRequest => Results.BadRequest(new { error = result.Message, plan = result.Plan }),
    _ => Results.StatusCode(StatusCodes.Status500InternalServerError)
};

public sealed record RuleConceptSelectionRequest(string ConceptKey);
public sealed record BaseAbilityScoreInputRequest(int Score);
public sealed record AdvancementLevelRequest(int Level);
/// <summary>
/// Configures the standalone and embedded Character Sheet host, its service boundaries, authenticated
/// API routes, and static client assets.
/// </summary>
public partial class Program;
