// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public partial class StatsTests
{
    [Fact]
    public void Quantiles_WithNaN_PropagatesNaN()
    {
        var quantiles = new double[3];
        Stats.Quantiles([1.0, double.NaN, 3.0, 4.0], quantiles);
        foreach (var q in quantiles)
        {
            Assert.True(double.IsNaN(q));
        }
    }

    [Fact]
    public void Quantiles_WithExtremeBounds_InterpolatesWithoutOverflow()
    {
        var quantiles = new double[1];
        Stats.Quantiles([-double.MaxValue, double.MaxValue], quantiles);
        Assert.Equal(0.0, quantiles[0]);

        var halfQuantiles = new Half[1];
        Stats.Quantiles([-Half.MaxValue, Half.MaxValue], halfQuantiles);
        Assert.Equal(Half.Zero, halfQuantiles[0]);
    }

    [Fact]
    public void Quantiles_KeepTheRemainderWhenTheWeightedValuesNearlyCancel()
    {
        // At p = 2⁻⁵³ the two terms are -(1 - p) and 1. The gap between the values rounds to 2⁵³.
        var large = Math.ScaleB(1, 53);
        var p = 1 / large;
        Assert.Equal(p, Stats.Quantile<double>([-1, large], p));
        Assert.Equal(-p, Stats.Quantile<double>([-large, 1], 1 - p));

        // The gap overflows. Only three quarters of the extra step above 2¹⁰²² remain.
        var unit = Math.ScaleB(1, 1022);
        Assert.Equal(Math.ScaleB(0.75, 970),
            Stats.Quantile<double>([-3 * unit, Math.BitIncrement(unit)], 0.75));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(sizeof(double))]
    public void Quantiles_CanOverwriteProbabilitiesAtAnOffset(int byteOffset)
    {
        double[] buffer = [0.0, 0.5, 1.0, 0.0];
        Span<double> destination;
        // SAFETY: both views stay inside the same array, and every bit pattern represents a double.
        unsafe
        {
            var bytes = MemoryMarshal.AsBytes(buffer.AsSpan());
            destination = MemoryMarshal.Cast<byte, double>(bytes[byteOffset..])[..3];
        }

        Stats.Quantiles<double>([4, 12], buffer.AsSpan(0, 3), destination);
        Assert.Equal([4.0, 8.0, 12.0], destination.ToArray());
    }

    [Fact]
    public void Quantiles_CanOverwriteProbabilitiesWithNarrowerResults()
    {
        double[] buffer = [0.0, 0.5, 1.0];
        Span<float> destination;
        // SAFETY: both views stay inside the array. Every bit pattern represents a float or a double.
        unsafe
        {
            destination = MemoryMarshal.Cast<double, float>(buffer.AsSpan(1))[..3];
        }

        Stats.Quantiles<int, float>([4, 12], buffer, destination);
        Assert.Equal([4.0f, 8.0f, 12.0f], destination.ToArray());
    }

    [Fact]
    public void Quantiles_WhenAnInteriorWeightRoundsToOne_PreservesALoneInfinity()
    {
        var cuts = new Half[15_000];
        Stats.Quantiles([Half.NegativeInfinity, Half.One], cuts, QuantileMethod.Weibull);

        // The 10,000th cut falls just below the upper endpoint.
        Assert.Equal(Half.NegativeInfinity, cuts[9_999]);
        Assert.Equal(Half.One, cuts[10_000]);

        Stats.Quantiles([Half.NegativeInfinity, Half.PositiveInfinity], cuts, QuantileMethod.Weibull);
        Assert.True(Half.IsNaN(cuts[9_999]));
    }

    [Fact]
    public void Quantiles_DoesNotMutateTheInput()
    {
        double[] values = [5.0, 1.0, 4.0, 2.0, 3.0];
        var quartiles = new double[3];

        Stats.Quantiles(values, quartiles);

        Assert.Equal([5.0, 1.0, 4.0, 2.0, 3.0], values);
        Assert.Equal([2.0, 3.0, 4.0], quartiles);
    }

    [Fact]
    public void Quantiles_DestinationLengthSetsTheNumberOfIntervals()
    {
        var median = new double[1];
        Stats.Quantiles([1.0, 2.0, 3.0, 4.0, 5.0], median);
        Assert.Equal([3.0], median);
    }

    [Fact]
    public void Quantiles_RejectsEmptyInputAndEmptyDestination()
    {
        _ = Assert.Throws<EmptySequenceException>(() => Stats.Quantiles<double>([], new double[3]));
        _ = Assert.Throws<ArgumentException>(() => Stats.Quantiles<double>([1.0], []));
    }
}
