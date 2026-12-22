// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values;

namespace Axiotypic.Language.Annotations;

public class WordFeatureKeyTests
{
    private static readonly AlphaNumericCode s_possessor = new("psor");

    [Fact]
    public void ImplicitConversions_GiveTheKeyOfTheWordsOwnFeature()
    {
        WordFeatureKey fromCode = new AlphaNumericCode("Number");
        WordFeatureKey fromUniversal = UniversalFeatureName.Number;

        Assert.Equal(new WordFeatureKey(new AlphaNumericCode("Number")), fromCode);
        Assert.Equal(fromCode, fromUniversal);
        Assert.Null(fromUniversal.Layer);
    }

    [Fact]
    public void Equals_WithDifferentLayer_ReturnsFalse()
    {
        WordFeatureKey own = UniversalFeatureName.Number;

        Assert.NotEqual(own, new WordFeatureKey(UniversalFeatureName.Number, s_possessor));
    }

    [Theory]
    [InlineData("Number=Sing", "Number")]
    [InlineData("Number[psor]=Plur", "Number[psor]")]
    public void ToString_WritesTheNameAsInFeats(string feature, string expected)
    {
        var f = WordFeature.ParseInvariant(feature);

        Assert.Equal(expected, new WordFeatureKey(f.Name, f.Layer).ToString());
    }
}
