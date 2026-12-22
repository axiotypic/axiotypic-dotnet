// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Numerics;

public class DataFrameTests
{
    [Fact]
    public void IndexerGet()
    {
        var series1 = Series.Create([1, 2, 3, 4, 5]);
        var series2 = Series.Create([5, 4, 3, 2, 1]);

        var frame = new DataFrame
        {
            series1,
            series2
        };

        Assert.Same(series1, frame[0]);
        Assert.Same(series2, frame[1]);
    }

    [Fact]
    public void IndexerGetName()
    {
        var series1 = Series.Create([1, 2, 3, 4, 5], "series1");
        var series2 = Series.Create([5, 4, 3, 2, 1], "series2");

        var frame = new DataFrame
        {
            series1,
            series2
        };

        Assert.Same(series1, frame["series1"]);
        Assert.Same(series2, frame["series2"]);
    }

    [Fact]
    public void CollectionInitializer()
    {
        var series1 = Series.Create([1, 2, 3, 4, 5], "series1");
        var series2 = Series.Create([5, 4, 3, 2, 1], "series2");

        DataFrame frame = [series1, series2];

        Assert.Same(series1, frame["series1"]);
        Assert.Same(series2, frame["series2"]);
    }

    [Fact]
    public void Enumerate()
    {
        var series1 = Series.Create([1, 2, 3, 4, 5], "series1");
        var series2 = Series.Create([5, 4, 3, 2, 1], "series2");

        DataFrame frame = [series1, series2];

        var seriesArray = frame.ToArray();

        Assert.Same(series1, seriesArray[0]);
        Assert.Same(series2, seriesArray[1]);
    }

    [Fact]
    public void RowCollection()
    {
        var series1 = Series.Create([1, 2, 3, 4, 5]);
        var series2 = Series.Create([6.648, 7.185, 8.8946, 9.0, -10]);

        DataFrame frame = [series1, series2];

        Assert.Equal(5, frame.Rows.Count);

        foreach (var row in frame.Rows)
        {
            Assert.Equal(2, row.Count);
        }

        Assert.Equal(1, frame.Rows[0][0]);
        Assert.Equal(6.648, frame.Rows[0][1]);
        Assert.Equal(2, frame.Rows[1][0]);
        Assert.Equal(7.185, frame.Rows[1][1]);
        Assert.Equal(3, frame.Rows[2][0]);
        Assert.Equal(8.8946, frame.Rows[2][1]);
        Assert.Equal(4, frame.Rows[3][0]);
        Assert.Equal(9.0, frame.Rows[3][1]);
        Assert.Equal(5, frame.Rows[4][0]);
        Assert.Equal(-10.0, frame.Rows[4][1]);
    }

    [Fact]
    public void RowCollection_WithEmptyFrame_ShouldHaveZeroRows()
    {
        var frame = new DataFrame();

        Assert.Empty(frame.Rows);
    }

    [Fact]
    public void AsReadOnly_preserves_frame_name()
    {
        var frame = new DataFrame("frame-name")
        {
            Series.Create([1, 2, 3], "values"),
        };

        var readOnly = frame.AsReadOnly();

        Assert.Equal("frame-name", readOnly.Name);
        Assert.Equal("values", readOnly[0].Name);
    }

    [Fact]
    public void SerializeDeserializeReflectedInt32()
    {
        var series1 = Series.Create([.. Enumerable.Range(0, 100)]);
        var series2 = Series.Create([.. Enumerable.Range(0, 100)]);

        var frame = new DataFrame
        {
            series1,
            series2
        };

        var json = JsonSerializer.Serialize(frame, NumericsJsonSharedOptions.Reflected);

        TestContext.Current.TestOutputHelper?.WriteLine(json);

        Assert.NotNull(json);

        var deserialized = JsonSerializer.Deserialize<DataFrame>(json, NumericsJsonSharedOptions.Reflected);

        Assert.NotNull(deserialized);
        Assert.Equivalent(frame, deserialized);
    }

    [Fact]
    public void SerializeDeserializeReflectedFloat()
    {
        var series1 = Series.Create([.. Enumerable.Range(5000, 50).Select(i => i / 333f), float.MinValue, float.MaxValue]);
        var series2 = Series.Create([.. Enumerable.Range(-77777, 50).Select(i => i / 333f), float.MinValue, float.MaxValue]);

        var frame = new DataFrame
        {
            series1,
            series2
        };

        var json = JsonSerializer.Serialize(frame, NumericsJsonSharedOptions.Reflected);

        TestContext.Current.TestOutputHelper?.WriteLine(json);

        Assert.NotNull(json);

        var deserialized = JsonSerializer.Deserialize<DataFrame>(json, NumericsJsonSharedOptions.Reflected);

        Assert.NotNull(deserialized);
        Assert.Equivalent(frame, deserialized);
    }

