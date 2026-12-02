using System.Text.Json;
using System.Text.Json.Nodes;
using CharacterSheet.Application.Characters;

namespace CharacterSheet.UnitTests;

public sealed class NativeEstablishmentTrainingVerificationTests
{
    [Fact]
    public void RequiresMatchingSourceAndCompleteNativeComposition()
    {
        var id = Guid.NewGuid();
        var fingerprint = new string('a', 64);
        var request = new CharacterEstablishmentRequest(Guid.NewGuid(), 7, 0, 1, "first-party-001", fingerprint);
        var grant = new { sourceId = "background.example", occurrenceId = "background-occurrence",
            benefitId = "training", kind = "skill-training", targetId = "skill.arcana", ranks = 0, proficient = true };
        var result = JsonSerializer.SerializeToElement(new
        {
            status = "resolved",
            sources = new[] { new { sourceId = "upbringing.example", occurrenceId = "upbringing-occurrence" },
                new { sourceId = "background.example", occurrenceId = "background-occurrence" } },
            selectedPaths = Array.Empty<object>(),
            earnedProjection = new { grants = new[] { grant }, competencyGrants = Array.Empty<object>(),
                equipmentReplacements = Array.Empty<object>(), equipment = new { status = "resolved" },
                startingItems = Array.Empty<object>(), currency = Array.Empty<object>() }
        });
        var plan = new VerifiedLifeExperienceGrantPlan(id, 7, 0, request.RulesetId, fingerprint,
            new LifeExperienceDraftProposal("upbringing.example", "background.example",
                new Dictionary<string, IReadOnlyList<string>>(), new Dictionary<string, string>()), result);
        var projected = JsonSerializer.SerializeToNode(new { contractVersion = 1, rulesetId = request.RulesetId,
            fingerprint, status = "partial", classSkillChoices = new[] { new { status = "resolved" } },
            skillDuplicateChoices = Array.Empty<object>(), issues = Array.Empty<object>() })!;
        var source = new NativeClassDecisionPrimarySnapshot(id, 7, 0, request.RulesetId, fingerprint,
            JsonSerializer.SerializeToElement(new { }), true, projected,
            JsonSerializer.SerializeToNode(new[] { grant }));
        Assert.True(NativeEstablishmentTrainingVerification.Matches(source, plan, request, id, projected));
        Assert.False(NativeEstablishmentTrainingVerification.Matches(source with { TrainingSourcesComplete = false },
            plan, request, id, projected));
        Assert.False(NativeEstablishmentTrainingVerification.Matches(source with { LifeTraining = new JsonArray() },
            plan, request, id, projected));
        var changed = projected.DeepClone();
        changed["classSkillChoices"]![0]!["status"] = "incomplete";
        Assert.False(NativeEstablishmentTrainingVerification.Matches(source, plan, request, id, changed));
        Assert.False(NativeEstablishmentTrainingVerification.Matches(source, plan, request with { ExpectedCharacterRevision = 8 },
            id, projected));
    }
}
