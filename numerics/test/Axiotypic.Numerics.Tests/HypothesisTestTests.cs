// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>Checks the parts of the hypothesis tests that have no reference values: edge cases and errors.</summary>
public sealed class HypothesisTestTests
{
    private static readonly double[] s_sample = [4.0, 5.5, 6.0, 7.5, 9.0];

    [Fact]
    public void Paired_MatchesAPublishedExample()
    {
        // The sleep data of Student (1908), with the extra hours that two drugs gave ten patients.
        double[] first = [0.7, -1.6, -0.2, -1.2, -0.1, 3.4, 3.7, 0.8, 0.0, 2.0];
        double[] second = [1.9, 0.8, 1.1, 0.1, -0.1, 4.4, 5.5, 1.6, 4.6, 3.4];

        var result = TTest.Paired(first, second);
        var (lower, upper) = result.GetConfidenceInterval();

        Assert.Equal(-4.0621, result.Statistic, 5e-5);
        Assert.Equal(9.0, result.DegreesOfFreedom);
        Assert.Equal(0.002833, result.PValue, 5e-7);
        Assert.Equal(-1.58, result.Estimate, 1e-12);
        Assert.Equal(-2.4598858, lower, 5e-8);
        Assert.Equal(-0.7001142, upper, 5e-8);
    }

    [Theory]
    [InlineData(AlternativeHypothesis.TwoSided)]
    [InlineData(AlternativeHypothesis.Greater)]
    [InlineData(AlternativeHypothesis.Less)]
    public void ConfidenceInterval_EndsWhereTheTestChangesItsMind(AlternativeHypothesis alternative)
    {
        double[] other = [1.0, 2.5, 2.0, 4.0];

        foreach (var level in new[] { 0.2, 0.9, 0.999 })
        {
            var (low, high) = TTest.OneSample(s_sample, 0.0, alternative).GetConfidenceInterval(level);
            var (lower, upper) = TTest.TwoSample(s_sample, other, 0.0, alternative)
                .GetConfidenceInterval(level);

            foreach (var mean in new[] { low, high }.Where(double.IsFinite))
            {
                Assert.Equal(1.0 - level, TTest.OneSample(s_sample, mean, alternative).PValue, 1e-12);
            }

            foreach (var difference in new[] { lower, upper }.Where(double.IsFinite))
            {
                var result = TTest.TwoSample(s_sample, other, difference, alternative);
                Assert.Equal(1.0 - level, result.PValue, 1e-12);
            }

            Assert.Equal(alternative == AlternativeHypothesis.Less, double.IsNegativeInfinity(low));
            Assert.Equal(alternative == AlternativeHypothesis.Greater, double.IsPositiveInfinity(high));
        }
    }

    [Fact]
    public void TTests_OfAnotherNumberType_MatchThoseOfDoubles()
    {
        int[] whole = [3, 5, 8, 13];
        double[] numbers = [3.0, 5.0, 8.0, 13.0];
        NaInt<int>[] nullable = [3, 5, 8, 13];
        decimal[] decimals = [4.5m, 5.5m, 6.5m, 9m];
        double[] halves = [4.5, 5.5, 6.5, 9.0];

        Assert.Equal(TTest.OneSample(numbers, 4.0), TTest.OneSample(whole, 4.0));
        Assert.Equal(TTest.OneSample(numbers, 4.0), TTest.OneSample(nullable, 4.0));
        Assert.Equal(TTest.Paired(numbers, halves), TTest.Paired(whole, decimals));
        Assert.Equal(
            TTest.TwoSample(numbers, halves), TTest.TwoSample(whole, decimals));
    }

