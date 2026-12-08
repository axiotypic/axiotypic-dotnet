// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics.Serialization;

namespace Axiotypic.Numerics;

public class ReadOnlyDataFrameTests
{
    [Fact]
    public void IndexerGet()
    {
        var series1 = Series.Create([1, 2, 3, 4, 5]).AsReadOnly();
        var series2 = Series.Create([5, 4, 3, 2, 1]).AsReadOnly();

        ReadOnlyDataFrame frame = [series1, series2];

        Assert.Same(series1, frame[0]);
        Assert.Same(series2, frame[1]);
    }

    [Fact]
    public void RowCollection()
    {
        var series1 = Series.Create([1, 2, 3, 4, 5]).AsReadOnly();
        var series2 = Series.Create([6.648, 7.185, 8.8946, 9.0, -10]).AsReadOnly();

        ReadOnlyDataFrame frame = [series1, series2];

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
        var frame = ReadOnlyDataFrame.Empty;

        Assert.Empty(frame.Rows);
    }

    [Fact]
    public void SerializeDeserializeReflectedInt32()
    {
        var series1 = Series.Create([.. Enumerable.Range(0, 100)]).AsReadOnly();
        var series2 = Series.Create([.. Enumerable.Range(0, 100)]).AsReadOnly();

        ReadOnlyDataFrame frame = [series1, series2];

        var json = JsonSerializer.Serialize(frame, NumericsJsonSharedOptions.Reflected);

        TestContext.Current.TestOutputHelper?.WriteLine(json);

        Assert.NotNull(json);

        var deserialized = JsonSerializer.Deserialize<ReadOnlyDataFrame>(json, NumericsJsonSharedOptions.Reflected);

        Assert.NotNull(deserialized);
        Assert.Equivalent(frame, deserialized);
    }

    [Fact]
    public void SerializeDeserializeReflectedFloat()
    {
        var series1 = Series.Create([.. Enumerable.Range(5000, 50).Select(i => i / 333f), float.MinValue, float.MaxValue]).AsReadOnly();
        var series2 = Series.Create([.. Enumerable.Range(-77777, 50).Select(i => i / 333f), float.MinValue, float.MaxValue]).AsReadOnly();

        ReadOnlyDataFrame frame = [series1, series2];

        var json = JsonSerializer.Serialize(frame, NumericsJsonSharedOptions.Reflected);

        TestContext.Current.TestOutputHelper?.WriteLine(json);

        Assert.NotNull(json);

        var deserialized = JsonSerializer.Deserialize<ReadOnlyDataFrame>(json, NumericsJsonSharedOptions.Reflected);

        Assert.NotNull(deserialized);
        Assert.Equivalent(frame, deserialized);
    }

    [Fact]
    public void SerializeDeserializeReflectedDouble()
    {
        var series1 = Series.Create([.. Enumerable.Range(500000, 50).Select(i => i / 333.3), double.MinValue, double.MaxValue]).AsReadOnly();
        var series2 = Series.Create([.. Enumerable.Range(-7777777, 50).Select(i => i / 333.3), double.MinValue, double.MaxValue]).AsReadOnly();

        ReadOnlyDataFrame frame = [series1, series2];

        var json = JsonSerializer.Serialize(frame, NumericsJsonSharedOptions.Reflected);

        TestContext.Current.TestOutputHelper?.WriteLine(json);

        Assert.NotNull(json);

        var deserialized = JsonSerializer.Deserialize<ReadOnlyDataFrame>(json, NumericsJsonSharedOptions.Reflected);

        Assert.NotNull(deserialized);
        Assert.Equivalent(frame, deserialized);
    }

    [Fact]
    public void SerializeDeserializeReflectedDateTime64Int64()
    {

        var series1 = Series.Create([DateTime64.Now, DateTime64.Now, DateTime64.Now]).AsReadOnly();
        var series2 = Series.Create([5L, 4L, 3L]).AsReadOnly();

        ReadOnlyDataFrame frame = [series1, series2];

        var json = JsonSerializer.Serialize(frame, NumericsJsonSharedOptions.Reflected);

        TestContext.Current.TestOutputHelper?.WriteLine(json);

        Assert.NotNull(json);

        var deserialized = JsonSerializer.Deserialize<ReadOnlyDataFrame>(json, NumericsJsonSharedOptions.Reflected);

        Assert.NotNull(deserialized);
        Assert.Equivalent(frame, deserialized);
    }

    [Fact]
    public void SerializeDeserializeReflectedDateMixed()
    {

        var series1 = Series.Create([DateTime64.Now, DateTime64.Now, DateTime64.Now]).AsReadOnly();
        var series2 = Series.Create([5L, 4L, 3L]).AsReadOnly();
        var series3 = Series.Create([186352.1111, 0.0000067, -6984135]).AsReadOnly();
        var series4 = Series.Create([(byte)1, (byte)2, (byte)3]).AsReadOnly();

        ReadOnlyDataFrame frame = [series1, series2, series3, series4];

        var json = JsonSerializer.Serialize(frame, NumericsJsonSharedOptions.Reflected);

        TestContext.Current.TestOutputHelper?.WriteLine(json);

        Assert.NotNull(json);

        var deserialized = JsonSerializer.Deserialize<ReadOnlyDataFrame>(json, NumericsJsonSharedOptions.Reflected);

        Assert.NotNull(deserialized);
        Assert.Equivalent(frame, deserialized);
    }

