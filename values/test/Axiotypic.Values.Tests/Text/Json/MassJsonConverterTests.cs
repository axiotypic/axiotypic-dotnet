// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Values.Units;

namespace Axiotypic.Values.Text.Json;

public class MassJsonConverterTests
{
    [Theory]
    [MemberData(nameof(MassData))]
    public void Deserialize(string data, double massInGrams)
    {
        var expected = Mass.FromGrams(massInGrams);
        var options = JsonSerializerOptions.Default;
        var result = JsonSerializer.Deserialize<Mass>(data, options);
        Assert.Equal(expected, result);
    }

    public static TheoryData<string, double> MassData => new()
    {
        { @"""48615.256 g""", 48615.256 },
        { @"""48615.256 kg""", 48615256 }
    };
}

