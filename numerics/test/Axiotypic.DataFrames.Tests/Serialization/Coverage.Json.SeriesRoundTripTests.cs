// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames.Serialization;

/// <summary>
/// Round trips of every element type through the series, data frame and data set converters, with
/// the exact JSON text each writes.
/// </summary>
public class CoverageJsonSeriesRoundTripTests
{
    public static TheoryData<string, string> TagsWithOptions => CoverageJson.TagsWithOptions;

    [Theory]
    [MemberData(nameof(TagsWithOptions))]
    public void Series_OfEveryElementType_RoundTripsExactJson(string tag, string optionsName)
    {
        var typeCase = CoverageJson.Case(tag);
        var options = CoverageJson.Options(optionsName);
        var expected = typeCase.SeriesJson();
        var series = typeCase.CreateSeries();

        Assert.Equal(expected, JsonSerializer.Serialize(series, options));
        Assert.Equal(expected, JsonSerializer.Serialize(series, typeCase.SeriesType, options));

        var erased = JsonSerializer.Deserialize<Series>(expected, options);
        typeCase.AssertSeries(erased);
        Assert.IsType(typeCase.SeriesType, erased);
        Assert.Equal(expected, JsonSerializer.Serialize(erased, options));

        var typed = JsonSerializer.Deserialize(expected, typeCase.SeriesType, options);
        typeCase.AssertSeries(typed);
        Assert.IsType(typeCase.SeriesType, typed);
    }

    [Theory]
    [MemberData(nameof(TagsWithOptions))]
    public void ReadOnlySeries_OfEveryElementType_RoundTripsExactJson(string tag, string optionsName)
    {
        var typeCase = CoverageJson.Case(tag);
        var options = CoverageJson.Options(optionsName);
        var expected = typeCase.SeriesJson();
        var series = typeCase.CreateSeries().AsReadOnly();

        Assert.Equal(expected, JsonSerializer.Serialize(series, options));
        Assert.Equal(expected, JsonSerializer.Serialize(series, typeCase.ReadOnlySeriesType, options));

        var erased = JsonSerializer.Deserialize<ReadOnlySeries>(expected, options);
        typeCase.AssertSeries(erased);
        Assert.IsType(typeCase.ReadOnlySeriesType, erased);
        Assert.Equal(expected, JsonSerializer.Serialize(erased, options));

        var typed = JsonSerializer.Deserialize(expected, typeCase.ReadOnlySeriesType, options);
        typeCase.AssertSeries(typed);
        Assert.IsType(typeCase.ReadOnlySeriesType, typed);
    }

    [Theory]
    [MemberData(nameof(TagsWithOptions))]
    public void EmptySeries_OfEveryElementType_RoundTripsExactJson(string tag, string optionsName)
    {
        var typeCase = CoverageJson.Case(tag);
        var options = CoverageJson.Options(optionsName);
        var expected = typeCase.EmptySeriesJson;
        var series = typeCase.CreateEmptySeries();

        Assert.Equal(expected, JsonSerializer.Serialize(series, options));
        Assert.Equal(expected, JsonSerializer.Serialize(series.AsReadOnly(), options));

        var mutable = JsonSerializer.Deserialize<Series>(expected, options);
        typeCase.AssertEmptySeries(mutable);
        Assert.IsType(typeCase.SeriesType, mutable);

        var readOnly = JsonSerializer.Deserialize<ReadOnlySeries>(expected, options);
        typeCase.AssertEmptySeries(readOnly);
        Assert.IsType(typeCase.ReadOnlySeriesType, readOnly);
    }

    [Theory]
    [MemberData(nameof(TagsWithOptions))]
    public void SeriesWithNameCategoriesAndLabels_OfEveryElementType_RoundTripsExactJson(string tag, string optionsName)
    {
        var typeCase = CoverageJson.Case(tag);
        var options = CoverageJson.Options(optionsName);
        var expected = typeCase.SeriesJson("named", decorated: true);
        var series = typeCase.CreateSeries("named", decorated: true);

        Assert.Equal(expected, JsonSerializer.Serialize(series, options));
        Assert.Equal(expected, JsonSerializer.Serialize(series.AsReadOnly(), options));

        var mutable = JsonSerializer.Deserialize<Series>(expected, options);
        typeCase.AssertSeries(mutable, "named", decorated: true);
        Assert.Equal(expected, JsonSerializer.Serialize(mutable, options));

        var readOnly = JsonSerializer.Deserialize<ReadOnlySeries>(expected, options);
        typeCase.AssertSeries(readOnly, "named", decorated: true);
        Assert.Equal(expected, JsonSerializer.Serialize(readOnly, options));
    }

