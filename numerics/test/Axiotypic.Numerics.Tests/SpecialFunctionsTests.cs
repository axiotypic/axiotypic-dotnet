// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;

namespace Axiotypic.Numerics;

/// <summary>The public log gamma and digamma functions against mpmath, their recurrences and their limits.</summary>
public sealed class SpecialFunctionsTests
{
    // Eight roundings. Log gamma needs the most just above 3, where z ln(z) multiplies the error of the logarithm by
    // about four. The reference has 60 digits, so its own error is only the last rounding.
    private const double Tolerance = 8.0 / (1L << 52);

    private static readonly JsonElement s_reference = ReferenceFile.Load("special_functions.json");

    public static TheoryData<double, double, double> Values =>
    [
        .. s_reference.GetProperty("values").EnumerateArray().Select(e => new TheoryDataRow<double, double, double>(
            e.GetProperty("z").GetDouble(),
            e.GetProperty("logGamma").GetDouble(),
            e.TryGetProperty("digamma", out var digamma) ? digamma.GetDouble() : double.NegativeInfinity)),
    ];

    [Theory]
    [MemberData(nameof(Values))]
    public void TheValuesMatchTheReference(double z, double logGamma, double digamma)
    {
        // The tolerance for log gamma is relative even next to its zeros at 1 and 2.
        Assert.Equal(logGamma, SpecialFunctions.LogGamma(z), Tolerance * Math.Abs(logGamma));

        // Digamma is relative only away from its zero near 1.46.
        if (double.IsInfinity(digamma))
        {
            Assert.Equal(digamma, SpecialFunctions.Digamma(z));
            return;
        }

        Assert.Equal(digamma, SpecialFunctions.Digamma(z), Tolerance * Math.Max(1, Math.Abs(digamma)));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void TheZerosOfLogGammaAreExactAndPositive(double z)
    {
        Assert.Equal(0L, BitConverter.DoubleToInt64Bits(SpecialFunctions.LogGamma(z)));
    }

    [Fact]
    public void LogGammaChangesSignAtItsZeros()
    {
        Assert.True(SpecialFunctions.LogGamma(Math.BitDecrement(1)) > 0);
        Assert.True(SpecialFunctions.LogGamma(Math.BitIncrement(1)) < 0);
        Assert.True(SpecialFunctions.LogGamma(Math.BitDecrement(2)) < 0);
        Assert.True(SpecialFunctions.LogGamma(Math.BitIncrement(2)) > 0);
    }

    [Fact]
    public void TheRecurrencesHoldOverTheWholeRange()
    {
        // Four arguments for each power of ten, from the subnormal numbers up.
        for (var step = -4 * 323; step <= 4 * 305; step++)
        {
            var z = Math.Pow(10, step / 4.0);
            var next = z + 1;

            // Rounding z + 1 moves the argument. Allow for that as well as for the largest term of each side.
            var moved = Math.BitIncrement(next) - next;
            var logZ = Math.Log(z);
            var logGamma = SpecialFunctions.LogGamma(z);
            var digamma = SpecialFunctions.Digamma(next);
            var size = Math.Max(1, Math.Max(Math.Abs(logGamma), Math.Abs(logZ)));
            Assert.Equal(
                logGamma + logZ, SpecialFunctions.LogGamma(next), (2 * Tolerance * size) + (moved * Math.Abs(digamma)));

            // Subtract 1/z from digamma only where it is finite.
            if (z > 1e-300)
            {
                var largest = Math.Max(1, Math.Max(1 / z, Math.Abs(digamma)));
                Assert.Equal(
                    SpecialFunctions.Digamma(z) + (1 / z), digamma, (2 * Tolerance * largest) + (moved / z));
            }
        }
    }

    [Theory]
    [InlineData(0.0)]
    [InlineData(-double.Epsilon)]
    [InlineData(-0.5)]
    [InlineData(-1.0)]
    [InlineData(double.MinValue)]
    [InlineData(double.NegativeInfinity)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NaN)]
    public void OtherArgumentsGiveNaN(double z)
    {
        Assert.True(double.IsNaN(SpecialFunctions.LogGamma(z)));
        Assert.True(double.IsNaN(SpecialFunctions.Digamma(z)));
    }

    // The analyzers treat this as a duplicate of zero in the theory above.
    [Fact]
    public void NegativeZeroGivesNaN()
    {
        Assert.True(double.IsNaN(SpecialFunctions.LogGamma(double.NegativeZero)));
        Assert.True(double.IsNaN(SpecialFunctions.Digamma(double.NegativeZero)));
    }

    [Fact]
    public void TheEndsOfTheRangeOverflow()
    {
        Assert.Equal(double.PositiveInfinity, SpecialFunctions.LogGamma(double.MaxValue));
        Assert.Equal(Math.Log(double.MaxValue), SpecialFunctions.Digamma(double.MaxValue), 1e-12);
        Assert.Equal(double.NegativeInfinity, SpecialFunctions.Digamma(double.Epsilon));
    }

    [Fact]
    public void TheCallsDoNotAllocate()
    {
        double[] arguments = [0.1, 0.5, 1, 1.7, 2, 3, 8, 12, 1e6];
        var sum = arguments.Sum(z => SpecialFunctions.LogGamma(z) + SpecialFunctions.Digamma(z));
        var before = AllocationCounter.Start();
        foreach (var z in arguments)
        {
            sum += SpecialFunctions.LogGamma(z) + SpecialFunctions.Digamma(z);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.True(double.IsFinite(sum));
    }
}