    [Fact]
    public void MissingAndInfiniteValues_GiveNaN()
    {
        NaInt<int>[] missing = [1, NaInt<int>.Na, 3];
        AssertNaN(TTest.OneSample(missing, 1.0));

        // The interval of the mean does not depend on the one tested.
        var untested = TTest.OneSample(s_sample, double.NaN);
        Assert.Equal(double.NaN, untested.PValue);
        Assert.Equal(TTest.OneSample(s_sample, 0.0).GetConfidenceInterval(), untested.GetConfidenceInterval());

        foreach (var value in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            double[] sample = [1.0, value, 3.0, 4.0, 6.0];

            AssertNaN(TTest.OneSample(sample, 1.0));
            AssertNaN(TTest.OneSample(sample, 1.0, AlternativeHypothesis.Greater));
            AssertNaN(TTest.OneSample(sample, 1.0, AlternativeHypothesis.Less));
            AssertNaN(TTest.Paired(sample, s_sample));
            AssertNaN(TTest.Paired(s_sample, sample));

            foreach (var equalVariances in new[] { false, true })
            {
                AssertNaN(TTest.TwoSample(sample, s_sample, equalVariances: equalVariances));
                AssertNaN(TTest.TwoSample(s_sample, sample, equalVariances: equalVariances));
                AssertNaN(TTest.TwoSample(sample, sample, equalVariances: equalVariances));
            }
        }

        static void AssertNaN(TTestResult result)
        {
            Assert.Equal(double.NaN, result.Statistic);
            Assert.Equal(double.NaN, result.PValue);
            Assert.Equal((double.NaN, double.NaN), result.GetConfidenceInterval());
        }
    }

    [Fact]
    public void SamplesWithoutSpread_GiveAnInfiniteStatistic()
    {
        // Their mean can round, so check sizes where dividing the sum by the count does not give the value back.
        for (var count = 2; count < 200; count++)
        {
            var x = Enumerable.Repeat(0.1, count).ToArray();
            var same = Enumerable.Repeat(0.1, count + 1).ToArray();
            var larger = Enumerable.Repeat(0.3, count).ToArray();

            Check(TTest.OneSample(x, 0.1), double.NaN, double.NaN);
            Check(TTest.OneSample(x, 0.3), double.NegativeInfinity, 0.0);
            Check(TTest.OneSample(x, 0.3, AlternativeHypothesis.Greater), double.NegativeInfinity, 1.0);
            Check(TTest.OneSample(x, 0.3, AlternativeHypothesis.Less), double.NegativeInfinity, 0.0);
            Check(TTest.Paired(x, x), double.NaN, double.NaN);
            Check(TTest.Paired(larger, x), double.PositiveInfinity, 0.0);

            foreach (var equalVariances in new[] { false, true })
            {
                Check(
                    TTest.TwoSample(x, same, equalVariances: equalVariances), double.NaN, double.NaN);
                Check(
                    TTest.TwoSample(larger, x, equalVariances: equalVariances),
                    double.PositiveInfinity,
                    0.0);
            }
        }

        static void Check(TTestResult result, double statistic, double probability)
        {
            Assert.Equal(statistic, result.Statistic);
            Assert.Equal(probability, result.PValue);
            Assert.Equal(0.0, result.StandardError);

            if (result.Alternative == AlternativeHypothesis.TwoSided)
            {
                Assert.Equal((result.Estimate, result.Estimate), result.GetConfidenceInterval());
            }
        }
    }

    [Fact]
    public void EqualVariances_AllowASingleValue()
    {
        double[] single = [12.0];

        // The spread comes from the larger sample alone.
        var result = TTest.TwoSample(single, s_sample, equalVariances: true);
        var error = SpanPrimitives.StandardDeviation<double>(s_sample) * Math.Sqrt(1.2);

        Assert.Equal(4.0, result.DegreesOfFreedom);
        Assert.Equal(error, result.StandardError, 1e-14);
        Assert.Equal(5.6 / error, result.Statistic, 1e-14);
    }