    [Theory]
    [MemberData(nameof(TagsWithOptions))]
    public void DataFrame_WithColumnsOfEveryElementType_RoundTripsExactJson(string tag, string optionsName)
    {
        var typeCase = CoverageJson.Case(tag);
        var options = CoverageJson.Options(optionsName);
        var expected = "{\"name\":\"frame\",\"col\":["
            + typeCase.SeriesJson("plain") + ","
            + typeCase.SeriesJson("decorated", decorated: true) + "]}";
        var frame = new DataFrame(
            [typeCase.CreateSeries("plain"), typeCase.CreateSeries("decorated", decorated: true)],
            "frame");

        Assert.Equal(expected, JsonSerializer.Serialize(frame, options));
        Assert.Equal(expected, JsonSerializer.Serialize(frame.AsReadOnly(), options));

        var mutable = JsonSerializer.Deserialize<DataFrame>(expected, options);
        Assert.NotNull(mutable);
        Assert.Equal("frame", mutable.Name);
        Assert.Equal(2, mutable.Count);
        typeCase.AssertSeries(mutable[0], "plain");
        typeCase.AssertSeries(mutable[1], "decorated", decorated: true);
        Assert.Same(mutable[1], mutable["decorated"]);
        Assert.Equal(expected, JsonSerializer.Serialize(mutable, options));

        var readOnly = JsonSerializer.Deserialize<ReadOnlyDataFrame>(expected, options);
        Assert.NotNull(readOnly);
        Assert.Equal("frame", readOnly.Name);
        Assert.Equal(2, readOnly.Count);
        typeCase.AssertSeries(readOnly[0], "plain");
        typeCase.AssertSeries(readOnly[1], "decorated", decorated: true);
        Assert.Same(readOnly[0], readOnly["plain"]);
        Assert.Equal(expected, JsonSerializer.Serialize(readOnly, options));
    }

    [Theory]
    [MemberData(nameof(TagsWithOptions))]
    public void DataFrameCollection_WithFramesOfEveryElementType_RoundTripsExactJson(string tag, string optionsName)
    {
        var typeCase = CoverageJson.Case(tag);
        var options = CoverageJson.Options(optionsName);
        var expected = "{\"name\":\"set\",\"frames\":["
            + "{\"name\":\"first\",\"col\":[" + typeCase.SeriesJson("decorated", decorated: true) + "]},"
            + "{\"col\":[" + typeCase.SeriesJson("a") + "," + typeCase.SeriesJson("b") + "]},"
            + "{\"col\":[]}]}";
        var set = new DataFrameCollection(
            [
                new DataFrame([typeCase.CreateSeries("decorated", decorated: true)], "first"),
                new DataFrame([typeCase.CreateSeries("a"), typeCase.CreateSeries("b")]),
                new DataFrame(),
            ],
            "set");

        Assert.Equal(expected, JsonSerializer.Serialize(set, options));
        Assert.Equal(expected, JsonSerializer.Serialize(set.AsReadOnly(), options));

        var mutable = JsonSerializer.Deserialize<DataFrameCollection>(expected, options);
        Assert.NotNull(mutable);
        Assert.Equal("set", mutable.Name);
        Assert.Equal(3, mutable.Count);
        Assert.Equal("first", mutable[0].Name);
        typeCase.AssertSeries(Assert.Single(mutable[0]), "decorated", decorated: true);
        Assert.Null(mutable[1].Name);
        Assert.Equal(2, mutable[1].Count);
        typeCase.AssertSeries(mutable[1][0], "a");
        typeCase.AssertSeries(mutable[1][1], "b");
        Assert.Empty(mutable[2]);
        Assert.Equal(expected, JsonSerializer.Serialize(mutable, options));

        var readOnly = JsonSerializer.Deserialize<ReadOnlyDataFrameCollection>(expected, options);
        Assert.NotNull(readOnly);
        Assert.Equal("set", readOnly.Name);
        Assert.Equal(3, readOnly.Count);
        Assert.Equal("first", readOnly[0].Name);
        typeCase.AssertSeries(Assert.Single(readOnly[0]), "decorated", decorated: true);
        Assert.Equal(2, readOnly[1].Count);
        typeCase.AssertSeries(readOnly[1][1], "b");
        Assert.Empty(readOnly[2]);
        Assert.Equal(expected, JsonSerializer.Serialize(readOnly, options));
    }

