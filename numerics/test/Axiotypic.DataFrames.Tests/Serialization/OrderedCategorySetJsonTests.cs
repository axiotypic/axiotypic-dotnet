// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Serialization;

/// <summary>
/// Pins how an ordered category set is written and read: the <c>ord</c> property, and the order of
/// the values.
/// </summary>
public sealed class OrderedCategorySetJsonTests
{
    private const string OrderedInts = "{\"d\":\"int32\",\"l\":3,\"ord\":true,\"v\":[50,10,90]}";

    private static readonly JsonSerializerOptions s_options = DataFrameJsonSharedOptions.Reflected;

    private static ICategorySet? Read(string json)
    {
        return CoverageJson.Read(json, (ref reader) => CategorySetJsonReader.Read(ref reader));
    }

    private static string Write(IReadOnlyCategorySet categorySet)
    {
        return CoverageJson.Write(writer => CategorySetJsonWriter.WriteCategorySet(writer, categorySet, s_options));
    }

    private static string Fixture()
    {
        // The file ends with a newline, which the writer does not emit.
        var path = Path.Combine(AppContext.BaseDirectory, "Serialization", "Fixtures", "records-analysis-ordinal.json");
        return File.ReadAllText(path).TrimEnd('\r', '\n');
    }

    private static DataFrame CreateFrame()
    {
        NaValue<string>[] stages = ["emerging", NaValue<string>.Na, "achieved", "not_yet"];
        var clarityLabels = new ValueLabelCollection<int>
        {
            { 10, "Unclear" }, { 50, "Partly clear" }, { 90, "Clear" },
        };

        return new DataFrame("records_analysis_ordinal")
        {
            Series.Create(
                stages, "stage", CategorySet.CreateOrdered<NaValue<string>>("not_yet", "emerging", "achieved")),
            Series.Create([10, 90, 50, 10], "clarity", CategorySet.CreateOrdered(10, 50, 90), clarityLabels),
            Series.Create(["blue", "red", "blue", "blue"], "color", ["red", "blue"]),
        };
    }

    [Fact]
    public void AStandaloneSet_IsAPlainArray_ThatLosesItsOrder()
    {
        var set = CategorySet.CreateOrdered(50, 10, 90);

        var json = JsonSerializer.Serialize(set, s_options);
        var read = JsonSerializer.Deserialize<CategorySet<int>>(json, s_options)!;

        Assert.Equal("[50,10,90]", json);
        Assert.False(read.IsOrdered);
        Assert.Equal([10, 50, 90], read.Order());

        Assert.Equal("[50,10,90]", JsonSerializer.Serialize(set.AsReadOnly(), s_options));
        _ = Assert.Throws<NotSupportedException>(() => JsonSerializer.Deserialize<ReadOnlyCategorySet<int>>(json, s_options));
        _ = Assert.Throws<NotSupportedException>(
            () => JsonSerializer.Deserialize<ReadOnlyValueLabelCollection<int>>("[]", s_options));
    }

    [Fact]
    public void AnOrderedSet_IsWrittenWithItsOrder()
    {
        var set = CategorySet.CreateOrdered(50, 10, 90);

        Assert.Equal(OrderedInts, Write(set));
        Assert.Equal(OrderedInts, Write(set.AsReadOnly()));
        Assert.Equal(OrderedInts, Write(ReadOnlyCategorySet.CreateOrdered(50, 10, 90)));
        Assert.Equal(
            OrderedInts,
            CoverageJson.Write(writer => CategorySetJsonWriter.WriteCategorySet<int>(writer, set, s_options)));
        Assert.Equal(
            "{\"d\":\"string\",\"l\":3,\"ord\":true,\"v\":[\"not_yet\",\"emerging\",\"achieved\"]}",
            Write(CategorySet.CreateOrdered("not_yet", "emerging", "achieved")));
    }