    [Fact]
    public void SerializeDeserializeReflectedDouble()
    {
        var series1 = Series.Create([.. Enumerable.Range(500000, 50).Select(i => i / 333.3), double.MinValue, double.MaxValue]);
        var series2 = Series.Create([.. Enumerable.Range(-7777777, 50).Select(i => i / 333.3), double.MinValue, double.MaxValue]);

        var frame = new DataFrame
        {
            series1,
            series2
        };

        var json = JsonSerializer.Serialize(frame, NumericsJsonSharedOptions.Reflected);

        TestContext.Current.TestOutputHelper?.WriteLine(json);

        Assert.NotNull(json);

        var deserialized = JsonSerializer.Deserialize<DataFrame>(json, NumericsJsonSharedOptions.Reflected);

        Assert.NotNull(deserialized);
        Assert.Equivalent(frame, deserialized);
    }

    [Fact]
    public void SerializeDeserializeReflectedDateTime64Int64()
    {

        var series1 = Series.Create([DateTime64.Now, DateTime64.Now, DateTime64.Now]);
        var series2 = Series.Create([5L, 4L, 3L]);

        var frame = new DataFrame
        {
            series1,
            series2
        };

        var json = JsonSerializer.Serialize(frame, NumericsJsonSharedOptions.Reflected);

        TestContext.Current.TestOutputHelper?.WriteLine(json);

        Assert.NotNull(json);

        var deserialized = JsonSerializer.Deserialize<DataFrame>(json, NumericsJsonSharedOptions.Reflected);

        Assert.NotNull(deserialized);
        Assert.Equivalent(frame, deserialized);
    }

    [Fact]
    public void SerializeDeserializeReflectedDateMixed()
    {

        var series1 = Series.Create([DateTime64.Now, DateTime64.Now, DateTime64.Now]);
        var series2 = Series.Create([5L, 4L, 3L]);
        var series3 = Series.Create([186352.1111, 0.0000067, -6984135]);
        var series4 = Series.Create([(byte)1, (byte)2, (byte)3]);

        var frame = new DataFrame
        {
            series1,
            series2,
            series3,
            series4
        };

        var json = JsonSerializer.Serialize(frame, NumericsJsonSharedOptions.Reflected);

        TestContext.Current.TestOutputHelper?.WriteLine(json);

        Assert.NotNull(json);

        var deserialized = JsonSerializer.Deserialize<DataFrame>(json, NumericsJsonSharedOptions.Reflected);

        Assert.NotNull(deserialized);
        Assert.Equivalent(frame, deserialized);
    }

    [Fact]
    public void SerializeDeserializeSourceGeneratedInt32()
    {
        var series1 = Series.Create([1, 2, 3, 4, 5]);
        var series2 = Series.Create([5, 4, 3, 2, 1]);

        var frame = new DataFrame
        {
            series1,
            series2
        };

        var json = JsonSerializer.Serialize(frame, NumericsJsonSharedOptions.SourceGenerated);

        TestContext.Current.TestOutputHelper?.WriteLine(json);

        Assert.NotNull(json);

        var deserialized = JsonSerializer.Deserialize<DataFrame>(json, NumericsJsonSharedOptions.SourceGenerated);

        Assert.NotNull(deserialized);
        Assert.Equivalent(frame, deserialized);
    }

    [Fact]
    public void SerializeDeserializeSourceGeneratedFloat()
    {
        var series1 = Series.Create([.. Enumerable.Range(5000, 50).Select(i => i / 333f), float.MinValue, float.MaxValue]);
        var series2 = Series.Create([.. Enumerable.Range(-77777, 50).Select(i => i / 333f), float.MinValue, float.MaxValue]);

        var frame = new DataFrame
        {
            series1,
            series2
        };

        var json = JsonSerializer.Serialize(frame, NumericsJsonSharedOptions.SourceGenerated);

        TestContext.Current.TestOutputHelper?.WriteLine(json);

        Assert.NotNull(json);

        var deserialized = JsonSerializer.Deserialize<DataFrame>(json, NumericsJsonSharedOptions.SourceGenerated);

        Assert.NotNull(deserialized);
        Assert.Equivalent(frame, deserialized);
    }

    [Fact]
    public void SerializeDeserializeSourceGeneratedDouble()
    {
        var series1 = Series.Create([.. Enumerable.Range(500000, 50).Select(i => i / 333.3), double.MinValue, double.MaxValue]);
        var series2 = Series.Create([.. Enumerable.Range(-7777777, 50).Select(i => i / 333.3), double.MinValue, double.MaxValue]);

        var frame = new DataFrame
        {
            series1,
            series2
        };

        var json = JsonSerializer.Serialize(frame, NumericsJsonSharedOptions.SourceGenerated);

        TestContext.Current.TestOutputHelper?.WriteLine(json);

        Assert.NotNull(json);

        var deserialized = JsonSerializer.Deserialize<DataFrame>(json, NumericsJsonSharedOptions.SourceGenerated);

        Assert.NotNull(deserialized);
        Assert.Equivalent(frame, deserialized);
    }

