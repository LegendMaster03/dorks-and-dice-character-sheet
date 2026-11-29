using CharacterSheet.Application.Characters;

namespace CharacterSheet.Web;

/// <summary>
/// Resolve the actor only from the redeemed Site tool-host context, never
/// from submitted character or receipt data. The owner check is a separate
/// mandatory Site projection verified by the application coordinator.
/// </summary>
public sealed class SiteInnateSpellActorSource(
    IHttpContextAccessor accessor) : ICharacterInnateSpellActorSource
{
    public Guid? GetActorUserId()
    {
        var context = accessor.HttpContext;
        if (context is null) return null;
        var site = HostedToolAuthenticationMiddleware.GetAuthenticationContext(context);
        if (site?.ToolSlug != "character-sheet" ||
            site.SiteMode != "dorks-and-dice" ||
            !Guid.TryParse(site.User?.Id, out var actor) ||
            actor == Guid.Empty)
            return null;
        return actor;
    }
}

/// <summary>
/// The production Rules Core native ledger verifier is not implemented.
/// Explicitly fail closed rather than accepting a browser state snapshot,
/// inventing a proficiency/casting rule, or treating a saved Origin as enough
/// to authorize free-cast expenditure. Replace only when the authenticated
/// Rules Core calculation and event-policy integration have been implemented.
/// </summary>
public sealed class UnavailableInnateSpellLedgerEvaluator :
    ITrustedInnateSpellLedgerEvaluator
{
    public Task<TrustedInnateSpellLedgerCandidate?> CalculateAsync(
        TrustedInnateSpellLedgerEvaluation input,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Task.FromResult<TrustedInnateSpellLedgerCandidate?>(null);
    }
}


/// <summary>Owner-authorized ordinary gameplay declarations. The native
/// evaluator calculates the ledger transition; the store checks revisions.</summary>
public static class InnateSpellLedgerEndpoints
{
    public sealed record ActionRequest(string Action, string? GrantId, long? ExpectedRevision);

    public static void MapInnateSpellLedgerEndpoints(this WebApplication app)
    {
        app.MapGet("/api/characters/{characterId:guid}/state/innate-spells", async (
            Guid characterId, CharacterInnateSpellLedgerService service, CancellationToken ct) =>
            Respond(await service.GetAsync(characterId, ct)));
        app.MapPost("/api/characters/{characterId:guid}/state/innate-spells", async (
            Guid characterId, ActionRequest request, CharacterInnateSpellLedgerService service,
            CancellationToken ct) =>
        {
            var action = request.Action switch
            {
                "initialize" => CharacterInnateSpellLedgerAction.Initialize,
                "spend" => CharacterInnateSpellLedgerAction.SpendFreeCast,
                "short-rest" => CharacterInnateSpellLedgerAction.ShortRest,
                "long-rest" => CharacterInnateSpellLedgerAction.LongRest,
                "advance" => CharacterInnateSpellLedgerAction.Advance,
                _ => (CharacterInnateSpellLedgerAction?)null
            };
            if (action is null)
                return Results.BadRequest(new { error = "Unsupported innate spell action." });
            return Respond(await service.ApplyAsync(characterId, action.Value, request.GrantId,
                request.ExpectedRevision, ct));
        });
    }

    private static IResult Respond(CharacterInnateSpellLedgerResult result)
    {
        var status = result.Status switch
        {
            CharacterInnateSpellLedgerStatus.Ready or CharacterInnateSpellLedgerStatus.Applied or
                CharacterInnateSpellLedgerStatus.LedgerMissing => 200,
            CharacterInnateSpellLedgerStatus.Unauthenticated => 401,
            CharacterInnateSpellLedgerStatus.NotFoundOrNotOwned => 404,
            CharacterInnateSpellLedgerStatus.ArchivedReadOnly or
                CharacterInnateSpellLedgerStatus.RevisionConflict or
                CharacterInnateSpellLedgerStatus.OriginChanged or
                CharacterInnateSpellLedgerStatus.CharacterChanged or
                CharacterInnateSpellLedgerStatus.LedgerAlreadyInitialized => 409,
            CharacterInnateSpellLedgerStatus.NativeUnavailable or
                CharacterInnateSpellLedgerStatus.ProjectionUnavailable => 503,
            _ => 422
        };
        return Results.Json(new {
            status = result.Status.ToString(),
            revision = result.Revision,
            reason = result.Reason,
            ledger = result.Ledger is { } ledger
                ? System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement>(ledger.LedgerJson)
                : (System.Text.Json.JsonElement?)null
        }, statusCode: status);
    }
}
