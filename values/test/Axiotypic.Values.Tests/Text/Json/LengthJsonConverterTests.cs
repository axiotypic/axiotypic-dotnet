// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Values.Units;

namespace Axiotypic.Values.Text.Json;

public class LengthJsonConverterTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public void JsonRoundtrip_PreservesLengthIncludingZero(double metres)
    {
        var length = Length.FromMetres(metres);

        var restored = JsonSerializer.Deserialize<Length>(JsonSerializer.Serialize(length));

        Assert.Equal(length, restored);
    }

    [Theory]
    [MemberData(nameof(LengthData))]
    public void Deserialize(string data, double lengthInCm)
    {
        var expected = Length.FromCentimetres(lengthInCm);
        var options = JsonSerializerOptions.Default;
        var result = JsonSerializer.Deserialize<Length>(data, options);
        Assert.Equal(expected, result);
    }

    public static TheoryData<string, double> LengthData => new()
    {
        { @"""48615.256 cm""", 48615.256 },
        { @"""48615.256 m""", 4861525.6 }
    };
}

