// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.DataFrames.Serialization;

namespace Axiotypic.DataFrames;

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

    [Theory]
    [MemberData(nameof(DataFrameTests.ColumnsWithOptions), MemberType = typeof(DataFrameTests))]
    public void SerializeDeserialize(string columns, string optionsName)
    {
        var options = CoverageJson.Options(optionsName);
        ReadOnlyDataFrame frame = [.. DataFrameTests.CreateColumns(columns).Select(column => column.AsReadOnly())];

        var json = JsonSerializer.Serialize(frame, options);

        TestContext.Current.TestOutputHelper?.WriteLine(json);

        RoundTrip.AssertFrame(frame, JsonSerializer.Deserialize<ReadOnlyDataFrame>(json, options));
    }

    [Fact]
    public void Constructor_WithNullColumnElement_ThrowsArgumentNullException()
    {
        _ = Assert.Throws<ArgumentNullException>(() => _ = new ReadOnlyDataFrame([null!]));
        _ = Assert.Throws<ArgumentNullException>(() => _ = new ReadOnlyDataFrame([Series.Create([1, 2]).AsReadOnly(), null!]));
    }
}
