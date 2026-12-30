// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public sealed class MultipleComparisonsTests
{
    private static readonly JsonElement s_reference = ReferenceFile.Load("holm.json").GetProperty("cases");

    public static TheoryData<string> Cases => ReferenceFile.Names(s_reference);

    [Theory]
    [MemberData(nameof(Cases))]
    public void HolmMatchesR(string name)
    {
        var entry = ReferenceFile.Find(s_reference, name);
        var pValues = ReferenceFile.Doubles(entry.GetProperty("pValues"));
        var given = pValues.ToArray();
        var adjusted = MultipleComparisons.Holm(pValues);
        var expected = ReferenceFile.Doubles(entry.GetProperty("adjusted"));
        Assert.Equal(expected.Length, adjusted.Length);
        for (var i = 0; i < expected.Length; i++)
            Assert.Equal(expected[i], adjusted[i], 1e-12);
        Assert.Equal(given, pValues);
    }

    [Fact]
    public void HolmKeepsTheOrderOfTheInput()
    {
        var adjusted = MultipleComparisons.Holm([0.01, 0.04, 0.03]);
        Assert.Equal(3, adjusted.Length);
        Assert.Equal(0.03, adjusted[0], 1e-15);
        Assert.Equal(0.06, adjusted[1], 1e-15);
        Assert.Equal(0.06, adjusted[2], 1e-15);
    }

    [Fact]
    public void HolmGivesEqualPValuesEqualResultsAndStaysWithinOne()
    {
        var adjusted = MultipleComparisons.Holm([0.4, 0.004, 0.4, 0.004, 1, 0]);
        Assert.Equal(adjusted[0], adjusted[2]);
        Assert.Equal(adjusted[1], adjusted[3]);
        Assert.Equal(0.02, adjusted[1], 1e-15);
        Assert.Equal([1, 1, 0], [adjusted[0], adjusted[4], adjusted[5]]);
    }

    [Fact]
    public void HolmLeavesOnePValueUnchangedAndAcceptsNone()
    {
        Assert.Equal([0.04], MultipleComparisons.Holm([0.04]));
        Assert.Empty(MultipleComparisons.Holm([]));
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(-1e-300)]
    [InlineData(1.0000000000000002)]
    [InlineData(double.PositiveInfinity)]
    public void HolmRejectsAMissingOrImpossiblePValue(double value)
    {
        var error = Assert.Throws<ArgumentOutOfRangeException>(
            "pValues", () => MultipleComparisons.Holm([0.01, value, 0.03]));
        Assert.Contains("index 1", error.Message, StringComparison.Ordinal);
    }
}