    [Fact]
    public void AnUnorderedSet_IsWrittenAsBefore()
    {
        Assert.Equal("{\"d\":\"int32\",\"l\":1,\"v\":[50]}", Write(new CategorySet<int>([50])));
        Assert.Equal("{\"d\":\"int32\",\"l\":1,\"v\":[50]}", Write(new CategorySet<int>([50], ordered: false)));
        Assert.DoesNotContain("ord", Write(new CategorySet<int>([50, 10, 90])), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(OrderedInts)]
    [InlineData("{\"d\":\"int32\",\"ord\":true,\"v\":[50,10,90]}")]
    [InlineData("{\"ord\":true,\"d\":\"int32\",\"l\":3,\"v\":[50,10,90]}")]
    [InlineData("{\"d\":\"int32\",\"v\":[50,10,90],\"ord\":true}")]
    [InlineData("{\"d\":\"int32\",\"v\":[50,10,90],\"l\":3,\"ord\":true}")]
    public void TheReader_KeepsTheOrder_WhereverThePropertyComes(string json)
    {
        var set = Assert.IsType<CategorySet<int>>(Read(json));

        Assert.True(set.IsOrdered);
        Assert.Equal([50, 10, 90], set);
        Assert.Equal(1, set.IndexOf(10));
        Assert.Equal(OrderedInts, Write(set));
    }

    [Theory]
    [InlineData("{\"d\":\"int32\",\"l\":3,\"v\":[50,10,90]}")]
    [InlineData("{\"d\":\"int32\",\"l\":3,\"ord\":false,\"v\":[50,10,90]}")]
    [InlineData("{\"d\":\"int32\",\"v\":[50,10,90],\"ord\":false}")]
    public void TheReader_ReadsAnUnorderedSet_WhenThePropertyIsFalseOrAbsent(string json)
    {
        var set = Assert.IsType<CategorySet<int>>(Read(json));

        Assert.False(set.IsOrdered);
        Assert.True(set.SetEquals([50, 10, 90]));
        Assert.DoesNotContain("ord", Write(set), StringComparison.Ordinal);
    }

    [Fact]
    public void AnEmptyOrderedSet_SurvivesARoundTrip()
    {
        const string Json = "{\"d\":\"int32\",\"l\":0,\"ord\":true,\"v\":[]}";

        var set = Assert.IsType<CategorySet<int>>(Read(Json));

        Assert.Equal(Json, Write(new CategorySet<int>([], ordered: true)));
        Assert.True(set.IsOrdered);
        Assert.Empty(set);
        Assert.Equal(Json, Write(set));
        _ = Assert.Throws<JsonException>(() => Read("{\"d\":\"int32\",\"ord\":true}"));
    }

    [Fact]
    public void TheTypedReader_ReadsAnOrderedSet()
    {
        var set = CoverageJson.Read(OrderedInts, (ref reader) => CategorySetJsonReader.Read<int>(ref reader));

        Assert.NotNull(set);
        Assert.True(set.IsOrdered);
        Assert.Equal([50, 10, 90], set);
    }

    [Fact]
    public void AnOrderedSetOfText_SurvivesARoundTripInItsOwnOrder()
    {
        var set = CategorySet.CreateOrdered("never", "rarely", "sometimes", "often", "always", "b", "a");

        var read = Assert.IsType<CategorySet<string>>(Read(Write(set)));

        Assert.True(read.IsOrdered);
        // Set equality alone would miss a change in order.
        Assert.Equal(set.ToArray(), read.ToArray());
        Assert.Equal(4, read.IndexOf("always"));
    }

    [Theory]
    [InlineData("{\"d\":\"int32\",\"ord\":true,\"ord\":true,\"v\":[50]}")]
    [InlineData("{\"d\":\"int32\",\"ord\":true,\"v\":[50],\"ord\":false}")]
    [InlineData("{\"d\":\"int32\",\"ord\":1,\"v\":[50]}")]
    [InlineData("{\"d\":\"int32\",\"ord\":\"true\",\"v\":[50]}")]
    [InlineData("{\"d\":\"int32\",\"ord\":null,\"v\":[50]}")]
    [InlineData("{\"d\":\"int32\",\"ord\":[true],\"v\":[50]}")]
    [InlineData("{\"d\":\"int32\",\"ord\":true,\"v\":[50,10,50]}")]
    [InlineData("{\"d\":\"na_int32\",\"ord\":true,\"v\":[50,null]}")]
    [InlineData("{\"d\":\"na_int32\",\"v\":[null,50],\"ord\":true}")]
    [InlineData("{\"d\":\"na_string\",\"ord\":true,\"v\":[\"a\",null]}")]
    [InlineData("{\"d\":\"na_float64\",\"ord\":true,\"v\":[1.5,null]}")]
    public void TheReader_RefusesAnInvalidOrderedSet(string json)
    {
        _ = Assert.Throws<JsonException>(() => Read(json));
    }

    [Fact]
    public void AnUnorderedSet_CanStillListAMissingValue()
    {
        var set = Assert.IsType<CategorySet<NaInt<int>>>(Read("{\"d\":\"na_int32\",\"ord\":false,\"v\":[50,null]}"));

        Assert.False(set.IsOrdered);
        Assert.Equal(2, set.Count);
    }

    [Fact]
    public void AnOrdinalSeries_SurvivesARoundTrip_WithAMissingElement()
    {
        NaInt<int>[] values = [10, NaInt<int>.Na, 90, 50];
        var series = Series.Create(values, "clarity", CategorySet.CreateOrdered<NaInt<int>>(50, 10, 90));

        var json = JsonSerializer.Serialize(series);
        var read = JsonSerializer.Deserialize<Series<NaInt<int>>>(json);

        Assert.Equal(
            "{\"name\":\"clarity\",\"cat\":{\"d\":\"na_int32\",\"l\":3,\"ord\":true,\"v\":[50,10,90]},"
            + "\"vec\":{\"d\":\"na_int32\",\"l\":4,\"v\":[10,null,90,50]}}",
            json);
        Assert.NotNull(read);
        Assert.True(read.IsOrdinal);
        Assert.Equal([50, 10, 90], read.Categories.Select(category => (int)category));
        Assert.Equal([false, true, false, false], read.Select(value => value.IsNa));
        Assert.Equal([false, true, false, false], read.CategoryCodes().Select(code => code.IsNa));
        Assert.Equal(json, JsonSerializer.Serialize(read));
        Assert.Equal(json, JsonSerializer.Serialize(series.AsReadOnly()));
    }

    [Theory]
    [InlineData("default")]
    [InlineData("records")]
    [InlineData("numerics")]
    public void TheWriter_WritesTheOrdinalFixture(string options)
    {
        var serializerOptions = options switch
        {
            "default" => JsonSerializerOptions.Default,
            "records" => new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
                DictionaryKeyPolicy = JsonNamingPolicy.SnakeCaseLower,
            },
            _ => DataFrameJsonSharedOptions.Default,
        };

        Assert.Equal(Fixture(), JsonSerializer.Serialize(CreateFrame(), serializerOptions));
        Assert.Equal(Fixture(), JsonSerializer.Serialize(CreateFrame().AsReadOnly(), serializerOptions));
    }

