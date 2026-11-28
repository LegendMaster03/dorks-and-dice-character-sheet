using CharacterSheet.Application.Characters;

namespace CharacterSheet.Web;

public static class CustomOriginEstablishmentEndpoints
{
    public static void MapCustomOriginEstablishmentEndpoints(this WebApplication app)
    {
        app.MapPost("/api/characters/{characterId:guid}/origin/establish-custom", async (
            Guid characterId, CharacterEstablishmentRequest request,
            CustomOriginEstablishmentService service, HttpContext context, CancellationToken ct) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var result = await service.EstablishAsync(characterId, request, ct);
            if (result.Status == CharacterEstablishmentStatus.Unauthenticated) return Results.Unauthorized();
            if (result.Status == CharacterEstablishmentStatus.NotFoundOrNotOwned) return Results.NotFound();
            var code = result.Status switch
            {
                CharacterEstablishmentStatus.Applied or CharacterEstablishmentStatus.AlreadyApplied => 200,
                CharacterEstablishmentStatus.InvalidRequest => 400,
                CharacterEstablishmentStatus.ArchivedReadOnly => 403,
                CharacterEstablishmentStatus.Conflict or CharacterEstablishmentStatus.AlreadyEstablished
                    or CharacterEstablishmentStatus.SheetNotInitialized => 409,
                CharacterEstablishmentStatus.Blocked => 422,
                _ => 503
            };
            return Results.Json(new { status = result.Status.ToString(), revision = result.OriginRevision,
                issues = result.Issues,
                originEstablished = result.OriginRevision is > 0,
                effectiveMechanicsReady = false }, statusCode: code);
        });
    }
}