    [Fact]
    public void TTests_RejectSamplesThatAreTooSmall()
    {
        double[] single = [1.0];

        Assert.Throws<NumericsArgumentException>(() => TTest.OneSample(single, 0.0));
        Assert.Throws<NumericsArgumentException>(() => TTest.OneSample<double>([], 0.0));
        Assert.Throws<NumericsArgumentException>(() => TTest.Paired(single, single));
        Assert.Throws<NumericsArgumentException>(() => TTest.Paired(single, s_sample));
        Assert.Throws<NumericsArgumentException>(() => TTest.TwoSample(single, s_sample));
        Assert.Throws<NumericsArgumentException>(() => TTest.TwoSample(s_sample, single));
        Assert.Throws<NumericsArgumentException>(
            () => TTest.TwoSample(single, single, equalVariances: true));
        Assert.Throws<NumericsArgumentException>(
            () => TTest.TwoSample<double, double>([], s_sample, equalVariances: true));
        Assert.Throws<NumericsArgumentException>(
            () => TTest.TwoSample<double, double>(s_sample, [], equalVariances: true));
    }

    [Fact]
    public void TTests_RejectOtherArguments()
    {
        const AlternativeHypothesis Unknown = (AlternativeHypothesis)3;
        var series = Series.Create(s_sample);

        Assert.Throws<ArgumentOutOfRangeException>(() => TTest.OneSample(s_sample, 0.0, Unknown));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => TTest.Paired(s_sample, s_sample, 0.0, Unknown));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => TTest.TwoSample(s_sample, s_sample, 0.0, Unknown));

        Assert.Throws<ArgumentNullException>(() => TTest.OneSample((IReadOnlySeries<double>)null!, 0.0));
        Assert.Throws<ArgumentNullException>(() => TTest.Paired((IReadOnlySeries<double>)null!, series));
        Assert.Throws<ArgumentNullException>(() => TTest.Paired(series, (IReadOnlySeries<double>)null!));
        Assert.Throws<ArgumentNullException>(() => TTest.TwoSample((IReadOnlySeries<double>)null!, series));
        Assert.Throws<ArgumentNullException>(() => TTest.TwoSample(series, (IReadOnlySeries<double>)null!));

        var result = TTest.OneSample(s_sample, 0.0);

        foreach (var level in new[] { 0.0, 1.0, -0.5, 95.0, double.NaN })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => result.GetConfidenceInterval(level));
        }
    }

    [Fact]
    public void Independence_OfATransposedTable_IsTheSame()
    {
        var table = new NumericMatrix<int>([10, 4, 7, 3, 9, 12], 2, 3);
        var transposed = new NumericMatrix<int>([10, 3, 4, 9, 7, 12], 3, 2);
        var result = ChiSquaredTest.Independence(table);

        Assert.Equal(result.Statistic, ChiSquaredTest.Independence(transposed).Statistic, 1e-14);
        Assert.Equal(result.DegreesOfFreedom, ChiSquaredTest.Independence(transposed).DegreesOfFreedom);

        // The correction is for two rows and two columns only.
        Assert.Equal(result, ChiSquaredTest.Independence(table, continuityCorrection: false));
    }

    [Fact]
    public void ChiSquaredTests_OfCountsThatAreMissingOrAllZero_GiveNaN()
    {
        double[] counts = [double.NaN, 4.0, 5.0];
        double[] expected = [3.0, 3.0, 3.0];
        NaInt<int>[] missing = [1, NaInt<int>.Na, 3];
        int[] zeros = [0, 0, 0];

        AssertNaN(ChiSquaredTest.GoodnessOfFit(counts));
        AssertNaN(ChiSquaredTest.GoodnessOfFit(counts, expected));
        AssertNaN(ChiSquaredTest.GoodnessOfFit(expected, counts));
        AssertNaN(ChiSquaredTest.GoodnessOfFit(missing));
        AssertNaN(ChiSquaredTest.GoodnessOfFit(zeros));

        foreach (var isCorrected in new[] { true, false })
        {
            AssertNaN(Independence(isCorrected, double.NaN, 1.0, 2.0, 3.0));
            AssertNaN(Independence(isCorrected, double.PositiveInfinity, 1.0, 2.0, 3.0));
            AssertNaN(Independence(isCorrected, 0.0, 0.0, 2.0, 3.0));
            AssertNaN(Independence(isCorrected, 0.0, 1.0, 0.0, 3.0));
            AssertNaN(Independence(isCorrected, 0.0, 0.0, 0.0, 0.0));
        }

        static ChiSquaredTestResult Independence(bool isCorrected, params double[] cells)
        {
            return ChiSquaredTest.Independence(new NumericMatrix<double>(cells, 2, 2), isCorrected);
        }

        static void AssertNaN(ChiSquaredTestResult result)
        {
            Assert.Equal(double.NaN, result.Statistic);
            Assert.Equal(double.NaN, result.PValue);
        }
    }

    [Fact]
    public void GoodnessOfFit_WithAnImpossibleCategory_IsInfiniteOnlyIfItWasObserved()
    {
        double[] expected = [0.0, 5.0, 5.0];

        var observed = ChiSquaredTest.GoodnessOfFit([1, 4, 5], expected);
        Assert.Equal(double.PositiveInfinity, observed.Statistic);
        Assert.Equal(0.0, observed.PValue);

        Assert.Equal(double.NaN, ChiSquaredTest.GoodnessOfFit([0, 5, 5], expected).Statistic);
    }

    [Fact]
    public void ChiSquaredTests_RejectOtherArguments()
    {
        double[] expected = [5.0, 5.0, 5.0];
        var series = Series.Create(expected);

        Assert.Throws<NumericsArgumentException>(() => ChiSquaredTest.GoodnessOfFit<int>([]));
        Assert.Throws<NumericsArgumentException>(() => ChiSquaredTest.GoodnessOfFit([5]));
        Assert.Throws<NumericsArgumentException>(() => ChiSquaredTest.GoodnessOfFit([5, -1]));
        Assert.Throws<NumericsArgumentException>(() => ChiSquaredTest.GoodnessOfFit([5, 10], expected));
        Assert.Throws<NumericsArgumentException>(() => ChiSquaredTest.GoodnessOfFit([5, 11, -1], expected));
        Assert.Throws<NumericsArgumentException>(
            () => ChiSquaredTest.GoodnessOfFit([5, 5, 5], [20.0, -10.0, 5.0]));
        Assert.Throws<NumericsArgumentException>(() => ChiSquaredTest.GoodnessOfFit([5, 5, 6], expected));
        Assert.Throws<NumericsArgumentException>(() => ChiSquaredTest.GoodnessOfFit([5, 5, 5], expected, 2));
        Assert.Throws<NumericsArgumentException>(
            () => ChiSquaredTest.GoodnessOfFit([5, 5, 5], expected, int.MaxValue));
        Assert.Throws<ArgumentOutOfRangeException>(
            () => ChiSquaredTest.GoodnessOfFit([5, 5, 5], expected, -1));
        Assert.Equal(1, ChiSquaredTest.GoodnessOfFit([5, 5, 5], expected, 1).DegreesOfFreedom);

        Assert.Throws<ArgumentNullException>(() => ChiSquaredTest.GoodnessOfFit((IReadOnlySeries<int>)null!));
        Assert.Throws<ArgumentNullException>(
            () => ChiSquaredTest.GoodnessOfFit((IReadOnlySeries<int>)null!, series));
        Assert.Throws<ArgumentNullException>(() => ChiSquaredTest.GoodnessOfFit(series, null!));

        Assert.Throws<NumericsArgumentException>(
            () => ChiSquaredTest.Independence(new NumericMatrix<int>([1, 2, 3], 1, 3)));
        Assert.Throws<NumericsArgumentException>(
            () => ChiSquaredTest.Independence(new NumericMatrix<int>([1, 2, 3], 3, 1)));
        Assert.Throws<NumericsArgumentException>(
            () => ChiSquaredTest.Independence(new NumericMatrix<int>([1, 2, 3, -4], 2, 2)));
        Assert.Throws<NumericsArgumentException>(() => ChiSquaredTest.Independence(default(NumericMatrix<int>)));
    }
}
