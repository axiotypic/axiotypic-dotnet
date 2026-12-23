// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public partial class SpanPrimitivesTests
{
    [Fact]
    public void Variance_Span_Double()
    {
        ReadOnlySpan<double> sequence = [1, 2, 3, 4, 5];
        var variance = SpanPrimitives.Variance(sequence);
        Assert.Equal(2.5, variance);
    }

    [Fact]
    public void Variance_OfFewerThanTwoValues_SaysHowManyItNeeds()
    {
        var variance = Assert.Throws<NumericsArgumentException>(() => SpanPrimitives.Variance<double>([1]));
        var deviation = Assert.Throws<NumericsArgumentException>(() => SpanPrimitives.StandardDeviation<double>([1]));

        Assert.Equal("A sample variance needs at least two values.", variance.Message);
        Assert.Equal("A sample standard deviation needs at least two values.", deviation.Message);
    }

    [Fact]
    public void Variance_Span_Double_2()
    {
        ReadOnlySpan<double> sequence = [10, 12, 23, 23, 16, 23, 21, 16];
        var variance = SpanPrimitives.Variance(sequence);
        Assert.Equal(27.428571428571, variance, 0.000000000001);
    }

    [Fact]
    public void Variance_Span_Double_WithCorrectMean_MatchesComputedMean()
    {
        ReadOnlySpan<double> sequence = [1, 2, 3, 4, 5];
        var variance = SpanPrimitives.Variance(sequence, mean: 3.0);
        Assert.Equal(2.5, variance);
    }

    [Fact]
    public void Variance_Span_Double_WithShiftedMean_IsUsed()
    {
        ReadOnlySpan<double> sequence = [1, 2, 3, 4, 5];
        var variance = SpanPrimitives.Variance(sequence, mean: 0.0);
        // Σ(xᵢ − 0)² / (n − 1) = (1 + 4 + 9 + 16 + 25) / 4 = 13.75
        Assert.Equal(13.75, variance);
    }

    [Fact]
    public void Variance_Span_IntToDouble()
    {
        ReadOnlySpan<int> sequence = [1, 2, 3, 4, 5];
        var variance = SpanPrimitives.Variance<int, double>(sequence);
        Assert.Equal(2.5, variance);
    }

    [Fact]
    public void Variance_RejectsOverflowInTheMeanDeviationOrSumOfSquares()
    {
        _ = Assert.Throws<OverflowException>(() => SpanPrimitives.Variance<int>([int.MaxValue, 1]));
        _ = Assert.Throws<OverflowException>(() => SpanPrimitives.Variance<int>([int.MinValue, 1], int.MaxValue));
        _ = Assert.Throws<OverflowException>(() => SpanPrimitives.PopulationVariance<int>([-40_000, 40_000]));
        _ = Assert.Throws<OverflowException>(() => Sequence.Variance([50_000, 0], 0));
        Assert.Equal(1_600_000_000L, SpanPrimitives.PopulationVariance<int, long>([-40_000, 40_000]));
    }

    [Fact]
    public void Variance_WithUnsignedResults_CanSquareDeviationsBelowTheMean()
    {
        Assert.Equal(8u, SpanPrimitives.Variance<uint>([0, 4]));
        Assert.Equal((byte)4, SpanPrimitives.PopulationVariance<byte>([0, 4], 2));
        Assert.Equal((NaInt<uint>)8u, SpanPrimitives.Variance<NaInt<uint>>([0u, 4u]));
    }
}
