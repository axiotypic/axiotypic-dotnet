// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Numerics;

public class SequenceFunctionContractTests
{
    [Fact]
    public void Sequence_OfASeries_ReadsItsStorage()
    {
        var series = Series.Create(Enumerable.Range(0, 10_000).Select(i => (double)(i % 7)).ToArray());
        IEnumerable<double> values = series;
        _ = Sequence.Variance(values); // Compile it first.

        var before = AllocationCounter.Start();
        var variance = Sequence.Variance(values);
        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(series.Variance(), variance);
        Assert.Equal(series.Variance(), Sequence.Variance(values.Select(x => x)));
        Assert.True(allocated < 10_000, $"Allocated {allocated} bytes.");
    }

    [Fact]
    public void HarmonicMean_PreservesTheResidualWhenLargeReciprocalsCancel()
    {
        var x = double.ScaleB(1, -900);
        double[] values = [x, -x / 2, x, 1.0];

        Assert.Equal(4.0, SpanPrimitives.HarmonicMean<double>(values));
        Assert.Equal(4.0, Sequence.HarmonicMean(SingleUse(values)));
        Assert.Equal(4.0, Series.Create(values).HarmonicMean());
    }

    [Fact]
    public void HarmonicMean_PreservesTinyValuesAndLargeFiniteReciprocals()
    {
        double[] tiny = [double.Epsilon, double.Epsilon];
        double[] large = [double.MaxValue, double.MaxValue];
        double[] mixed = [1.0, double.Epsilon];
        Assert.Equal(double.Epsilon, SpanPrimitives.HarmonicMean<double>(tiny));
        Assert.Equal(double.Epsilon, Sequence.HarmonicMean(SingleUse(tiny)));
        Assert.Equal(2 * double.Epsilon, Sequence.HarmonicMean(SingleUse(mixed)));
        Assert.Equal(2 * double.Epsilon, Series.Create(mixed).HarmonicMean());
        Assert.Equal(double.MaxValue, SpanPrimitives.HarmonicMean<double>(large), 4e292);
        Assert.Equal(double.MaxValue, Sequence.HarmonicMean(SingleUse(large)), 4e292);
    }

    [Fact]
    public void GeometricMean_OfFiniteValuesStaysFiniteNearTheUpperLimit()
    {
        var large = Enumerable.Repeat(double.MaxValue, 100).ToArray();
        Assert.Equal(double.MaxValue, SpanPrimitives.GeometricMean<double>(large), 1e295);
        Assert.Equal(double.MaxValue, Sequence.GeometricMean(SingleUse(large)), 1e295);
    }

    [Fact]
    public void GeometricAndHarmonicMeansRoundOnlyTheResultInNarrowTypes()
    {
        var values = Enumerable.Repeat((Half)4, 70_000).ToArray();
        var series = Series.Create(values);

        Assert.Equal((Half)4, Sequence.GeometricMean(SingleUse(values)));
        Assert.Equal((Half)4, Sequence.HarmonicMean(SingleUse(values)));
        Assert.Equal((Half)4, series.GeometricMean());
        Assert.Equal((Half)4, series.HarmonicMean());

        var bfloats = Enumerable.Repeat((BFloat16)2, 1_000).ToArray();
        Assert.Equal((BFloat16)2, SpanPrimitives.GeometricMean<BFloat16>(bfloats));
        Assert.Equal((BFloat16)2, SpanPrimitives.HarmonicMean<BFloat16>(bfloats));
        Assert.Equal((BFloat16)2, Sequence.GeometricMean(SingleUse(bfloats)));
        Assert.Equal((BFloat16)2, Sequence.HarmonicMean(SingleUse(bfloats)));

        double[] wide = [1e-100, 1e100];
        Assert.Equal(1f, SpanPrimitives.GeometricMean<double, float>(wide));
        Assert.Equal(1f, Sequence.GeometricMean<double, float>(SingleUse(wide)));
        Assert.Equal(2f, SpanPrimitives.HarmonicMean<double, float>([1e100, 1.0]));
    }

    [Fact]
    public void GeometricMeanSupportsPromotedIntegerInputsAndOnePassSequences()
    {
        Assert.Equal(4.0, Sequence.GeometricMean<int, double>(SingleUse<int>([1, 4, 16])), 1e-12);
        Assert.Equal(4.0, Sequence.GeometricMean(SingleUse<double>([1, 4, 16])), 1e-12);
    }

    [Fact]
    public void GeometricMeanAvoidsMultiplicationOverflow()
    {
        var result = Sequence.GeometricMean(SingleUse<double>([1e200, 1e200]));
        Assert.InRange(result / 1e200, 1 - 1e-12, 1 + 1e-12);
    }

    [Fact]
    public void GeometricMeanUsesIeeeLogarithmDomain()
    {
        Assert.Equal(0.0, Sequence.GeometricMean<double>([0.0, 4.0]));
        Assert.True(double.IsNaN(Sequence.GeometricMean<double>([-1.0, 4.0])));
        Assert.True(double.IsNaN(Sequence.GeometricMean<double>([double.NaN, 4.0])));
        Assert.True(double.IsNaN(Sequence.GeometricMean<double>([0.0, double.PositiveInfinity])));
        Assert.Equal(double.PositiveInfinity, Sequence.GeometricMean<double>([4.0, double.PositiveInfinity]));
    }

