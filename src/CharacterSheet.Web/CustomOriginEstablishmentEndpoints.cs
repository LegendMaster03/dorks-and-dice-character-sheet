using CharacterSheet.Application.Characters;

namespace CharacterSheet.Web;

public static class CustomOriginEstablishmentEndpoints
{
    public sealed record EstablishCustomDraftRequest(Guid RequestId,
        long ExpectedDraftRevision, string RulesetId, string Fingerprint);

    public static void MapCustomOriginEstablishmentEndpoints(this WebApplication app)
    {
        app.MapPost("/api/characters/{characterId:guid}/origin/establish-custom-draft", async (
            Guid characterId, EstablishCustomDraftRequest request,
            CustomOriginEstablishmentService service, HttpContext context, CancellationToken ct) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var result = await service.EstablishDraftAsync(characterId, request.RequestId,
                request.ExpectedDraftRevision, request.RulesetId, request.Fingerprint, ct);
            return ToResponse(result);
        });

        app.MapPost("/api/characters/{characterId:guid}/origin/establish-custom", async (
            Guid characterId, CharacterEstablishmentRequest request,
            CustomOriginEstablishmentService service, HttpContext context, CancellationToken ct) =>
        {
            context.Response.Headers.CacheControl = "no-store";
            var result = await service.EstablishAsync(characterId, request, ct);
            return ToResponse(result);
        });
    }

    private static IResult ToResponse(CustomOriginEstablishmentService.Result result)
    {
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
    }
}