    [Theory]
    [InlineData(CoverageJson.Reflected)]
    [InlineData(CoverageJson.SourceGenerated)]
    public void Series_NameWithEscapesAndNonAscii_RoundTripsExactJson(string optionsName)
    {
        var options = CoverageJson.Options(optionsName);
        var series = Series.Create([1, 2], "caf\u00e9 \"quoted\" \\ <tag>\n");
        const string expected =
            "{\"name\":\"caf\u00e9 \\\"quoted\\\" \\\\ <tag>\\n\",\"vec\":{\"d\":\"int32\",\"l\":2,\"v\":[1,2]}}";

        Assert.Equal(expected, JsonSerializer.Serialize(series, options));

        var deserialized = JsonSerializer.Deserialize<Series<int>>(expected, options);
        Assert.NotNull(deserialized);
        Assert.Equal("caf\u00e9 \"quoted\" \\ <tag>\n", deserialized.Name);
        Assert.Equal([1, 2], deserialized.ToArray());
    }

    [Theory]
    [InlineData(CoverageJson.Reflected)]
    [InlineData(CoverageJson.SourceGenerated)]
    public void Series_WithRepeatedCategoricalValuesAndLabeledNa_RoundTripsExactJson(string optionsName)
    {
        var options = CoverageJson.Options(optionsName);
        var series = Series.Create<NaInt<int>>(
            [1, NaInt<int>.Na, 2, 1, NaInt<int>.Na],
            "answers",
            new CategorySet<NaInt<int>>([1, 2, NaInt<int>.Na, 3]),
            new ValueLabelCollection<NaInt<int>>([new(1, "yes"), new(2, "no"), new(NaInt<int>.Na, "missing")]));
        const string expected =
            "{\"name\":\"answers\","
            + "\"cat\":{\"d\":\"na_int32\",\"l\":4,\"v\":[1,2,null,3]},"
            + "\"lbl\":{\"d\":\"na_int32\",\"l\":3,\"v\":{\"yes\":1,\"no\":2,\"missing\":null}},"
            + "\"vec\":{\"d\":\"na_int32\",\"l\":5,\"v\":[1,null,2,1,null]}}";

        Assert.Equal(expected, JsonSerializer.Serialize(series, options));

        var deserialized = JsonSerializer.Deserialize<Series<NaInt<int>>>(expected, options);
        Assert.NotNull(deserialized);
        Assert.Equal("answers", deserialized.Name);
        Assert.True(series.AsReadOnlySpan().SequenceEqual(deserialized.AsReadOnlySpan()));
        Assert.Equal(4, deserialized.Categories.Count);
        Assert.Contains(NaInt<int>.Na, (ISet<NaInt<int>>)deserialized.Categories);
        Assert.Contains(3, (ISet<NaInt<int>>)deserialized.Categories);
        Assert.Equal("missing", deserialized.ValueLabels[NaInt<int>.Na]);
        Assert.Equal("no", deserialized.ValueLabels[2]);
        Assert.Equal(expected, JsonSerializer.Serialize(deserialized, options));
    }

    [Theory]
    [InlineData(CoverageJson.Reflected)]
    [InlineData(CoverageJson.SourceGenerated)]
    public void NullJson_DeserializesToNullForEveryContainer(string optionsName)
    {
        var options = CoverageJson.Options(optionsName);

        Assert.Null(JsonSerializer.Deserialize<Series>("null", options));
        Assert.Null(JsonSerializer.Deserialize<Series<int>>("null", options));
        Assert.Null(JsonSerializer.Deserialize<ReadOnlySeries>("null", options));
        Assert.Null(JsonSerializer.Deserialize<DataFrame>("null", options));
        Assert.Null(JsonSerializer.Deserialize<ReadOnlyDataFrame>("null", options));
        Assert.Null(JsonSerializer.Deserialize<DataFrameCollection>("null", options));
        Assert.Null(JsonSerializer.Deserialize<ReadOnlyDataFrameCollection>("null", options));
    }
}
