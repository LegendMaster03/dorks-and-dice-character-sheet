using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.RulesCore;
using Microsoft.AspNetCore.Mvc;

namespace CharacterSheet.Web;

/// <summary>
/// Provides a same-origin, authenticated bridge to native Rules Core endpoints so the browser does not
/// need to possess upstream delegation credentials.
/// </summary>
public static class NativeRulesCoreEndpoints
{
    public static void MapNativeRulesCoreEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/native-rules");
        group.AddEndpointFilter(async (invocation, next) =>
        {
            invocation.HttpContext.Response.Headers.CacheControl = "no-store";
            // The user session must be a redeemed Site-issued Character Sheet
            // ticket; the ordinary delegation capability stays server-only.
            if (HostedToolAuthenticationMiddleware.GetAuthenticationContext(
                    invocation.HttpContext) is null)
                return Results.Unauthorized();
            return await next(invocation);
        });

        group.MapGet("/ruleset", ([FromServices] INativeRulesCoreGateway gateway,
            CancellationToken cancellationToken) =>
            Forward(() => gateway.GetNativeRulesetAsync(cancellationToken)));

        group.MapGet("/options", (string fingerprint, string category, string? q,
            int? limit, int? offset, [FromServices] INativeRulesCoreGateway gateway,
            CancellationToken cancellationToken) =>
            Forward(() => gateway.SearchNativeOptionsAsync(
                fingerprint, category, q, limit ?? 50, offset ?? 0, cancellationToken)));

        group.MapGet("/origins/methods", (string fingerprint, string? creatureTypeId,
            [FromServices] INativeRulesCoreGateway gateway, CancellationToken cancellationToken) =>
            Forward(() => gateway.DiscoverNativeOriginMethodsAsync(fingerprint, creatureTypeId, cancellationToken)));

        group.MapGet("/origins/presets", (string fingerprint,
            [FromServices] INativeRulesCoreGateway gateway, CancellationToken cancellationToken) =>
            Forward(() => gateway.DiscoverNativeOriginPresetsAsync(fingerprint, cancellationToken)));

        group.MapGet("/origins/choice-catalog", (string fingerprint, string catalogId,
            [FromServices] INativeRulesCoreGateway gateway, CancellationToken cancellationToken) =>
            Forward(() => gateway.DiscoverNativeOriginChoiceCatalogAsync(fingerprint, catalogId, cancellationToken)));

        group.MapGet("/origins/construct/components/{definitionId}/configuration", (string definitionId, string fingerprint,
            [FromServices] INativeRulesCoreGateway gateway, CancellationToken cancellationToken) =>
            Forward(() => gateway.DiscoverNativeConstructConfigurationAsync(definitionId, fingerprint, cancellationToken)));

        group.MapPost("/origins/construct/preview", (JsonElement request,
            [FromServices] INativeRulesCoreGateway gateway, CancellationToken cancellationToken) =>
            Forward(() => gateway.PreviewNativeConstructAsync(request, cancellationToken)));

        group.MapPost("/origins/life-experiences/preview", (JsonElement request,
            [FromServices] INativeRulesCoreGateway gateway, CancellationToken cancellationToken) =>
            Forward(() => gateway.PreviewNativeLifeExperiencesAsync(request, cancellationToken)));

        group.MapGet("/harvesting", (string fingerprint,
            [FromServices] INativeRulesCoreGateway gateway, CancellationToken cancellationToken) =>
            Forward(() => gateway.GetNativeHarvestingCatalogAsync(
                fingerprint, cancellationToken)));

        group.MapPost("/harvesting/resolve", (JsonElement request,
            [FromServices] INativeRulesCoreGateway gateway, CancellationToken cancellationToken) =>
            Forward(() => gateway.ResolveNativeHarvestingTableAsync(request, cancellationToken)));

        group.MapPost("/harvesting/outcome", (JsonElement request,
            [FromServices] INativeRulesCoreGateway gateway, CancellationToken cancellationToken) =>
            Forward(() => gateway.EvaluateNativeHarvestingOutcomeAsync(request, cancellationToken)));

        group.MapPost("/advancements/eligibility", (JsonElement request,
            [FromServices] INativeRulesCoreGateway gateway, CancellationToken cancellationToken) =>
            Forward(() => gateway.EvaluateNativeAdvancementAsync(request, cancellationToken)));

        // Stateless condition evaluation only; no grant, character mutation or
        // independent fictional-event certification is involved.
        group.MapPost("/conditions/roll-mode", (JsonElement request,
            [FromServices] INativeRulesCoreGateway gateway, CancellationToken cancellationToken) =>
            Forward(() => gateway.ResolveNativeConditionRollModeAsync(request, cancellationToken)));

        group.MapPost("/characters/project", (JsonElement request,
            [FromServices] INativeRulesCoreGateway gateway, CancellationToken cancellationToken) =>
            Forward(() => gateway.ProjectNativeCharacterAsync(request, cancellationToken)));

        // Initial-construction preview only. The server does not accept a
        // browser's existing profile or DM approval as trusted character state.
        group.MapPost("/origins/preview", (JsonElement request,
            [FromServices] INativeRulesCoreGateway gateway, CancellationToken cancellationToken) =>
            Forward(() => gateway.PreviewNativeOriginAsync(request, cancellationToken)));
    }

    private static async Task<IResult> Forward(Func<Task<JsonNode>> operation)
    {
        try
        {
            return Results.Ok(await operation());
        }
        catch (RulesCoreGatewayException error)
        {
            var status = error.StatusCode is 400 or 401 or 403 or 409 or 422
                ? error.StatusCode.Value : StatusCodes.Status503ServiceUnavailable;
            // Do not leak target paths, Site credentials or private diagnostics.
            return Results.Json(new { error = status == 409
                ? "ruleset_version_mismatch"
                : status == 400 ? "invalid_native_request"
                : status is 401 or 403 ? "native_mechanics_access_denied"
                : status == 422 ? "native_mechanics_unresolved"
                : "native_mechanics_unavailable" }, statusCode: status);
        }
    }
}
