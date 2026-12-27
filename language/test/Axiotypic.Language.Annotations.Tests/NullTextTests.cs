// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Language.Annotations;

public class NullTextTests
{
    [Fact]
    public void ConstructorsNameTheNullArgument()
    {
        Assert.Throws<ArgumentNullException>("word", () => new TokenText((string)null!));
        Assert.Throws<ArgumentNullException>("value", () => new PosTag(null!));
        Assert.Throws<ArgumentNullException>("value", () => new TreebankPosTag(null!));
        Assert.Throws<ArgumentNullException>("value", () => new UniversalFeatureName(null!));
        Assert.Throws<ArgumentNullException>("value", () => new UniversalPosTag(null!));
        Assert.Throws<ArgumentNullException>("value", () => new UniversalRelationTag(null!));
    }

    [Fact]
    public void TryParseReturnsFalseForNull()
    {
        AssertRefusesNull<AttributeValue>();
        AssertRefusesNull<PosTag>();
        AssertRefusesNull<ReadOnlyAttributeValueCollection>();
        AssertRefusesNull<ReadOnlyWordFeatureCollection>();
        AssertRefusesNull<ReadOnlyWordFeatureValueCollection>();
        AssertRefusesNull<Token>();
        AssertRefusesNull<TokenIndex>();
        AssertRefusesNull<TokenText>();
        AssertRefusesNull<Word>();
        AssertRefusesNull<WordFeature>();
        AssertRefusesNull<WordFeatureCollection>();
    }

    private static void AssertRefusesNull<T>()
        where T : IParsable<T>
    {
        Assert.False(T.TryParse(null, CultureInfo.InvariantCulture, out var result), typeof(T).Name);
        Assert.Equal(default, result);
    }
}
