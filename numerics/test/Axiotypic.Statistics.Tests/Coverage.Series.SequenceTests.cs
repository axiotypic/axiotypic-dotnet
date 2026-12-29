// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

/// <summary>
/// The <see cref="IEnumerable{T}"/> layer. Each function has a path for a source that exposes a
/// span (an array or a list) and a path that enumerates; both are tested against the same values.
/// </summary>
public sealed class SequenceLayerCoverageTests
{
    // A source with no span to take, so the enumerating path runs.
    private static IEnumerable<T> Lazy<T>(params T[] values)
    {
        foreach (var value in values)
        {
            yield return value;
        }
    }

    // -------- Max and Min --------

    [Fact]
    public void MaxAndMin_OfASpanSourceAndAnEnumeratedSource_Agree()
    {
        int[] values = [5, -2, 9, 0, 9, -7, 3];

        Assert.Equal(9, Sequence.Max(values));
        Assert.Equal(9, Sequence.Max(new List<int>(values)));
        Assert.Equal(9, Sequence.Max(Lazy(values)));
        Assert.Equal(-7, Sequence.Min(values));
        Assert.Equal(-7, Sequence.Min(new List<int>(values)));
        Assert.Equal(-7, Sequence.Min(Lazy(values)));
    }

    [Fact]
    public void MaxAndMin_OfAnEnumeratedSource_FindAnExtremeInAnyPosition()
    {
        Assert.Equal(9.5, Sequence.Max(Lazy(9.5, 1.0, 2.0)));
        Assert.Equal(9.5, Sequence.Max(Lazy(1.0, 9.5, 2.0)));
        Assert.Equal(9.5, Sequence.Max(Lazy(1.0, 2.0, 9.5)));
        Assert.Equal(-9.5, Sequence.Min(Lazy(-9.5, 1.0, 2.0)));
        Assert.Equal(-9.5, Sequence.Min(Lazy(1.0, -9.5, 2.0)));
        Assert.Equal(-9.5, Sequence.Min(Lazy(1.0, 2.0, -9.5)));
        Assert.Equal(4, Sequence.Max(Lazy(4)));
        Assert.Equal(4, Sequence.Min(Lazy(4)));
    }

    [Fact]
    public void MaxAndMin_PreserveTheSignOfZeroAcrossSourceTypes()
    {
        double[] negativeFirst = [-0.0, +0.0];
        double[] positiveFirst = [+0.0, -0.0];

        Assert.True(double.IsPositive(Sequence.Max(negativeFirst)));
        Assert.True(double.IsPositive(Sequence.Max(Lazy(negativeFirst))));
        Assert.True(double.IsNegative(Sequence.Min(positiveFirst)));
        Assert.True(double.IsNegative(Sequence.Min(Lazy(positiveFirst))));
    }

    [Fact]
    public void MaxAndMin_WithNaN_AreNaN()
    {
        double[] array = [1.0, double.NaN, 2.0];

        Assert.True(double.IsNaN(Sequence.Max(Lazy(double.NaN, 1.0, 2.0))));
        Assert.True(double.IsNaN(Sequence.Max(Lazy(1.0, double.NaN, 2.0))));
        Assert.True(double.IsNaN(Sequence.Max(Lazy(1.0, 2.0, double.NaN))));
        Assert.True(double.IsNaN(Sequence.Max(array)));
        Assert.True(double.IsNaN(Sequence.Min(Lazy(double.NaN, 1.0, 2.0))));
        Assert.True(double.IsNaN(Sequence.Min(Lazy(1.0, double.NaN, 2.0))));
        Assert.True(double.IsNaN(Sequence.Min(Lazy(1.0, 2.0, double.NaN))));
        Assert.True(double.IsNaN(Sequence.Min(array)));
    }

    [Fact]
    public void MaxAndMin_OfAnEmptyEnumeratedSource_Throw()
    {
        AssertThrows(() => Sequence.Max(Lazy<int>()));
        AssertThrows(() => Sequence.Min(Lazy<int>()));

        // A source that exposes a span takes a different path and must fail the same way.
        AssertThrows(() => Sequence.Max(Array.Empty<int>()));
        AssertThrows(() => Sequence.Min(Array.Empty<int>()));
        AssertThrows(() => Sequence.Max(new List<int>()));
        AssertThrows(() => Sequence.Min(new List<int>()));

        static void AssertThrows(Func<int> extreme)
        {
            var exception = Assert.Throws<InvalidOperationException>(() => _ = extreme());
            Assert.Equal("Sequence contains no elements.", exception.Message);
        }
    }

