// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Language.Annotations.Serialization;
using Axiotypic.Values;

namespace Axiotypic.Language.Annotations;

public class WordFeatureCollectionTests
{
    private static readonly JsonSerializerOptions s_arrayOptions = new()
    {
        Converters = { new JsonKeyedCollectionConverter<WordFeatureCollection, WordFeature, JsonStringWordFeatureConverter>() }
    };

    [Fact]
    public void ArrayConverterRejectsDuplicateKeysWithoutRepeatingTheName()
    {
        const string json = """["PrivateName[psor]=Sing","PrivateName[psor]=Plur"]""";
        var error = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<WordFeatureCollection>(json, s_arrayOptions));
        Assert.DoesNotContain("PrivateName", error.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void ArrayConverterPreservesOrderLayersAndEditability()
    {
        const string json = """["Number[psor]=Sing","Number=Plur"]""";
        var features = JsonSerializer.Deserialize<WordFeatureCollection>(json, s_arrayOptions)!;
        Assert.Equal(json, JsonSerializer.Serialize(features, s_arrayOptions));
        features.RemoveAt(0);
        Assert.Equal("Number=Plur", features.ToString());
        Assert.Empty(JsonSerializer.Deserialize<WordFeatureCollection>("[]", s_arrayOptions)!);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<WordFeatureCollection>("[null]", s_arrayOptions));
    }

    [Fact]
    public void CreateAndAsReadOnlyKeepIndependentLists()
    {
        var first = WordFeature.ParseInvariant("Number=Sing");
        var second = WordFeature.ParseInvariant("Number[psor]=Plur");
        WordFeature[] items = [first, second];
        var mutable = WordFeatureCollection.Create(items.AsSpan());
        var fixedList = ReadOnlyWordFeatureCollection.Create(items.AsSpan());
        var snapshot = mutable.AsReadOnly();

        items[0] = second;
        Assert.Equal(first, mutable[0]);
        mutable.Clear();
        Assert.Equal("Number=Sing|Number[psor]=Plur", fixedList.ToString());
        Assert.Equal(fixedList, snapshot);

        Assert.Throws<InvalidOperationException>(() => WordFeatureCollection.Create(items.AsSpan()));
        Assert.Throws<InvalidOperationException>(() => ReadOnlyWordFeatureCollection.Create(items.AsSpan()));
    }

    [Fact]
    public void CreationNamesTheCollectionWithANullFeature()
    {
        WordFeature[] items = [null!];
        Assert.Throws<ArgumentNullException>("features", () => new WordFeatureCollection(items));
        Assert.Throws<ArgumentNullException>("items", () => WordFeatureCollection.Create(items.AsSpan()));
        Assert.Throws<ArgumentNullException>("items", () => ReadOnlyWordFeatureCollection.Create(items.AsSpan()));
    }

    [Fact]
    public void RepeatedLookupsDoNotAllocate()
    {
        var features = WordFeatureCollection.ParseInvariant("Number[psor]=Sing|Number=Plur");
        var name = new AlphaNumericCode("Number");
        Assert.True(features.ContainsName(name));

        var before = AllocationCounter.Start();
        var found = features.ContainsName(name);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.True(found);
        Assert.Equal(0, allocated);
    }

    [Theory]
    [InlineData("Voice=Pass", 1)]
    [InlineData("Voice=Pass|Gender=Masc", 2)]
    [InlineData("Voice=Pass|Number=Sing|Gender=Masc", 3)]
    public void ParseAndFormat(string feature, int count)
    {
        var col = WordFeatureCollection.ParseInvariant(feature);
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
        var col = WordFeatureCollection.ParseInvariant(feature);
        Assert.Equal(count, col.Count);
        var json = JsonSerializer.Serialize(col);
        var deserialized = JsonSerializer.Deserialize<WordFeatureCollection>(json);

        Assert.NotNull(deserialized);
        Assert.Equal(count, deserialized.Count);

        for (var i = 0; i < deserialized.Count; i++)
        {
            Assert.Equal(col[i], deserialized[i]);
        }
    }

    [Fact]
    public void JsonSerialize_WithLongFeatureCollection_DoesNotAssumeFixedItemWidth()
    {
        var feature = string.Join('|', Enumerable.Range(0, 33).Select(i => $"F{i}=A"));
        var col = WordFeatureCollection.ParseInvariant(feature);

        var json = JsonSerializer.Serialize(col);
        var deserialized = JsonSerializer.Deserialize<WordFeatureCollection>(json);

        Assert.NotNull(deserialized);
        Assert.Equal(feature, deserialized.ToString());
    }