    [Fact]
    public void SerializeDeserializeSourceGeneratedDateTime64Int64()
    {

        var series1 = Series.Create([DateTime64.Now, DateTime64.Now, DateTime64.Now]);
        var series2 = Series.Create([5L, 4L, 3L]);

        var frame = new DataFrame
        {
            series1,
            series2
        };

        var json = JsonSerializer.Serialize(frame, NumericsJsonSharedOptions.SourceGenerated);

        TestContext.Current.TestOutputHelper?.WriteLine(json);

        Assert.NotNull(json);

        var deserialized = JsonSerializer.Deserialize<DataFrame>(json, NumericsJsonSharedOptions.SourceGenerated);

        Assert.NotNull(deserialized);
        Assert.Equivalent(frame, deserialized);
    }

    [Fact]
    public void SerializeDeserializeSourceGeneratedDateMixed()
    {

        var series1 = Series.Create([DateTime64.Now, DateTime64.Now, DateTime64.Now]);
        var series2 = Series.Create([5L, 4L, 3L]);
        var series3 = Series.Create([186352.1111, 0.0000067, -6984135]);
        var series4 = Series.Create([(byte)1, (byte)2, (byte)3]);

        var frame = new DataFrame
        {
            series1,
            series2,
            series3,
            series4
        };

        var json = JsonSerializer.Serialize(frame, NumericsJsonSharedOptions.SourceGenerated);

        TestContext.Current.TestOutputHelper?.WriteLine(json);

        Assert.NotNull(json);

        var deserialized = JsonSerializer.Deserialize<DataFrame>(json, NumericsJsonSharedOptions.SourceGenerated);

        Assert.NotNull(deserialized);
        Assert.Equivalent(frame, deserialized);
    }

    [Fact]
    public void SerializeDeserializeSourceGeneratedDateNaMixed()
    {

        var series1 = Series.Create<NaInt<DateTime64>>([DateTime64.Now, DateTime64.Now, DateTime64.Now]);
        var series2 = Series.Create<NaInt<long>>([5L, 4L, 3L]);
        var series3 = Series.Create([186352.1111, 0.0000067, -6984135]);
        var series4 = Series.Create([(byte)1, (byte)2, (byte)3]);

        var frame = new DataFrame
        {
            series1,
            series2,
            series3,
            series4
        };

        var json = JsonSerializer.Serialize(frame, NumericsJsonSharedOptions.SourceGenerated);

        TestContext.Current.TestOutputHelper?.WriteLine(json);

        Assert.NotNull(json);

        var deserialized = JsonSerializer.Deserialize<DataFrame>(json, NumericsJsonSharedOptions.SourceGenerated);

        Assert.NotNull(deserialized);
        Assert.Equivalent(frame, deserialized);
    }

    [Fact]
    public void IndexerByName_ValidatesNullAndUpdatesSeriesName_AndRowCollectionsValidateBounds()
    {
        var frame = new DataFrame([Series.Create([1, 2, 3], "a")]);
        _ = Assert.Throws<ArgumentNullException>(() => frame[null!] = Series.Create([4, 5, 6]));

        var replacement = Series.Create([4, 5, 6], "other");
        frame["a"] = replacement;
        Assert.Equal("a", replacement.Name);
        Assert.Same(replacement, frame["a"]);

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => _ = frame.Rows[-1]);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => _ = frame.Rows[3]);

        var readOnlyFrame = frame.AsReadOnly();
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => _ = readOnlyFrame.Rows[-1]);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => _ = readOnlyFrame.Rows[3]);
    }

    [Fact]
    public void AutoColumnNamesAvoidCollisions_IntIndexerValidatesBoundsFirst_AndDefaultRowIsSafe()
    {
        var frame = new DataFrame([Series.Create([1, 2], "0"), Series.Create([3, 4])]);
        Assert.Equal("0", frame[0].Name);
        Assert.Equal("1", frame[1].Name);

        var frameWithExistingOne = new DataFrame([Series.Create([1, 2], "1"), Series.Create([3, 4])]);
        Assert.Equal("1", frameWithExistingOne[0].Name);
        Assert.Equal("2", frameWithExistingOne[1].Name);

        frame.Insert(0, Series.Create([5, 6]));
        Assert.Equal("2", frame[0].Name);

        _ = Assert.Throws<ArgumentOutOfRangeException>(() => frame[-1] = Series.Create([1, 2, 3]));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => frame[99] = Series.Create([1, 2, 3]));

        DataFrameRow defaultRow = default;
        Assert.Empty(defaultRow);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => _ = defaultRow[0]);

        ReadOnlyDataFrameRow defaultReadOnlyRow = default;
        Assert.Empty(defaultReadOnlyRow);
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => _ = defaultReadOnlyRow[0]);

        _ = Assert.Throws<ArgumentNullException>(() => _ = new DataFrame([null!]));
        _ = Assert.Throws<ArgumentNullException>(() => _ = new DataFrame([Series.Create([1, 2]), null!]));

        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DataFrame>(
            "{\"name\":\"a\",\"name\":\"b\",\"col\":[]}",
            NumericsJsonSharedOptions.Reflected));
        var duplicate = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DataFrame>(
            "{\"col\":[],\"col\":[]}",
            NumericsJsonSharedOptions.Reflected));
        Assert.Contains("only once", duplicate.Message, StringComparison.Ordinal);
    }
}
