// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public partial class SpanPrimitivesTests
{
    [Fact]
    public void Quantiles_WithNaN_PropagatesNaN()
    {
        var quantiles = new double[3];
        SpanPrimitives.Quantiles([1.0, double.NaN, 3.0, 4.0], quantiles);
        foreach (var q in quantiles)
        {
            Assert.True(double.IsNaN(q));
        }
    }

    [Fact]
    public void Quantiles_WithExtremeBounds_InterpolatesWithoutOverflow()
    {
        var quantiles = new double[1];
        SpanPrimitives.Quantiles([-double.MaxValue, double.MaxValue], quantiles);
        Assert.Equal(0.0, quantiles[0]);

        var halfQuantiles = new Half[1];
        SpanPrimitives.Quantiles([-Half.MaxValue, Half.MaxValue], halfQuantiles);
        Assert.Equal(Half.Zero, halfQuantiles[0]);
    }

    [Fact]
    public void Quantiles_WhenAnInteriorWeightRoundsToOne_PreservesALoneInfinity()
    {
        var cuts = new Half[15_000];
        SpanPrimitives.Quantiles([Half.NegativeInfinity, Half.One], cuts, QuantileMethod.Weibull);

        // The 10,000th cut falls just below the upper endpoint.
        Assert.Equal(Half.NegativeInfinity, cuts[9_999]);
        Assert.Equal(Half.One, cuts[10_000]);

        SpanPrimitives.Quantiles([Half.NegativeInfinity, Half.PositiveInfinity], cuts, QuantileMethod.Weibull);
        Assert.True(Half.IsNaN(cuts[9_999]));
    }

    [Fact]
    public void Quantiles_DoesNotMutateTheInput()
    {
        double[] values = [5.0, 1.0, 4.0, 2.0, 3.0];
        var quartiles = new double[3];

        SpanPrimitives.Quantiles(values, quartiles);

        Assert.Equal([5.0, 1.0, 4.0, 2.0, 3.0], values);
        Assert.Equal([2.0, 3.0, 4.0], quartiles);
    }

    [Fact]
    public void Quantiles_DestinationLengthSetsTheNumberOfIntervals()
    {
        var median = new double[1];
        SpanPrimitives.Quantiles([1.0, 2.0, 3.0, 4.0, 5.0], median);
        Assert.Equal([3.0], median);
    }

    [Fact]
    public void Quantiles_RejectsEmptyInputAndEmptyDestination()
    {
        _ = Assert.Throws<EmptySequenceException>(() => SpanPrimitives.Quantiles<double>([], new double[3]));
        _ = Assert.Throws<ArgumentException>(() => SpanPrimitives.Quantiles<double>([1.0], []));
    }
}
