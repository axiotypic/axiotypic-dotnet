// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public class SequenceFunctionContractTests
{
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
