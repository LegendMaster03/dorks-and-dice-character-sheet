using CharacterSheet.Application.Characters;

namespace CharacterSheet.Web;

public static class CharacterLifeExperienceDraftEndpoints
{
    public sealed record SaveRequest(long ExpectedRevision, string RulesetId, string Fingerprint, LifeExperienceDraftProposal Proposal);

    public static void MapCharacterLifeExperienceDraftEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/characters/{characterId:guid}/life-experiences/draft");
        group.AddEndpointFilter(async (invocation, next) =>
        {
            invocation.HttpContext.Response.Headers.CacheControl = "no-store";
            return await next(invocation);
        });
        group.MapGet("", async (Guid characterId, CharacterLifeExperienceDraftService service, CancellationToken token) =>
            Respond(await service.GetAsync(characterId, token)));
        group.MapPut("", async (Guid characterId, SaveRequest request, CharacterLifeExperienceDraftService service, CancellationToken token) =>
            Respond(await service.SaveAsync(characterId, request.ExpectedRevision, request.RulesetId, request.Fingerprint, request.Proposal, token)));
    }

    private static IResult Respond(LifeExperienceDraftResult result) => result.Status switch
    {
        LifeExperienceDraftStatus.Ready => Results.Ok(result.Draft),
        LifeExperienceDraftStatus.Unauthorized => Results.Unauthorized(),
        LifeExperienceDraftStatus.NotFound => Results.NotFound(),
        LifeExperienceDraftStatus.AccessUnavailable => Error(503, "character_authorization_unavailable"),
        LifeExperienceDraftStatus.Uninitialized => Error(409, "character_sheet_not_initialized"),
        LifeExperienceDraftStatus.ReadOnly => Error(403, "character_archived_read_only"),
        LifeExperienceDraftStatus.Invalid => Error(400, "invalid_life_experience_draft"),
        LifeExperienceDraftStatus.Conflict => Error(409, "life_experience_revision_or_rules_conflict"),
        LifeExperienceDraftStatus.AlreadyEarned => Error(409, "life_experiences_already_earned"),
        LifeExperienceDraftStatus.InventoryVerificationUnavailable => Error(422, "life_experience_inventory_verification_unavailable"),
        _ => Error(503, "life_experience_rules_unavailable")
    };

    private static IResult Error(int status, string error) => Results.Json(new { error }, statusCode: status);
}