    [Fact]
    public void SerializeDeserializeSourceGeneratedInt32()
    {
        var series1 = Series.Create([1, 2, 3, 4, 5]).AsReadOnly();
        var series2 = Series.Create([5, 4, 3, 2, 1]).AsReadOnly();

        ReadOnlyDataFrame frame = [series1, series2];

        var json = JsonSerializer.Serialize(frame, NumericsJsonSharedOptions.SourceGenerated);

        TestContext.Current.TestOutputHelper?.WriteLine(json);

        Assert.NotNull(json);

        var deserialized = JsonSerializer.Deserialize<ReadOnlyDataFrame>(json, NumericsJsonSharedOptions.SourceGenerated);

        Assert.NotNull(deserialized);
        Assert.Equivalent(frame, deserialized);
    }

    [Fact]
    public void SerializeDeserializeSourceGeneratedFloat()
    {
        var series1 = Series.Create([.. Enumerable.Range(5000, 50).Select(i => i / 333f), float.MinValue, float.MaxValue]).AsReadOnly();
        var series2 = Series.Create([.. Enumerable.Range(-77777, 50).Select(i => i / 333f), float.MinValue, float.MaxValue]).AsReadOnly();

        ReadOnlyDataFrame frame = [series1, series2];

        var json = JsonSerializer.Serialize(frame, NumericsJsonSharedOptions.SourceGenerated);

        TestContext.Current.TestOutputHelper?.WriteLine(json);

        Assert.NotNull(json);

        var deserialized = JsonSerializer.Deserialize<ReadOnlyDataFrame>(json, NumericsJsonSharedOptions.SourceGenerated);

        Assert.NotNull(deserialized);
        Assert.Equivalent(frame, deserialized);
    }

    [Fact]
    public void SerializeDeserializeSourceGeneratedDouble()
    {
        var series1 = Series.Create([.. Enumerable.Range(500000, 50).Select(i => i / 333.3), double.MinValue, double.MaxValue]).AsReadOnly();
        var series2 = Series.Create([.. Enumerable.Range(-7777777, 50).Select(i => i / 333.3), double.MinValue, double.MaxValue]).AsReadOnly();

        ReadOnlyDataFrame frame = [series1, series2];

        var json = JsonSerializer.Serialize(frame, NumericsJsonSharedOptions.SourceGenerated);

        TestContext.Current.TestOutputHelper?.WriteLine(json);

        Assert.NotNull(json);

        var deserialized = JsonSerializer.Deserialize<ReadOnlyDataFrame>(json, NumericsJsonSharedOptions.SourceGenerated);

        Assert.NotNull(deserialized);
        Assert.Equivalent(frame, deserialized);
    }

    [Fact]
    public void SerializeDeserializeSourceGeneratedDateTime64Int64()
    {

        var series1 = Series.Create([DateTime64.Now, DateTime64.Now, DateTime64.Now]).AsReadOnly();
        var series2 = Series.Create([5L, 4L, 3L]).AsReadOnly();

        ReadOnlyDataFrame frame = [series1, series2];

        var json = JsonSerializer.Serialize(frame, NumericsJsonSharedOptions.SourceGenerated);

        TestContext.Current.TestOutputHelper?.WriteLine(json);

        Assert.NotNull(json);

        var deserialized = JsonSerializer.Deserialize<ReadOnlyDataFrame>(json, NumericsJsonSharedOptions.SourceGenerated);

        Assert.NotNull(deserialized);
        Assert.Equivalent(frame, deserialized);
    }

    [Fact]
    public void SerializeDeserializeSourceGeneratedDateMixed()
    {

        var series1 = Series.Create([DateTime64.Now, DateTime64.Now, DateTime64.Now]).AsReadOnly();
        var series2 = Series.Create([5L, 4L, 3L]).AsReadOnly();
        var series3 = Series.Create([186352.1111, 0.0000067, -6984135]).AsReadOnly();
        var series4 = Series.Create([(byte)1, (byte)2, (byte)3]).AsReadOnly();

        ReadOnlyDataFrame frame = [series1, series2, series3, series4];

        var json = JsonSerializer.Serialize(frame, NumericsJsonSharedOptions.SourceGenerated);

        TestContext.Current.TestOutputHelper?.WriteLine(json);

        Assert.NotNull(json);

        var deserialized = JsonSerializer.Deserialize<ReadOnlyDataFrame>(json, NumericsJsonSharedOptions.SourceGenerated);

        Assert.NotNull(deserialized);
        Assert.Equivalent(frame, deserialized);
    }

    [Fact]
    public void Constructor_WithNullColumnElement_ThrowsArgumentNullException()
    {
        _ = Assert.Throws<ArgumentNullException>(() => _ = new ReadOnlyDataFrame([null!]));
        _ = Assert.Throws<ArgumentNullException>(() => _ = new ReadOnlyDataFrame([Series.Create([1, 2]).AsReadOnly(), null!]));
    }
}
