using CharacterSheet.Application.Characters;

namespace CharacterSheet.Web;

public static class CharacterEstablishmentEndpoints
{
    public static void MapCharacterEstablishmentEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/characters/{characterId:guid}/establishment");
        group.AddEndpointFilter(async (invocation, next) =>
        {
            invocation.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(invocation);
        });

        group.MapGet("", async (Guid characterId, CharacterEstablishmentService service,
            CancellationToken ct) => Respond(await service.GetAsync(characterId, ct)));

        // The request accepts revisions and an idempotency key only. The
        // trusted application provider, not this route, supplies grant plans.
        group.MapPost("", async (Guid characterId, CharacterEstablishmentRequest request,
            CharacterEstablishmentService service, CancellationToken ct) =>
            Respond(await service.EstablishAsync(characterId, request, ct)));
    }

    private static IResult Respond(CharacterEstablishmentResult result)
    {
        if (result.Status == CharacterEstablishmentStatus.Unauthenticated)
            return Results.Unauthorized();
        if (result.Status == CharacterEstablishmentStatus.NotFoundOrNotOwned)
            return Results.NotFound();

        var statusCode = result.Status switch
        {
            CharacterEstablishmentStatus.Applied or
            CharacterEstablishmentStatus.AlreadyApplied or
            CharacterEstablishmentStatus.AlreadyEstablished or
            CharacterEstablishmentStatus.NotRecorded => 200,
            CharacterEstablishmentStatus.InvalidRequest => 400,
            CharacterEstablishmentStatus.ArchivedReadOnly => 403,
            CharacterEstablishmentStatus.Conflict or
            CharacterEstablishmentStatus.SheetNotInitialized => 409,
            CharacterEstablishmentStatus.Blocked => 422,
            _ => 503
        };

        return Results.Json(new
        {
            status = result.Status.ToString(),
            receipt = result.Receipt,
            issues = result.Issues,
            // A historical receipt never promises current gameplay readiness.
            effectiveMechanicsReady = false
        }, statusCode: statusCode);
    }
}