    [Fact]
    public void MaxAndMin_OfNull_Throw()
    {
        IEnumerable<int> none = null!;
        IEnumerable<double> noDoubles = null!;

        _ = Assert.Throws<ArgumentNullException>(() => Sequence.Max(none));
        _ = Assert.Throws<ArgumentNullException>(() => Sequence.Min(none));
        _ = Assert.Throws<ArgumentNullException>(() => noDoubles.MaxFloatingPoint());
        _ = Assert.Throws<ArgumentNullException>(() => noDoubles.MinFloatingPoint());
    }

    [Fact]
    public void MaxAndMinFloatingPoint_OfASpanSourceAndAnEnumeratedSource_Agree()
    {
        double[] values = [2.5, -0.5, 8.25, 8.0, -3.75];

        Assert.Equal(8.25, values.MaxFloatingPoint());
        Assert.Equal(8.25, new List<double>(values).MaxFloatingPoint());
        Assert.Equal(8.25, Lazy(values).MaxFloatingPoint());
        Assert.Equal(-3.75, values.MinFloatingPoint());
        Assert.Equal(-3.75, new List<double>(values).MinFloatingPoint());
        Assert.Equal(-3.75, Lazy(values).MinFloatingPoint());
        Assert.Equal(4.0f, Lazy(4.0f).MaxFloatingPoint());
        Assert.Equal(4.0f, Lazy(4.0f).MinFloatingPoint());
    }

    [Fact]
    public void MaxAndMinFloatingPoint_OfNothing_AreNaN()
    {
        Assert.True(double.IsNaN(Array.Empty<double>().MaxFloatingPoint()));
        Assert.True(double.IsNaN(Lazy<double>().MaxFloatingPoint()));
        Assert.True(double.IsNaN(Array.Empty<double>().MinFloatingPoint()));
        Assert.True(double.IsNaN(Lazy<double>().MinFloatingPoint()));
    }

    [Fact]
    public void MaxAndMinFloatingPoint_WithNaN_AreNaN()
    {
        double[] array = [1.0, double.NaN];

        Assert.True(double.IsNaN(Lazy(double.NaN, 1.0, 2.0).MaxFloatingPoint()));
        Assert.True(double.IsNaN(Lazy(1.0, double.NaN, 2.0).MaxFloatingPoint()));
        Assert.True(double.IsNaN(Lazy(1.0, 2.0, double.NaN).MaxFloatingPoint()));
        Assert.True(double.IsNaN(array.MaxFloatingPoint()));
        Assert.True(double.IsNaN(Lazy(double.NaN, 1.0, 2.0).MinFloatingPoint()));
        Assert.True(double.IsNaN(Lazy(1.0, double.NaN, 2.0).MinFloatingPoint()));
        Assert.True(double.IsNaN(Lazy(1.0, 2.0, double.NaN).MinFloatingPoint()));
        Assert.True(double.IsNaN(array.MinFloatingPoint()));
    }

    // -------- SumChecked --------

    [Fact]
    public void SumChecked_OfASpanSourceAndAnEnumeratedSource_Agree()
    {
        int[] values = [2, 200, 2000, 20000];

        Assert.Equal(22202, Sequence.SumChecked(values));
        Assert.Equal(22202, Sequence.SumChecked(Lazy(values)));
        Assert.Equal(22202L, Sequence.SumChecked<int, long>(values));
        Assert.Equal(22202L, Sequence.SumChecked<int, long>(Lazy(values)));
        Assert.Equal(22202.0, Sequence.SumChecked<int, double>(new List<int>(values)));
    }

    [Fact]
    public void SumChecked_ReportsTheNumberOfElements()
    {
        int[] values = [2, 200, 2000];

        Assert.Equal(2202, Sequence.SumChecked(values, out var arraySize));
        Assert.Equal(3, arraySize);
        Assert.Equal(2202, Sequence.SumChecked(Lazy(values), out var lazySize));
        Assert.Equal(3, lazySize);
        Assert.Equal(2202.0, Sequence.SumChecked<int, double>(Lazy(values), out var convertedSize));
        Assert.Equal(3, convertedSize);
        Assert.Equal(0, Sequence.SumChecked(Lazy<int>(), out var emptySize));
        Assert.Equal(0, emptySize);
    }

    [Fact]
    public void SumChecked_ThrowsOnOverflow()
    {
        short[] values = [2, 200, 4000, 30000];

        _ = Assert.Throws<OverflowException>(() => Sequence.SumChecked(values));
        _ = Assert.Throws<OverflowException>(() => Sequence.SumChecked(Lazy(values)));
        _ = Assert.Throws<OverflowException>(() => Sequence.SumChecked<short, byte>(Lazy(values)));
        Assert.Equal(34202, Sequence.SumChecked<short, int>(Lazy(values)));
    }

