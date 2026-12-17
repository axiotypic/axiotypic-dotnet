// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public partial class SpanPrimitivesTests
{
    // -------- Stats stubs: PopulationVariance / StdDev / PopulationStdDev --------

    [Fact]
    public void PopulationVariance_Span_Double()
    {
        ReadOnlySpan<double> x = [1, 2, 3, 4, 5];
        // mean = 3, sumSqDev = 10, popvar = 10/5 = 2
        Assert.Equal(2.0, SpanPrimitives.PopulationVariance(x));
    }

    [Fact]
    public void PopulationVariance_WithMean_UsesSuppliedMean()
    {
        ReadOnlySpan<double> x = [1, 2, 3, 4, 5];
        // Σ(xᵢ − 0)² / n = 55/5 = 11
        Assert.Equal(11.0, SpanPrimitives.PopulationVariance(x, mean: 0.0));
    }

    [Fact]
    public void StandardDeviation_Span_Double_MatchesSampleVariance()
    {
        ReadOnlySpan<double> x = [1, 2, 3, 4, 5];
        var stddev = SpanPrimitives.StandardDeviation(x);
        // sample variance = 2.5, stddev = sqrt(2.5)
        Assert.Equal(Math.Sqrt(2.5), stddev, 1e-10);
    }

    [Fact]
    public void PopulationStandardDeviation_Span_Double_MatchesPopulationVariance()
    {
        ReadOnlySpan<double> x = [1, 2, 3, 4, 5];
        var popstddev = SpanPrimitives.PopulationStandardDeviation(x);
        // population variance = 2, popstddev = sqrt(2)
        Assert.Equal(Math.Sqrt(2.0), popstddev, 1e-10);
    }

    // -------- Stats stubs: GeometricMean / HarmonicMean --------

    [Fact]
    public void GeometricMean_Span_Double()
    {
        // Geometric mean of [1, 2, 4, 8] = (1·2·4·8)^(1/4) = 64^0.25 = 2.828...
        ReadOnlySpan<double> x = [1, 2, 4, 8];
        Assert.Equal(Math.Pow(64.0, 0.25), SpanPrimitives.GeometricMean(x), 1e-10);
    }

    [Fact]
    public void HarmonicMean_Span_Double()
    {
        // Harmonic mean of [1, 2, 4] = 3 / (1/1 + 1/2 + 1/4) = 3 / 1.75 = 12/7
        ReadOnlySpan<double> x = [1, 2, 4];
        Assert.Equal(12.0 / 7.0, SpanPrimitives.HarmonicMean(x), 1e-10);
    }

    // -------- Stats stubs: Median / Mode --------

    [Fact]
    public void Median_Span_Odd_ReturnsMiddleValue()
    {
        ReadOnlySpan<int> x = [3, 1, 2];
        Assert.Equal(2, SpanPrimitives.Median(x));
    }

    [Fact]
    public void Median_Span_Even_MeanOfMiddleTwo()
    {
        ReadOnlySpan<int> x = [1, 2, 3, 4];
        Assert.Equal(2, SpanPrimitives.Median(x));
    }

    [Fact]
    public void Median_Span_Even_DoesNotMutateInput()
    {
        int[] arr = [5, 1, 3, 2, 4];
        ReadOnlySpan<int> x = arr;
        _ = SpanPrimitives.Median(x);
        Assert.Equal([5, 1, 3, 2, 4], arr);
    }

    [Fact]
    public void Median_Span_Even_Smaller()
    {
        ReadOnlySpan<int> x = [1, 2, 3, 4];
        Assert.Equal(2, SpanPrimitives.Median(x, MedianMethod.SmallerOfMiddleTwo));
    }

    [Fact]
    public void Median_Span_Even_Larger()
    {
        ReadOnlySpan<int> x = [1, 2, 3, 4];
        Assert.Equal(3, SpanPrimitives.Median(x, MedianMethod.LargerOfMiddleTwo));
    }

    [Fact]
    public void Mode_Span_ReturnsMostFrequent()
    {
        ReadOnlySpan<int> x = [1, 2, 2, 3, 3, 3, 4];
        Assert.Equal(3, SpanPrimitives.Mode(x));
    }

    [Fact]
    public void Mode_Span_TieReturnsFirstToReachPeak()
    {
        // 2 reaches frequency 2 before 1 does → 2 wins the tie.
        ReadOnlySpan<int> x = [1, 2, 2, 1];
        Assert.Equal(2, SpanPrimitives.Mode(x));
    }

    // -------- Stats stubs: Quantiles --------

    [Fact]
    public void Quantiles_Span_Double_Quartiles()
    {
        // Python: statistics.quantiles([1, 2, 3, 4, 5], n=4, method="exclusive")
        //   → [1.5, 3.0, 4.5]
        ReadOnlySpan<double> x = [1, 2, 3, 4, 5];
        var q = new double[3];
        SpanPrimitives.Quantiles(x, q, QuantileMethod.Weibull);
        Assert.Equal(3, q.Length);
        Assert.Equal(1.5, q[0], 1e-10);
        Assert.Equal(3.0, q[1], 1e-10);
        Assert.Equal(4.5, q[2], 1e-10);
    }
}
