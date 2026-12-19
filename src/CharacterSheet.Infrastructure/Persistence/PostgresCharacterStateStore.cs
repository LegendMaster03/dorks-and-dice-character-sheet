using System.Security.Cryptography;
using System.Text.Json;
using CharacterSheet.Application.Persistence;
using CharacterSheet.Domain.Characters;
using Microsoft.EntityFrameworkCore;

namespace CharacterSheet.Infrastructure.Persistence;

/// <summary>
/// Persists character-owned routine state and inventory changes, preserving stable item occurrence
/// identifiers across updates.
/// </summary>
public sealed class PostgresCharacterStateStore(CharacterSheetDbContext dbContext)
    : ICharacterStateStore
{
    public Task<CharacterSheetRoot?> GetAsync(
        Guid characterId,
        CancellationToken cancellationToken = default) =>
        BuildQuery(tracking: false)
            .SingleOrDefaultAsync(value => value.CharacterId == characterId, cancellationToken);

    public async Task<IReadOnlyList<string>> GetVerifiedEventIdsAsync(Guid characterId,
        CancellationToken cancellationToken = default) =>
        await dbContext.Database.SqlQuery<string>(
            $"""SELECT "EventId" AS "Value" FROM character_verified_state_events WHERE "CharacterId" = {characterId}""")
            .ToArrayAsync(cancellationToken);

    public async Task<IReadOnlyList<CharacterSpellAcquisitionReceipt>> GetSpellAcquisitionReceiptsAsync(
        Guid characterId, CancellationToken cancellationToken = default)
    {
        // Retain removal receipts as well as current acquisitions. A mismatch
        // between the receipt payload and its owning event fails closed.
        var rows = await dbContext.Database.SqlQuery<string>(
            $"""SELECT CASE WHEN ("SpellAcquisition"::jsonb->>'eventId') = "EventId" THEN "SpellAcquisition" ELSE '' END AS "Value" FROM character_verified_state_events WHERE "CharacterId" = {characterId} AND "SpellAcquisition" IS NOT NULL""")
            .ToArrayAsync(cancellationToken);
        var receipts = rows.Select(CharacterSpellAcquisitionReceipt.Decode)
            .OrderBy(x => x.ExpectedRevision).ToArray();
        CharacterSpellAcquisitionReceipt.Replay(receipts);
        return receipts;
    }

    public async Task<IReadOnlyList<CharacterEarnedClassLevelReceipt>> GetEarnedClassLevelReceiptsAsync(
        Guid characterId, CancellationToken cancellationToken = default)
    {
        var rows = await dbContext.Database.SqlQuery<string>(
            $"""SELECT CASE WHEN ("EarnedClassLevel"::jsonb->>'eventId') = "EventId" THEN "EarnedClassLevel" ELSE '' END AS "Value" FROM character_verified_state_events WHERE "CharacterId" = {characterId} AND "EarnedClassLevel" IS NOT NULL""")
            .ToArrayAsync(cancellationToken);
        var receipts = rows.Select(CharacterEarnedClassLevelReceipt.Decode).OrderBy(r => r.ExpectedRevision).ToArray();
        if (receipts.Select(r => (r.OccurrenceId, r.ClassLevel)).Distinct().Count() != receipts.Length)
            throw new InvalidOperationException("Earned class level history is inconsistent.");
        return receipts;
    }

    public async Task<IReadOnlyList<CharacterEarnedFeatReceipt>> GetEarnedFeatReceiptsAsync(
        Guid characterId, CancellationToken cancellationToken = default)
    {
        var rows = await dbContext.Database.SqlQuery<string>(
            $"""SELECT CASE WHEN ("EarnedFeat"::jsonb->>'eventId') = "EventId" THEN "EarnedFeat" ELSE '' END AS "Value" FROM character_verified_state_events WHERE "CharacterId" = {characterId} AND "EarnedFeat" IS NOT NULL""")
            .ToArrayAsync(cancellationToken);
        var receipts = rows.Select(CharacterEarnedFeatReceipt.Decode).OrderBy(r => r.ExpectedRevision).ToArray();
        if (receipts.Any(r => r.CharacterId != characterId) ||
            receipts.Select(r => r.OpportunityId).Distinct(StringComparer.Ordinal).Count() != receipts.Length ||
            receipts.Select(r => r.AdvancementEntryId).Distinct().Count() != receipts.Length)
            throw new InvalidOperationException("Earned feat history is inconsistent.");
        return receipts;
    }

    public async Task<IReadOnlyList<CharacterMagicCastReceipt>> GetPendingTableCastsAsync(Guid characterId,
        CancellationToken cancellationToken = default)
    {
        // Find initiated receipts without the deterministic terminal receipt.
        // Revalidate the exact saved event chain; never treat a malformed
        // terminal record as an open or validly completed cast.
        var rows = await dbContext.Database.SqlQuery<string>(
            $"""SELECT CASE WHEN (a."MagicCast"::jsonb->>'receiptId') = a."EventId" THEN a."MagicCast" ELSE '' END AS "Value" FROM character_verified_state_events a WHERE a."CharacterId" = {characterId} AND a."MagicCast" IS NOT NULL AND a."MagicCast"::jsonb->'tableEvidence' IS NOT NULL AND a."MagicCast"::jsonb->'event'->>'state' = '0' AND NOT EXISTS (SELECT 1 FROM character_verified_state_events b WHERE b."CharacterId" = a."CharacterId" AND b."MagicCast" IS NOT NULL AND (b."MagicCast"::jsonb->'event'->'context'->'identity'->>'eventId') = (a."MagicCast"::jsonb->'event'->'context'->'identity'->>'eventId') AND b."MagicCast"::jsonb->'event'->>'state' IN ('1','2'))""")
            .ToArrayAsync(cancellationToken);
        var pending = rows.Select(CharacterMagicCastReceipt.Decode).ToArray();
        foreach (var receipt in pending)
            if (receipt.TableEvidence is null || receipt.Event.State != CharacterMagicCastState.Initiated ||
                receipt.Event.Context.Identity.CasterId != characterId.ToString("D") ||
                await GetMagicCastAsync(characterId, receipt.Event.Context.Identity.EventId, cancellationToken) != receipt.Event)
                throw new InvalidOperationException("Pending table cast history is inconsistent.");
        return pending;
    }

    public async Task<CharacterMagicCastEvent?> GetMagicCastAsync(Guid characterId, string castId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(castId) || castId.Length > 256 ||
            castId != castId.Trim() || castId.Any(char.IsControl))
            throw new ArgumentException("Invalid cast identity.", nameof(castId));
        // SQL returns only the two possible lifecycle receipts. Reconstruct
        // and verify the exact identity and transition, including tombstones.
        var rows = await dbContext.Database.SqlQuery<string>(
            $"""SELECT CASE WHEN ("MagicCast"::jsonb->>'receiptId') = "EventId" THEN "MagicCast" ELSE '' END AS "Value" FROM character_verified_state_events WHERE "CharacterId" = {characterId} AND "MagicCast" IS NOT NULL AND (("MagicCast"::jsonb -> 'event' -> 'context' -> 'identity' ->> 'eventId') COLLATE "C") = {castId}""")
            .ToArrayAsync(cancellationToken);
        CharacterMagicCastEvent? current = null;
        foreach (var receipt in rows.Select(CharacterMagicCastReceipt.Decode).OrderBy(x => x.ExpectedRevision))
        {
            if (receipt.Event.Context.Identity.CasterId != characterId.ToString("D") ||
                receipt.Event.Context.Identity.EventId != castId ||
                !CharacterMagicCastReceipt.MatchesPrior(current, receipt))
                throw new InvalidOperationException("Verified cast history is inconsistent.");
            current = receipt.Event;
        }
        return current;
    }

    public async Task<CharacterMagicLifecycleState?> GetMagicLifecycleAsync(Guid characterId,
        CancellationToken cancellationToken = default)
    {
        var rows = await dbContext.Database.SqlQuery<string>(
            $"""SELECT "Snapshot" AS "Value" FROM character_magic_lifecycle WHERE "CharacterId" = {characterId}""")
            .ToArrayAsync(cancellationToken);
        if (rows.Length == 0) return null;
        var state = CharacterMagicLifecycleState.DecodeStored(rows.Single());
        if (state.ScopeId != characterId.ToString("D"))
            throw new InvalidOperationException("Magical lifecycle scope does not match the character.");
        return state;
    }

    public async Task<CharacterMagicDisplaySnapshot?> GetMagicDisplayAsync(Guid characterId,
        long expectedRevision, CancellationToken cancellationToken = default)
    {
        // One statement uses the same PostgreSQL MVCC snapshot for the root
        // revision and both ledgers. Never present newer receipts alongside
        // older ordinary state.
        var rows = await dbContext.Database.SqlQuery<string>(
            $"""
            SELECT jsonb_build_object('snapshot',
                (SELECT "Snapshot" FROM character_magic_lifecycle WHERE "CharacterId" = r."CharacterId"),
                'acquisitions', COALESCE((SELECT jsonb_agg(CASE WHEN ("SpellAcquisition"::jsonb->>'eventId') = "EventId"
                    THEN "SpellAcquisition" ELSE '' END)
                    FROM character_verified_state_events WHERE "CharacterId" = r."CharacterId" AND "SpellAcquisition" IS NOT NULL),
                    '[]'::jsonb))::text AS "Value"
            FROM character_sheet_roots r WHERE r."CharacterId" = {characterId} AND r."MutationRevision" = {expectedRevision}
            """).ToArrayAsync(cancellationToken);
        if (rows.Length == 0) return null;
        using var document = JsonDocument.Parse(rows.Single());
        var root = document.RootElement;
        var receipts = root.GetProperty("acquisitions").EnumerateArray()
            .Select(x => CharacterSpellAcquisitionReceipt.Decode(x.GetString()!)).ToArray();
        var active = CharacterSpellAcquisitionReceipt.Replay(receipts);
        if (receipts.Any(x => x.ExpectedRevision >= expectedRevision))
            throw new InvalidOperationException("Acquisition display revision mismatch.");
        var stored = root.GetProperty("snapshot").GetString();
        var lifecycle = stored is null ? null : CharacterMagicLifecycleState.DecodeStored(stored);
        if (lifecycle is not null && lifecycle.ScopeId != characterId.ToString("D"))
            throw new InvalidOperationException("Magical display scope mismatch.");
        return new(active, lifecycle);
    }

    public async Task<CharacterSheetRoot?> SetAdvancementProgressAsync(
        Guid characterId,
        int? value,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null) return null;

        root.SetAdvancementProgress(value, changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        return root;
    }

    public async Task<CharacterSheetRoot?> SetCurrencyBalanceAsync(
        Guid characterId,
        string currencyKey,
        long amount,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null) return null;

        root.SetCurrencyBalance(currencyKey, amount, changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        return root;
    }

    public async Task<CharacterSheetRoot?> RemoveCurrencyBalanceAsync(
        Guid characterId,
        string currencyKey,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null) return null;

        root.RemoveCurrencyBalance(currencyKey, changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        return root;
    }

    public async Task<CharacterSheetRoot?> SetProfileAsync(
        Guid characterId,
        string? alignment,
        string? deity,
        string? age,
        string? height,
        string? weight,
        string? appearance,
        string? personalityTraits,
        string? ideals,
        string? bonds,
        string? flaws,
        string? backstory,
        string? alliesAndOrganizations,
        string? symbol,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null) return null;

        root.SetProfile(
            alignment,
            deity,
            age,
            height,
            weight,
            appearance,
            personalityTraits,
            ideals,
            bonds,
            flaws,
            backstory,
            alliesAndOrganizations,
            symbol,
            changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        return root;
    }

    public async Task<CharacterSheetRoot?> SetCurrentHitPointsAsync(
        Guid characterId,
        int? currentHitPoints,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null)
        {
            return null;
        }

        root.SetCurrentHitPoints(currentHitPoints, changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        return root;
    }

    public async Task<CharacterSheetRoot?> SetDeathSavesAsync(
        Guid characterId,
        int successes,
        int failures,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null)
        {
            return null;
        }

        root.SetDeathSaves(successes, failures, changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        return root;
    }

    public async Task<CharacterSheetRoot?> ApplyIntegerStateMutationsAsync(
        Guid characterId,
        IReadOnlyList<CharacterIntegerStateMutation> mutations,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(mutations);
        if (mutations.Any(value => CharacterNativeHealthKeys.IsManaged(value.ResourceKey) ||
            CharacterNativeMagicKeys.IsManaged(value.ResourceKey)))
            throw new InvalidOperationException("Native health inputs require a verified health transition.");
        // Resource transitions already evaluated by Rules Core must compare
        // against persisted PostgreSQL state, not merely an EF-tracked snapshot.
        // ExecuteUpdate compiles to a conditional UPDATE and obtains the row lock
        // before testing the expected current value. Concurrent requests using
        // the same expected value can therefore never both commit.
        if (mutations.Count == 1 &&
            mutations[0] is {
                Target: CharacterIntegerStateMutationTarget.Resource,
                Operation: CharacterIntegerStateMutationOperation.Set,
                ExpectedValue: int expected
            } guarded)
        {
            var key = CharacterRulesInputKey.Normalize(guarded.ResourceKey
                ?? throw new ArgumentException(
                    "An expected-current resource mutation requires a resource key.",
                    nameof(mutations)));
            if (guarded.Amount < 0)
                throw new ArgumentOutOfRangeException(nameof(mutations),
                    "A native resource current value can not be negative.");

            await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
            // Keep the same lock order as innate-ledger CAS: root first.
            // All aggregate changes must increment MutationRevision, even
            // when their caller timestamp does not advance UpdatedAt.
            var rootLock = await dbContext.CharacterSheets.FromSqlInterpolated(
                $"""SELECT * FROM character_sheet_roots WHERE "CharacterId" = {characterId} FOR UPDATE""")
                .AsNoTracking().SingleOrDefaultAsync(cancellationToken);
            if (rootLock is null)
                throw new InvalidOperationException(
                    "Character Sheet does not exist for this resource mutation.");

            if (CharacterOrdinaryCastingState.IsLegacyOrdinary(key))
                await RejectManagedOrdinaryAsync(characterId, cancellationToken);
            var changed = await dbContext.CharacterRulesInputs
                .Where(value => value.CharacterId == characterId &&
                    value.Kind == CharacterRulesInputKind.Resource &&
                    value.Key == key &&
                    value.IntegerValue == expected)
                .ExecuteUpdateAsync(update => update
                    .SetProperty(value => value.IntegerValue, (int?)guarded.Amount)
                    .SetProperty(value => value.UpdatedAt, changedAt),
                    cancellationToken);
            if (changed != 1)
            {
                var exists = await dbContext.CharacterSheets.AsNoTracking()
                    .AnyAsync(value => value.CharacterId == characterId, cancellationToken);
                throw new InvalidOperationException(exists
                    ? $"Resource '{key}' changed since the operation was evaluated."
                    : "Character Sheet does not exist for this resource mutation.");
            }

            // One root UPDATE under the existing root lock. The PostgreSQL
            // BEFORE UPDATE trigger advances MutationRevision from the locked
            // database row, not the caller's possibly stale EF snapshot.
            // Do not issue a second UPDATE for UpdatedAt: the trigger would
            // correctly count it as another root revision. Preserve timestamp
            // monotonicity within this same statement instead.
            var rooted = await dbContext.CharacterSheets
                .Where(value => value.CharacterId == characterId &&
                    value.MutationRevision == rootLock.MutationRevision &&
                    value.MutationRevision < long.MaxValue)
                .ExecuteUpdateAsync(update => update
                    .SetProperty(value => value.MutationRevision,
                        value => value.MutationRevision + 1L)
                    .SetProperty(value => value.UpdatedAt,
                        value => value.UpdatedAt >= changedAt
                            ? value.UpdatedAt : changedAt), cancellationToken);
            if (rooted != 1)
                throw new DbUpdateConcurrencyException(
                    "Character changed during the guarded native resource mutation.");
            await transaction.CommitAsync(cancellationToken);
            // Do not return the tracked root from before the conditional UPDATE.
            return await GetAsync(characterId, cancellationToken);
        }
        if (mutations.Any(value => value.ExpectedValue is not null))
            throw new InvalidOperationException(
                "Expected-current mutations must be one native resource Set operation.");

        await using var ordinaryLock = mutations.Any(value =>
            CharacterOrdinaryCastingState.IsLegacyOrdinary(value.ResourceKey))
            ? await LockLegacyOrdinaryAsync(characterId, cancellationToken) : null;
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null) return null;
        root.ApplyIntegerStateMutations(mutations, changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        if (ordinaryLock is not null) await ordinaryLock.CommitAsync(cancellationToken);
        return root;
    }

    public async Task<CharacterSheetRoot?> CommitVerifiedIntegerBatchAsync(
        Guid characterId,
        CharacterVerifiedIntegerBatch batch,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(batch);
        if (batch.ExpectedRevision is < 0 or long.MaxValue ||
            batch.EventIds is null || batch.EventIds.Count is < 1 or > 1200 ||
            batch.EventIds.Any(id => string.IsNullOrWhiteSpace(id) || id.Length > 160 ||
                id != id.Trim() || id.Any(char.IsControl)) ||
            batch.EventIds.Distinct(StringComparer.Ordinal).Count() != batch.EventIds.Count ||
            batch.Mutations is null || batch.Mutations.Count > 300 ||
            (batch.HealthInputs?.Count ?? 0) > 300 ||
            batch.Mutations.Count + (batch.HealthInputs?.Count ?? 0) == 0 &&
                batch.OrdinaryCasting is null && batch.SpellAcquisition is null && batch.MagicCast is null && batch.MagicLifecycle is null && batch.Advancement is null && batch.EarnedFeat is null)
            throw new ArgumentException("A bounded verified batch and distinct event IDs are required.", nameof(batch));

        // Copy the plan before asynchronous work. Restrict it to exact Set
        // transitions of already initialized values, not free-form adjustments.
        var events = batch.EventIds.ToArray();
        var mutations = batch.Mutations.ToArray();
        var healthInputs = batch.HealthInputs?.ToArray() ?? [];
        // Encode before async work; the exact immutable strings are compared
        // and committed under the existing root lock.
        string? previousCasting = batch.OrdinaryCasting?.Expected?.Encode();
        string? nextCasting = batch.OrdinaryCasting?.Next.Encode();
        if (batch.OrdinaryCasting is { } casting &&
            (nextCasting is null || previousCasting == nextCasting ||
             casting.Expected is { } old && old.Profile != casting.Next.Profile))
            throw new ArgumentException("Ordinary casting initialization/change must preserve a valid selected profile.", nameof(batch));
        var acquisition = batch.SpellAcquisition;
        var acquisitionEvidence = acquisition?.Receipt.Encode();
        if (acquisition is not null &&
            (acquisition.Receipt.ExpectedRevision != batch.ExpectedRevision ||
             !events.Contains(acquisition.Receipt.EventId, StringComparer.Ordinal)))
            throw new ArgumentException("Spell acquisition evidence must bind the same revision and event.", nameof(batch));
        var cast = batch.MagicCast;
        var castEvidence = cast?.Next.Encode();
        var materials = cast?.Materials?.ToArray() ?? [];
        if (cast is not null)
        {
            var next = cast.Next;
            if (next.Event.Context.Identity.CasterId != characterId.ToString("D") ||
                next.ExpectedRevision != batch.ExpectedRevision ||
                !events.Contains(next.ReceiptId, StringComparer.Ordinal) ||
                !CharacterMagicCastReceipt.MatchesPrior(cast.Expected, next) ||
                acquisition is not null ||
                materials.Length > 64 ||
                materials.Any(m => m is null || m.OccurrenceId == Guid.Empty ||
                    m.NextQuantity < 0 || m.ExpectedQuantity <= m.NextQuantity) ||
                materials.Select(m => m.OccurrenceId).Distinct().Count() != materials.Length ||
                next.Event.State != CharacterMagicCastState.Completed &&
                    (materials.Length > 0 || batch.OrdinaryCasting is not null ||
                        mutations.Length > 0 || healthInputs.Length > 0) ||
                next.Event.State == CharacterMagicCastState.Completed &&
                    ((next.Event.Context.Identity.PaymentRoute == 0) != (batch.OrdinaryCasting is not null)) ||
                next.Event.State == CharacterMagicCastState.Completed &&
                    batch.OrdinaryCasting is { Expected: null })
                throw new ArgumentException("Invalid verified cast transaction shape.", nameof(batch));
        }
        var lifecycle = batch.MagicLifecycle;
        string? expectedLifecycle = null;
        string? nextLifecycle = null;
        if (lifecycle is not null)
        {
            var lifecycleEvents = lifecycle.Validate(characterId);
            expectedLifecycle = lifecycle.Expected?.EncodeStored();
            nextLifecycle = lifecycle.Next.EncodeStored();
            var payloads = lifecycle.Next.PersistentPayloads.Where(p =>
                !lifecycle.EvaluatedPrior.PersistentPayloads.Any(o => o.OccurrenceId == p.OccurrenceId)).ToArray();
            if (payloads.Length > 0 &&
                (cast is null || cast.Next.Event.State != CharacterMagicCastState.Completed ||
                    payloads.Any(p => p.Plan.CastId != cast.Next.Event.Context.Identity.EventId ||
                        p.Plan.SpellId != cast.Next.Event.Context.Identity.SpellId ||
                        p.GrantId != cast.Next.Event.Context.Identity.GrantId ||
                        p.Plan.SourceOccurrenceId != cast.Next.Event.Context.Identity.OccurrenceId ||
                        p.SourceId != cast.Next.Event.Context.SourceId ||
                        p.FormId != cast.Next.Event.Context.Identity.FormId ||
                        p.Plan.ActualTier != cast.Next.Event.Context.Identity.ActualTier ||
                        p.Plan.EffectiveTier != cast.Next.Event.Context.EffectiveTier ||
                        p.Plan.TargetId != cast.Next.Event.Context.Identity.TargetRef)))
                throw new ArgumentException("Persistent payload must bind the same completed cast.", nameof(batch));
            if (lifecycleEvents.Any(id => !events.Contains(id, StringComparer.Ordinal)) ||
                acquisition is not null ||
                cast is not null && (cast.Next.Event.State != CharacterMagicCastState.Completed ||
                    cast.Next.Event.Context.Identity.Fingerprint != lifecycle.Next.Fingerprint))
                throw new ArgumentException("Magical lifecycle change must bind its events and compatible transaction.", nameof(batch));
        }
        var advancement = batch.Advancement;
        var advancementOptions = advancement?.SelectedOptions?.ToDictionary(x => x.Key, x => x.Value, StringComparer.Ordinal);
        string? advancementPrior = null;
        string? earnedLevelEvidence = null;
        if (advancement is not null)
        {
            advancement = advancement with { SelectedOptions = advancementOptions! };
            advancement.Validate();
            advancementPrior = advancement.ExpectedOrdinary?.Encode();
            earnedLevelEvidence = advancement.Fingerprint is null ? null : advancement.Receipt(batch.ExpectedRevision).Encode();
            if (advancement.Decisions is not null &&
                advancement.Decisions.ExpectedOriginRevision != batch.ExpectedOriginRevision)
                throw new ArgumentException("Class decisions must bind the transaction's Origin revision.", nameof(batch));
            if (!events.Contains(advancement.EventId, StringComparer.Ordinal) ||
                acquisition is not null || cast is not null || lifecycle is not null ||
                batch.OrdinaryCasting is not null && advancementPrior != previousCasting)
                throw new ArgumentException("Verified advancement must bind its ordinary transition and event.", nameof(batch));
        }
        var feat = batch.EarnedFeat;
        string? featEvidence = null;
        if (feat is not null)
        {
            featEvidence = feat.Encode();
            if (feat.CharacterId != characterId || feat.ExpectedRevision != batch.ExpectedRevision ||
                batch.ExpectedOriginRevision is null || events.Length != 1 || events[0] != feat.EventId ||
                batch.OrdinaryCasting is not null || acquisition is not null || cast is not null ||
                lifecycle is not null || advancement is not null || healthInputs.Length != 0 || mutations.Length != 0)
                throw new ArgumentException("An earned feat must use the exact isolated verified event.", nameof(batch));
        }
        var healthKeys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var change in healthInputs)
        {
            if (change is null || string.IsNullOrWhiteSpace(change.Key) ||
                change.Key != CharacterRulesInputKey.Normalize(change.Key) ||
                CharacterNativeHealthKeys.Kind(change.Key) is not { } kind ||
                !healthKeys.Add(change.Key) || change.Expected == change.Next ||
                !CharacterNativeHealthKeys.IsManaged(change.Key) && change.Next is not null)
                throw new ArgumentException("Invalid or duplicate verified health input change.", nameof(batch));
            foreach (var value in new[] { change.Expected, change.Next }.OfType<CharacterHealthInputValue>())
            {
                if (kind == CharacterRulesInputKind.Resource
                    ? value.IntegerValue is not (>= 0 and <= 1_000_000) || value.TextValue is not null
                    : value.IntegerValue is not null || string.IsNullOrWhiteSpace(value.TextValue) ||
                        value.TextValue.Length > 160 || value.TextValue != value.TextValue.Trim() ||
                        value.TextValue.Any(char.IsControl))
                    throw new ArgumentException("Invalid health input value.", nameof(batch));
            }
        }
        var targets = new HashSet<(CharacterIntegerStateMutationTarget, string?)>();
        foreach (var mutation in mutations)
        {
            if (mutation is null || mutation.Operation != CharacterIntegerStateMutationOperation.Set ||
                mutation.ExpectedValue is not int expected || expected < 0 || mutation.Amount < 0 ||
                !Enum.IsDefined(mutation.Target) ||
                (mutation.Target == CharacterIntegerStateMutationTarget.Resource) != (mutation.ResourceKey is not null))
                throw new ArgumentException("Verified batch mutations require bounded nonnegative exact Set inputs.", nameof(batch));
            var key = mutation.ResourceKey is null ? null : CharacterRulesInputKey.Normalize(mutation.ResourceKey);
            if (key is not null && (healthKeys.Contains(key) || CharacterNativeHealthKeys.IsManaged(key) ||
                CharacterNativeHealthKeys.IsLegacyDice(key) || CharacterNativeHealthKeys.IsLegacyTemporary(key) ||
                CharacterNativeMagicKeys.IsManaged(key)))
                throw new ArgumentException("Health-owned resources require the typed health input changes.", nameof(batch));
            if (!targets.Add((mutation.Target, key)))
                throw new ArgumentException("A verified batch can set each target only once.", nameof(batch));
        }

        // Do not reuse possibly stale tracked values. The dedicated operation
        // must never discard pending changes belonging to another operation.
        if (dbContext.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Verified batch requires a clean persistence context.");
        dbContext.ChangeTracker.Clear();
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var locked = await dbContext.CharacterSheets.FromSqlInterpolated(
            $"""SELECT * FROM character_sheet_roots WHERE "CharacterId" = {characterId} FOR UPDATE""")
            .AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (locked is null) return null;

        // Receipts are character-scoped and survive ordinary state edits.
        // Reject any repeated event, even if a new revision is supplied.
        // We do not return stale previously computed state as a new result.
        var replay = await dbContext.Database.SqlQuery<int>(
            $"""SELECT 1 AS "Value" FROM character_verified_state_events WHERE "CharacterId" = {characterId} AND "EventId" = ANY({events}) LIMIT 1""")
            .ToArrayAsync(cancellationToken);
        if (replay.Length != 0)
            throw new InvalidOperationException("A verified state event was already committed.");
        if (locked.MutationRevision != batch.ExpectedRevision)
            throw new InvalidOperationException("Character state changed since the operation was evaluated.");

        // Independently versioned ledgers serialize on the same root lock.
        if (batch.ExpectedOriginRevision is long expectedOrigin)
        {
            var actualOrigin = await dbContext.AuthorizedOrigins.AsNoTracking()
                .Where(x => x.CharacterId == characterId)
                .Select(x => (long?)x.Revision).SingleOrDefaultAsync(cancellationToken);
            if (expectedOrigin < 0 || (actualOrigin ?? 0) != expectedOrigin)
                throw new InvalidOperationException("Character Origin changed since the operation was evaluated.");
        }
        if (batch.RequireNoInnateSpellLedger && await dbContext.InnateSpellLedgers.AsNoTracking()
            .AnyAsync(x => x.CharacterId == characterId, cancellationToken))
            throw new InvalidOperationException("A separate innate spell ledger requires coordinated rest recovery.");

        if (batch.RequireNoLiveMagicEffects &&
            (await GetMagicLifecycleAsync(characterId, cancellationToken))?.Occurrences.Any(
                o => o.Phase != CharacterMagicEffectPhase.Terminated) == true)
            throw new InvalidOperationException("Live magical effects require coordinated lifecycle recovery.");

        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null || root.MutationRevision != batch.ExpectedRevision)
            throw new InvalidOperationException("Character state changed since the operation was evaluated.");

        if (feat is not null)
        {
            var priorFeats = await GetEarnedFeatReceiptsAsync(characterId, cancellationToken);
            if (priorFeats.Any(r => r.OpportunityId == feat.OpportunityId ||
                    r.AdvancementEntryId == feat.AdvancementEntryId) ||
                root.AdvancementEntries.Any(e => e.Id == feat.AdvancementEntryId))
                throw new InvalidOperationException("The earned feat opportunity is already spent.");
        }

        // Managed casting is one complete saved snapshot, never a second
        // pool alongside legacy ordinary balances. A legacy migration requires
        // a separate explicitly verified transition, not this bootstrap path.
        var magicRows = root.RulesInputs.Where(input =>
            CharacterNativeMagicKeys.IsManaged(input.Key)).ToArray();
        if (nextCasting is not null)
        {
            if (magicRows.Any(row => row.Key != CharacterOrdinaryCastingState.Key ||
                    row.Kind != CharacterRulesInputKind.StringFact) ||
                magicRows.Length > 1 ||
                root.RulesInputs.Any(row => CharacterOrdinaryCastingState.IsLegacyOrdinary(row.Key)) ||
                root.RulesInputs.Any(row => row.Kind == CharacterRulesInputKind.Choice &&
                    row.Key == "spellcasting.resource-system" &&
                    row.TextValue != batch.OrdinaryCasting!.Next.Profile) ||
                mutations.Any(m => CharacterOrdinaryCastingState.IsLegacyOrdinary(m.ResourceKey)) ||
                magicRows.SingleOrDefault()?.TextValue != previousCasting)
                throw new InvalidOperationException("Ordinary casting state is stale, conflicting, or requires migration.");
        }
        if (magicRows.Length > 0 && mutations.Any(m =>
                CharacterOrdinaryCastingState.IsLegacyOrdinary(m.ResourceKey)))
            throw new InvalidOperationException("Managed casting excludes legacy ordinary resource transitions.");

        CharacterAdvancementEntry? advancedEntry = null;
        if (advancement is not null)
        {
            if (magicRows.Length > 1 ||
                magicRows.Any(row => row.Key != CharacterOrdinaryCastingState.Key ||
                    row.Kind != CharacterRulesInputKind.StringFact) ||
                magicRows.SingleOrDefault()?.TextValue != advancementPrior ||
                root.RulesInputs.Any(row => CharacterOrdinaryCastingState.IsLegacyOrdinary(row.Key)) ||
                root.AdvancementEntries.Any(e => e.Kind != CharacterAdvancementKind.Class &&
                    e.Kind != CharacterAdvancementKind.Feat) ||
                root.AdvancementEntries.Any(e => e.Kind == CharacterAdvancementKind.Class &&
                    e.RuleConceptKey == advancement.ClassId && e.Id != advancement.OccurrenceId))
                throw new InvalidOperationException("Advancement source or ordinary resource state changed since review.");
            advancedEntry = root.AdvancementEntries.SingleOrDefault(e => e.Id == advancement.OccurrenceId);
            if (advancement.FinalizeStartingLevel)
            {
                if (!root.CreationCandidate || batch.ExpectedOriginRevision is not > 0 ||
                    root.AdvancementEntries.Count != 1 ||
                    advancedEntry is not { Kind: CharacterAdvancementKind.Class, Ordinal: 0, Level: 1 } ||
                    advancedEntry.RuleConceptKey != advancement.ClassId ||
                    root.HitPointGains.Count != 1 ||
                    root.HitPointGains.Single().AdvancementOccurrenceId != advancement.OccurrenceId ||
                    root.HitPointGains.Single().ClassLevel != 1 ||
                    root.HitPointGains.Single().HitDieValue != advancement.HitDieValue ||
                    root.RulesInputs.Any(row => row.Kind == CharacterRulesInputKind.KnownSpell ||
                        CharacterNativeMagicKeys.IsLearned(row.Key)) ||
                    (await GetEarnedClassLevelReceiptsAsync(characterId, cancellationToken)).Count != 0 ||
                    (await GetSpellAcquisitionReceiptsAsync(characterId, cancellationToken)).Count != 0 ||
                    root.RulesInputs.Any(row => row.Key.StartsWith("native-decision.", StringComparison.Ordinal) &&
                        (advancement.Decisions is null || row.Kind != CharacterRulesInputKind.Choice ||
                         !row.Key.StartsWith("native-decision." + advancement.ClassId + ".", StringComparison.Ordinal))))
                    throw new InvalidOperationException("Starting class evidence is incomplete, stale, or already earned.");
            }
            else if (advancement.PreviousLevel == 0)
            {
                if (advancedEntry is not null || !root.AdvancementEntries.Any(e => e.Kind == CharacterAdvancementKind.Class))
                    throw new InvalidOperationException("Verified multiclass occurrence is unavailable.");
                CharacterNormalProgressionPolicy.EnsureNewProgressionAllowed(root.AdvancementEntries, CharacterAdvancementKind.Class);
            }
            else
            {
                if (advancedEntry is null || advancedEntry.Kind != CharacterAdvancementKind.Class ||
                    advancedEntry.RuleConceptKey != advancement.ClassId || advancedEntry.Level != advancement.PreviousLevel)
                    throw new InvalidOperationException("Verified class level changed since review.");
                CharacterNormalProgressionPolicy.EnsureLevelChangeAllowed(root.AdvancementEntries, advancedEntry, advancement.NextLevel);
            }
        }

        CharacterSpellAcquisitionReceipt? removedAcquisition = null;
        if (acquisition is not null)
        {
            var history = await GetSpellAcquisitionReceiptsAsync(characterId, cancellationToken);
            var active = CharacterSpellAcquisitionReceipt.Replay(history);
            var scoped = root.RulesInputs.Where(row => row.Kind == CharacterRulesInputKind.KnownSpell || CharacterNativeMagicKeys.IsLearned(row.Key)).ToArray();
            if (scoped.Length != active.Count || scoped.Any(row => row.Kind != CharacterRulesInputKind.KnownSpell ||
                    row.TextValue is not null || row.IntegerValue is not null || row.BooleanValue is not null ||
                    !CharacterNativeMagicKeys.TryReadLearned(row.Key, out _, out _)) ||
                active.Any(receipt => !scoped.Any(row => row.Key ==
                    CharacterNativeMagicKeys.Learned(receipt.OccurrenceId, receipt.SpellId!))))
                throw new InvalidOperationException("Scoped decisions conflict with verified acquisition history.");
            CharacterSpellAcquisitionReceipt.Replay(history.Append(acquisition.Receipt));
            if (acquisition.Receipt.PriorAcquisitionEventId is { } prior)
                removedAcquisition = active.Single(row => row.EventId == prior);
            if (acquisition.Receipt.SpellId is { } spell &&
                scoped.Any(row => row.Key == CharacterNativeMagicKeys.Learned(
                    acquisition.Receipt.OccurrenceId, spell)))
                throw new InvalidOperationException("The recorded spell decision changed since evaluation.");
        }

        if (cast is not null)
        {
            var prior = await GetMagicCastAsync(characterId, cast.Next.Event.Context.Identity.EventId, cancellationToken);
            if (prior != cast.Expected || !CharacterMagicCastReceipt.MatchesPrior(prior, cast.Next))
                throw new InvalidOperationException("The casting event changed since evaluation.");
            var pending = await GetPendingTableCastsAsync(characterId, cancellationToken);
            // A pending table-authorized cast may not be finalized via a
            // different adapter that omits its durable claim and evidence.
            if (cast.Next.TableEvidence is null && pending.Any(p => p.Event == prior))
                throw new InvalidOperationException("Local table casting evidence is required for this terminal phase.");
            if (cast.Next.TableEvidence is { } table)
            {
                if (batch.ExpectedOriginRevision != table.OriginRevision || !batch.RequireNoInnateSpellLedger ||
                    materials.Length != 0)
                    throw new ArgumentException("Local table casting must retain exact Origin and ledger evidence and have no material debit.", nameof(batch));
                if (cast.Next.Event.State == CharacterMagicCastState.Initiated
                    ? pending.Count != 0
                    : pending.Count != 1 || pending[0].Event != prior ||
                        pending[0].TableEvidence!.ActorId != table.ActorId ||
                        pending[0].TableEvidence!.OriginRevision != table.OriginRevision ||
                        pending[0].TableEvidence!.RollRequirement != table.RollRequirement)
                    throw new InvalidOperationException("Local table casting claim changed since evaluation.");
            }
            foreach (var material in materials)
            {
                var item = root.InventoryItemOccurrences.SingleOrDefault(x => x.Id == material.OccurrenceId);
                if (item?.Quantity != material.ExpectedQuantity)
                    throw new InvalidOperationException("A casting material quantity changed since evaluation.");
                // Depleting a container could detach unrelated inventory.
                // That consequence needs its own verified operation.
                if (material.NextQuantity == 0 && root.InventoryItemOccurrences.Any(
                    x => x.ContainerOccurrenceId == material.OccurrenceId))
                    throw new InvalidOperationException("Casting material contains other inventory.");
            }
        }

        if (lifecycle is not null &&
            (await GetMagicLifecycleAsync(characterId, cancellationToken))?.EncodeStored() != expectedLifecycle)
            throw new InvalidOperationException("Magical lifecycle scope changed since evaluation.");

        // Check every value against the locked, freshly read aggregate.
        // Current HP and death saves were not previously supported by the
        // single-resource ExpectedValue branch.
        foreach (var mutation in mutations)
        {
            int? actual = mutation.Target switch
            {
                CharacterIntegerStateMutationTarget.CurrentHitPoints => root.CurrentHitPoints,
                CharacterIntegerStateMutationTarget.DeathSaveSuccesses => root.DeathSaveSuccesses,
                CharacterIntegerStateMutationTarget.DeathSaveFailures => root.DeathSaveFailures,
                CharacterIntegerStateMutationTarget.Resource => root.RulesInputs.SingleOrDefault(input =>
                    input.Kind == CharacterRulesInputKind.Resource &&
                    input.Key == CharacterRulesInputKey.Normalize(mutation.ResourceKey!))?.IntegerValue,
                _ => null
            };
            if (actual != mutation.ExpectedValue)
                throw new InvalidOperationException("A verified state target changed since the operation was evaluated.");
        }

        // Validate typed health inputs against the same locked aggregate,
        // and ensure the resulting temporary HP slot has coherent provenance.
        var healthValues = root.RulesInputs.Where(input =>
                CharacterNativeHealthKeys.Kind(input.Key) == input.Kind)
            .ToDictionary(input => input.Key, input =>
                new CharacterHealthInputValue(input.IntegerValue, input.TextValue), StringComparer.Ordinal);
        foreach (var change in healthInputs)
        {
            if (healthValues.GetValueOrDefault(change.Key) != change.Expected)
                throw new InvalidOperationException("A verified health input changed since the operation was evaluated.");
            if (change.Next is null) healthValues.Remove(change.Key);
            else healthValues[change.Key] = change.Next;
        }
        if (healthInputs.Length > 0)
        {
            var hasDice = healthValues.Keys.Any(key => key.StartsWith(CharacterNativeHealthKeys.HitDiePrefix,
                StringComparison.Ordinal));
            if (hasDice && healthValues.Keys.Any(CharacterNativeHealthKeys.IsLegacyDice))
                throw new InvalidOperationException("Native and legacy Hit Dice balances can not coexist.");
            var hasTemp = healthValues.TryGetValue(CharacterNativeHealthKeys.TemporaryHitPoints, out var temp);
            var hasGrant = healthValues.ContainsKey(CharacterNativeHealthKeys.TemporaryGrant);
            if (hasGrant != (hasTemp && temp!.IntegerValue > 0) ||
                hasTemp && healthValues.Keys.Any(CharacterNativeHealthKeys.IsLegacyTemporary))
                throw new InvalidOperationException("Temporary HP and exact grant identity must be committed together.");
        }

        try
        {
            if (advancement is not null)
            {
                if (advancedEntry is null)
                {
                    var ordinal = root.AdvancementEntries.Where(e => e.Kind == CharacterAdvancementKind.Class)
                        .Select(e => e.Ordinal ?? -1).DefaultIfEmpty(-1).Max() + 1;
                    advancedEntry = root.AddAdvancement(CharacterAdvancementKind.Class, advancement.ClassId,
                        Math.Max(1, ordinal), null, changedAt, advancement.OccurrenceId);
                }
                else if (!advancement.FinalizeStartingLevel)
                    root.SetAdvancementLevel(advancedEntry.Id, advancement.NextLevel, changedAt);
                if (advancement.FinalizeStartingLevel)
                {
                    foreach (var proposal in root.RulesInputs.Where(row =>
                        row.Key.StartsWith("native-decision.", StringComparison.Ordinal)).ToArray())
                        root.RemoveRulesInput(proposal.Kind, proposal.Key, changedAt);
                    root.RecordVerifiedStateChange(changedAt);
                }
                foreach (var pair in advancement.SelectedOptions)
                    root.SetRulesInput(CharacterRulesInputKind.Choice, pair.Key, null, null, pair.Value, changedAt);
                if (!advancement.FinalizeStartingLevel)
                    root.SetHitPointGain(advancedEntry.Id, advancement.NextLevel, advancement.HitDieValue, changedAt);
            }
            root.ApplyIntegerStateMutations(mutations, changedAt);
            foreach (var change in healthInputs)
            {
                var kind = CharacterNativeHealthKeys.Kind(change.Key)!.Value;
                if (change.Next is null) root.RemoveRulesInput(kind, change.Key, changedAt);
                else root.SetRulesInput(kind, change.Key, change.Next.IntegerValue, null,
                    change.Next.TextValue, changedAt);
            }
            if (nextCasting is not null)
                root.SetRulesInput(CharacterRulesInputKind.StringFact, CharacterOrdinaryCastingState.Key,
                    null, null, nextCasting, changedAt);
            if (removedAcquisition is not null)
                root.RemoveRulesInput(CharacterRulesInputKind.KnownSpell,
                    CharacterNativeMagicKeys.Learned(removedAcquisition.OccurrenceId, removedAcquisition.SpellId!), changedAt);
            if (acquisition?.Receipt.SpellId is { } acquiredSpell)
                root.SetRulesInput(CharacterRulesInputKind.KnownSpell,
                    CharacterNativeMagicKeys.Learned(acquisition.Receipt.OccurrenceId, acquiredSpell),
                    null, null, null, changedAt);
            if (cast is not null)
            {
                if (materials.Length > 0)
                    root.ApplyInventoryTransaction(materials.Select(m => new CharacterInventoryConsumption(
                        m.OccurrenceId, m.ExpectedQuantity - m.NextQuantity)).ToArray(), [], changedAt);
            }
            if (feat is not null)
                root.AddAdvancement(CharacterAdvancementKind.Feat, feat.FeatId,
                    null, null, changedAt, feat.AdvancementEntryId);
            if (cast is not null || lifecycle is not null)
                root.RecordVerifiedStateChange(changedAt);
            await dbContext.SaveChangesAsync(cancellationToken);
            if (lifecycle is not null)
            {
                var count = expectedLifecycle is null
                    ? await dbContext.Database.ExecuteSqlInterpolatedAsync(
                        $"""INSERT INTO character_magic_lifecycle ("CharacterId", "Snapshot") VALUES ({characterId}, {nextLifecycle})""", cancellationToken)
                    : await dbContext.Database.ExecuteSqlInterpolatedAsync(
                        $"""UPDATE character_magic_lifecycle SET "Snapshot" = {nextLifecycle} WHERE "CharacterId" = {characterId} AND "Snapshot" = {expectedLifecycle}""", cancellationToken);
                if (count != 1) throw new InvalidOperationException("Magical lifecycle scope changed before commit.");
            }
            // The existing PostgreSQL root trigger advances the database
            // revision once, irrespective of the number of aggregate setters.
            foreach (var eventId in events)
            {
                if (feat is not null && eventId == feat.EventId)
                    await dbContext.Database.ExecuteSqlInterpolatedAsync(
                        $"""INSERT INTO character_verified_state_events ("CharacterId", "EventId", "CreatedAt", "EarnedFeat") VALUES ({characterId}, {eventId}, {changedAt}, {featEvidence})""",
                        cancellationToken);
                else if (acquisition is not null && eventId == acquisition.Receipt.EventId)
                    await dbContext.Database.ExecuteSqlInterpolatedAsync(
                        $"""INSERT INTO character_verified_state_events ("CharacterId", "EventId", "CreatedAt", "SpellAcquisition") VALUES ({characterId}, {eventId}, {changedAt}, {acquisitionEvidence})""",
                        cancellationToken);
                else if (advancement is not null && eventId == advancement.EventId && earnedLevelEvidence is not null)
                    await dbContext.Database.ExecuteSqlInterpolatedAsync(
                        $"""INSERT INTO character_verified_state_events ("CharacterId", "EventId", "CreatedAt", "EarnedClassLevel") VALUES ({characterId}, {eventId}, {changedAt}, {earnedLevelEvidence})""",
                        cancellationToken);
                else if (cast is not null && eventId == cast.Next.ReceiptId)
                    await dbContext.Database.ExecuteSqlInterpolatedAsync(
                        $"""INSERT INTO character_verified_state_events ("CharacterId", "EventId", "CreatedAt", "MagicCast") VALUES ({characterId}, {eventId}, {changedAt}, {castEvidence})""",
                        cancellationToken);
                else
                    await dbContext.Database.ExecuteSqlInterpolatedAsync(
                        $"""INSERT INTO character_verified_state_events ("CharacterId", "EventId", "CreatedAt") VALUES ({characterId}, {eventId}, {changedAt})""",
                        cancellationToken);
            }
            await transaction.CommitAsync(cancellationToken);
        }
        catch
        {
            // Disposal rolls back the SQL transaction; discard failed staged
            // EF state so a later operation cannot publish it.
            dbContext.ChangeTracker.Clear();
            throw;
        }

        dbContext.ChangeTracker.Clear();
        return await GetAsync(characterId, cancellationToken);
    }

    public async Task<CharacterSheetRoot?> AddInventoryItemOccurrenceAsync(
        Guid characterId,
        string ruleConceptKey,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null)
        {
            return null;
        }

        root.AddInventoryItemOccurrence(ruleConceptKey, changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        return root;
    }

    public async Task<CharacterSheetRoot?> AddCustomInventoryItemOccurrenceAsync(
        Guid characterId,
        string customName,
        int quantity,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null)
        {
            return null;
        }

        root.AddCustomInventoryItemOccurrence(customName, changedAt, quantity);
        await dbContext.SaveChangesAsync(cancellationToken);
        return root;
    }

    public async Task<CharacterSheetRoot?> ApplyInventoryTransactionAsync(
        Guid characterId,
        IReadOnlyList<CharacterInventoryConsumption> consumptions,
        IReadOnlyList<CharacterInventoryAddition> additions,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default,
        Guid? operationId = null)
    {
        if (operationId == Guid.Empty)
            throw new ArgumentException("Inventory operation ID can not be empty.", nameof(operationId));

        // All keyed submissions serialize at the character root. The receipt
        // and inventory mutations commit together; a retry never consumes or
        // adds inventory twice, even when the original HTTP response was lost.
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var locked = await dbContext.CharacterSheets.FromSqlInterpolated(
            $"""SELECT * FROM character_sheet_roots WHERE "CharacterId" = {characterId} FOR UPDATE""")
            .AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (locked is null) return null;

        string? digest = null;
        if (operationId is Guid id)
        {
            // Bind an ID to the exact request, not only to the character.
            // Ordering is significant: a retry must resubmit its saved payload.
            digest = Convert.ToHexString(SHA256.HashData(
                JsonSerializer.SerializeToUtf8Bytes(new { consumptions, additions })));
            var prior = await dbContext.Database.SqlQuery<string>(
                $"""SELECT "PayloadHash" AS "Value" FROM character_inventory_transaction_receipts WHERE "CharacterId" = {characterId} AND "OperationId" = {id}""")
                .SingleOrDefaultAsync(cancellationToken);
            if (prior is not null)
            {
                if (!string.Equals(prior, digest, StringComparison.Ordinal))
                    throw new InvalidOperationException("Inventory operation ID was already used for a different request.");
                await transaction.CommitAsync(cancellationToken);
                return await GetAsync(characterId, cancellationToken);
            }
        }

        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null) return null;
        root.ApplyInventoryTransaction(consumptions, additions, changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        if (operationId is Guid receiptId)
        {
            await dbContext.Database.ExecuteSqlInterpolatedAsync(
                $"""INSERT INTO character_inventory_transaction_receipts ("CharacterId", "OperationId", "PayloadHash", "CreatedAt") VALUES ({characterId}, {receiptId}, {digest!}, {changedAt})""",
                cancellationToken);
        }
        await transaction.CommitAsync(cancellationToken);
        return root;
    }

    public async Task<CharacterSheetRoot?> UpdateInventoryItemOccurrenceAsync(
        Guid characterId,
        Guid occurrenceId,
        int quantity,
        bool isCarried,
        bool isEquipped,
        bool isAttuned,
        Guid? containerOccurrenceId,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default,
        int? armorManufacturedSizeIndex = null, bool? shieldUsableOrdinaryUnmodified = null)
    {
        // Serialize equipment edits before reading the aggregate. Two
        // independent occurrence updates otherwise both see no worn suit
        // (or shield) and both commit, despite the domain duplicate check.
        if (dbContext.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Inventory state update requires a settled character context.");
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        var locked = await dbContext.CharacterSheets.FromSqlInterpolated(
            $"""SELECT * FROM character_sheet_roots WHERE "CharacterId" = {characterId} FOR UPDATE""")
            .AsNoTracking().SingleOrDefaultAsync(cancellationToken);
        if (locked is null) return null;
        // Discard unchanged tracked snapshots so the locked read includes
        // the first writer's persisted equipment and current root revision.
        dbContext.ChangeTracker.Clear();
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null)
        {
            return null;
        }

        root.UpdateInventoryItemOccurrence(
            occurrenceId,
            quantity,
            isCarried,
            isEquipped,
            isAttuned,
            containerOccurrenceId,
            changedAt, armorManufacturedSizeIndex, shieldUsableOrdinaryUnmodified);
        await dbContext.SaveChangesAsync(cancellationToken);
        await dbContext.Entry(root).ReloadAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return root;
    }

    public async Task<CharacterSheetRoot?> RemoveInventoryItemOccurrenceAsync(
        Guid characterId,
        Guid occurrenceId,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null)
        {
            return null;
        }

        root.RemoveInventoryItemOccurrence(occurrenceId, changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        return root;
    }

    public async Task<CharacterSheetRoot?> SetRulesInputAsync(
        Guid characterId,
        CharacterRulesInputKind kind,
        string key,
        int? integerValue,
        bool? booleanValue,
        string? textValue,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        if (kind == CharacterRulesInputKind.KnownSpell || CharacterNativeHealthKeys.IsManaged(key) ||
            CharacterNativeMagicKeys.IsManaged(key) || CharacterNativeMagicKeys.IsLearned(key))
            throw new InvalidOperationException("Managed native inputs require a verified transition.");
        await using var ordinaryLock = CharacterOrdinaryCastingState.IsLegacyOrdinary(key) ||
            string.Equals(key?.Trim(), "spellcasting.resource-system", StringComparison.OrdinalIgnoreCase)
            ? await LockLegacyOrdinaryAsync(characterId, cancellationToken) : null;
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null) return null;
        root.SetRulesInput(kind, key, integerValue, booleanValue, textValue, changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        if (ordinaryLock is not null) await ordinaryLock.CommitAsync(cancellationToken);
        return root;
    }

    public async Task<CharacterSheetRoot?> RemoveRulesInputAsync(
        Guid characterId,
        CharacterRulesInputKind kind,
        string key,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        if (kind == CharacterRulesInputKind.KnownSpell || CharacterNativeHealthKeys.IsManaged(key) ||
            CharacterNativeMagicKeys.IsManaged(key) || CharacterNativeMagicKeys.IsLearned(key))
            throw new InvalidOperationException("Managed native inputs require a verified transition.");
        await using var ordinaryLock = CharacterOrdinaryCastingState.IsLegacyOrdinary(key) ||
            string.Equals(key?.Trim(), "spellcasting.resource-system", StringComparison.OrdinalIgnoreCase)
            ? await LockLegacyOrdinaryAsync(characterId, cancellationToken) : null;
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null) return null;
        root.RemoveRulesInput(kind, key, changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        if (ordinaryLock is not null) await ordinaryLock.CommitAsync(cancellationToken);
        return root;
    }

    // Serialize legacy pool/profile mutations with managed initialization.
    // This uses the same root-first lock order as the verified state batch.
    private async Task<Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction> LockLegacyOrdinaryAsync(
        Guid characterId, CancellationToken cancellationToken)
    {
        if (dbContext.ChangeTracker.HasChanges())
            throw new InvalidOperationException("Ordinary resource editing requires a clean persistence context.");
        dbContext.ChangeTracker.Clear();
        var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            await dbContext.CharacterSheets.FromSqlInterpolated(
                $"""SELECT * FROM character_sheet_roots WHERE "CharacterId" = {characterId} FOR UPDATE""")
                .AsNoTracking().SingleOrDefaultAsync(cancellationToken);
            await RejectManagedOrdinaryAsync(characterId, cancellationToken);
            return transaction;
        }
        catch
        {
            await transaction.DisposeAsync();
            throw;
        }
    }

    private async Task RejectManagedOrdinaryAsync(Guid characterId, CancellationToken cancellationToken)
    {
        if (await dbContext.CharacterRulesInputs.AsNoTracking().AnyAsync(input =>
            input.CharacterId == characterId && input.Key == CharacterOrdinaryCastingState.Key,
            cancellationToken))
            throw new InvalidOperationException("Managed casting requires a verified ordinary resource transition.");
    }

    public async Task<CharacterSheetRoot?> SetHitPointGainAsync(
        Guid characterId,
        Guid advancementOccurrenceId,
        int classLevel,
        int hitDieValue,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null) return null;
        root.SetHitPointGain(advancementOccurrenceId, classLevel, hitDieValue, changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        return root;
    }

    public async Task<CharacterSheetRoot?> RemoveHitPointGainAsync(
        Guid characterId,
        Guid advancementOccurrenceId,
        int classLevel,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null) return null;
        root.RemoveHitPointGain(advancementOccurrenceId, classLevel, changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        return root;
    }

    public async Task<CharacterSheetRoot?> AddNoteAsync(
        Guid characterId,
        string content,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null)
        {
            return null;
        }

        root.AddNote(content, changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        return root;
    }

    public async Task<CharacterSheetRoot?> UpdateNoteAsync(
        Guid characterId,
        Guid noteId,
        string content,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null)
        {
            return null;
        }

        root.UpdateNote(noteId, content, changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        return root;
    }

    public async Task<CharacterSheetRoot?> RemoveNoteAsync(
        Guid characterId,
        Guid noteId,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null)
        {
            return null;
        }

        root.RemoveNote(noteId, changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        return root;
    }

    public async Task<CharacterSheetRoot?> AddConditionAsync(
        Guid characterId,
        string? ruleConceptKey,
        string? customName,
        int? level,
        int? counterCurrent,
        int? counterMaximum,
        string? duration,
        string? notes,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null) return null;
        root.AddCondition(
            ruleConceptKey,
            customName,
            level,
            counterCurrent,
            counterMaximum,
            duration,
            notes,
            changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        return root;
    }

    public async Task<CharacterSheetRoot?> UpdateConditionAsync(
        Guid characterId,
        Guid conditionId,
        string? customName,
        int? level,
        int? counterCurrent,
        int? counterMaximum,
        string? duration,
        string? notes,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null) return null;
        root.UpdateCondition(
            conditionId,
            customName,
            level,
            counterCurrent,
            counterMaximum,
            duration,
            notes,
            changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        return root;
    }

    public async Task<CharacterSheetRoot?> RemoveConditionAsync(
        Guid characterId,
        Guid conditionId,
        DateTimeOffset changedAt,
        CancellationToken cancellationToken = default)
    {
        var root = await GetTrackedAsync(characterId, cancellationToken);
        if (root is null) return null;
        root.RemoveCondition(conditionId, changedAt);
        await dbContext.SaveChangesAsync(cancellationToken);
        return root;
    }

    private Task<CharacterSheetRoot?> GetTrackedAsync(
        Guid characterId,
        CancellationToken cancellationToken) =>
        BuildQuery(tracking: true)
            .SingleOrDefaultAsync(value => value.CharacterId == characterId, cancellationToken);

    private IQueryable<CharacterSheetRoot> BuildQuery(bool tracking)
    {
        var query = dbContext.CharacterSheets
            .Include(value => value.Profile)
            .Include(value => value.CurrencyBalances)
            .Include(value => value.InventoryItemOccurrences)
            .Include(value => value.Notes)
            .Include(value => value.Conditions)
            .Include(value => value.RulesInputs)
            .Include(value => value.HitPointGains)
            .Include(value => value.AdvancementEntries)
            .AsQueryable();
        return tracking ? query : query.AsNoTracking();
    }
}
