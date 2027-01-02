// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics;

public sealed class ComplexVarianceTests
{
    // The mean is 3 + 3i. The differences are -2 - 2i, -i and 2 + 3i. Their squared magnitudes are 8, 1 and 13, and
    // their squares are 8i, -1 and -5 + 12i.
    private static readonly Complex[] s_values = [new(1, 1), new(3, 2), new(5, 6)];

    [Fact]
    public void OppositeImaginaryValuesSeparateTheTwoStatistics()
    {
        Complex[] values = [Complex.ImaginaryOne, -Complex.ImaginaryOne];

        Assert.Equal(2.0, values.ComplexVariance());
        Assert.Equal(1.0, values.PopulationComplexVariance());
        Assert.Equal(new Complex(-2, 0), values.PseudoVariance());
        Assert.Equal(new Complex(-1, 0), values.PopulationPseudoVariance());

        // The generic calls keep their meaning.
        Assert.Equal(new Complex(-2, 0), values.Variance());
        Assert.Equal(new Complex(-1, 0), values.PopulationVariance());
        Assert.Equal(new Complex(-2, 0), values.Variance<Complex, Complex>());
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1e15, -1e15)]
    [InlineData(-4e15, 7)]
    public void AddingAConstantChangesNeitherStatistic(double real, double imaginary)
    {
        // Every sum is exact, so the statistics are too.
        var values = Array.ConvertAll(s_values, value => value + new Complex(real, imaginary));

        Assert.Equal(11.0, values.ComplexVariance());
        AssertClose(22.0 / 3.0, values.PopulationComplexVariance());
        Assert.Equal(-3.0, values.PseudoVariance().Real, 1e-14);
        Assert.Equal(10.0, values.PseudoVariance().Imaginary, 1e-14);
        Assert.Equal(-2.0, values.PopulationPseudoVariance().Real, 1e-14);
        Assert.Equal(20.0 / 3.0, values.PopulationPseudoVariance().Imaginary, 1e-14);
    }

    [Fact]
    public void FractionsMatchExactArithmeticAndNumPy()
    {
        // Python fractions give these values. np.var of NumPy 2.6.0 agrees, with ddof=1 and ddof=0.
        Complex[] values = [new(1.5, 2), new(-0.25, 1), new(3, -4.5), new(0.75, 0.125), new(-2, -1)];

        AssertClose(9.803125, values.ComplexVariance());
        AssertClose(7.8425, values.PopulationComplexVariance());
        AssertClose(-2.765625, values.PseudoVariance().Real);
        AssertClose(-3.615625, values.PseudoVariance().Imaginary);
        AssertClose(-2.2125, values.PopulationPseudoVariance().Real);
        AssertClose(-2.8925, values.PopulationPseudoVariance().Imaginary);
    }

    [Fact]
    public void ASuppliedMeanIsTheCenter()
    {
        // About zero the squared magnitudes are 2, 13 and 61, and the squares are 2i, 5 + 12i and -11 + 60i.
        Assert.Equal(38.0, s_values.ComplexVariance(Complex.Zero));
        AssertClose(76.0 / 3.0, s_values.PopulationComplexVariance(mean: Complex.Zero));
        Assert.Equal(new Complex(-3, 37), s_values.PseudoVariance(Complex.Zero));
        AssertClose(-2.0, s_values.PopulationPseudoVariance(mean: Complex.Zero).Real);
        AssertClose(74.0 / 3.0, s_values.PopulationPseudoVariance(mean: Complex.Zero).Imaginary);

        Assert.Equal(11.0, s_values.ComplexVariance(new Complex(3, 3)));
        Assert.Equal(new Complex(-3, 10), s_values.PseudoVariance(new Complex(3, 3)));
        Assert.Equal(0.0, Stats.PopulationComplexVariance([s_values[0]], s_values[0]));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AResultThatFitsSurvivesALargerSum(bool supplyMean)
    {
        Complex? mean = supplyMean ? Complex.Zero : null;
        var size = Math.ScaleB(1.0, 511);
        Complex[] values = [size, -size, size, -size];
        var rotated = Array.ConvertAll(values, value => value * Complex.ImaginaryOne);

        // The sum of the four squares is two to the power of 1024, which is too large for a double.
        var expected = Math.ScaleB(1.0, 1022);
        Assert.Equal(expected, values.PopulationComplexVariance(mean));
        Assert.Equal(expected, rotated.PopulationComplexVariance(mean));
        Assert.Equal(new Complex(expected, 0), values.PopulationPseudoVariance(mean));
        Assert.Equal(new Complex(-expected, 0), rotated.PopulationPseudoVariance(mean));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APartThatIsTooLargeDoesNotSpoilTheOther(bool supplyMean)
    {
        Complex? mean = supplyMean ? Complex.Zero : null;
        Complex diagonal = new(1e200, 1e200);
        Complex[] equal = [diagonal, -diagonal];
        Assert.Equal(double.PositiveInfinity, equal.ComplexVariance(mean));
        Assert.Equal(new Complex(0, double.PositiveInfinity), equal.PseudoVariance(mean));

        // The square of the real part is too large and that of the imaginary part rounds to zero. Their product is one.
        Complex uneven = new(Math.ScaleB(1.0, 600), Math.ScaleB(1.0, -600));
        Complex[] different = [uneven, -uneven];
        Assert.Equal(double.PositiveInfinity, different.PopulationComplexVariance(mean));
        Assert.Equal(new Complex(double.PositiveInfinity, 2), different.PopulationPseudoVariance(mean));
    }

    [Fact]
    public void SquaresThatCancelExactlyGiveZeroRatherThanInfinity()
    {
        // 9 + 16 - 25 is zero. Each square rounds, and the rounding errors times two to the power of 1200 overflow.
        var u = Math.ScaleB(1 + Math.ScaleB(1.0, -26), 600);
        Complex[] values = [new(3 * u, 0), new(4 * u, 0), new(0, 5 * u)];
        Assert.Equal(Complex.Zero, values.PseudoVariance(Complex.Zero));
        Assert.Equal(Complex.Zero, values.PopulationPseudoVariance(Complex.Zero));

        // The opposite values bring the mean to zero.
        Complex[] balanced = [.. values, .. values.Select(value => -value)];
        Assert.Equal(Complex.Zero, balanced.PseudoVariance());
        Assert.Equal(Complex.Zero, balanced.PopulationPseudoVariance());
    }

    [Fact]
    public void ASmallProductSurvivesTheScaleOfLargerValues()
    {
        // The first two products are zero. The third is one, but two to the power of -1200 once both parts are scaled.
        var large = Math.ScaleB(1.0, 600);
        Complex[] values = [new(large, 0), new(0, large), new(1, 1)];
        Assert.Equal(new Complex(0, 1), values.PseudoVariance(Complex.Zero));
        Assert.Equal(new Complex(0, 2.0 / 3.0), values.PopulationPseudoVariance(Complex.Zero));

        // The opposite values bring the mean to zero, so the products add up to two.
        Complex[] balanced = [.. values, .. values.Select(value => -value)];
        Assert.Equal(new Complex(0, 0.8), balanced.PseudoVariance());
        Assert.Equal(new Complex(0, 2.0 / 3.0), balanced.PopulationPseudoVariance());
    }

    [Fact]
    public void AlmostEqualSquaresKeepTheirDifference()
    {
        // About zero the squares add up to (1 + 2⁻⁴⁰)² - 1, which is 2⁻³⁹ + 2⁻⁸⁰ and fits in a double.
        Complex[] values = [1 + Math.ScaleB(1.0, -40), Complex.ImaginaryOne];
        var expected = Math.ScaleB(1.0, -39) + Math.ScaleB(1.0, -80);
        Assert.Equal(new Complex(expected, 0), values.PseudoVariance(Complex.Zero));
        Assert.Equal(new Complex(expected / 2, 0), values.PopulationPseudoVariance(Complex.Zero));
    }

    [Fact]
    public void ASingleValueHasSpreadAboutAnotherCenter()
    {
        Assert.Equal(Complex.One, Stats.PopulationPseudoVariance([Complex.One], Complex.Zero));
        Assert.Equal(1.0, Stats.PopulationComplexVariance([Complex.One], Complex.Zero));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AConstantPartDoesNotHideASmallSpread(bool supplyMean)
    {
        Complex? mean = supplyMean ? new Complex(0, 5) : null;
        var size = Math.ScaleB(1.0, -520);
        Complex[] values = [new(size, 5), new(-size, 5)];
        var expected = Math.ScaleB(1.0, -1040);

        Assert.Equal(expected, values.PopulationComplexVariance(mean));
        Assert.Equal(new Complex(expected, 0), values.PopulationPseudoVariance(mean));
    }

    [Fact]
    public void ADistanceThatOverflowsGivesInfinityRatherThanNaN()
    {
        Complex[] values = [double.MaxValue, -double.MaxValue];
        Assert.Equal(double.PositiveInfinity, values.ComplexVariance());
        Assert.Equal(double.PositiveInfinity, values.ComplexVariance(double.MaxValue));
        Assert.Equal(new Complex(double.PositiveInfinity, 0), values.PseudoVariance(double.MaxValue));

        Complex[] equal = [new(double.MaxValue, double.MinValue), new(double.MaxValue, double.MinValue)];
        Assert.Equal(0.0, equal.ComplexVariance());
        Assert.Equal(Complex.Zero, equal.PseudoVariance());
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void ANonfinitePartGivesNaN(double part)
    {
        foreach (var bad in new Complex[] { new(part, 1), new(1, part) })
        {
            AssertNaN([1, bad, 2], null);
            AssertNaN([1, bad, 2], Complex.One);
            AssertNaN([1, 2], bad);
            Assert.True(double.IsNaN(Stats.PopulationComplexVariance([bad])));
        }
    }

    [Fact]
    public void ShortSamplesFollowTheRulesForRealOnes()
    {
        Complex[] one = [new(3, -4)];
        Assert.Equal(0.0, one.PopulationComplexVariance());
        Assert.Equal(Complex.Zero, one.PopulationPseudoVariance());
        _ = Assert.Throws<NumericsArgumentException>(() => one.ComplexVariance());
        _ = Assert.Throws<NumericsArgumentException>(() => one.PseudoVariance());
        _ = Assert.Throws<NumericsArgumentException>(() => Stats.ComplexVariance([]));
        _ = Assert.Throws<NumericsArgumentException>(() => Stats.PseudoVariance([]));
        _ = Assert.Throws<EmptySequenceException>(() => Stats.PopulationComplexVariance([]));
        _ = Assert.Throws<EmptySequenceException>(() => Stats.PopulationPseudoVariance([]));
    }

    [Fact]
    public void StridedTensorsIgnoreTheValuesBetween()
    {
        Complex[] padded = [s_values[0], Complex.NaN, s_values[1], Complex.NaN, s_values[2]];
        var view = padded.AsReadOnlyTensorSpan([3], [2]);

        Assert.Equal(11.0, view.ComplexVariance());
        Assert.Equal(38.0, view.ComplexVariance(Complex.Zero));
        Assert.Equal(s_values.PopulationComplexVariance(), view.PopulationComplexVariance());
        Assert.Equal(s_values.PseudoVariance(), view.PseudoVariance());
        Assert.Equal(s_values.PopulationPseudoVariance(), view.PopulationPseudoVariance());

        _ = Assert.Throws<NumericsArgumentException>(() =>
            Stats.PopulationComplexVariance(s_values.AsReadOnlyTensorSpan([1, 3])));
        _ = Assert.Throws<NumericsArgumentException>(() =>
            Stats.PopulationPseudoVariance(s_values.AsReadOnlyTensorSpan([1, 3])));
    }

    private static void AssertNaN(Complex[] values, Complex? mean)
    {
        Assert.True(double.IsNaN(values.ComplexVariance(mean)));
        Assert.True(double.IsNaN(values.PopulationComplexVariance(mean)));
        foreach (var result in new[] { values.PseudoVariance(mean), values.PopulationPseudoVariance(mean) })
        {
            Assert.True(double.IsNaN(result.Real));
            Assert.True(double.IsNaN(result.Imaginary));
        }
    }

    private static void AssertClose(double expected, double actual)
    {
        Assert.Equal(expected, actual, 1e-14 * Math.Abs(expected));
    }
}