    [Fact]
    public void Add_DuplicateFeatureName_Throws()
    {
        var col = WordFeatureCollection.ParseInvariant("Voice=Pass");
        var duplicate = WordFeature.ParseInvariant("Voice=Act");
        _ = Assert.Throws<InvalidOperationException>(() => col.Add(duplicate));
    }

    [Fact]
    public void Insert_DuplicateFeatureName_Throws()
    {
        var col = WordFeatureCollection.ParseInvariant("Voice=Pass|Gender=Masc");
        var duplicate = WordFeature.ParseInvariant("Voice=Act");
        _ = Assert.Throws<InvalidOperationException>(() => col.Insert(0, duplicate));
    }

    [Fact]
    public void Constructor_DuplicateFeatureName_Throws()
    {
        WordFeature[] features =
        [
            WordFeature.ParseInvariant("Voice=Pass"),
            WordFeature.ParseInvariant("Voice=Act"),
        ];

        _ = Assert.Throws<InvalidOperationException>(() => new WordFeatureCollection(features));
    }

    [Fact]
    public void IndexerSetter_DuplicateFeatureName_Throws()
    {
        var col = WordFeatureCollection.ParseInvariant("Voice=Pass|Gender=Masc");
        _ = Assert.Throws<InvalidOperationException>(() => col[1] = WordFeature.ParseInvariant("Voice=Act"));
    }

    [Fact]
    public void IndexerSetter_SameSlotSameName_ReplacesValue()
    {
        var col = WordFeatureCollection.ParseInvariant("Voice=Pass|Gender=Masc");
        var updated = WordFeature.ParseInvariant("Voice=Act");
        col[0] = updated;

        Assert.Equal(updated, col[0]);
    }

    [Fact]
    public void Insert_NewFeatureName_AddsAtIndex()
    {
        var col = WordFeatureCollection.ParseInvariant("Voice=Pass|Gender=Masc");
        var added = WordFeature.ParseInvariant("Number=Sing");
        col.Insert(1, added);

        Assert.Equal(3, col.Count);
        Assert.Equal(added, col[1]);
    }

    [Fact]
    public void Add_LayeredFeature_AlongsideTheUnlayeredFeatureOfTheSameName()
    {
        var col = WordFeatureCollection.ParseInvariant("Number=Sing");
        col.Add(WordFeature.ParseInvariant("Number[psor]=Plur"));

        Assert.Equal("Number=Sing|Number[psor]=Plur", col.ToString());
        _ = Assert.Throws<InvalidOperationException>(
            () => col.Add(WordFeature.ParseInvariant("Number[psor]=Sing")));
    }

    [Fact]
    public void ContainsName_DoesNotMatchALayeredFeature()
    {
        var col = WordFeatureCollection.ParseInvariant("Number[psor]=Plur");

        Assert.False(col.ContainsName(new AlphaNumericCode("Number")));

        col.Add(WordFeature.ParseInvariant("Number=Sing"));

        Assert.True(col.ContainsName(new AlphaNumericCode("Number")));
    }

    [Fact]
    public void Insert_NullItem_Throws()
    {
        var col = WordFeatureCollection.ParseInvariant("Voice=Pass");
        _ = Assert.Throws<ArgumentNullException>(() => col.Insert(0, null!));
    }

    [Theory]
    [InlineData("Voice=Pass|Voice=Act")]
    [InlineData("Number[psor]=Sing|Number[psor]=Plur")]
    public void TryParse_And_Parse_And_JsonDeserialize_RejectDuplicateFeatureNames(string raw)
    {
        Assert.False(WordFeatureCollection.TryParse(raw, CultureInfo.InvariantCulture, out _));
        Assert.False(WordFeatureCollection.TryParse(raw.AsSpan(), CultureInfo.InvariantCulture, out _));
        _ = Assert.Throws<FormatException>(() => WordFeatureCollection.ParseInvariant(raw));
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<WordFeatureCollection>($"\"{raw}\""));
    }

    [Fact]
    public void TryParse_AllowsSameFeatureNameAcrossDifferentLayers()
    {
        Assert.True(WordFeatureCollection.TryParse("Number=Sing|Number[psor]=Plur", CultureInfo.InvariantCulture, out var parsed));
        Assert.Equal(2, parsed.Count);
    }
}
