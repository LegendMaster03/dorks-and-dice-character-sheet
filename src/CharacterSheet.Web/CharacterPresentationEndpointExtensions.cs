using CharacterSheet.Application.Characters;

namespace CharacterSheet.Web;

/// <summary>
/// Exposes the authorized read-only presentation boundary. Build and mechanics results can be
/// independently unavailable without changing persisted Character state.
/// </summary>
public static class CharacterPresentationEndpointExtensions
{
    public static void MapCharacterPresentationEndpoints(this WebApplication app)
    {
        app.MapGet("/api/characters/{characterId:guid}/presentation", async (
            Guid characterId,
            CharacterPresentationService service,
            ILogger<CharacterPresentationService> logger,
            CancellationToken cancellationToken,
            string? taskTrainingKey = null,
            string? taskAbility = null) =>
        {
            if ((taskTrainingKey is null) != (taskAbility is null) ||
                taskTrainingKey is not null &&
                (taskTrainingKey.Length > 160 ||
                 !(taskTrainingKey.StartsWith("skill.", StringComparison.Ordinal) ||
                   taskTrainingKey.StartsWith("competency.", StringComparison.Ordinal)) ||
                 taskAbility is not ("strength" or "dexterity" or "constitution" or "intelligence" or "wisdom" or "charisma")))
                return Results.BadRequest(new { error = "A native training identity and valid task ability are required." });
            // This read-only task projection never changes the stored character.
            var result = await service.GetAsync(characterId, cancellationToken, taskTrainingKey, taskAbility);
            foreach (var diagnostic in result.IntegrationDiagnostics ?? [])
            {
                logger.LogWarning(
                    "Character presentation integration degradation for {CharacterId}: {Diagnostic}",
                    characterId,
                    diagnostic);
            }

            return result.Status switch
            {
                CharacterPresentationAccessStatus.Ready => Results.Ok(result.View),
                CharacterPresentationAccessStatus.NotFoundOrNotOwned => Results.NotFound(new
                {
                    error = "Character unavailable."
                }),
                CharacterPresentationAccessStatus.ProjectionUnavailable => Results.Json(new
                {
                    error = "Site Character authorization is unavailable for this request."
                }, statusCode: StatusCodes.Status503ServiceUnavailable),
                CharacterPresentationAccessStatus.Unauthenticated => Results.Unauthorized(),
                CharacterPresentationAccessStatus.SheetNotInitialized => Results.NotFound(new
                {
                    error = "Digital Character Sheet is not initialized."
                }),
                _ => Results.StatusCode(StatusCodes.Status500InternalServerError)
            };
        });
    }
}
