// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values.TestValues;

namespace Axiotypic.Values;

public class BinaryInt32ValueTests
{
    [Fact]
    public void Values_with_equal_underlying_values_are_equal()
    {
        var v1 = BinaryInt32Value.False;
        var v2 = BinaryInt32Value.False;
        Assert.Equal(v1, v2);

        var v3 = BinaryInt32Value.True;
        var v4 = BinaryInt32Value.True;
        Assert.Equal(v3, v4);
    }

    [Fact]
    public void Values_with_nonnequal_underlying_values_are_not_equal()
    {
        var v1 = BinaryInt32Value.False;
        var v2 = BinaryInt32Value.True;
        Assert.NotEqual(v1, v2);

        var v3 = BinaryInt32Value.True;
        var v4 = BinaryInt32Value.False;
        Assert.NotEqual(v3, v4);
    }

    [Fact]
    public void JsonDeserialize_OutOfRangeNumericValue_ThrowsJsonException()
    {
        _ = Assert.Throws<System.Text.Json.JsonException>(() => System.Text.Json.JsonSerializer.Deserialize<BinaryInt32Value>("99"));
    }
}