    [Theory]
    [InlineData(SummationCompensation.None)]
    [InlineData(SummationCompensation.Pairwise)]
    [InlineData(SummationCompensation.KahanBabushka)]
    [InlineData(SummationCompensation.KahanBabushkaNeumaier)]
    public void SumChecked_EveryCompensation_SumsExactlyRepresentableValues(SummationCompensation summation)
    {
        double[] values = [1.5, 2.5, 3.0, -0.5, 8.0];

        Assert.Equal(14.5, Sequence.SumChecked(values, summation));
        Assert.Equal(14.5, Sequence.SumChecked(Lazy(values), summation));
        Assert.Equal(14.5f, Sequence.SumChecked<double, float>(values, summation));
        Assert.Equal(14.5f, Sequence.SumChecked<double, float>(Lazy(values), summation));
    }

    [Theory]
    [InlineData(SummationCompensation.Pairwise)]
    [InlineData(SummationCompensation.KahanBabushka)]
    [InlineData(SummationCompensation.KahanBabushkaNeumaier)]
    public void SumChecked_Compensated_GivesTheSameResultForASpanSourceAndAnEnumeratedSource(
        SummationCompensation summation)
    {
        double[] values = [1.0, 1e-16, 1e-16, 1e-16];

        Assert.Equal(Math.BitIncrement(1.0), Sequence.SumChecked(values, summation));
        Assert.Equal(Math.BitIncrement(1.0), Sequence.SumChecked(Lazy(values), summation));
    }

    [Fact]
    public void SumChecked_OfAnEnumeratedSource_WithoutCompensation_AddsInOrder()
    {
        Assert.Equal(1.0, Sequence.SumChecked(Lazy(1.0, 1e-16, 1e-16, 1e-16), SummationCompensation.None));
        Assert.Equal(0.0, Sequence.SumChecked(Lazy(1e100, 1.0, -1e100), SummationCompensation.None));
        Assert.Equal(1.0, Sequence.SumChecked(Lazy(1e100, 1.0, -1e100), SummationCompensation.KahanBabushkaNeumaier));
    }

    [Fact]
    public void SumChecked_OfNull_Throws()
    {
        IEnumerable<int> none = null!;
        IEnumerable<double> noDoubles = null!;

        _ = Assert.Throws<ArgumentNullException>(() => Sequence.SumChecked(none));
        _ = Assert.Throws<ArgumentNullException>(() => Sequence.SumChecked<int, long>(none));
        _ = Assert.Throws<ArgumentNullException>(() => Sequence.SumChecked(noDoubles, SummationCompensation.Pairwise));
    }

    // -------- Mean --------

    [Fact]
    public void Mean_OfASpanSourceAndAnEnumeratedSource_Agree()
    {
        int[] values = [1, 2, 3, 4];

        Assert.Equal(2, Sequence.Mean(values));
        Assert.Equal(2, Sequence.Mean(Lazy(values)));
        Assert.Equal(2.5, Sequence.Mean<int, double>(values));
        Assert.Equal(2.5, Sequence.Mean<int, double>(Lazy(values)));
    }

    [Fact]
    public void Mean_OfNothing_Throws()
    {
        _ = Assert.Throws<EmptySequenceException>(() => Sequence.Mean(Array.Empty<int>()));
        _ = Assert.Throws<EmptySequenceException>(() => Sequence.Mean(Lazy<int>()));
        _ = Assert.Throws<EmptySequenceException>(() => Sequence.Mean<int, double>(Lazy<int>()));
    }

    // -------- Variance and standard deviation --------

    [Fact]
    public void Variance_OfASpanSourceAndAnEnumeratedSource_Agree()
    {
        double[] values = [1.0, 2.0, 3.0, 4.0, 5.0];

        Assert.Equal(2.5, Sequence.Variance(values));
        Assert.Equal(2.5, Sequence.Variance(Lazy(values)));
        Assert.Equal(13.75, Sequence.Variance(values, 0.0));
        Assert.Equal(13.75, Sequence.Variance(Lazy(values), 0.0));
        Assert.Equal(2.5f, Sequence.Variance<double, float>(values));
        Assert.Equal(2.5f, Sequence.Variance<double, float>(Lazy(values)));
        Assert.Equal(13.75f, Sequence.Variance<double, float>(Lazy(values), 0.0));
    }

    [Fact]
    public void PopulationVariance_OfASpanSourceAndAnEnumeratedSource_Agree()
    {
        double[] values = [1.0, 2.0, 3.0, 4.0, 5.0];

        Assert.Equal(2.0, Sequence.PopulationVariance(values));
        Assert.Equal(2.0, Sequence.PopulationVariance(Lazy(values)));
        Assert.Equal(11.0, Sequence.PopulationVariance(values, 0.0));
        Assert.Equal(11.0, Sequence.PopulationVariance(Lazy(values), 0.0));
        Assert.Equal(2.0f, Sequence.PopulationVariance<double, float>(values));
        Assert.Equal(2.0f, Sequence.PopulationVariance<double, float>(Lazy(values)));
        Assert.Equal(11.0f, Sequence.PopulationVariance<double, float>(Lazy(values), 0.0));
    }

