// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values;

namespace Axiotypic.Language.Annotations;

public class ReadOnlyWordFeatureValueCollectionTests
{
    private static readonly AlphaNumericCode s_possessor = new("psor");

    [Fact]
    public void TryGetValue_FindsAFeatureByName()
    {
        var col = ReadOnlyWordFeatureValueCollection.ParseInvariant("Gender=Masc|Number=Sing");

        Assert.True(col.TryGetValue(UniversalFeatureName.Number, out var number));
        Assert.Equal("Number=Sing", number.ToString());
    }

    // A German possessive determiner states its own number and its possessor's: two features, not a
    // collision, and a lookup by bare name finds the word's own.
    [Fact]
    public void Parse_WithLayeredFeature_KeysItApartFromTheWordsOwn()
    {
        var col = ReadOnlyWordFeatureValueCollection.ParseInvariant("Number=Sing|Number[psor]=Plur");

        Assert.Equal(2, col.Count);

        Assert.True(col.TryGetValue(UniversalFeatureName.Number, out var own));
        Assert.Equal("Number=Sing", own.ToString());

        Assert.True(col.TryGetValue(new WordFeatureKey(UniversalFeatureName.Number, s_possessor), out var possessor));
        Assert.Equal("Number[psor]=Plur", possessor.ToString());
    }

    [Fact]
    public void TryGetValue_ByBareName_DoesNotFindALayeredFeature()
    {
        var col = ReadOnlyWordFeatureValueCollection.ParseInvariant("Number[psor]=Plur|Poss=Yes");

        Assert.False(col.TryGetValue(UniversalFeatureName.Number, out _));
        Assert.False(col.TryGetValue(new AlphaNumericCode("Number"), out _));
        Assert.True(col.ContainsKey(new WordFeatureKey(UniversalFeatureName.Number, s_possessor)));
    }

    [Theory]
    [InlineData("Number[psor]=Plur")]
    [InlineData("Number=Sing|Number[psor]=Plur")]
    [InlineData("Case=Nom|Gender=Masc|Number=Sing|Number[psor]=Plur|Person=1|Poss=Yes|PronType=Prs")]
    public void ToString_WithLayeredFeature_RoundTrips(string features)
    {
        var col = ReadOnlyWordFeatureValueCollection.ParseInvariant(features);

        Assert.Equal(features, col.ToString());
        Assert.Equal(col, ReadOnlyWordFeatureValueCollection.ParseInvariant(col.ToString()));
    }

    [Fact]
    public void Constructor_WithLayeredFeature_HoldsIt()
    {
        var col = new ReadOnlyWordFeatureValueCollection(
            [WordFeature.ParseInvariant("Number=Sing"), WordFeature.ParseInvariant("Number[psor]=Plur")]);

        Assert.Equal(2, col.Count);
    }

    // Keyed collections cannot hold a repeated key; parsing refuses it rather than throwing from the keying.
    [Theory]
    [InlineData("Number=Sing|Number=Plur")]
    [InlineData("Number[psor]=Sing|Number[psor]=Plur")]
    public void TryParse_WithRepeatedFeature_ReturnsFalse(string features)
    {
        Assert.False(ReadOnlyWordFeatureValueCollection.TryParse(features, CultureInfo.InvariantCulture, out _));
    }
}
