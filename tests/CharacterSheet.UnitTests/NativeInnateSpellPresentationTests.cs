using System.Text.Json;
using CharacterSheet.Application.Characters;

namespace CharacterSheet.UnitTests;

public sealed class NativeInnateSpellPresentationTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(3)]
    [InlineData(5)]
    public void InfernalCourseKeepsSourceAbilityAndLevelGateWithoutExecutableResources(int level)
    {
        var spells = new[] {
            ("thaumaturgy", "species.tiefling", 1),
            ("fire-bolt", "ancestry.tiefling.infernal", 1),
            ("hellish-rebuke", "ancestry.tiefling.infernal", 3),
            ("darkness", "ancestry.tiefling.infernal", 5)
        }.Select(s => new {
            grantId = "grant:" + s.Item1, sourceId = s.Item2, spellId = s.Item1,
            availability = level >= s.Item3 ? "available" : "locked",
            unlockCharacterLevel = s.Item3, spellcastingAbility = "charisma",
            atWill = s.Item3 == 1, slotCasting = s.Item3 > 1,
            freeUsesPerRecharge = s.Item3 > 1 ? (int?)1 : null,
            recharge = s.Item3 > 1 ? "long-rest" : null
        });
        var course = JsonSerializer.SerializeToElement(new {
            status = "resolved", characterLevel = level, previewOnly = true, spells
        });
        var profiles = NativeInnateSpellPresentation.Read(course, level);
        Assert.Equal(4, profiles.Count);
        Assert.All(profiles, p => {
            Assert.Equal("charisma", p.CastingAbility);
            Assert.Null(p.Resources);
            Assert.Contains(p.Metadata!, m => m.Key == "execution" && m.Value.Contains("unavailable"));
        });
        Assert.Equal("species.tiefling", profiles[0].CastingSource);
        Assert.Equal("ancestry.tiefling.infernal", profiles[2].CastingSource);
        Assert.Contains(profiles[2].Metadata!, m => m.Key == "availability" &&
            m.Value == (level >= 3 ? "Available" : "Unlocks at character level 3"));
        Assert.Contains(profiles[3].Metadata!, m => m.Key == "availability" &&
            m.Value == (level >= 5 ? "Available" : "Unlocks at character level 5"));
        Assert.Empty(NativeInnateSpellPresentation.Read(course, level + 1));
    }

    [Fact]
    public void UnresolvedCourseIsNotTreatedAsVerified()
    {
        var course = JsonSerializer.SerializeToElement(new {
            status = "unresolved", characterLevel = 1, previewOnly = true,
            spells = Array.Empty<object>()
        });
        Assert.Empty(NativeInnateSpellPresentation.Read(course, 1));
    }
}
