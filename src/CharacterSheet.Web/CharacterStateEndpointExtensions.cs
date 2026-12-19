using CharacterSheet.Application.Characters;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.Web;

/// <summary>
/// Routes mutable character-state requests through application authorization and validation before
/// they reach persistence.
/// </summary>
public static class CharacterStateEndpointExtensions
{
    public static void MapCharacterStateEndpoints(this WebApplication app)
    {
        app.MapGet("/api/characters/{characterId:guid}/state", async (
            Guid characterId,
            CharacterStateService service,
            CancellationToken cancellationToken) =>
            ToApiResult(
                await service.GetAsync(characterId, cancellationToken),
                mutating: false));

        app.MapPut("/api/characters/{characterId:guid}/state/progression", async (
            Guid characterId,
            CharacterAdvancementProgressRequest request,
            CharacterStateService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return ToApiResult(
                    await service.SetAdvancementProgressAsync(
                        characterId,
                        request.Value,
                        cancellationToken),
                    mutating: true);
            }
            catch (ArgumentOutOfRangeException exception)
            {
                return Results.BadRequest(new { error = exception.Message });
            }
        });

        app.MapPut("/api/characters/{characterId:guid}/state/currency", async (
            Guid characterId,
            CharacterCurrencyBalanceRequest request,
            CharacterStateService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return ToApiResult(
                    await service.SetCurrencyBalanceAsync(
                        characterId,
                        request.Key,
                        request.Amount,
                        cancellationToken),
                    mutating: true);
            }
            catch (ArgumentException exception)
            {
                return Results.BadRequest(new { error = exception.Message });
            }
        });

        app.MapDelete("/api/characters/{characterId:guid}/state/currency", async (
            Guid characterId,
            string key,
            CharacterStateService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return ToApiResult(
                    await service.RemoveCurrencyBalanceAsync(
                        characterId,
                        key,
                        cancellationToken),
                    mutating: true);
            }
            catch (ArgumentException exception)
            {
                return Results.BadRequest(new { error = exception.Message });
            }
        });

        app.MapPut("/api/characters/{characterId:guid}/state/profile", async (
            Guid characterId,
            CharacterProfileRequest request,
            CharacterStateService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return ToApiResult(
                    await service.SetProfileAsync(
                        characterId,
                        request.Alignment,
                        request.Deity,
                        request.Age,
                        request.Height,
                        request.Weight,
                        request.Appearance,
                        request.PersonalityTraits,
                        request.Ideals,
                        request.Bonds,
                        request.Flaws,
                        request.Backstory,
                        request.AlliesAndOrganizations,
                        request.Symbol,
                        cancellationToken),
                    mutating: true);
            }
            catch (ArgumentException exception)
            {
                return Results.BadRequest(new { error = exception.Message });
            }
        });

        app.MapPut("/api/characters/{characterId:guid}/state/health", async (
            Guid characterId,
            CharacterHealthRequest request,
            CharacterStateService service,
            CancellationToken cancellationToken) =>
            ToApiResult(
                await service.SetCurrentHitPointsAsync(
                    characterId,
                    request.CurrentHitPoints,
                    cancellationToken),
                mutating: true));

        app.MapPost("/api/characters/{characterId:guid}/state/health/adjust", async (
            Guid characterId,
            NativeManualHealthDeclaration request,
            NativeManualHealthService service,
            CancellationToken cancellationToken) =>
        {
            var change = await service.AdjustAsync(characterId, request, cancellationToken);
            return change.Result is { } result ? ToApiResult(result, mutating: true) :
                Results.Json(new { error = change.Error }, statusCode: change.Conflict ? 409 : 422);
        });

        app.MapPut("/api/characters/{characterId:guid}/state/death-saves", async (
            Guid characterId,
            CharacterDeathSavesRequest request,
            CharacterStateService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return ToApiResult(
                    await service.SetDeathSavesAsync(
                        characterId,
                        request.Successes,
                        request.Failures,
                        cancellationToken),
                    mutating: true);
            }
            catch (ArgumentOutOfRangeException exception)
            {
                return Results.BadRequest(new { error = exception.Message });
            }
        });

        app.MapPut("/api/characters/{characterId:guid}/state/rules-inputs", async (
            Guid characterId,
            CharacterRulesInputStateRequest request,
            CharacterStateService service,
            CharacterPresentationService presentation,
            CancellationToken cancellationToken) =>
        {
            try
            {
                // Persisted ranks are allocation inputs, not authoritative levels.
                // Ask the current Core-backed projection for the allowable allocation.
                // The Core kernel still caps effective levels if state changes between
                // this check and persistence.
                if (request.Kind?.Trim() == CharacterRulesInputKinds.CompetencyRank &&
                    request.Key?.Trim().StartsWith("competency.", StringComparison.Ordinal) == true)
                {
                    var state = await service.GetAsync(characterId, cancellationToken);
                    if (state.Status != CharacterStateAccessStatus.Ready || state.View is null)
                        return ToApiResult(state, mutating: true);
                    if (state.View.ReadOnly)
                        return Results.StatusCode(StatusCodes.Status403Forbidden);

                    var current = await presentation.GetAsync(characterId, cancellationToken);
                    var competency = current.View?.Mechanics?.Competencies?.Entries
                        .FirstOrDefault(entry => entry.Key == request.Key.Trim());
                    if (competency?.MaximumAllocatedRanks is not int maximum)
                        return Results.Conflict(new { error = "Current Rules Core competency allocation limit is unavailable." });
                    if (request.IntegerValue is not int rank || rank < 0 || rank > maximum)
                        return Results.BadRequest(new { error = $"Allocated ranks must be a whole number from 0 through {maximum}." });
                }
                return ToApiResult(
                    await service.SetRulesInputAsync(
                        characterId,
                        request.Kind,
                        request.Key,
                        request.IntegerValue,
                        request.BooleanValue,
                        request.TextValue,
                        cancellationToken),
                    mutating: true);
            }
            catch (ArgumentException exception)
            {
                return Results.BadRequest(new { error = exception.Message });
            }
        });

        app.MapDelete("/api/characters/{characterId:guid}/state/rules-inputs/{kind}", async (
            Guid characterId,
            string kind,
            string key,
            CharacterStateService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return ToApiResult(
                    await service.RemoveRulesInputAsync(
                        characterId,
                        kind,
                        key,
                        cancellationToken),
                    mutating: true);
            }
            catch (ArgumentException exception)
            {
                return Results.BadRequest(new { error = exception.Message });
            }
        });

        app.MapPut("/api/characters/{characterId:guid}/state/hit-point-gains/{advancementOccurrenceId:guid}/{classLevel:int}", async (
            Guid characterId,
            Guid advancementOccurrenceId,
            int classLevel,
            CharacterHitPointGainRequest request,
            CharacterStateService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return ToApiResult(
                    await service.SetHitPointGainAsync(
                        characterId,
                        advancementOccurrenceId,
                        classLevel,
                        request.HitDieValue,
                        cancellationToken),
                    mutating: true);
            }
            catch (Exception exception) when (
                exception is ArgumentException
                or InvalidOperationException)
            {
                return Results.BadRequest(new { error = exception.Message });
            }
        });

        app.MapDelete("/api/characters/{characterId:guid}/state/hit-point-gains/{advancementOccurrenceId:guid}/{classLevel:int}", async (
            Guid characterId,
            Guid advancementOccurrenceId,
            int classLevel,
            CharacterStateService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return ToApiResult(
                    await service.RemoveHitPointGainAsync(
                        characterId,
                        advancementOccurrenceId,
                        classLevel,
                        cancellationToken),
                    mutating: true);
            }
            catch (ArgumentException exception)
            {
                return Results.BadRequest(new { error = exception.Message });
            }
        });

        app.MapPost("/api/characters/{characterId:guid}/state/recovery/{procedureKey}", async (
            Guid characterId,
            string procedureKey,
            CharacterRecoveryRequest request,
            CharacterRecoveryService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return ToRecoveryApiResult(
                    await service.ResolveAsync(
                        characterId,
                        procedureKey,
                        request,
                        cancellationToken));
            }
            catch (ArgumentException exception)
            {
                return Results.BadRequest(new { error = exception.Message });
            }
        });

        app.MapPost("/api/characters/{characterId:guid}/state/inventory", async (
            Guid characterId,
            CharacterInventoryItemOccurrenceRequest request,
            CharacterStateService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var result = !string.IsNullOrWhiteSpace(request.ConceptKey)
                    ? await service.AddInventoryItemOccurrenceAsync(
                        characterId,
                        request.ConceptKey,
                        cancellationToken)
                    : await service.AddCustomInventoryItemOccurrenceAsync(
                        characterId,
                        request.CustomName
                            ?? throw new ArgumentException(
                                "A custom inventory item name is required when conceptKey is omitted."),
                        request.Quantity,
                        cancellationToken);
                return ToApiResult(result, mutating: true);
            }
            catch (ArgumentException exception)
            {
                return Results.BadRequest(new { error = exception.Message });
            }
        });

        app.MapPost("/api/characters/{characterId:guid}/state/inventory/transaction", async (
            Guid characterId,
            CharacterInventoryTransactionRequest request,
            CharacterStateService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return ToApiResult(
                    await service.ApplyInventoryTransactionAsync(
                        characterId,
                        (request.Consumptions ?? [])
                            .Select(value => new CharacterInventoryConsumption(
                                value.OccurrenceId,
                                value.Quantity))
                            .ToArray(),
                        (request.Additions ?? [])
                            .Select(value => new CharacterInventoryAddition(
                                value.ConceptKey,
                                value.CustomName,
                                value.Quantity))
                            .ToArray(),
                        cancellationToken,
                        request.OperationId),
                    mutating: true);
            }
            catch (Exception exception) when (
                exception is ArgumentException
                or InvalidOperationException
                or OverflowException)
            {
                return Results.BadRequest(new { error = exception.Message });
            }
        });

        app.MapPut("/api/characters/{characterId:guid}/state/inventory/{occurrenceId:guid}", async (
            Guid characterId,
            Guid occurrenceId,
            CharacterInventoryItemOccurrenceStateRequest request,
            CharacterStateService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return ToApiResult(
                    await service.UpdateInventoryItemOccurrenceAsync(
                        characterId,
                        occurrenceId,
                        request.Quantity,
                        request.IsCarried,
                        request.IsEquipped,
                        request.IsAttuned,
                        request.ContainerOccurrenceId,
                        cancellationToken, request.ArmorManufacturedSizeIndex, request.ShieldUsableOrdinaryUnmodified),
                    mutating: true);
            }
            catch (Exception exception) when (
                exception is ArgumentException
                or InvalidOperationException)
            {
                return Results.BadRequest(new { error = exception.Message });
            }
        });

        app.MapDelete("/api/characters/{characterId:guid}/state/inventory/{occurrenceId:guid}", async (
            Guid characterId,
            Guid occurrenceId,
            CharacterStateService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return ToApiResult(
                    await service.RemoveInventoryItemOccurrenceAsync(
                        characterId,
                        occurrenceId,
                        cancellationToken),
                    mutating: true);
            }
            catch (ArgumentException exception)
            {
                return Results.BadRequest(new { error = exception.Message });
            }
        });

        app.MapPost("/api/characters/{characterId:guid}/state/notes", async (
            Guid characterId,
            CharacterNoteRequest request,
            CharacterStateService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return ToApiResult(
                    await service.AddNoteAsync(
                        characterId,
                        request.Content,
                        cancellationToken),
                    mutating: true);
            }
            catch (ArgumentException exception)
            {
                return Results.BadRequest(new { error = exception.Message });
            }
        });

        app.MapPut("/api/characters/{characterId:guid}/state/notes/{noteId:guid}", async (
            Guid characterId,
            Guid noteId,
            CharacterNoteRequest request,
            CharacterStateService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return ToApiResult(
                    await service.UpdateNoteAsync(
                        characterId,
                        noteId,
                        request.Content,
                        cancellationToken),
                    mutating: true);
            }
            catch (ArgumentException exception)
            {
                return Results.BadRequest(new { error = exception.Message });
            }
        });

        app.MapDelete("/api/characters/{characterId:guid}/state/notes/{noteId:guid}", async (
            Guid characterId,
            Guid noteId,
            CharacterStateService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return ToApiResult(
                    await service.RemoveNoteAsync(
                        characterId,
                        noteId,
                        cancellationToken),
                    mutating: true);
            }
            catch (ArgumentException exception)
            {
                return Results.BadRequest(new { error = exception.Message });
            }
        });
        app.MapPost("/api/characters/{characterId:guid}/state/conditions", async (
            Guid characterId,
            CharacterConditionCreateRequest request,
            CharacterStateService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return ToApiResult(
                    await service.AddConditionAsync(
                        characterId,
                        request.ConceptKey,
                        request.CustomName,
                        request.Level,
                        request.CounterCurrent,
                        request.CounterMaximum,
                        request.Duration,
                        request.Notes,
                        cancellationToken),
                    mutating: true);
            }
            catch (ArgumentException exception)
            {
                return Results.BadRequest(new { error = exception.Message });
            }
        });

        app.MapPut("/api/characters/{characterId:guid}/state/conditions/{conditionId:guid}", async (
            Guid characterId,
            Guid conditionId,
            CharacterConditionUpdateRequest request,
            CharacterStateService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return ToApiResult(
                    await service.UpdateConditionAsync(
                        characterId,
                        conditionId,
                        request.CustomName,
                        request.Level,
                        request.CounterCurrent,
                        request.CounterMaximum,
                        request.Duration,
                        request.Notes,
                        cancellationToken),
                    mutating: true);
            }
            catch (ArgumentException exception)
            {
                return Results.BadRequest(new { error = exception.Message });
            }
        });

        app.MapDelete("/api/characters/{characterId:guid}/state/conditions/{conditionId:guid}", async (
            Guid characterId,
            Guid conditionId,
            CharacterStateService service,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return ToApiResult(
                    await service.RemoveConditionAsync(
                        characterId,
                        conditionId,
                        cancellationToken),
                    mutating: true);
            }
            catch (ArgumentException exception)
            {
                return Results.BadRequest(new { error = exception.Message });
            }
        });
    }

    private static IResult ToRecoveryApiResult(CharacterRecoveryResult result) => result.Status switch
    {
        CharacterRecoveryAccessStatus.Ready => Results.Ok(new
        {
            resolution = result.Resolution,
            state = result.State
        }),
        CharacterRecoveryAccessStatus.UnsupportedConsequence => Results.Json(new
        {
            error = result.Message ?? "Recovery uses a Character state consequence this version can not persist safely.",
            resolution = result.Resolution,
            state = result.State
        }, statusCode: StatusCodes.Status422UnprocessableEntity),
        CharacterRecoveryAccessStatus.NotFoundOrNotOwned => Results.NotFound(new
        {
            error = "Character unavailable."
        }),
        CharacterRecoveryAccessStatus.ProjectionUnavailable => Results.Json(new
        {
            error = result.Message ?? "Rules Core or Site Character projection is unavailable for this request."
        }, statusCode: StatusCodes.Status503ServiceUnavailable),
        CharacterRecoveryAccessStatus.Unauthenticated => Results.Unauthorized(),
        CharacterRecoveryAccessStatus.SheetNotInitialized => Results.NotFound(new
        {
            error = "Digital Character Sheet is not initialized."
        }),
        CharacterRecoveryAccessStatus.ArchivedReadOnly => Results.Conflict(new
        {
            error = "Archived Characters are read-only. Restore the Character through the Site before applying recovery."
        }),
        _ => Results.StatusCode(StatusCodes.Status500InternalServerError)
    };

    private static IResult ToApiResult(CharacterStateResult result, bool mutating) => result.Status switch
    {
        CharacterStateAccessStatus.Ready => Results.Ok(result.View),
        CharacterStateAccessStatus.NotFoundOrNotOwned => Results.NotFound(new
        {
            error = "Character unavailable."
        }),
        CharacterStateAccessStatus.ProjectionUnavailable => Results.Json(new
        {
            error = "Site Character authorization is unavailable for this request."
        }, statusCode: StatusCodes.Status503ServiceUnavailable),
        CharacterStateAccessStatus.Unauthenticated => Results.Unauthorized(),
        CharacterStateAccessStatus.SheetNotInitialized => Results.NotFound(new
        {
            error = "Digital Character Sheet is not initialized."
        }),
        CharacterStateAccessStatus.ArchivedReadOnly when mutating => Results.Conflict(new
        {
            error = "Archived Characters are read-only. Restore the Character through the Site before editing Character state."
        }),
        CharacterStateAccessStatus.EntryNotFound => Results.NotFound(new
        {
            error = "Character state entry unavailable."
        }),
        _ => Results.StatusCode(StatusCodes.Status500InternalServerError)
    };
}

