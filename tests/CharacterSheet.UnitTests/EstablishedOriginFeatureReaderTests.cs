using System.Text.Json;
using CharacterSheet.Application.Characters;

namespace CharacterSheet.UnitTests;

public sealed class EstablishedOriginFeatureReaderTests
{
    [Fact]
    public void EstablishedConfiguredTraitUsesActualParametersAndNotSourceDefaults()
    {
        using var doc = JsonDocument.Parse("""
            {"inherentGrants":[
              {"id":"breath","identity":{"kind":1,"mechanicalDefinitionId":"trait.breath-weapon",
                "occurrence":{"source":{"id":"species.dragonborn"},"occurrencePath":"/traits/0"}},
               "effectiveValue":{"id":"breath-weapon","description":"Use your configured breath."},
               "parameters":{"damageType":"fire","area":{"shape":"cone","lengthFeet":15}}},
              {"id":"size","identity":{"kind":0},"effectiveValue":"medium"}
            ]}
            """);
        var profile = JsonSerializer.SerializeToElement(new { underlying = doc.RootElement, current = doc.RootElement });
        var feature = Assert.Single(EstablishedOriginFeatureReader.Read(profile));
        Assert.Equal("Breath Weapon", feature.Label);
        Assert.Equal("established", feature.State);
        Assert.Equal("fire", feature.Effects!.Single(x => x.Key == "parameter.damageType").Value);
        Assert.Contains("cone", feature.Effects!.Single(x => x.Key == "parameter.area").Value);
        Assert.Contains("15", feature.Effects!.Single(x => x.Key == "parameter.area").Value);
    }

    [Theory]
    [InlineData("biological")]
    [InlineData("construct-assembly")]
    public void CommittedConstructionDescriptionUsesExactSavedProfile(string methodId)
    {
        using var configuration = JsonDocument.Parse("""
            {"inherentGrants":[{"id":"configured","identity":{"kind":1,
            "mechanicalDefinitionId":"trait.breath-weapon","occurrence":{"source":{"id":"species.dragonborn"}}},
            "parameters":{"damageType":"fire","shape":"cone"}}]}
            """);
        var committed = JsonSerializer.SerializeToElement(new
        {
            underlying = configuration.RootElement, current = configuration.RootElement
        });
        var nativeResult = methodId == "biological"
            ? JsonSerializer.SerializeToElement(new { profile = committed })
            : JsonSerializer.SerializeToElement(new { origin = new { profile = committed } });
        var evidence = JsonSerializer.SerializeToElement(new { methodId, nativeResult });
        Assert.True(EstablishedOriginFeatureReader.TryGetCommittedConstructionProfile(
            evidence, committed, 1, out var profile, out var method));
        Assert.Equal(methodId, method);
        var trait = Assert.Single(EstablishedOriginFeatureReader.Read(profile));
        Assert.Equal("fire", trait.Effects!.Single(x => x.Key == "parameter.damageType").Value);
        Assert.Equal("cone", trait.Effects!.Single(x => x.Key == "parameter.shape").Value);
        Assert.False(EstablishedOriginFeatureReader.TryGetCommittedConstructionProfile(
            evidence, committed, 2, out _, out _));
        Assert.False(EstablishedOriginFeatureReader.TryGetCommittedConstructionProfile(
            evidence, configuration.RootElement, 1, out _, out _));
    }

    [Fact]
    public void DifferentCurrentConfigurationDoesNotClaimPrimaryTraitsAreActive()
    {
        using var doc = JsonDocument.Parse("""{"underlying":{"inherentGrants":[]},"current":{"inherentGrants":[],"changed":true}}""");
        Assert.Empty(EstablishedOriginFeatureReader.Read(doc.RootElement));
    }
}
