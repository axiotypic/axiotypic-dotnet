// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Values.TestValues;

namespace Axiotypic.Values;

public class SerializableValueTests
{
    [Fact]
    public void Serialize_value()
    {
        var v1 = BinaryInt32Value.False;
        var json = JsonSerializer.Serialize(v1);
        var json2 = JsonSerializer.Serialize((int)v1);
        Assert.Equal(json, json2);
    }

    [Fact]
    public void Serialize_deserialize()
    {
        var v1 = BinaryInt32Value.False;
        var json = JsonSerializer.Serialize(v1);
        var v2 = JsonSerializer.Deserialize<BinaryInt32Value>(json);
        Assert.Equal(v1, v2);
    }

    [Fact]
    public void Serialize_deserialize_uint16_value()
    {
        var v1 = (UInt16Value)ushort.MaxValue;
        var json = JsonSerializer.Serialize(v1);
        var v2 = JsonSerializer.Deserialize<UInt16Value>(json);

        Assert.Equal("65535", json);
        Assert.Equal(v1, v2);
    }
}
