using System.Text.Json;
using System.Text.Json.Nodes;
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
        Assert.Equal("spell.thaumaturgy", profiles[0].SpellConceptKey);
        Assert.Equal("spell.hellish-rebuke", profiles[2].SpellConceptKey);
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

    [Fact]
    public async Task ExactReferenceLookupPreservesSeparateGrantsAndRejectsWrongSnapshot()
    {
        var profiles = new SpellcastingProfilePresentationView[]
        {
            new("innate.one", "Innate — Darkness", SpellConceptKey: "spell.darkness"),
            new("innate.two", "Innate — Darkness", SpellConceptKey: "spell.darkness"),
            new("innate.three", "Innate — Unknown", SpellConceptKey: "spell.unknown")
        };
        var requests = new System.Collections.Concurrent.ConcurrentBag<string>();
        var resolved = await NativeInnateSpellPresentation.ResolveReferencesAsync(
            profiles, "first-party-001", "current", (id, ct) =>
            {
                requests.Add(id);
                return Task.FromResult(JsonSerializer.SerializeToNode(new {
                    contractVersion = 1, rulesetId = "first-party-001",
                    fingerprint = id == "spell.darkness" ? "current" : "stale",
                    category = "spell", options = new[] {
                        new { id, kind = "spell", name = "Darkness", spellPresentation = new {
                            level = 2, castingTime = "Action", range = "60 feet",
                            sourceUrl = "javascript:alert(1)", damageTypes = new[] { "<unsafe>" },
                            entries = new[] { "Not a presentation field" }
                        }}
                    }
                })!);
            }, CancellationToken.None);
        Assert.Equal(2, requests.Count);
        Assert.Equal(profiles.Select(p => p.Key), resolved.Select(p => p.Key));
        Assert.All(resolved.Take(2), profile =>
        {
            Assert.Equal(2, profile.SpellReference!.Level);
            Assert.Equal("Darkness", profile.SpellReference.Name);
            Assert.Null(profile.SpellReference.SourceUrl);
            Assert.Null(profile.SpellReference.DamageTypes);
        });
        Assert.Null(resolved[2].SpellReference);
    }
}