public sealed record CharacterAdvancementProgressRequest(int? Value);

public sealed record CharacterCurrencyBalanceRequest(string Key, long Amount);

public sealed record CharacterProfileRequest(
    string? Alignment,
    string? Deity,
    string? Age,
    string? Height,
    string? Weight,
    string? Appearance,
    string? PersonalityTraits,
    string? Ideals,
    string? Bonds,
    string? Flaws,
    string? Backstory,
    string? AlliesAndOrganizations,
    string? Symbol);

public sealed record CharacterRulesInputStateRequest(
    string Kind,
    string Key,
    int? IntegerValue,
    bool? BooleanValue,
    string? TextValue);

public sealed record CharacterHitPointGainRequest(int HitDieValue);

public sealed record CharacterInventoryItemOccurrenceRequest(
    string? ConceptKey = null,
    string? CustomName = null,
    int Quantity = 1);

public sealed record CharacterInventoryConsumptionRequest(
    Guid OccurrenceId,
    int Quantity);

public sealed record CharacterInventoryAdditionRequest(
    string? ConceptKey = null,
    string? CustomName = null,
    int Quantity = 1);

public sealed record CharacterInventoryTransactionRequest(
    IReadOnlyList<CharacterInventoryConsumptionRequest>? Consumptions = null,
    IReadOnlyList<CharacterInventoryAdditionRequest>? Additions = null,
    Guid? OperationId = null);

public sealed record CharacterInventoryItemOccurrenceStateRequest(
    int Quantity,
    bool IsCarried,
    bool IsEquipped,
    bool IsAttuned,
    Guid? ContainerOccurrenceId,
    int? ArmorManufacturedSizeIndex = null, bool? ShieldUsableOrdinaryUnmodified = null);

public sealed record CharacterNoteRequest(string Content);

public sealed record CharacterHealthRequest(int? CurrentHitPoints);

public sealed record CharacterDeathSavesRequest(int Successes, int Failures);

public sealed record CharacterConditionCreateRequest(
    string? ConceptKey,
    string? CustomName,
    int? Level,
    int? CounterCurrent,
    int? CounterMaximum,
    string? Duration,
    string? Notes);

public sealed record CharacterConditionUpdateRequest(
    string? CustomName,
    int? Level,
    int? CounterCurrent,
    int? CounterMaximum,
    string? Duration,
    string? Notes);
