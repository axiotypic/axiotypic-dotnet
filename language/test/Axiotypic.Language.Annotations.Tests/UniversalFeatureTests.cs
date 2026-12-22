// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Language.Annotations;

public class UniversalFeatureTests
{
    [Theory]
    [MemberData(nameof(Tags))]
    public void Parse_valid_tags(string tagStr)
    {
        var tag = UniversalFeatureName.ParseInvariant(tagStr);
        Assert.NotEqual(default, tag);
    }

    [Theory]
    [MemberData(nameof(Tags))]
    public void Serialize_deserialize(string tagStr)
    {
        var tag = UniversalFeatureName.Parse(tagStr, CultureInfo.InvariantCulture);
        var json = JsonSerializer.Serialize(tag);
        var deserialized = JsonSerializer.Deserialize<UniversalFeatureName>(json);
        Assert.Equal(tag, deserialized);
    }

    [Fact]
    public void All_has_every_universal_feature()
    {
        Assert.Equal(
            Tags.Select(row => row.Data).Order(StringComparer.Ordinal),
            UniversalFeatureName.All.Select(name => name.ToString()).Order(StringComparer.Ordinal));
    }

    // The list at https://universaldependencies.org/u/feat/index.html.
    public static readonly TheoryData<string> Tags =
    [
        "Abbr",
        "Animacy",
        "Aspect",
        "Case",
        "Clusivity",
        "Definite",
        "Degree",
        "Deixis",
        "DeixisRef",
        "Evident",
        "ExtPos",
        "Foreign",
        "Gender",
        "Mood",
        "NounClass",
        "NumType",
        "Number",
        "Person",
        "Polarity",
        "Polite",
        "Poss",
        "PronType",
        "Reflex",
        "Tense",
        "Typo",
        "VerbForm",
        "Voice",
    ];
}
