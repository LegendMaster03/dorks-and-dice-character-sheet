using CharacterSheet.Application.Characters;
using Microsoft.AspNetCore.Mvc;

namespace CharacterSheet.Web;

public static class NativeOwnerShortRestEndpoints
{
    public static void MapNativeOwnerShortRestEndpoints(this WebApplication app)
    {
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
            var result = await service.ResolveAsync(characterId, request, cancellationToken);
            return result.Status switch
            {
                "committed" => Results.Ok(new { status = result.Status, state = result.State }),
                "invalid-declaration" => Results.BadRequest(new { error = "Confirm the qualifying rest and applicable table facts, and supply valid Hit Die rolls." }),
                "character-unavailable" => Results.NotFound(new { error = "Character unavailable." }),
                "conflict" => Results.Conflict(new { error = result.Reason ?? "Character state changed." }),
                _ => Results.Json(new { error = result.Status, reason = result.Reason },
                    statusCode: StatusCodes.Status422UnprocessableEntity)
            };
        });
    }
}
