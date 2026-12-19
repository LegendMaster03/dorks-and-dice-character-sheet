using CharacterSheet.Application.Characters;
using Microsoft.AspNetCore.Mvc;

namespace CharacterSheet.Web;

public static class NativeOwnerShortRestEndpoints
{
    public static void MapNativeOwnerShortRestEndpoints(this WebApplication app)
    {
        app.MapPost("/api/characters/{characterId:guid}/state/rest/hit-dice-setup", async (
            Guid characterId, NativeHitDiceSetupDeclaration request,
            [FromServices] NativeOwnerShortRestService service, CancellationToken cancellationToken) =>
            Reply(await service.SetupHitDiceAsync(characterId, request, cancellationToken),
                "Enter the exact remaining dice for every earned pool. Existing balances can not be replaced here."));

        app.MapGet("/api/characters/{characterId:guid}/state/rest/long", async (
            Guid characterId, HttpContext http, [FromServices] NativeOwnerShortRestService service,
            CancellationToken cancellationToken) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            var view = await service.InspectLongAsync(characterId, cancellationToken);
            return view.Status == "character-unavailable" ? Results.NotFound() : Results.Ok(view);
        });
        app.MapPost("/api/characters/{characterId:guid}/state/rest/long", async (
            Guid characterId, NativeOwnerLongRestDeclaration request,
            [FromServices] NativeOwnerShortRestService service, CancellationToken cancellationToken) =>
            Reply(await service.ResolveLongAsync(characterId, request, cancellationToken),
                "Confirm the completed Long Rest and the applicable table facts."));

        app.MapGet("/api/characters/{characterId:guid}/state/rest/short", async (
            Guid characterId, HttpContext http, [FromServices] NativeOwnerShortRestService service,
            CancellationToken cancellationToken) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            var view = await service.InspectAsync(characterId, cancellationToken);
            return view.Status == "character-unavailable" ? Results.NotFound() : Results.Ok(view);
        });
        app.MapPost("/api/characters/{characterId:guid}/state/rest/short", async (
            Guid characterId, NativeOwnerShortRestDeclaration request,
            [FromServices] NativeOwnerShortRestService service,
            CancellationToken cancellationToken) =>
        {
            return Reply(await service.ResolveAsync(characterId, request, cancellationToken),
                "Confirm the qualifying rest and applicable table facts, and supply valid Hit Die rolls.");
        });
    }

    private static IResult Reply(NativeCharacterRestCommitResult result, string invalid) => result.Status switch
    {
        "committed" => Results.Ok(new { status = result.Status, state = result.State }),
        "invalid-declaration" => Results.BadRequest(new { error = invalid }),
        "character-unavailable" => Results.NotFound(new { error = "Character unavailable." }),
        "conflict" => Results.Conflict(new { error = result.Reason ?? "Character state changed." }),
        _ => Results.Json(new { error = result.Status, reason = result.Reason },
            statusCode: StatusCodes.Status422UnprocessableEntity)
    };
}
