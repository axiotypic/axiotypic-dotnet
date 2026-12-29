// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.DataFrames.Serialization;

namespace Axiotypic.DataFrames;

public class DataPoint3DTests
{
    [Fact]
    public void Create()
    {
        var point = DataPoint.Create(1, 2, 3);
        Assert.Equal(1, point.X);
        Assert.Equal(2, point.Y);
        Assert.Equal(3, point.Z);
    }

    [Fact]
    public void SerializeDeserializeReflected()
    {
        var point = DataPoint.Create(1, 2, 3);

        var json = JsonSerializer.Serialize(point, DataFrameJsonSharedOptions.Reflected);

        Assert.NotNull(json);

        TestContext.Current.TestOutputHelper?.WriteLine(json);

        var deserialized = JsonSerializer.Deserialize<DataPoint3D<int>>(json, DataFrameJsonSharedOptions.Reflected);

        Assert.Equal(1, deserialized.X);
        Assert.Equal(2, deserialized.Y);
        Assert.Equal(3, deserialized.Z);
        Assert.Equal(point, deserialized);
    }

    [Fact]
    public void SerializeDeserializeSourceGenerated()
    {
        var point = DataPoint.Create(1, 2, 3);

        var json = JsonSerializer.Serialize(point, DataFrameJsonSharedOptions.SourceGenerated);

        Assert.NotNull(json);

        TestContext.Current.TestOutputHelper?.WriteLine(json);

        var deserialized = JsonSerializer.Deserialize<DataPoint3D<int>>(json, DataFrameJsonSharedOptions.SourceGenerated);

        Assert.Equal(1, deserialized.X);
        Assert.Equal(2, deserialized.Y);
        Assert.Equal(3, deserialized.Z);
        Assert.Equal(point, deserialized);
    }
}
