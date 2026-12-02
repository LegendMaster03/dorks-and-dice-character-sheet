using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;
using CharacterSheet.Domain.Characters;

namespace CharacterSheet.UnitTests;

public sealed class NativeMagicLifecyclePlanTranslatorTests
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    [Fact]
    public void ExactStagedEventsComposeWithoutChangingRootRevisionOrReplayingPayload()
    {
        var character = Guid.NewGuid();
        var owner = character.ToString("D");
        var fingerprint = new string('a', 64);
        var saved = new CharacterStateView(character, false, 10, new(0, 0), [], [], [], MutationRevision: 8);
        var initial = new CharacterMagicLifecycleState("first-party-001", fingerprint, owner, 0, 10, [], [], []);
        var occurrence = new CharacterMagicOccurrence("effect", "effect.example", "source", "source-occurrence",
            "create", owner, [owner], 1, 1, CharacterMagicEffectPhase.Active, 10, 20, [], null, null, []);
        var establish = new VerifiedMagicLifecycleCommand("create", 0, VerifiedMagicLifecycleKind.Establish,
            10, owner, "policy", Establishment: occurrence, Coexistence: 0, EvidenceId: "verified-create");
        var receipt = new CharacterMagicLifecycleReceipt("create", NativeMagicLifecyclePlanTranslator.Digest(establish), null);
        var active = initial with { Revision = 1, Occurrences = [occurrence], Receipts = [receipt] };
        var expire = new VerifiedMagicLifecycleCommand("expire", 1, VerifiedMagicLifecycleKind.AdvanceTime,
            20, owner, "clock-policy", EvidenceId: "verified-time");
        var ended = active with { Revision = 2, Tick = 20,
            Occurrences = [occurrence with { Phase = CharacterMagicEffectPhase.Terminated, EndReason = "duration-expired" }],
            Receipts = [receipt, new("expire", NativeMagicLifecyclePlanTranslator.Digest(expire), null)] };
        JsonNode Response(CharacterMagicLifecycleState state) =>
            JsonSerializer.SerializeToNode(new { status = "resolved", snapshot = state }, Wire)!;
        var steps = new[] { new VerifiedMagicLifecycleStep(establish, Response(active)), new(expire, Response(ended)) };
        var batch = Assert.IsType<CharacterVerifiedIntegerBatch>(NativeMagicLifecyclePlanTranslator.Translate(
            saved, fingerprint, null, initial, steps).Batch);
        Assert.Equal(8, batch.ExpectedRevision);
        Assert.Equal(2, batch.EventIds.Count);
        Assert.Equal(ended.Encode(), batch.MagicLifecycle!.Next.Encode());
        Assert.Null(NativeMagicLifecyclePlanTranslator.Translate(saved, fingerprint, active, initial, steps).Batch);
        Assert.Null(NativeMagicLifecyclePlanTranslator.Translate(saved, fingerprint, null, initial,
            [steps[0], steps[1] with { Command = expire with { EvidenceId = "wrong" } }]).Batch);
        var activation = Response(ended);
        activation["activation"] = new JsonObject();
        Assert.Null(NativeMagicLifecyclePlanTranslator.Translate(saved, fingerprint, null, initial,
            [steps[0], steps[1] with { Response = activation }]).Batch);
        Assert.Null(NativeMagicLifecyclePlanTranslator.Translate(saved, fingerprint, null, initial,
            [steps[0], steps[1] with { Command = expire with { ActionReceiptId = "external" } }]).Batch);
    }
}
