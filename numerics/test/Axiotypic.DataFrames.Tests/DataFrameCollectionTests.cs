// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.DataFrames.Serialization;

namespace Axiotypic.DataFrames;

public class DataFrameCollectionTests
{
    [Theory]
    [MemberData(nameof(JsonOptions))]
    public void DataFrameCollection_serializes_and_deserializes_name_and_frames(JsonSerializerOptions options)
    {
        var dataSet = CreateDataFrameCollection();

        var json = JsonSerializer.Serialize(dataSet, options);
        var deserialized = JsonSerializer.Deserialize<DataFrameCollection>(json, options);

        Assert.NotNull(deserialized);
        Assert.Equal("dataset", deserialized.Name);
        Assert.Equal(2, deserialized.Count);
        AssertDataFrame(deserialized[0], "frame-1", [1, 2, 3]);
        AssertDataFrame(deserialized[1], "frame-2", [4, 5, 6]);
    }

    [Theory]
    [MemberData(nameof(JsonOptions))]
    public void ReadOnlyDataFrameCollection_serializes_and_deserializes_name_and_frames(JsonSerializerOptions options)
    {
        var dataSet = CreateDataFrameCollection().AsReadOnly();

        var json = JsonSerializer.Serialize(dataSet, options);
        var deserialized = JsonSerializer.Deserialize<ReadOnlyDataFrameCollection>(json, options);

        Assert.NotNull(deserialized);
        Assert.Equal("dataset", deserialized.Name);
        Assert.Equal(2, deserialized.Count);
        AssertReadOnlyDataFrame(deserialized[0], "frame-1", [1, 2, 3]);
        AssertReadOnlyDataFrame(deserialized[1], "frame-2", [4, 5, 6]);
    }

    [Fact]
    public void AsReadOnly_preserves_name_and_frame_order()
    {
        var dataSet = CreateDataFrameCollection();

        var readOnly = dataSet.AsReadOnly();

        Assert.Equal("dataset", readOnly.Name);
        Assert.Equal(2, readOnly.Count);
        Assert.Equal("frame-1", readOnly[0].Name);
        Assert.Equal("frame-2", readOnly[1].Name);
    }

    [Fact]
    public void List_members_delegate_to_underlying_frame_collection()
    {
        var frame1 = CreateFrame("frame-1", [1, 2, 3]);
        var frame2 = CreateFrame("frame-2", [4, 5, 6]);
        var dataSet = new DataFrameCollection("dataset");

        dataSet.Add(frame1);
        dataSet.Insert(1, frame2);

        Assert.Equal(2, dataSet.Count);
        Assert.Same(frame1, dataSet[0]);
        Assert.Same(frame2, dataSet[1]);
        Assert.Contains(frame2, dataSet);
        Assert.Equal(1, dataSet.IndexOf(frame2));

        var copy = new DataFrame[2];
        dataSet.CopyTo(copy, 0);
        Assert.Same(frame1, copy[0]);
        Assert.Same(frame2, copy[1]);

        Assert.True(dataSet.Remove(frame1));
        _ = Assert.Single(dataSet);

        dataSet.Clear();
        Assert.Empty(dataSet);
    }

    [Theory]
    [InlineData("{\"name\":\"a\",\"name\":\"b\",\"frames\":[]}")]
    [InlineData("{\"frames\":[],\"frames\":[]}")]
    public void Deserialize_WithDuplicateProperties_ThrowsJsonException(string json)
    {
        _ = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<DataFrameCollection>(json, DataFrameJsonSharedOptions.Reflected));
    }

    public static TheoryData<JsonSerializerOptions> JsonOptions => new()
    {
        DataFrameJsonSharedOptions.Reflected,
        DataFrameJsonSharedOptions.SourceGenerated,
    };

    private static DataFrameCollection CreateDataFrameCollection()
    {
        var dataSet = new DataFrameCollection("dataset")
        {
            CreateFrame("frame-1", [1, 2, 3]),
            CreateFrame("frame-2", [4, 5, 6]),
        };

        return dataSet;
    }

    private static DataFrame CreateFrame(string name, int[] values)
    {
        return new DataFrame(name)
        {
            Series.Create(values, "values"),
        };
    }

    private static void AssertDataFrame(DataFrame frame, string name, int[] expectedValues)
    {
        Assert.Equal(name, frame.Name);
        var series = Assert.IsType<Series<int>>(frame["values"]);
        Assert.True(series.AsSpan().SequenceEqual(expectedValues));
    }

    private static void AssertReadOnlyDataFrame(ReadOnlyDataFrame frame, string name, int[] expectedValues)
    {
        Assert.Equal(name, frame.Name);
        var series = Assert.IsType<ReadOnlySeries<int>>(frame["values"]);
        Assert.True(series.AsReadOnlySpan().SequenceEqual(expectedValues));
    }
}
