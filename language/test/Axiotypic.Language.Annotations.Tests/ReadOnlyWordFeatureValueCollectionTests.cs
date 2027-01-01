// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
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
    public void Parse_KeepsTheOrderOfTheText()
    {
        const string text = "PronType=Prs|Case=Nom|Number[psor]=Plur|Gender=Masc|Poss=Yes|Number=Sing";
        var col = ReadOnlyWordFeatureValueCollection.ParseInvariant(text);

        Assert.Equal(text.Split('|'), col.Select(feature => feature.ToString()));
        Assert.Equal(text, col.ToString());
        Assert.NotEqual(col, ReadOnlyWordFeatureValueCollection.ParseInvariant(
            "Case=Nom|PronType=Prs|Number[psor]=Plur|Gender=Masc|Poss=Yes|Number=Sing"));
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

    // Every caller shares this instance, so a change through ICollection<T> would reach all of them.
    [Fact]
    public void Empty_RejectsChanges()
    {
        ICollection<WordFeature> empty = ReadOnlyWordFeatureValueCollection.Empty;

        Assert.True(empty.IsReadOnly);
        _ = Assert.Throws<NotSupportedException>(() => empty.Add(WordFeature.ParseInvariant("Number=Sing")));
        _ = Assert.Throws<NotSupportedException>(empty.Clear);
        Assert.Empty(ReadOnlyWordFeatureValueCollection.Empty);
    }

    [Fact]
    public void NewCollections_RejectWrites()
    {
        Check([]);
        Check(new());
        Check(new(ReadOnlyWordFeatureValueCollection.Empty));
        Check(JsonSerializer.Deserialize<ReadOnlyWordFeatureValueCollection>("[]")!);
        Check(JsonSerializer.Deserialize<ReadOnlyWordFeatureValueCollection>("""["Number=Sing"]""")!);
        Check(ReadOnlyWordFeatureValueCollection.ParseInvariant("Number=Sing"));

        static void Check(ReadOnlyWordFeatureValueCollection collection)
        {
            ICollection<WordFeature> items = collection;
            var before = collection.ToString();

            Assert.True(items.IsReadOnly);
            _ = Assert.Throws<NotSupportedException>(() => items.Add(WordFeature.ParseInvariant("Number=Sing")));
            _ = Assert.Throws<NotSupportedException>(items.Clear);
            Assert.Equal(before, collection.ToString());
        }
    }

    [Fact]
    public void Deserialize_ReadsTheFeatures()
    {
        var col = JsonSerializer.Deserialize<ReadOnlyWordFeatureValueCollection>("[\"Gender=Masc\",\"Number=Sing\"]");

        Assert.Equal(ReadOnlyWordFeatureValueCollection.ParseInvariant("Gender=Masc|Number=Sing"), col);
    }
}