    [Fact]
    public void TheReader_ReadsTheOrdinalFixture_AndWritesItBackUnchanged()
    {
        var frame = JsonSerializer.Deserialize<DataFrame>(Fixture());
        var readOnly = JsonSerializer.Deserialize<ReadOnlyDataFrame>(Fixture());

        Assert.NotNull(frame);
        Assert.NotNull(readOnly);
        Assert.Equal(Fixture(), JsonSerializer.Serialize(frame));
        Assert.Equal(Fixture(), JsonSerializer.Serialize(readOnly));

        var stage = Assert.IsType<ReadOnlySeries<NaValue<string>>>(readOnly[0]);
        Assert.True(stage.IsOrdinal);
        Assert.Equal(["not_yet", "emerging", "achieved"], stage.Categories.Select(category => category.Value));
        Assert.Equal([false, true, false, false], stage.Select(value => value.IsNa));
        Assert.Equal([1, 2, 0], stage.CategoryCodes().Where(code => !code.IsNa).Select(code => (int)code));
        Assert.Equal([1, 1, 1], stage.CategoryCounts());

        var clarity = Assert.IsType<ReadOnlySeries<int>>(readOnly[1]);
        Assert.True(clarity.IsOrdinal);
        Assert.Equal([10, 50, 90], clarity.Categories);
        Assert.Equal([0, 2, 1, 0], clarity.CategoryCodes().Select(code => (int)code));
        Assert.Equal(10, clarity.CategoryMedian());
        Assert.Equal(90, clarity.CategoryMax());
        Assert.True(clarity.HasValueLabels);

        var color = Assert.IsType<ReadOnlySeries<string>>(readOnly[2]);
        Assert.True(color.IsCategorical);
        Assert.False(color.IsOrdinal);
        Assert.Equal(4, color.CategoryCounts().Sum());

        var mutableStage = Assert.IsType<Series<NaValue<string>>>(frame[0]);
        Assert.True(mutableStage.IsOrdinal);
        Assert.Equal(2, mutableStage.Categories.IndexOf("achieved"));
        Assert.False(Assert.IsType<Series<string>>(frame[2]).IsOrdinal);
    }
}