    [Fact]
    public void StandardDeviations_OfASpanSourceAndAnEnumeratedSource_Agree()
    {
        int[] values = [2, 4, 4, 4, 5, 5, 7, 9];

        Assert.Equal(2.0, Sequence.PopulationStandardDeviation<int, double>(values), 1e-12);
        Assert.Equal(2.0, Sequence.PopulationStandardDeviation<int, double>(Lazy(values)), 1e-12);
        Assert.Equal(Math.Sqrt(32.0 / 7.0), Sequence.StandardDeviation<int, double>(values), 1e-12);
        Assert.Equal(Math.Sqrt(32.0 / 7.0), Sequence.StandardDeviation<int, double>(Lazy(values)), 1e-12);
        Assert.Equal(Math.Sqrt(2.5), Sequence.StandardDeviation(Lazy(1.0, 2.0, 3.0, 4.0, 5.0)), 1e-12);
        Assert.Equal(Math.Sqrt(2.0), Sequence.PopulationStandardDeviation(Lazy(1.0, 2.0, 3.0, 4.0, 5.0)), 1e-12);
    }

    [Fact]
    public void Variance_OfTooFewElements_Throws()
    {
        _ = Assert.Throws<NumericsArgumentException>(() => Sequence.Variance(Lazy(4.0)));
        _ = Assert.Throws<NumericsArgumentException>(() => Sequence.Variance<double, float>(Lazy<double>()));
        _ = Assert.Throws<NumericsArgumentException>(() => Sequence.StandardDeviation(Lazy(4.0)));
        _ = Assert.Throws<EmptySequenceException>(() => Sequence.PopulationVariance(Lazy<double>()));
        _ = Assert.Throws<EmptySequenceException>(() => Sequence.PopulationVariance<double, float>(Lazy<double>()));
        _ = Assert.Throws<EmptySequenceException>(() => Sequence.PopulationStandardDeviation(Lazy<double>()));
        Assert.Equal(0.0, Sequence.PopulationVariance(Lazy(4.0)));
    }

    [Fact]
    public void VarianceFunctions_OfNull_Throw()
    {
        IEnumerable<double> none = null!;

        _ = Assert.Throws<ArgumentNullException>(() => Sequence.Variance(none));
        _ = Assert.Throws<ArgumentNullException>(() => Sequence.Variance<double, float>(none));
        _ = Assert.Throws<ArgumentNullException>(() => Sequence.PopulationVariance(none));
        _ = Assert.Throws<ArgumentNullException>(() => Sequence.PopulationVariance<double, float>(none));
        _ = Assert.Throws<ArgumentNullException>(() => Sequence.StandardDeviation(none));
        _ = Assert.Throws<ArgumentNullException>(() => Sequence.PopulationStandardDeviation(none));
    }

    // -------- Geometric mean, harmonic mean and mode --------

    [Fact]
    public void GeometricAndHarmonicMean_OfAnEnumeratedSource()
    {
        int[] integers = [1, 2, 4];

        Assert.Equal(2.0 * Math.Sqrt(2.0), Sequence.GeometricMean(Lazy(1.0, 2.0, 4.0, 8.0)), 1e-12);
        Assert.Equal(9.0, Sequence.GeometricMean<int, double>(Lazy(3, 9, 27)), 1e-12);
        Assert.Equal(12.0 / 7.0, Sequence.HarmonicMean(Lazy(1.0, 2.0, 4.0)), 1e-12);
        Assert.Equal(12.0 / 7.0, Sequence.HarmonicMean<int, double>(integers), 1e-12);

        _ = Assert.Throws<EmptySequenceException>(() => Sequence.GeometricMean(Lazy<double>()));
        _ = Assert.Throws<EmptySequenceException>(() => Sequence.HarmonicMean(Lazy<double>()));
        _ = Assert.Throws<ArgumentNullException>(() => Sequence.GeometricMean<double>(null!));
        _ = Assert.Throws<ArgumentNullException>(() => Sequence.HarmonicMean<double>(null!));
    }

    [Fact]
    public void Mode_OfAnEnumeratedSource()
    {
        int[] array = [3, 3, 1];

        Assert.Equal(3, Sequence.Mode(Lazy(1, 2, 2, 3, 3, 3, 4)));
        Assert.Equal(2, Sequence.Mode(Lazy(1, 2, 2, 1)));
        Assert.Equal(3.0, Sequence.Mode<int, double>(array));

        _ = Assert.Throws<EmptySequenceException>(() => Sequence.Mode(Lazy<int>()));
        _ = Assert.Throws<ArgumentNullException>(() => Sequence.Mode<int>(null!));
    }
}
