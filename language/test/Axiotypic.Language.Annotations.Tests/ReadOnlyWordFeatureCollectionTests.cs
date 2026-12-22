// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Language.Annotations;

public class ReadOnlyWordFeatureCollectionTests
{
    [Theory]
    [InlineData("Voice=Pass", 1)]
    [InlineData("Voice=Pass|Gender=Masc", 2)]
    [InlineData("Voice=Pass|Number=Sing|Gender=Masc", 3)]
    public void ParseAndFormat(string feature, int count)
    {
        var col = ReadOnlyWordFeatureCollection.ParseInvariant(feature);
        Assert.Equal(count, col.Count);
        var s = col.ToString();
        Assert.Equal(feature, s);
    }

    [Theory]
    [InlineData("Voice=Pass", 1)]
    [InlineData("Voice=Pass|Gender=Masc", 2)]
    [InlineData("Voice=Pass|Number=Sing|Gender=Masc", 3)]
    public void JsonSerializeDeserialize(string feature, int count)
    {
        var col = ReadOnlyWordFeatureCollection.ParseInvariant(feature);
        Assert.Equal(count, col.Count);
        AssertJson.Roundtrip(col);
    }

    // German possessive determiners distinguish the number of the noun from that of its possessor.
    [Theory]
    [InlineData("Case=Dat|Gender=Fem|Number=Sing|Number[psor]=Sing|Person=1|Poss=Yes|PronType=Prs")]
    [InlineData("Case=Acc|Gender=Neut|Number=Sing|Number[psor]=Sing|Person=2|Polite=Infm|Poss=Yes|PronType=Prs")]
    public void ParseAndFormat_WithLayeredFeature(string feature)
    {
        var col = ReadOnlyWordFeatureCollection.ParseInvariant(feature);

        Assert.Equal(feature.AsSpan().Count('|') + 1, col.Count);
        Assert.Contains(col, f => f.Name.Equals("Number") && f.Layer is null);
        Assert.Contains(col, f => f.Name.Equals("Number") && f.Layer is { } layer && layer.Equals("psor"));
        Assert.Equal(feature, col.ToString());
        AssertJson.Roundtrip(col);
    }

    [Fact]
    public void JsonSerialize_WithLongFeatureCollection_DoesNotAssumeFixedItemWidth()
    {
        var feature = string.Join('|', Enumerable.Range(0, 33).Select(i => $"F{i}=A"));
        var col = ReadOnlyWordFeatureCollection.ParseInvariant(feature);

        AssertJson.Roundtrip(col);
    }
}
