// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

public sealed class SequenceCompletionTests
{
    private static readonly double[] s_twoValueQuartiles = [1.0, 1.5, 2.0];
    private static readonly double[] s_singleValueQuartiles = [7.0, 7.0, 7.0];

    [Fact]
    public void ModeUsesPeakFrequencyAndEnumeratesOnce()
    {
        var enumerations = 0;
        Assert.Equal(2L, Sequence.Mode<int, long>(Values()));
        Assert.Equal(1, enumerations);

        IEnumerable<int> Values()
        {
            Assert.Equal(1, ++enumerations);
            yield return 1;
            yield return 2;
            yield return 2;
            yield return 1;
        }
    }

    [Fact]
    public void ModePropagatesNaNAndChecksOutputConversion()
    {
        Assert.True(double.IsNaN(Sequence.Mode(new[] { double.NaN, 1.0, double.NaN })));
        Assert.True(double.IsNaN(Sequence.Mode(new[] { 1.0, double.NaN, 1.0 })));
        _ = Assert.Throws<OverflowException>(() => Sequence.Mode<int, byte>([300, 300]));
        _ = Assert.Throws<EmptySequenceException>(() => Sequence.Mode(Array.Empty<int>()));
        _ = Assert.Throws<ArgumentNullException>(() => Sequence.Mode<int>(null!));
    }

    [Fact]
    public void PromotedSampleVarianceUsesChosenAccumulatorAndSingleEnumeration()
    {
        var enumerations = 0;
        Assert.Equal(0.5, Sequence.Variance<int, double>(Values()));
        Assert.Equal(1, enumerations);
        Assert.Equal(0.5, Sequence.Variance<int, double>([1, 2]));
        _ = Assert.Throws<NumericsArgumentException>(() => Sequence.Variance<int, double>([1]));
        _ = Assert.Throws<ArgumentNullException>(() => Sequence.Variance<int, double>(null!));

        IEnumerable<int> Values()
        {
            Assert.Equal(1, ++enumerations);
            yield return 1;
            yield return 2;
        }
    }

    [Theory]
    [InlineData(SummationCompensation.Pairwise)]
    [InlineData(SummationCompensation.KahanBabushka)]
    [InlineData(SummationCompensation.KahanBabushkaNeumaier)]
    public void CompensationRecoversSmallPositiveAddends(SummationCompensation method)
    {
        double[] values = [1e16, .. Enumerable.Repeat(1.0, 1024)];
        const double expected = 10000000000001024.0;
        Assert.Equal(expected, SpanPrimitives.SumChecked<double, double>(values, method));
        Assert.Equal(expected, Sequence.SumChecked<double, double>(SingleUse(values), method));
    }

    [Theory]
    [InlineData(SummationCompensation.None)]
    [InlineData(SummationCompensation.Pairwise)]
    [InlineData(SummationCompensation.KahanBabushka)]
    [InlineData(SummationCompensation.KahanBabushkaNeumaier)]
    public void SummationHasExplicitEmptyAndNonFiniteBehavior(SummationCompensation method)
    {
        Assert.Equal(0.0, Sequence.SumChecked<double, double>(SingleUse([]), method));
        Assert.Equal(double.PositiveInfinity, Sequence.SumChecked<double, double>(SingleUse([1.0, double.PositiveInfinity]), method));
        Assert.Equal(double.NegativeInfinity, SpanPrimitives.SumChecked<double, double>([double.NegativeInfinity, 1.0], method));
        Assert.True(double.IsNaN(Sequence.SumChecked<double, double>(SingleUse([double.PositiveInfinity, double.NegativeInfinity]), method)));
        Assert.True(double.IsNaN(SpanPrimitives.SumChecked<double, double>([1.0, double.NaN], method)));
    }

    [Theory]
    [InlineData(SummationCompensation.Pairwise)]
    [InlineData(SummationCompensation.KahanBabushka)]
    [InlineData(SummationCompensation.KahanBabushkaNeumaier)]
    public void SpanAndStreamingSummationUseSameTreeAndPromotedType(SummationCompensation method)
    {
        float[] values = Enumerable.Range(0, 513).Select(i => i % 2 == 0 ? 1e8f : 0.25f).ToArray();
        var expected = SpanPrimitives.SumChecked<float, double>(values, method);
        Assert.Equal(expected, Sequence.SumChecked<float, double>(values.Where(_ => true), method));
        Assert.Equal(25700000064.0, expected);
    }

    [Fact]
    public void UnknownCompensationIsRejectedForEmptyAndNonEmptySources()
    {
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => SpanPrimitives.SumChecked<double, double>([], (SummationCompensation)99));
        _ = Assert.Throws<ArgumentOutOfRangeException>(() => Sequence.SumChecked<double, double>(SingleUse([1.0]), (SummationCompensation)(-1)));
    }

    [Fact]
    public void QuantilesClampRatherThanExtrapolateSmallSamples()
    {
        var quartiles = new double[3];

        SpanPrimitives.Quantiles([1.0, 2.0], quartiles, QuantileMethod.Weibull);
        Assert.Equal(s_twoValueQuartiles, quartiles);

        SpanPrimitives.Quantiles([7.0], quartiles, QuantileMethod.Weibull);
        Assert.Equal(s_singleValueQuartiles, quartiles);
    }

    private static IEnumerable<double> SingleUse(double[] values)
    {
        var enumerated = false;
        return Items();

        IEnumerable<double> Items()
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
