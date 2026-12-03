using CharacterSheet.Application.Characters;
using Microsoft.AspNetCore.Mvc;

namespace CharacterSheet.Web;

public static class NativeMagicOwnerEndpoints
{
    public static void MapNativeMagicOwnerEndpoints(this WebApplication app)
    {
        app.MapGet("/api/characters/{characterId:guid}/state/magic/access", async (Guid characterId,
            [FromServices] NativeMagicOwnerService service, HttpContext http, CancellationToken token) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(await service.ReadAccessAsync(characterId, token));
        });
        app.MapPost("/api/characters/{characterId:guid}/state/magic/roll", async (Guid characterId,
            NativeMagicRollIntent intent, [FromServices] SiteNativeMagicRollService service, HttpContext http,
            CancellationToken token) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            var result = await service.ResolveAsync(characterId, intent, token);
            return result.Status == "resolved" ? Results.Ok(result) :
                Results.Json(new { error = result.Reason ?? "ongoing-magic-roll-unavailable" }, statusCode: 422);
        });
        app.MapGet("/api/characters/{characterId:guid}/state/magic/voluntary-end", async (Guid characterId,
            [FromServices] NativeMagicOwnerService service, HttpContext http, CancellationToken token) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(await service.ReadVoluntaryEndsAsync(characterId, token));
        });
        app.MapPost("/api/characters/{characterId:guid}/state/magic/voluntary-end", async (Guid characterId,
            NativeMagicVoluntaryEndIntent intent, [FromServices] NativeMagicOwnerService service, CancellationToken token) =>
        {
            var result = await service.EndVoluntarilyAsync(characterId, intent, token);
            return result.Status switch
            {
                "committed" => Results.Ok(result.State),
                "conflict" => Results.Conflict(new { error = "Character or magical scope changed." }),
                "invalid-request" => Results.BadRequest(new { error = result.Status }),
                _ => Results.Json(new { error = result.Status, reason = result.Reason }, statusCode: 422)
            };
        });
        app.MapPost("/api/characters/{characterId:guid}/state/magic/cast", async (Guid characterId,
            NativeCastingIntent intent, [FromServices] NativeMagicOwnerService service, CancellationToken token) =>
        {
            if (intent.ExpectedRevision is not >= 0 || intent.TableFacts is null)
                return Results.BadRequest(new { error = "Exact revision and table facts are required." });
            var result = await service.CastAsync(characterId, intent, token);
            return result.Status switch
            {
                "preview" or "committed" => Results.Ok(result),
                "conflict" => Results.Conflict(new { error = result.Reason ?? "Character state changed." }),
                "invalid-or-unsupported-request" => Results.BadRequest(new { error = result.Status }),
                _ => Results.Json(new { error = result.Status, reason = result.Reason }, statusCode: 422)
            };
        });
        app.MapPost("/api/characters/{characterId:guid}/state/magic/table-payment", async (Guid characterId,
            NativeTableSpellPaymentIntent intent, [FromServices] NativeMagicOwnerService service, CancellationToken token) =>
        {
            var result = await service.RecordTablePaymentAsync(characterId, intent, token);
            return result.Status switch
            {
                "committed" => Results.Ok(result.State),
                "conflict" => Results.Conflict(new { error = "Character state changed or payment was already recorded." }),
                "invalid-request" => Results.BadRequest(new { error = result.Status }),
                _ => Results.Json(new { error = result.Status }, statusCode: 422)
            };
        });
        app.MapPost("/api/characters/{characterId:guid}/state/magic/ordinary-rest", async (Guid characterId,
            NativeTableOrdinaryRestIntent intent, [FromServices] NativeMagicOwnerService service, CancellationToken token) =>
        {
            var result = await service.RecordTableOrdinaryRestAsync(characterId, intent, token);
            return result.Status switch
            {
                "committed" => Results.Ok(result.State),
                "conflict" => Results.Conflict(new { error = "Character state changed or recovery was already recorded." }),
                "invalid-request" => Results.BadRequest(new { error = result.Status }),
                _ => Results.Json(new { error = result.Status }, statusCode: 422)
            };
        });
        app.MapPost("/api/characters/{characterId:guid}/state/magic/acquisition", async (Guid characterId,
            NativeSpellAcquisitionIntent intent, [FromServices] NativeMagicOwnerService service,
            CancellationToken token) =>
        {
            if (intent.ExpectedRevision is not >= 0) return Results.BadRequest(new { error = "An exact reviewed revision is required." });
            var result = await service.AcquireAsync(characterId, intent, token);
            return result.Status switch
            {
                "committed" => Results.Ok(result.State),
                "conflict" => Results.Conflict(new { error = result.Reason ?? "Character state changed." }),
                "invalid-request" => Results.BadRequest(new { error = result.Status }),
                _ => Results.Json(new { error = result.Status, reason = result.Reason }, statusCode: 422)
            };
        });
    }
}
