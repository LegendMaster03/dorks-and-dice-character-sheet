using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;
using CharacterSheet.Domain.Characters;
using CharacterSheet.Web;

namespace CharacterSheet.IntegrationTests;

public sealed class CompletedRestMagicEvidenceTests
{
    [Fact]
    public void SignerRechecksCompleteSavedCastingHistoryAndIndependentBalances()
    {
        var now = DateTimeOffset.UtcNow;
        var root = new CharacterSheetRoot(Guid.NewGuid(), now);
        var occurrence = Guid.NewGuid();
        root.SetCurrentHitPoints(8, now);
        root.SetRulesInput(CharacterRulesInputKind.Resource,
            CharacterNativeHealthKeys.HitDie(occurrence), 2, null, null, now);
        root.SetRulesInput(CharacterRulesInputKind.Resource,
            "resource.pact-magic", 0, null, null, now);
        var casting = new CharacterOrdinaryCastingState("spell-points", 30, 1);
        root.SetRulesInput(CharacterRulesInputKind.StringFact,
            CharacterOrdinaryCastingState.Key, null, null, casting.Encode(), now);
        var fingerprint = new string('a', 64);
        var context = JsonSerializer.SerializeToNode(new
        {
            restEventId = "rest", rest = 0,
            health = new { ownerId = root.CharacterId.ToString("D"),
                revision = root.MutationRevision, currentHitPoints = 8,
                dead = false, stableAtZero = false,
                hitDice = new[] { new { entitlement = new { occurrenceId = occurrence.ToString("D") },
                    remaining = 2 } } },
            character = new { rulesetId = "first-party-001", fingerprint,
                contractVersion = 1, status = "resolved", resources = new object[]
                {
                    new { id = "resource.pact-magic", current = 0 },
                    new { id = "resource.spell-slot.1", current = (int?)null }
                }}
        })!;
        context["ordinaryCasting"] = JsonNode.Parse("""
            {"status":"resolved","profile":0,"effectiveLevel":20,"maximumTier":9,
             "resources":[{"id":"resource.spell-points","maximum":133,"current":30,"recovery":"long-rest"}],
             "highTierMask":1}
            """);
        VerifiedCompletedRestSnapshot Evidence() => new("rest", root.MutationRevision,
            "first-party-001", fingerprint, JsonSerializer.SerializeToElement(context),
            JsonSerializer.SerializeToElement(new { expectedRevision = root.MutationRevision }));
        Assert.True(SiteCompletedRestEvidenceIssuer.MatchesSavedState(root, Evidence()));
        context["ordinaryCasting"]!["highTierMask"] = 0;
        Assert.False(SiteCompletedRestEvidenceIssuer.MatchesSavedState(root, Evidence()));
        context["ordinaryCasting"]!["highTierMask"] = 1;
        context["character"]!["resources"]!.AsArray().RemoveAt(0);
        Assert.False(SiteCompletedRestEvidenceIssuer.MatchesSavedState(root, Evidence()));
        context["ordinaryCasting"] = null;
        Assert.False(SiteCompletedRestEvidenceIssuer.MatchesSavedState(root, Evidence()));
    }
}