    [Fact]
    public void HarmonicMeanSupportsPromotedIntegerInputsAndOnePassSequences()
    {
        Assert.Equal(1.6, Sequence.HarmonicMean<int, double>(SingleUse<int>([1, 4])), 1e-12);
        Assert.Equal(1.6, Sequence.HarmonicMean(SingleUse<double>([1.0, 4.0])), 1e-12);
        Assert.Equal(1.6m, Sequence.HarmonicMean<decimal>([1m, 4m]));
        Assert.Equal(1.6m, Sequence.HarmonicMean<int, decimal>([1, 4]));
    }

    [Fact]
    public void HarmonicMeanUsesResultTypeDivisionDomain()
    {
        Assert.Equal(0.0, Sequence.HarmonicMean<double>([0.0, 4.0]));
        Assert.Equal(0.0, Sequence.HarmonicMean<int, double>([0, 4]));
        Assert.Equal(double.PositiveInfinity, Sequence.HarmonicMean<double>([-1.0, 1.0]));
        Assert.Equal(double.PositiveInfinity, Sequence.HarmonicMean<double>([double.PositiveInfinity]));
        Assert.True(double.IsNaN(Sequence.HarmonicMean<double>([double.NaN, 1.0])));
        Assert.Throws<DivideByZeroException>(() => Sequence.HarmonicMean<decimal>([0m, 4m]));
        Assert.Throws<DivideByZeroException>(() => Sequence.HarmonicMean<int, decimal>([0, 4]));
        Assert.Throws<DivideByZeroException>(() => SpanPrimitives.HarmonicMean<decimal>([0m, 4m]));
    }

    [Fact]
    public void StandardDeviationsSupportPromotedInputsAndEnumerateOnlyOnce()
    {
        Assert.Equal(Math.Sqrt(2), Sequence.StandardDeviation<int, double>(SingleUse<int>([1, 3])), 1e-12);
        Assert.Equal(1.0, Sequence.PopulationStandardDeviation<int, double>(SingleUse<int>([1, 3])));
        Assert.Equal(Math.Sqrt(2), Sequence.StandardDeviation(SingleUse<double>([1.0, 3.0])), 1e-12);
        Assert.Equal(1.0, Sequence.PopulationStandardDeviation(SingleUse<double>([1.0, 3.0])));
    }

    [Fact]
    public void StandardDeviationsUseSpanFastPathAndPopulationDenominator()
    {
        double[] values = [2, 4, 4, 4, 5, 5, 7, 9];
        Assert.Equal(2.0, Sequence.PopulationStandardDeviation(values));
        Assert.Equal(Math.Sqrt(32.0 / 7), Sequence.StandardDeviation(values), 1e-12);
        Assert.Equal(0.0, Sequence.PopulationStandardDeviation<double>([42.0]));
        Assert.Equal(0.0, Sequence.PopulationStandardDeviation<int, double>([42]));
    }

    [Fact]
    public void StandardDeviationsPropagateNonfiniteValues()
    {
        Assert.True(double.IsNaN(Sequence.StandardDeviation<double>([double.NaN, 1.0])));
        Assert.True(double.IsNaN(Sequence.PopulationStandardDeviation<double>([double.PositiveInfinity])));
    }

    [Fact]
    public void MeansRejectEmptySequences()
    {
        Assert.Throws<EmptySequenceException>(() => Sequence.GeometricMean(Array.Empty<double>()));
        Assert.Throws<EmptySequenceException>(() => Sequence.GeometricMean<int, double>(Array.Empty<int>()));
        Assert.Throws<EmptySequenceException>(() => Sequence.HarmonicMean(Array.Empty<double>()));
        Assert.Throws<EmptySequenceException>(() => Sequence.HarmonicMean<int, double>(Array.Empty<int>()));
    }

    [Fact]
    public void StandardDeviationsEnforceSampleAndPopulationMinimumLengths()
    {
        Assert.Throws<NumericsArgumentException>(() => Sequence.StandardDeviation(Array.Empty<double>()));
        Assert.Throws<NumericsArgumentException>(() => Sequence.StandardDeviation<double>([1.0]));
        Assert.Throws<NumericsArgumentException>(() => Sequence.StandardDeviation<int, double>(Array.Empty<int>()));
        Assert.Throws<NumericsArgumentException>(() => Sequence.StandardDeviation<int, double>([1]));
        Assert.Throws<EmptySequenceException>(() => Sequence.PopulationStandardDeviation(Array.Empty<double>()));
        Assert.Throws<EmptySequenceException>(() => Sequence.PopulationStandardDeviation<int, double>(Array.Empty<int>()));
    }

    [Fact]
    public void AllSequenceFunctionsRejectNull()
    {
        Assert.Throws<ArgumentNullException>(() => Sequence.GeometricMean<double>(null!));
        Assert.Throws<ArgumentNullException>(() => Sequence.GeometricMean<int, double>(null!));
        Assert.Throws<ArgumentNullException>(() => Sequence.HarmonicMean<double>(null!));
        Assert.Throws<ArgumentNullException>(() => Sequence.HarmonicMean<int, double>(null!));
        Assert.Throws<ArgumentNullException>(() => Sequence.StandardDeviation<double>(null!));
        Assert.Throws<ArgumentNullException>(() => Sequence.StandardDeviation<int, double>(null!));
        Assert.Throws<ArgumentNullException>(() => Sequence.PopulationStandardDeviation<double>(null!));
        Assert.Throws<ArgumentNullException>(() => Sequence.PopulationStandardDeviation<int, double>(null!));
    }

    private static IEnumerable<T> SingleUse<T>(T[] values)
    {
        var enumerated = false;
        return Enumerate();

        IEnumerable<T> Enumerate()
        {
            Assert.False(enumerated);
            enumerated = true;
            foreach (var value in values)
            {
                yield return value;
            }
        }
    }
}
