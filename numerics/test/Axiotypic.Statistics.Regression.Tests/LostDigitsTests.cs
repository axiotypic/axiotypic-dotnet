// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

/// <summary>Gaussian fits whose terms are so large that rounding the coefficients could change a test.</summary>
/// <remarks>
/// Three groups share a slope over 40 seconds, and the time is in Unix seconds. Without an intercept the solver cannot
/// subtract an origin, so the mean of a group is a coefficient of about -1.75e9 slopes plus the time in slopes. The exact
/// statistics come from rational arithmetic in Python on the same doubles.
/// </remarks>
public sealed class LostDigitsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private const int Count = 40;
    private const double Origin = 1_750_000_000;
    private const double Middle = Origin + 20;

    // Eleven rows a millisecond apart, and one 50 seconds later.
    private static readonly double[] s_microseconds =
        [0, 1000, 2000, 3000, 4000, 5000, 6000, 7000, 8000, 9000, 10_000, 50_000_000];

    [Theory]
    [InlineData(5e3, 3.530652645198729, 1.6807393220681266, 3.2662744455032615, 32302486367.335842)]
    [InlineData(1e6, 3.530652642146712, 1.6807393215192092, 3.2662744434975566, 1292088142966789.5)]
    [InlineData(1e9, 3.5306520875985608, 1.6807388255287632, 3.2662734598511727, 1.292087639372845e21)]
    [InlineData(1e14, 3.401309689682073, 1.6175499246839713, double.NaN, double.NaN)]
    public void EveryTestOfASteepSlopeIsNearTheExactOne(double slope, double joint, double single, double robust, double nested)
    {
        // A coefficient stored as one double moves the fitted values by up to 2e7 residual standard deviations here. The
        // solver keeps the lost digits. It stops within 1/1600 of a residual standard deviation, so 0.01 is a wide limit.
        var design = Groups(Origin);
        var fit = Fit(design, Steep(slope));
        var difference = Differences(fit.Schema);
        var one = Contrast.Linear(fit.Schema, [-1, 1, 0, 0]);
        var reduced = GeneralizedLinearModel.FitGaussian(fit.Specification.Without(fit.Schema.Term("group"))).GetFitOrThrow();
        Assert.Equal(joint, fit.WaldTest(difference.EqualTo()).Statistic, 0.01);
        Assert.Equal(single, fit.TTest(one.EqualTo()).Statistic, 0.01);
        if (double.IsNaN(nested))
        {
            // The residuals of the reduced fit are about 1e15 times those of the full one, and so is their rounding.
            IsRefused(() => fit.CompareNested(reduced));
            IsRefused(Bootstrap);
        }
        else
        {
            Assert.Equal(1, fit.CompareNested(reduced).Statistic / nested, 1e-5);
            Assert.Equal(1, Bootstrap().Statistic / nested, 1e-5);
        }

        // The same rows with a time that starts at zero have the same intervals, and need no correction.
        var start = Groups(0);
        var near = Fit(start, Steep(slope));
        var spacing = 2 * (Math.BitIncrement(slope * Count) - slope * Count);
        AssertNear(near.GetConfidenceIntervals(start), fit.GetConfidenceIntervals(design));
        AssertNear(near.GetPredictionIntervals(start), fit.GetPredictionIntervals(design));

        // At the steepest slope the responses themselves are rounded to a multiple of 1/2. Robust errors are then refused
        // wherever the time starts.
        foreach (var robustFit in new[] { fit, near })
        {
            var errors = robustFit.WithErrors(ErrorMethod.UnequalVariance());
            var hypothesis = Differences(robustFit.Schema).EqualTo();
            if (double.IsNaN(robust))
            {
                Assert.Throws<InvalidOperationException>(() => errors.WaldTest(hypothesis));
            }
            else
            {
                Assert.Equal(robust, errors.WaldTest(hypothesis).Statistic, 0.01);
            }
        }

        // A saved fit has no rows, but it has both parts of each weight.
        var loaded = Reload(fit);
        Assert.Equal(fit.WaldTest(difference.EqualTo()), loaded.WaldTest(Differences(loaded.Schema).EqualTo()));
        double[] middle = [1, 0, 0, Middle];
        Assert.Equal(fit.TTest(Contrast.Linear(fit.Schema, middle).EqualTo()),
            loaded.TTest(Contrast.Linear(loaded.Schema, middle).EqualTo()));

        var estimable = GeneralizedLinearModel.FitEstimable(fit.Specification).GetFitOrThrow();
        Assert.Equal(joint, estimable.WaldTest(difference.EqualTo()).Statistic, 0.01);

        ParametricBootstrapTest Bootstrap() =>
            ParametricBootstrapTest.Compare(reduced, fit, 10, 1, cancellationToken: TestContext.Current.CancellationToken);

        void AssertNear(FittedInterval[] expected, FittedInterval[] actual)
        {
            for (var i = 0; i < expected.Length; i++)
            {
                Assert.Equal(expected[i].Mean, actual[i].Mean, 0.01 + spacing);
                Assert.Equal(expected[i].Lower, actual[i].Lower, 0.01 + spacing);
                Assert.Equal(expected[i].Upper, actual[i].Upper, 0.01 + spacing);
            }
        }
    }

    [Theory]
    [InlineData(0, 3.530652645191923, 1.68073932207201, 3.266274445496198)]
    [InlineData(1e3, 3.530652645184894, 1.6807393220695197, 3.26627444548989)]
    [InlineData(2e3, 3.5306526451727853, 1.6807393220692763, 3.2662744454793753)]
    public void AnAcceptedTestIsNearTheExactOne(double slope, double joint, double single, double robust)
    {
        var fit = Fit(Groups(Origin), Steep(slope));
        var difference = Differences(fit.Schema).EqualTo();
        Assert.Equal(joint, fit.WaldTest(difference).Statistic, 0.01);
        Assert.Equal(single, fit.TTest(Contrast.Linear(fit.Schema, [-1, 1, 0, 0]).EqualTo()).Statistic, 0.01);
        Assert.Equal(robust, fit.WithErrors(ErrorMethod.UnequalVariance()).WaldTest(difference).Statistic, 0.01);

        var loaded = Reload(fit);
        Assert.Equal(fit.WaldTest(difference), loaded.WaldTest(Differences(loaded.Schema).EqualTo()));
    }

    [Theory]
    [InlineData(1e6, 3.530652642146712, 3.2662744434975566)]
    [InlineData(1e9, 3.5306520875985608, 3.2662734598511727)]
    public void SubtractingAnOriginGivesTheTests(double slope, double joint, double robust)
    {
        var y = Steep(slope);
        foreach (var fit in new[] { Fit(Groups(0), y), Fit(Groups(Origin, intercept: true), y) })
        {
            // The solver subtracts an origin itself if there is an intercept.
            var difference = Differences(fit.Schema).EqualTo();
            Assert.Equal(joint, fit.WaldTest(difference).Statistic, 1e-4);
            Assert.Equal(robust, fit.WithErrors(ErrorMethod.UnequalVariance()).WaldTest(difference).Statistic, 1e-4);
        }
    }

    [Fact]
    public void NearlyDependentColumnsAreRefusedWithoutATrend()
    {
        // The slope is zero, so no term is large. But the columns are nearly the same, and the solver gives a standard error
        // of 0.4765 instead of 1/√3. The p-value then moves from 0.0564 to 0.0466.
        var fit = FitAnyway(Line(9e14, 3), [0, 1, 0]);
        Assert.InRange(fit.Movement, 0, RegressionFit.LargestMovement);
        var slope = Contrast.Linear(fit.Schema, [0, 1]).EqualTo([6.5]);
        IsRefused(() => fit.TTest(slope));
        IsRefused(() => fit.GetCoefficientTest(1));
        IsRefused(() => fit.WaldTest(slope));
        IsRefused(() => fit.WithErrors(ErrorMethod.UnequalVariance()));
        IsRefused(() => Reload(fit).GetCoefficientTest(1));
        var error = Assert.Throws<InvalidOperationException>(() => fit.TTest(slope));
        Assert.Contains("columns of the design nearly depend on each other", error.Message, StringComparison.Ordinal);

        var near = Fit(Line(0, 3), [0, 1, 0]);
        Assert.Equal(0.0564, near.TTest(Contrast.Linear(near.Schema, [0, 1]).EqualTo([6.5])).PValue, 1e-4);
    }

    [Fact]
    public void APredictorRefusesTheIntervalsThatItsFitRefuses()
    {
        // The columns of the first fit are nearly the same. The second has a mean so large that its rounding is a fifth of the
        // residual standard deviation.
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create([1d], name: "constant"), ReadOnlySeries.Create([9e14], name: "t")];
        Check("columns of the design nearly depend on each other", FitAnyway(Line(9e14, 3), [0, 1, 0]), frame);
        Check("terms that are so much larger than the residuals", Fit(Mean(3), [1e15, 1e15 + 1, 1e15 + 2]), frame);

        static void Check(string expected, GaussianFit fit, ReadOnlyDataFrame frame)
        {
            var rows = fit.Schema.Inputs.Count == 0 ? fit.Schema.Transform(1) : fit.Schema.Transform(frame);
            var message = Assert.Throws<InvalidOperationException>(() => fit.GetConfidenceIntervals(rows)).Message;
            Assert.Contains(expected, message, StringComparison.Ordinal);
            using var stream = new MemoryStream();
            fit.ToPredictor().Save(stream);
            stream.Position = 0;
            foreach (var predictor in new[] { fit.ToPredictor(), RegressionPredictor.Load(stream) })
            {
                Assert.Single(predictor.Predict(frame));
                Assert.Equal(message, Assert.Throws<InvalidOperationException>(() => predictor.PredictIntervals(frame, 0.95)).Message);
            }
        }
    }

    [Fact]
    public void TheOverallTestIsRefusedIfRoundingCouldChangeItsPValue()
    {
        // The solver gives an F statistic of 14.6 or 20.0, which depends on the processor. The exact one is 21.17.
        double[] y = [5, 4, 1, -3];
        var fit = FitAnyway(Line(8e14, 4), y);
        IsRefused(() => fit.OverallTest);
        IsRefused(() => Reload(fit).OverallTest);

        var near = Fit(Line(0, 4), y).OverallTest!.Value;
        Assert.Equal(21.1739, near.Statistic, 1e-4);
        Assert.Equal(0.0451, near.PValue, 1e-4);
    }

    [Fact]
    public void TheOverallTestAnswersIfItsPValueIsNegligible()
    {
        // Rounding makes this statistic too small, by an amount that depends on the processor. It is still far beyond every
        // critical value. With 4 and 36 degrees of freedom, a statistic of 1e10 has a p-value of 2.9e-162.
        var y = Steep(1e9);
        var overall = Fit(Groups(Origin), y).OverallTest!.Value;
        Assert.InRange(overall.Statistic, 1e10, Fit(Groups(0), y).OverallTest!.Value.Statistic);
        Assert.True(overall.PValue < 1e-161);
    }

    [Fact]
    public void ALargeResponseIsRefusedOnlyWithoutPredictors()
    {
        // Doubles of this size are 1/8 apart. The mean of the reduced fit has that rounding, but the full fit subtracts
        // an origin.
        var y = Steep(0).Select(value => Math.ScaleB(1, 49) + Math.Round(8 * value) / 8).ToArray();
        var design = new DesignMatrixBuilder().Intercept()
            .Continuous("t", Enumerable.Range(0, Count).Select(i => (double)i).ToArray()).Build();
        var full = Fit(design, y);
        var reduced = GeneralizedLinearModel.FitGaussian(full.Specification.Without(design.Schema.Term("t"))).GetFitOrThrow();
        Assert.True(full.GetCoefficientTest(1).StandardError > 0);
        IsRefused(() => reduced.GetCoefficientTest(0));
        var error = Assert.Throws<InvalidOperationException>(() => full.CompareNested(reduced));
        Assert.Contains("subtract an origin from the response", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ErrorsOfQuietGroupsHaveALimitOfTheirOwn()
    {
        // The first two groups have a ten thousandth of the noise of the third, which sets the residual variance. Rounding
        // is far below that, but not below the errors of the quiet groups.
        var fit = Fit(Lines(Origin), Steep(1, quiet: 1e-4));
        double[] first = [1, 0, 0, Middle, 0, 0];
        double[] second = [0, 1, 0, 0, Middle, 0];
        double[] third = [0, 0, 1, 0, 0, Middle];
        var quiet = Difference(first, second);
        Assert.True(fit.TTest(quiet.EqualTo()).StandardError > 0.1);

        var errors = fit.WithErrors(ErrorMethod.UnequalVariance());
        IsRefused(() => errors.TTest(quiet.EqualTo()));
        IsRefused(() => errors.GetConfidenceIntervals(fit.Specification.Design));

        // Each of these two differences has the noise of the third group. Only a joint test compares the quiet ones.
        var noisy = Contrast.Stack(Difference(first, third), Difference(second, third));
        Assert.All(errors.Estimate(noisy), test => Assert.True(test.StandardError > 0.1));
        IsRefused(() => errors.WaldTest(noisy.EqualTo()));

        var centered = Fit(Lines(0), Steep(1, quiet: 1e-4));
        var expected = centered.WithErrors(ErrorMethod.UnequalVariance())
            .TTest(Contrast.Linear(centered.Schema, [-1, 1, 0, -20, 20, 0]).EqualTo());
        Assert.InRange(expected.StandardError, 1e-6, 1e-3);

        Contrast Difference(double[] from, double[] to) =>
            Contrast.Linear(fit.Schema, to.Zip(from, (a, b) => a - b).ToArray());
    }

    [Theory]
    [InlineData(LeverageCorrection.HC2)]
    [InlineData(LeverageCorrection.HC3)]
    public void ACorrectionForLeverageAlsoCorrectsTheRounding(LeverageCorrection correction)
    {
        // One row is so far from the others that the fit almost passes through it. The correction divides its residual, and
        // the rounding in it, by a number near zero. That matters for the mean at the time of that row.
        const double Far = 1e5;
        const double Last = Count - 1 + Far;
        var y = Steep(300);
        y[^1] += 300 * Far;
        var fit = Fit(Groups(Origin, last: Far), y);
        var centered = Fit(Groups(0, last: Far), y);
        var method = ErrorMethod.UnequalVariance(correction);
        IsRefused(() => fit.WithErrors(method).Estimate(Contrast.Linear(fit.Schema, [1, 0, 0, Origin + Last])));
        Assert.True(centered.WithErrors(method).Estimate(Contrast.Linear(centered.Schema, [1, 0, 0, Last]))[0].StandardError > 0);

        // The difference between two groups hardly uses that row.
        Assert.Equal(GetDifference(centered), GetDifference(fit), 0.01);

        static double GetDifference(GaussianFit fit) =>
            fit.WithErrors(ErrorMethod.UnequalVariance(LeverageCorrection.HC0))
                .TTest(Contrast.Linear(fit.Schema, [-1, 1, 0, 0]).EqualTo()).Statistic;
    }

    [Theory]
    [InlineData(LeverageCorrection.HC2, 3.584838300927465e-08, 0.04180112122385077)]
    [InlineData(LeverageCorrection.HC3, 0.00014537089509066324, 0.999552185757055)]
    public void ALeverageNearOneKeepsItsErrors(LeverageCorrection correction, double error, double probability)
    {
        // The last row has a leverage of 1 - 4.4e-8. Rounding in the covariance factor could change that difference by a third,
        // and the p-value of HC2 was 0.0707 with vector instructions and 0.0354 without.
        var fit = Fit(TwoColumns([.. s_microseconds.Select(time => 1.75e15 + time)]), [7, 4, 1, 9, 1, 3, 8, 4, 2, 0, 7, 0]);
        var test = fit.WithErrors(ErrorMethod.UnequalVariance(correction)).GetCoefficientTest(1);
        Assert.Equal(1, test.StandardError / error, 1e-6);
        Assert.Equal(probability, test.PValue, 1e-6);
    }

    [Theory]
    [InlineData(LeverageCorrection.HC2, 127240579.87756161, 0.9542344570223391)]
    [InlineData(LeverageCorrection.HC3, 152664063958.2724, 0.9999618313028517)]
    public void ALeverageNearOneKeepsItsErrorsWithAnIntercept(LeverageCorrection correction, double error, double probability)
    {
        // The second predictor differs from the first by at most 4e-12, and by 2e-8 in the last row. That row has a leverage of
        // 1 - 5.2e-8, and rounding made it seem to be 1.
        double[] x = [3, 1, 4, 1, 5, 9, 2, 6, 5, 3, 5, 8];
        double[] gap = [2, 0, 1, 4, 3, 1, 0, 2, 4, 1, 3, 20000];
        var design = new DesignMatrixBuilder().Intercept().Continuous<double>("x", x)
            .Continuous<double>("z", [.. x.Zip(gap, (value, d) => value + Math.ScaleB(d, -40))]).Build();
        var fit = Fit(design, [2, 7, 1, 8, 2, 8, 1, 8, 2, 8, 4, 5]);
        var test = fit.WithErrors(ErrorMethod.UnequalVariance(correction)).GetCoefficientTest(2);
        Assert.Equal(1, test.StandardError / error, 1e-6);
        Assert.Equal(probability, test.PValue, 1e-6);
    }

    [Theory]
    [InlineData(1.75e12, 100)]
    [InlineData(1.75e12, 60)]
    [InlineData(1.75e15, 60_000)]
    public void RoundingDoesNotHideALeverageOfOne(double origin, double gap)
    {
        // Only the last row has the second time, so the fit always passes through it. The leverage itself can round to a
        // number below one.
        var fit = Fit(TwoColumns([origin, origin, origin, origin, origin, origin + gap]), [3, 1, 4, 1, 5, 9]);
        foreach (var correction in new[] { LeverageCorrection.HC2, LeverageCorrection.HC3 })
        {
            var error = Assert.Throws<InvalidOperationException>(() => fit.WithErrors(ErrorMethod.UnequalVariance(correction)));
            Assert.Contains("at row 5 because its leverage is 1 or too close to 1", error.Message, StringComparison.Ordinal);
        }

        Assert.NotNull(fit.WithErrors(ErrorMethod.UnequalVariance(LeverageCorrection.HC0)));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1.75e9)]
    [InlineData(1.75e12)]
    [InlineData(1.75e15)]
    public void ALeverageIsAccurateWhereverTheOriginIs(double origin)
    {
        // For n rows with sum S and sum of squares Q, 1 - h = (n Q - S² - Q + 2 x S - n x²) / (n Q - S²).
        var x = Array.ConvertAll(s_microseconds, value => (long)value);
        var sum = x.Sum();
        var squares = x.Sum(value => value * value);
        var spread = x.Length * squares - sum * sum;
        double[] moved = [.. s_microseconds.Select(time => origin + time)];
        foreach (var design in new[] { TwoColumns(moved), new DesignMatrixBuilder().Intercept().Continuous<double>("x", moved).Build() })
        {
            var leverage = new FitScores(Fit(design, [7, 4, 1, 9, 1, 3, 8, 4, 2, 0, 7, 0])).Leverage;
            for (var i = 0; i < x.Length; i++)
            {
                var expected = (double)(spread - squares + 2 * x[i] * sum - x.Length * x[i] * x[i]) / spread;
                Assert.Equal(1, (1 - leverage[i]) / expected, 1e-6);
            }
        }
    }

    [Theory]
    [InlineData(16_384, 16, 1, 2, LeverageCorrection.HC0, 291.6132619991702)]
    [InlineData(16_384, 16, 1, 2, LeverageCorrection.HC2, 98333.23194250051)]
    [InlineData(16_384, 16, 1, 2, LeverageCorrection.HC3, 100695961.9669165)]
    [InlineData(20_000, 30, 0.5, 0.5, LeverageCorrection.HC0, 3792539.356996892)]
    [InlineData(20_000, 30, 0.5, 0.5, LeverageCorrection.HC2, 3792634.178768477)]
    [InlineData(20_000, 30, 0.5, 0.5, LeverageCorrection.HC3, 3792729.0029108133)]
    [InlineData(20_000, 18, 10_000, 1, LeverageCorrection.HC0, 3923.333033492896)]
    [InlineData(20_000, 18, 10_000, 1, LeverageCorrection.HC2, 2690874.1872532507)]
    [InlineData(20_000, 18, 10_000, 1, LeverageCorrection.HC3, 2755523893.5755167)]
    public void ALongColumnThatRepeatsAValueKeepsItsErrors(int n, int power, double first, double second,
        LeverageCorrection correction, double error)
    {
        // Every rounding of a repeated value goes the same way, so the errors of the factorization add up over the column. HC3
        // was wrong by a factor of 2.5 or more in the first two designs. In the last one, the solver stops 1e-7 residual standard
        // deviations or so from the least-squares solution, and HC3 multiplies that by a million.
        double[] x = [.. Enumerable.Repeat(1.0, n)];
        x[0] -= Math.ScaleB(1, -power);
        x[1] += Math.ScaleB(1, -power - 10);
        double[] y = [.. Enumerable.Range(0, n).Select(i => (double)(i % 2))];
        (y[0], y[1]) = (first, second);
        var test = Fit(TwoColumns(x), y).WithErrors(ErrorMethod.UnequalVariance(correction)).GetCoefficientTest(1);
        Assert.Equal(1, test.StandardError / error, 1e-6);
    }

    [Fact]
    public void AShortColumnThatRepeatsAValueKeepsItsTest()
    {
        // Each product of a repeated value rounds the same way in every row. The p-value was 0.0483. The exact numbers follow
        // from the difference of the two columns, which is zero in all rows but the first.
        const int Rows = 103;
        const double Value = 1.625;
        double[] x = [.. Enumerable.Repeat(Value, Rows)];
        double[] other = [Value - Math.ScaleB(1, -41), .. x[1..]];
        double[] y = [1.49, .. Enumerable.Range(1, Rows - 1).Select(i => (double)(i / 2 % 2))];
        var fit = FitAnyway(new DesignMatrixBuilder().Continuous<double>("x", x).Continuous<double>("other", other).Build(), y);
        var test = fit.GetCoefficientTest(1);
        Assert.Equal(1, test.StandardError / 1.110344516e12, 1e-6);
        Assert.Equal(0.05267037, test.PValue, 1e-3);
    }

    [Theory]
    [InlineData(-1050, -600)]
    [InlineData(900, 600)]
    public void TheUnitsDoNotChangeTheErrorsForALeverageNearOne(int predictor, int response)
    {
        // The example of ALeverageNearOneKeepsItsErrors. The errors are in range, although some numbers on the way to them are
        // not.
        double[] x = [.. s_microseconds.Select(time => Math.ScaleB(1.75e15 + time, predictor))];
        double[] y = [.. new double[] { 7, 4, 1, 9, 1, 3, 8, 4, 2, 0, 7, 0 }.Select(value => Math.ScaleB(value, response))];
        var test = Fit(TwoColumns(x), y).WithErrors(ErrorMethod.UnequalVariance(LeverageCorrection.HC2)).GetCoefficientTest(1);
        Assert.Equal(1, Math.ScaleB(test.StandardError, predictor - response) / 3.584838300927465e-08, 1e-6);
        Assert.Equal(0.04180112122385077, test.PValue, 1e-6);
    }

    [Fact]
    public void ACountFitHasADependableLeverageNearOne()
    {
        // These fits need no correction. The rows are those of ALeverageNearOneKeepsItsErrors.
        long[] counts = [12, 9, 6, 14, 6, 8, 13, 9, 7, 5, 12, 5];
        var trials = Array.ConvertAll(counts, _ => 20L);
        Check(design => GeneralizedLinearModel.FitPoisson(new RegressionSpec(design, Response.Poisson(counts), Link.Log)));
        Check(design =>
            GeneralizedLinearModel.FitBinomial(new RegressionSpec(design, Response.Binomial(counts, trials), Link.Logit)));

        static void Check<TFit>(Func<DesignMatrix, FitResult<TFit>> fit) where TFit : CountFit
        {
            var expected = fit(TwoColumns(s_microseconds)).GetFitOrThrow();
            var actual = fit(TwoColumns([.. s_microseconds.Select(time => 1.75e15 + time)])).GetFitOrThrow();
            Assert.InRange(1 - expected.Leverage[^1], 1e-8, 1e-7);
            Assert.Equal(1, (1 - actual.Leverage[^1]) / (1 - expected.Leverage[^1]), 1e-3);
            foreach (var correction in new[] { LeverageCorrection.HC2, LeverageCorrection.HC3 })
            {
                var method = ErrorMethod.UnequalVariance(correction);
                Assert.Equal(1, actual.WithErrors(method).GetCoefficientTest(1).StandardError /
                    expected.WithErrors(method).GetCoefficientTest(1).StandardError, 1e-3);
            }
        }
    }

    [Theory]
    [InlineData(100)]
    [InlineData(1e6)]
    [InlineData(1e9)]
    public void APermutationTestLeavesOutASteepSlope(double slope)
    {
        // The smaller model has the slope. The coefficients of the steeper two need a second number, which the permutations do
        // not have, so the test subtracts the means of that model.
        var y = Steep(slope);
        var expected = Compare(0);
        var actual = Compare(Origin);
        Assert.Equal(expected.Statistic, actual.Statistic, 1e-6 * expected.Statistic);
        Assert.Equal(expected.PValue, actual.PValue);

        RegressionPermutationTest Compare(double origin)
        {
            var extra = Enumerable.Range(0, Count).Select(i => i * 0.5698402909980532 % 1).ToArray();
            var spec = new RegressionSpec(Groups(origin, extra: extra), Response.Gaussian(y), Link.Identity);
            var small = GeneralizedLinearModel.Fit(spec.Without(spec.Design.Schema.Term("extra"))).GetFitOrThrow();
            return RegressionPermutationTest.Compare(small, spec, 99, 5, scheme: PermutationScheme.FreedmanLane,
                cancellationToken: TestContext.Current.CancellationToken);
        }
    }

    [Theory]
    [InlineData(PermutationScheme.ExchangeableResponses, true)]
    [InlineData(PermutationScheme.ExchangeableResponses, false)]
    [InlineData(PermutationScheme.FreedmanLane, true)]
    [InlineData(PermutationScheme.FreedmanLane, false)]
    public void APermutationTestLeavesOutALargeMean(PermutationScheme scheme, bool intercept)
    {
        // The smaller model is only a mean. A double near 2⁵² is a whole number, so the mean loses its fraction.
        double[] y = [3, 1, 2, 5, 4, 3];
        double[] x = [0, 0, 1, 1, 2, 2];
        var expected = Compare(0);
        Assert.True(expected.IsExact);
        foreach (var origin in (double[])[1L << 48, 1L << 52, -(1L << 52)])
        {
            var actual = Compare(origin);
            Assert.Equal(expected.Statistic, actual.Statistic, 1e-12);
            Assert.Equal(expected.Extreme, actual.Extreme);
        }

        RegressionPermutationTest Compare(double origin)
        {
            var builder = new DesignMatrixBuilder();
            var design = (intercept ? builder.Intercept() : builder.Continuous("constant", [1, 1, 1, 1, 1, 1])).Continuous("x", x).Build();
            var spec = new RegressionSpec(design, Response.Gaussian(Array.ConvertAll(y, value => origin + value)), Link.Identity);
            var small = GeneralizedLinearModel.Fit(spec.Without(design.Schema.Term("x"))).GetFitOrThrow();
            return RegressionPermutationTest.Compare(small, spec, 720, 5, scheme: scheme,
                cancellationToken: TestContext.Current.CancellationToken);
        }
    }

    [Theory]
    [InlineData(0, 1, 0)]
    [InlineData(1.75e9, 60, 1e9)]
    [InlineData(1.75e9, 60, 1e15)]
    [InlineData(1.75e12, 60_000, 1e9)]
    [InlineData(1.75e12, 60_000, 1e15)]
    [InlineData(1.75e12, 2, 1e4)]
    [InlineData(1.75e12, 2, 1e6)]
    public void APermutationTestOfASteepSlopeKeepsItsTies(double origin, double step, double slope)
    {
        // Of the 120 orders, 14 have at least the original F. The rounding of the steeper slope first leaves a part of the means
        // that is many times as large as the residuals. The exact values come from rational arithmetic in Python.
        var test = CompareFiveRows(origin, step, slope);
        Assert.True(test.IsExact);
        Assert.Equal(81.0 / 7, test.Statistic, 1e-9);
        Assert.Equal(14, test.Extreme);
    }

    [Fact]
    public void APermutationTestMarksOrdersThatRoundingCannotDecide()
    {
        // Two columns of Unix times in milliseconds that are only a few apart. Without a constant, a shift of the times would change
        // the model. In rational arithmetic in Python, 100 of the 120 orders have at least the observed F, and some tie with it.
        // Rounding moves one of those further below it than the allowance for ties.
        var design = TwoTimes([8, 11, 9, 9, 4], [5, 8, 4, 4, 10], [0, 0, 2, 2, 1]);
        HasUndecidedOrders(CompareOrders(design, "x", [8, 13, 10, 14, 6], PermutationScheme.FreedmanLane), 100);
    }

    [Fact]
    public void APermutationTestDoesNotTrustTiesThatAreOnlyRounding()
    {
        // The observed F is 1.8e24, but the rounding of these times leaves residuals that make it about 6e7. Some orders have the
        // same F as that only by chance. In rational arithmetic in Python, 2 of the 120 orders have at least the observed F.
        var design = TwoTimes([0, 5, 3, 5, 2], [3, 6, 6, 8, 3], [1, 0, 1, 0, 0]);
        HasUndecidedOrders(CompareOrders(design, "x", [2, 4, 2, 7, 4], PermutationScheme.FreedmanLane), 2);
    }

    [Fact]
    public void APermutationThatTheLargerModelFitsExactlyIsNotCountedAsSmaller()
    {
        // The larger model fits the original order and 35 others exactly. Rounding leaves residuals in some of these fits, so F is
        // about 1e28 and not infinite. The count comes from rational arithmetic in Python.
        double[] time = [5, 10, 2, 2, 10];
        var design = new DesignMatrixBuilder(5).Intercept().Continuous("t", time)
            .Continuous("square", Array.ConvertAll(time, value => value * value)).Continuous("x", [0, 0, 2, 2, 1]).Build();
        var test = CompareOrders(design, "x", [3, -2, 2006, 2006, 1001], PermutationScheme.FreedmanLane);
        Assert.Equal(double.PositiveInfinity, test.Statistic);
        HasUndecidedOrders(test, 36);
    }

    [Theory]
    [InlineData(0, 1)]
    [InlineData(1.75e9, 1)]
    [InlineData(1.75e9, 3)]
    [InlineData(1.75e12, 1)]
    public void APermutationTestWithAColumnOfOnesKeepsTheTiesOfLargeTimes(double origin, double constant)
    {
        // The column is not an intercept term, so the solver does not measure the times from their own origin. The exact values come
        // from rational arithmetic in Python.
        Check("x", [5, 9, 7, 5, 4], [1, 3, -2, 2, 2], PermutationScheme.FreedmanLane, 64.0 / 79, 60);
        Check("t", [5, 9, 7, 5, 4], [1, 3, -2, 2, 2], PermutationScheme.FreedmanLane, 120_000_000.0 / 37, 2);
        Check("t", [6, 6, 6, 9, 2], [-3, 1, 3, 1, 3], PermutationScheme.ExchangeableResponses, 288_114_030.0 / 83, 6);

        void Check(string term, double[] time, double[] rest, PermutationScheme scheme, double statistic, int extreme)
        {
            var builder = new DesignMatrixBuilder().Continuous("constant", [constant, constant, constant, constant, constant])
                .Continuous("t", Array.ConvertAll(time, value => origin + value));
            var design = (term == "x" ? builder.Continuous("x", [0, 2, 2, 1, 0]) : builder).Build();
            var test = CompareOrders(design, term, rest.Zip(time, (a, b) => a + 1000 * b).ToArray(), scheme);
            Assert.Equal(1, test.Statistic / statistic, 1e-9);
            Assert.Equal(extreme, test.Extreme);
        }
    }

    [Theory]
    [InlineData(0, 1.0111656636047, 44)]
    [InlineData(2000, 2.5274095145836, 25)]
    [InlineData(1.75e9, 2.5312499956004, 25)]
    public void APermutationTestWithoutAConstantDependsOnTheOrigin(double origin, double statistic, int extreme)
    {
        // The other column is 1 only for the first group, so a shift of the times would change the model. The exact values come from
        // rational arithmetic in Python.
        var design = new DesignMatrixBuilder().Continuous("first", [1, 0, 1, 0, 1])
            .Continuous("t", Array.ConvertAll([3, 3, 3, 4, 2], value => origin + value)).Continuous("x", [2, 0, 1, 1, 0]).Build();
        var test = CompareOrders(design, "x", [7, 8, -1, 6, -3], PermutationScheme.FreedmanLane);
        Assert.Equal(statistic, test.Statistic, 1e-9);
        Assert.Equal(extreme, test.Extreme);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1L << 40)]
    public void APermutationTestOfResponsesWithALargeMeanKeepsItsTies(double level)
    {
        // The test permutes the responses, and rounding of their mean moves each fit by about 1e-4 residual standard deviations.
        var design = new DesignMatrixBuilder().Continuous("ones", [1, 1, 1, 1, 1]).Continuous("x", [1, 0, 1, 1, 2]).Build();
        var test = CompareOrders(design, "x", Array.ConvertAll([2, 0, 0, 2, 4], value => level + value),
            PermutationScheme.ExchangeableResponses);
        Assert.Equal(7.5, test.Statistic, 1e-9);
        Assert.Equal(24, test.Extreme);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1.75e9)]
    public void APermutationTestRefusesResponsesThatAreExactApartFromRounding(double origin)
    {
        // The responses are 2 + 1.1t, so the smaller model leaves only the rounding of these decimal numbers.
        var design = new DesignMatrixBuilder().Continuous("ones", [1, 1, 1, 1, 1, 1])
            .Continuous("t", Array.ConvertAll([0, 3, 4, 6, 9, 11], value => origin + value)).Continuous("x", [0, 1, 0, 2, 1, 0]).Build();
        IsRefused(() => CompareOrders(design, "x", [2, 5.3, 6.4, 8.6, 11.9, 14.1], PermutationScheme.FreedmanLane));
    }

    [Theory]
    [InlineData(1125899906842624, 0.375)]
    [InlineData(-4503599627370496, 0.375)]
    [InlineData(-0.375, 72057594037927936)]
    public void APermutationTestAllowsForTheRoundingOfTheResidualsItPermutes(double mean, double offset)
    {
        // Exact fractions give an infinite F for this order and for one other. Rounding of the permuted residuals makes the other F
        // about 1e27, which is not a smaller F but one that could be infinite.
        double[] y = [10, 10, 15, 15, 10, 15];
        var design = new DesignMatrixBuilder().Continuous("a", [1, 0, 1, 0, 1, 0]).Continuous("b", [0, 1, 0, 1, 0, 1])
            .Continuous("t", [2, 2, 1, 3, 3, 3]).Continuous("u", [3, 3, 0, 3, 0, 2]).Continuous("x", [2, 2, 3, 3, 2, 3]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian(Array.ConvertAll(y, v => v + mean)), Link.Identity,
            Offset.Fixed([offset, offset, offset, offset, offset, offset]));
        var small = GeneralizedLinearModel.Fit(spec.Without(design.Schema.Term("x")), Token).GetFitOrThrow();
        var test = RegressionPermutationTest.Compare(small, spec, 720, 5, scheme: PermutationScheme.FreedmanLane,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(2, test.Extreme + test.Failed);
    }

    // The columns of the larger model, the responses, the blocks, and how many of the orders have at least the observed F in rational
    // arithmetic in Python. The last column is tested.
    public static TheoryData<double[][], double[], int[], int, int> OrdersThatNeedBounds => new()
    {
        // The other order has the same F, but the smaller model leaves only 1/17 of the length of the permuted residuals.
        {
            [[1750000000005, 1750000000001, 1750000000005, 1750000000005],
                [1750000000001, 1750000000001, 1750000000000, 1750000000000], [0, 2, 1, 2]],
            [3, 0, 1, 1], [0, 0, 1, 2], 2, 2
        },
        // F is smaller for the other order, by a part of 4e-9. Rounding of the residuals makes the two the same.
        {
            [[1750000002, 1750000005, 1750000005, 1750000005], [1750000000, 1750000002, 1750000003, 1750000003], [1, 0, 2, 1]],
            [32771, 49155, 32768, 32771], [0, 1, 2, 0], 1, 2
        },
        // The columns repeat each other nearly as closely as FitGaussian allows.
        { [[1, 2, 3, 4], [4e11, 8e11 + 1, 12e11, 16e11]], [1, 2, 3, 2], [0, 0, 1, 2], 1, 2 },
        // One order has an F of 0, but rounding along the columns of the smaller model makes it larger than the observed one.
        {
            [[1, 2, 0, 1], [1000000000, 2000000001, 1, 1000000001], [1, 2, 1, 1]],
            [2, 32770, 49154, 49152], [0, 0, 0, 0], 20, 24
        },
        // Rounding makes the observed F smaller, by a part of 0.0014. Two other orders have an F between the exact one and that.
        {
            [[1750000003, 1750000002, 1750000004, 1750000002], [1750000002, 1750000003, 1750000001, 1750000001], [2, 0, 2, 0]],
            [2000002, 0, 2000002, 2], [0, 0, 0, 0], 2, 24
        },
        // The larger model fits two orders exactly. It leaves no residuals in the original one, but rounding leaves some in the other.
        { [[2, 3, 4, 0], [2000001, 3000001, 4000001, 0]], [2000004, 3000004, 4000004, 0], [0, 0, 0, 0], 2, 24 },
    };

    [Theory]
    [MemberData(nameof(OrdersThatNeedBounds))]
    public void ThePValueBoundsOfAPermutationTestHoldTheExactPValue(double[][] columns, double[] response, int[] blocks, int extreme,
        int orders)
    {
        ArgumentNullException.ThrowIfNull(columns);
        var builder = new DesignMatrixBuilder();
        for (var j = 0; j < columns.Length; j++)
        {
            builder.Continuous($"x{j}", columns[j]);
        }

        var design = builder.Build();
        var spec = new RegressionSpec(design, Response.Gaussian(response), Link.Identity);
        var small = GeneralizedLinearModel.Fit(
            spec.Without(design.Schema.Term($"x{columns.Length - 1}")), Token).GetFitOrThrow();
        var test = RegressionPermutationTest.Compare(small, spec, 24, 5, blocks, PermutationScheme.FreedmanLane,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(orders, test.Permutations);
        Assert.InRange((double)extreme / orders, test.LowerBound, test.UpperBound);
        // The original order always counts.
        Assert.InRange(test.Extreme, 1, orders);
        Assert.Equal(test.Statistic, test.Statistics[0]);
    }

    [Theory]
    [InlineData(PermutationScheme.ExchangeableResponses)]
    [InlineData(PermutationScheme.FreedmanLane)]
    public void APermutationTestCountsAnExchangeOfIdenticalRowsAsATie(PermutationScheme scheme)
    {
        // F is so large that rounding could hide a difference between two orders. The last two rows have the same time, so an exchange
        // of these cannot change F. In rational arithmetic in Python, no other order has at least the observed F.
        var design = new DesignMatrixBuilder().Intercept().Continuous("time", [0, 1, 2, 3, 3]).Build();
        var test = CompareOrders(design, "time", [1, 1000000, 2000002, 3000001, 3000003], scheme);
        Assert.Equal((2, 0), (test.Extreme, test.Failed));
    }

    [Fact]
    public void APermutationTestRefusesAnExactFitWithRoundedResiduals()
    {
        // The responses less the offsets are -0.375 in every row, which is exact. The fit leaves residuals of about 1e-17, and an F
        // of these says nothing.
        var design = new DesignMatrixBuilder().Continuous("ones", [1, 1, 1, 1, 1]).Continuous("t", [2, 0, 2, 3, 1])
            .Continuous("x", [3, 2, 3, 3, 2]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian(new double[5]), Link.Identity,
            Offset.Fixed([0.375, 0.375, 0.375, 0.375, 0.375]));
        var small = GeneralizedLinearModel.Fit(spec.Without(design.Schema.Term("x")), Token).GetFitOrThrow();
        IsRefused(() => RegressionPermutationTest.Compare(small, spec, 120, 5, scheme: PermutationScheme.FreedmanLane,
            cancellationToken: TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData(PermutationScheme.ExchangeableResponses)]
    [InlineData(PermutationScheme.FreedmanLane)]
    public void APermutationTestAcceptsALargeOffsetThatIsTheSameInEveryRow(PermutationScheme scheme)
    {
        // One rounding step of this offset is longer than the residuals, but its error would be the same in every row.
        var design = new DesignMatrixBuilder().Continuous("ones", [1, 1, 1, 1, 1]).Continuous("x", [1, 0, 1, 1, 2]).Build();
        var offset = Offset.Fixed(Enumerable.Repeat((double)(1L << 56), 5).ToArray());
        var spec = new RegressionSpec(design, Response.Gaussian([2d, 0, 0, 2, 4]), Link.Identity, offset);
        var small = GeneralizedLinearModel.Fit(spec.Without(design.Schema.Term("x")), Token).GetFitOrThrow();
        var test = RegressionPermutationTest.Compare(small, spec, 120, 5, scheme: scheme,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(7.5, test.Statistic, 1e-9);
        Assert.Equal(24, test.Extreme);
    }

    [Theory]
    [InlineData(PermutationScheme.ExchangeableResponses)]
    [InlineData(PermutationScheme.FreedmanLane)]
    public void APermutationTestOfATrendWithALargeOriginKeepsItsTies(PermutationScheme scheme)
    {
        // The response rises and falls equally well, so 8 of the 120 orders have at least the original F of 25.
        // Shifting the times requires recognizing the column of ones as a constant.
        double[] step = [0, 1, 2, 3, 4];
        double[] rest = [0, 0, 2, 2, 4];
        Assert.Equal(8, Compare(0, 0).Extreme);
        var far = Compare(1e12, 1L << 52);
        Assert.Equal(25, far.Statistic, 1e-9);
        Assert.Equal(8, far.Extreme);

        RegressionPermutationTest Compare(double origin, double level)
        {
            var design = new DesignMatrixBuilder().Continuous("ones", [1, 1, 1, 1, 1])
                .Continuous("t", Array.ConvertAll(step, value => origin + value)).Build();
            var spec = new RegressionSpec(design, Response.Gaussian(Array.ConvertAll(rest, value => level + value)), Link.Identity);
            var small = GeneralizedLinearModel.Fit(spec.Without(design.Schema.Term("t"))).GetFitOrThrow();
            return RegressionPermutationTest.Compare(small, spec, 120, 5, scheme: scheme,
                cancellationToken: TestContext.Current.CancellationToken);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1L << 52)]
    public void APermutationThatTheSmallerModelFitsExactlyIsUndefined(double level)
    {
        // Two of the 24 orders of the residuals, -3 -1 1 3 and its reverse, lie on a line. The counts come from rational arithmetic
        // in Python.
        double[] rest = [-1, 3, -3, 1];
        var design = new DesignMatrixBuilder().Continuous("ones", [1, 1, 1, 1]).Continuous("t", [1, 2, 3, 4])
            .Continuous("x", [0, 0, 0, 1]).Build();
        HasUndefinedOrders(design, Array.ConvertAll(rest, value => level + value), 0.2, 20, 2);
    }

    [Fact]
    public void AnUndefinedPermutationDoesNotCountIfTheObservedStatisticIsZero()
    {
        // The counts come from rational arithmetic in Python.
        var design = new DesignMatrixBuilder().Continuous("ones", [1, 1, 1, 1]).Continuous("t", [2000, 2003, 2003, 2000])
            .Continuous("x", [0, 0, 1, 1]).Build();
        HasUndefinedOrders(design, [2, 1, 2, 1], 0, 16, 8);
    }

    [Fact]
    public void APermutationTestAllowsForTheRoundingOfModerateMeans()
    {
        // The means are too small to be left out. Their rounding keeps the smaller model from an exact fit of the second order, for
        // which F is 0/0 in rational arithmetic in Python.
        var design = new DesignMatrixBuilder().Continuous("ones", [1, 1, 1, 1]).Continuous("t", [1, 4, 5, 4])
            .Continuous("x", [2, 0, 1, 0]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian([1, 3000, 4003, 3002]), Link.Identity);
        var small = GeneralizedLinearModel.Fit(spec.Without(design.Schema.Term("x")), Token).GetFitOrThrow();
        var test = RegressionPermutationTest.Compare(small, spec, 2, 5, [0, 0, 2, 3], PermutationScheme.FreedmanLane,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal((1, 1), (test.Extreme, test.Failed));
    }

    [Theory]
    [InlineData(0, 1, 0)]
    [InlineData(1.75e9, 60, 1e9)]
    [InlineData(1.75e9, 60, 1e15)]
    [InlineData(1.75e12, 60_000, 1e15)]
    public void APermutationThatRoundingKeepsFromAnExactFitIsUndefined(double origin, double step, double slope)
    {
        // Rounding leaves residuals that are not 0 in the exact fit of the smaller model. The counts come from rational arithmetic
        // in Python.
        double[] time = [2, 1, 3, 2, 5, 0];
        double[] rest = [-3, -3, -3, 1, 1, -3];
        var design = new DesignMatrixBuilder().Continuous("first", [1, 0, 1, 0, 1, 0]).Continuous("second", [0, 1, 0, 1, 0, 1])
            .Continuous("t", Array.ConvertAll(time, value => origin + step * value)).Continuous("x", [1, 2, 2, 1, 0, 2]).Build();
        HasUndefinedOrders(design, rest.Zip(time, (a, b) => a + slope * b).ToArray(), 49.0 / 15, 158, 1);
    }

    [Theory]
    [InlineData(PermutationScheme.ExchangeableResponses, 1e4)]
    [InlineData(PermutationScheme.ExchangeableResponses, 1e6)]
    [InlineData(PermutationScheme.ExchangeableResponses, 1e8)]
    [InlineData(PermutationScheme.FreedmanLane, 1e4)]
    [InlineData(PermutationScheme.FreedmanLane, 1e6)]
    [InlineData(PermutationScheme.FreedmanLane, 1e8)]
    public void APermutationTestCountsTheOriginalOrder(PermutationScheme scheme, double slope)
    {
        // The slope is the term that is tested, so the statistic is very large and the test accepts more rounding. The fit has
        // a second number for each coefficient, but the permutations do not. The original order must still tie with itself.
        const int Rows = 6;
        var design = new DesignMatrixBuilder().Continuous("constant", [1, 1, 1, 1, 1, 1])
            .Continuous("t", Enumerable.Range(0, Rows).Select(i => Origin + i).ToArray()).Build();
        var spec = new RegressionSpec(design, Response.Gaussian(Steep(slope).AsSpan(0, Rows)), Link.Identity);
        var small = GeneralizedLinearModel.Fit(spec.Without(design.Schema.Term("t")), Token).GetFitOrThrow();
        var test = RegressionPermutationTest.Compare(small, spec, 720, 5, scheme: scheme,
            cancellationToken: TestContext.Current.CancellationToken);

        // Of the 720 orders, only the original and its reverse follow a line this closely, and their statistics are equal. With the
        // largest slope, rounding can separate them, so the test must then mark the reverse as undecided.
        Assert.True(test.IsExact);
        Assert.Equal(test.Statistic, test.Statistics[0]);
        Assert.InRange(test.LowerBound, 1.0 / 720, 2.0 / 720);
        Assert.Equal(2.0 / 720, test.UpperBound);
    }

    [Fact]
    public void APermutationTestChecksTheFitsThatItRepeats()
    {
        // The larger model fits almost exactly. With a second number for each coefficient, F is infinite. The permutations have no
        // second number, and with the largest times their rounding would give an F of about 1389 for the original order if they did
        // not measure the times from their own origin.
        double[] y = [4.0000039999999996e-15, 1000001, 2000002, 3000005.000002, 4000004, 5000005];
        foreach (var origin in (double[])[0, 1e6, 1_000_000_009, 1e11])
        {
            var test = Compare(origin);
            Assert.True(test.Statistic > 1e29);
            Assert.Equal(1.0 / 720, test.PValue);
        }

        RegressionPermutationTest Compare(double origin)
        {
            var design = new DesignMatrixBuilder().Continuous("constant", [1, 1, 1, 1, 1, 1])
                .Continuous("t", Enumerable.Range(0, 6).Select(i => origin + i).ToArray())
                .Continuous("fourth", [0, 0, 0, 1, 0, 0]).Build();
            var spec = new RegressionSpec(design, Response.Gaussian(y), Link.Identity);
            var small = GeneralizedLinearModel.Fit(spec.Without(design.Schema.Term("fourth"))).GetFitOrThrow();
            return RegressionPermutationTest.Compare(small, spec, 720, 5, scheme: PermutationScheme.FreedmanLane,
                cancellationToken: TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public void AParametricBootstrapChecksOnlyTheObservedFits()
    {
        // The fits are just below the limit, so many of the simulated ones are above it.
        var extra = Enumerable.Range(0, Count).Select(i => i * 0.5698402909980532 % 1).ToArray();
        var design = Groups(Origin, extra: extra);
        var slope = 1000 * 0.0045 / Fit(design, Steep(1000)).Movement;
        var expected = Compare(Groups(0, extra: extra));
        var actual = Compare(design);
        Assert.Equal(0, actual.Failed);
        Assert.Equal(expected.PValue, actual.PValue);

        ParametricBootstrapTest Compare(DesignMatrix rows)
        {
            var full = Fit(rows, Steep(slope));
            var reduced = GeneralizedLinearModel.FitGaussian(full.Specification.Without(rows.Schema.Term("extra"))).GetFitOrThrow();
            return ParametricBootstrapTest.Compare(reduced, full, 199, 3, cancellationToken: TestContext.Current.CancellationToken);
        }
    }

    [Fact]
    public void AParametricBootstrapOfASteepSlopeHasTheRightStatistics()
    {
        // The observed fits need a second number for each coefficient. The simulated ones do not, because they have no slope.
        var extra = Enumerable.Range(0, Count).Select(i => i * 0.5698402909980532 % 1).ToArray();
        var expected = Compare(0);
        var actual = Compare(Origin);
        Assert.Equal(0, actual.Failed);
        Assert.Equal(expected.PValue, actual.PValue);
        for (var i = 0; i < expected.Replicates.Count; i++)
        {
            Assert.Equal(expected.Replicates[i].Statistic, actual.Replicates[i].Statistic, 0.01);
        }

        ParametricBootstrapTest Compare(double origin)
        {
            var full = Fit(Groups(origin, extra: extra), Steep(1e6));
            var reduced = GeneralizedLinearModel.FitGaussian(full.Specification.Without(full.Schema.Term("extra"))).GetFitOrThrow();
            Assert.Equal(origin != 0, full.IsCorrected);
            return ParametricBootstrapTest.Compare(reduced, full, 199, 3, cancellationToken: TestContext.Current.CancellationToken);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void AParametricBootstrapDoesNotDependOnALargeTermOfBothModels(double offset)
    {
        // The responses are whole numbers of about 2⁵², so every one is exact. But the means of the smaller model are not whole.
        // A simulated response of that size would round them to 1 and 2, which puts part of z into the null model.
        const int Rows = 256;
        var z = Enumerable.Range(0, Rows).Select(i => i < Rows / 2 ? 0.0 : 1).ToArray();
        var design = new DesignMatrixBuilder().Continuous("x", z.Select(value => 1 + value / 2).ToArray()).Continuous("z", z).Build();
        var expected = Compare(0);
        var actual = Compare(Math.ScaleB(1, 52));
        Assert.Equal(9.76923076923077, actual.Statistic, 1e-9);
        Assert.Equal(0, actual.Failed);
        Assert.Equal(expected.PValue, actual.PValue);
        for (var i = 0; i < expected.Replicates.Count; i++)
        {
            Assert.Equal(expected.Replicates[i].Statistic, actual.Replicates[i].Statistic, 1e-9);
        }

        ParametricBootstrapTest Compare(double slope)
        {
            var y = z.Select((value, i) => slope * (1 + value / 2) + 1 + value + (i % 2 == 0 ? 1 : -1) + offset * value).ToArray();
            var full = Fit(design, y, z.Select(value => offset * value).ToArray());
            var reduced = GeneralizedLinearModel.FitGaussian(full.Specification.Without(design.Schema.Term("z"))).GetFitOrThrow();
            return ParametricBootstrapTest.Compare(reduced, full, 199, 3, cancellationToken: TestContext.Current.CancellationToken);
        }
    }

    // The exact values come from rational arithmetic in Python on the same doubles.
    [Theory]
    [InlineData(1e4, 1.964694401673948, 0.1423997286358427)]
    [InlineData(1e5, 1.924461567267203, 0.14546956330506214)]
    [InlineData(3e5, 1.9226459871173074, 0.1461997637721371)]
    [InlineData(1e6, 1.3566341589514674, 0.1848831059299847)]
    public void SubtractingAnOffsetLosesNoDigits(double slope, double statistic, double deviation)
    {
        // The response minus the offset is not a double. The rounding is up to 0.7 of a residual standard deviation.
        var part = Enumerable.Range(0, Count).Select(i => i * 0.5698402909980532 % 1).ToArray();
        var offset = Enumerable.Range(0, Count).Select(i => 0.1 * (i * 0.7548776662466927 % 1)).ToArray();
        var y = offset.Select((value, i) => slope * (Origin + i) + value + 0.5 * (i * 0.41421356237309503 % 1)).ToArray();
        var time = Enumerable.Range(0, Count).Select(i => Origin + i).ToArray();
        var fit = Fit(new DesignMatrixBuilder().Continuous("t", time).Continuous("part", part).Build(), y, offset);
        Assert.Equal(deviation, fit.ResidualStandardDeviation, 1e-6);
        Assert.Equal(statistic, fit.GetCoefficientTest(1).Statistic, 0.001);
        Assert.Equal(statistic, Reload(fit).GetCoefficientTest(1).Statistic, 0.001);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APairsBootstrapKeepsTheDigitsOfEachContrast(bool intercept)
    {
        // The replicates use the rounded coefficients, so the terms of a mean at a time cancel even with an intercept.
        double[] row = intercept ? [1, 0, 0, Middle] : [-1, 1, 0, 0];
        double[] near = intercept ? [1, 0, 0, 20] : row;
        foreach (var slope in new[] { 1, 1e6, 1e12, 1e14 })
        {
            var y = Steep(slope);
            var expected = Interval(Groups(0, intercept), WithoutSlope(y, slope), near);
            HasInterval(expected, Interval(Groups(Origin, intercept), y, row), intercept ? 20 * slope : 0);
        }

        static BootstrapResult Interval(DesignMatrix design, double[] y, double[] weights) =>
            Bootstrap(Fit(design, y), Contrast.Linear(design.Schema, weights))[0];
    }

    // Without the more accurate refits, the first two gave a standard error that was 1.6% or 2.5% too large on some processors.
    [Theory]
    [InlineData(1085510764353, 1750074817)]
    [InlineData(932119453672, 1750603615)]
    [InlineData(1e6, Origin)]
    [InlineData(1e6, 1000 * Origin)]
    [InlineData(1e12, Origin)]
    [InlineData(1e13, Origin)]
    [InlineData(1e14, Origin)]
    public void APairsBootstrapOfASteepSlopeIsRight(double slope, double origin)
    {
        var y = Steep(slope);
        var steep = Fit(Groups(origin), y);
        var flat = Fit(Groups(0), WithoutSlope(y, slope));
        foreach (var method in Enum.GetValues<BootstrapIntervalMethod>())
        {
            var actual = Resample(steep, method);
            HasInterval(Resample(flat, method).Intervals[3], actual.Intervals[3], slope);

            // The replicates are those of the interval. Their own rounding can hide the noise if the slope is steeper.
            if (slope <= 1e12)
            {
                var estimates = actual.Replicates.Select(replicate => replicate.Estimates[3] - slope).ToArray();
                Assert.Equal(1, Stats.StandardDeviation(estimates) / actual.Intervals[3].StandardError, 0.001);
            }
        }

        static PairsBootstrap Resample(GaussianFit fit, BootstrapIntervalMethod method) =>
            PairsBootstrap.ConfidenceIntervals(fit, 99, 8, method: method, cancellationToken: TestContext.Current.CancellationToken);
    }

    [Theory]
    [InlineData(false, BootstrapIntervalMethod.Percentile)]
    [InlineData(true, BootstrapIntervalMethod.Percentile)]
    [InlineData(false, BootstrapIntervalMethod.Basic)]
    [InlineData(true, BootstrapIntervalMethod.Basic)]
    public void ABlockBootstrapKeepsTheDigitsOfEachContrast(bool intercept, BootstrapIntervalMethod method)
    {
        // The contrasts are those of the pairs bootstrap, whose refits lose the same digits.
        double[] row = intercept ? [1, 0, 0, Middle] : [-1, 1, 0, 0];
        double[] near = intercept ? [1, 0, 0, 20] : row;
        foreach (var slope in new[] { 1, 1e6, 1e12, 1e14 })
        {
            var y = Steep(slope);
            var expected = Interval(Groups(0, intercept), WithoutSlope(y, slope), near);
            var actual = Interval(Groups(Origin, intercept), y, row);
            HasInterval(expected, actual, intercept ? 20 * slope : 0);
            Assert.Equal(4, actual.BlockLength);
        }

        BootstrapResult Interval(DesignMatrix design, double[] y, double[] weights) =>
            Blocks(Fit(design, y), Contrast.Linear(design.Schema, weights), method)[0];
    }

    [Fact]
    public void ABlockBootstrapRefusesRefitsThatNoCorrectionHelps()
    {
        // The pairs bootstrap refuses the same fit. The groups have means of about 1e21.
        IsRefused(() => Blocks(Fit(Groups(1000 * Origin), Steep(1e9)), null, BootstrapIntervalMethod.Percentile));
        Assert.True(Blocks(Fit(Groups(0), Steep(1e9)), null, BootstrapIntervalMethod.Percentile)[3].StandardError > 0);
    }

    private static IReadOnlyList<BootstrapResult> Blocks(GaussianFit fit, Contrast? contrast, BootstrapIntervalMethod method) =>
        BlockBootstrap.ConfidenceIntervals(fit, CosineErrorTests.Months(fit.ObservationCount), 4, 99, 8, contrast, method: method,
            cancellationToken: TestContext.Current.CancellationToken).Intervals;

    [Fact]
    public void AnEstimateIsWithinItsErrorLimit()
    {
        // The slope is a whole number, so the fit to the noise alone gives the difference from it.
        var needed = 0;
        for (var slope = 1.0; slope < 1e15; slope *= 10)
        {
            var y = Steep(slope);
            var errors = new double[1];
            var fit = Fit(Groups(Origin), y);
            var flat = Fit(Groups(0), WithoutSlope(y, slope));
            var row = Contrast.Linear(fit.Schema, [0, 0, 0, 1]);
            var expected = flat.Coefficients[3];
            var difference = fit.EstimateDifferences(row, [slope], errors)[0];
            var rounding = 1e-15 * Math.Abs(expected);
            Assert.Equal(expected, difference, errors[0] + rounding);
            Assert.InRange(errors[0], 0, 0.01 * flat.GetCoefficientTest(3).StandardError);
            needed += Math.Abs(fit.Coefficients[3] - slope - expected) > errors[0] + rounding ? 1 : 0;
        }

        // The rounded coefficient is not always that near.
        Assert.True(needed > 0);
    }

    [Fact]
    public void APairsBootstrapCountsTheReplicatesOnEachSide()
    {
        // The last row has nearly all of the influence. The replicates that have it are very close to each other, and rounding
        // took some of them to the other side of the estimate. The lower limit was then 0.15 standard errors too high.
        const double Far = 1e7;
        const double Slope = 1e7;
        var y = Steep(Slope);
        y[^1] += Slope * Far + 1e10;
        var flat = WithoutSlope(y, Slope);
        flat[^1] -= Slope * Far;
        HasInterval(Interval(0, flat), Interval(Origin, y), 20 * Slope);

        static BootstrapResult Interval(double origin, double[] response)
        {
            var fit = Fit(Groups(origin, last: Far), response);
            return PairsBootstrap.ConfidenceIntervals(fit, 99, 8, Contrast.Linear(fit.Schema, [1, 0, 0, origin + 20]),
                method: BootstrapIntervalMethod.BiasCorrectedAndAccelerated,
                cancellationToken: TestContext.Current.CancellationToken).Intervals[0];
        }
    }

    [Fact]
    public void APairsBootstrapCountsEachSideDespiteALargeResponse()
    {
        // The response of the last row is about 1e16. Its rounding is far larger than the distances between the replicates that
        // have the row, but nearly the same in all of them. The other responses are whole numbers, which have no rounding.
        // So the sides of these replicates count. Rounding the coefficients moved a limit by 0.1 standard errors.
        const double Slope = 1e6;
        double[] x = [.. Enumerable.Range(0, 23), 1e10 + 7];
        var noise = x.Select((_, i) => (double)((7 * i * i + i / 3) % 5 + i % 2)).ToArray();
        HasInterval(Interval(0, noise), Interval(1e6, [.. noise.Select((value, i) => value + Slope * x[i])]), 20 * Slope);

        BootstrapResult Interval(double origin, double[] response)
        {
            var fit = Fit(TwoColumns([.. x.Select(value => value + origin)]), response);
            return PairsBootstrap.ConfidenceIntervals(fit, 99, 7, Contrast.Linear(fit.Schema, [1, origin + 20]),
                method: BootstrapIntervalMethod.BiasCorrectedAndAccelerated,
                cancellationToken: TestContext.Current.CancellationToken).Intervals[0];
        }
    }

    [Fact]
    public void APairsBootstrapRefusesALimitThatDependsOnATie()
    {
        // With so few rows, some samples have each row once. Their estimate is equal to that of the data, and BCa counts it as
        // half below. Rounding separates the two, and the other methods do not count.
        const int Rows = 6;
        const double Slope = 1e6;
        var y = Steep(Slope).AsSpan(0, Rows).ToArray();
        var flat = WithoutSlope(y, Slope);
        HasInterval(Interval(0, flat, BootstrapIntervalMethod.Percentile), Interval(Origin, y, BootstrapIntervalMethod.Percentile),
            3 * Slope);
        Assert.True(double.IsFinite(Interval(0, flat, BootstrapIntervalMethod.BiasCorrectedAndAccelerated).Lower));
        IsRefused(() => Interval(Origin, y, BootstrapIntervalMethod.BiasCorrectedAndAccelerated));

        static BootstrapResult Interval(double origin, double[] response, BootstrapIntervalMethod method)
        {
            var fit = Fit(Line(origin, Rows), response);
            return PairsBootstrap.ConfidenceIntervals(fit, 99, 8, Contrast.Linear(fit.Schema, [1, origin + 3]), method: method,
                cancellationToken: TestContext.Current.CancellationToken).Intervals[0];
        }
    }

    [Fact]
    public void APairsBootstrapKeepsPredictorsThatNearlyRepeatEachOther()
    {
        // Replacing one predictor with its difference from the other changes no fitted value, and the slope over the difference is
        // the same. The solver leaves a larger error without that. Only the refits of the last case need a correction for it.
        (double Origin, double Gap, double Slope)[] cases = [(0, 1e-6, 1), (0, 1e-10, 1), (0, 3e-11, 1), (Origin, 0.006125, 3000)];
        foreach (var (origin, gap, slope) in cases)
        {
            var y = Steep(slope);
            var second = Enumerable.Range(0, Count).Select(i => origin + i + gap * (i * 0.5698402909980532 % 1)).ToArray();
            var difference = second.Select((value, i) => value - (origin + i)).ToArray();
            var expected = Bootstrap(Fit(Groups(0, extra: difference), y), null)[4];
            HasInterval(expected, Bootstrap(Fit(Groups(origin, extra: second), y), null)[4], 0);
        }
    }

    [Fact]
    public void APairsBootstrapAcceptsAResponseWithoutNoise()
    {
        // The rounding of the responses is the only noise. Some samples have the same estimate, but which side of it they are on
        // could only move a limit by less than the step between doubles.
        double[] x = [0, 1, 2, 3, 4, 5, 6, 7, 8];
        foreach (var divisor in new[] { 3.0, 7, 9, 10, 11, 13 })
        {
            var fit = Fit(TwoColumns(x), [.. x.Select(value => value / divisor)]);
            foreach (var method in Enum.GetValues<BootstrapIntervalMethod>())
            {
                var bootstrap = PairsBootstrap.ConfidenceIntervals(fit, 199, 3, method: method,
                    cancellationToken: TestContext.Current.CancellationToken);
                var interval = bootstrap.Intervals[1];
                Assert.InRange(interval.StandardError, 0, 1e-15);

                // BCa has no limits if every fit without one of the rows has the same estimate.
                if (double.IsNaN(interval.Lower))
                {
                    Assert.Single(bootstrap.Jackknife.Select(refit => refit.Estimates![1]).Distinct());
                    continue;
                }

                Assert.Equal(1 / divisor, interval.Lower, 1e-15);
                Assert.Equal(1 / divisor, interval.Upper, 1e-15);
            }
        }
    }

    [Fact]
    public void APairsBootstrapKeepsTheTiesOfAMean()
    {
        // Counting ones gives 425 samples below eight and 187 ties. The delete-one means are symmetric, so
        // the acceleration is zero and the adjusted quantiles fall in the groups with four and twelve ones.
        var token = TestContext.Current.CancellationToken;
        var binary = Fit(Mean(16), [.. Enumerable.Range(0, 16).Select(i => i / 8.0 < 1 ? 0.0 : 1)]);
        var result = PairsBootstrap.ConfidenceIntervals(binary, 999, 8,
            method: BootstrapIntervalMethod.BiasCorrectedAndAccelerated, cancellationToken: token);
        Assert.Equal(425, result.Replicates.Count(r => r.Estimates[0] < 0.5));
        Assert.Equal(187, result.Replicates.Count(r => r.Estimates[0] == 0.5));
        var interval = result.Intervals[0];
        Assert.Equal(0.25, interval.Lower);
        Assert.Equal(0.75, interval.Upper);

        // Rounded tenths can have different sums although the decimals have the same one. That must not count, so the interval
        // comes from the replicates as they are.
        double[] tenths = [0.1, 0.2, 0.5, 0.3, 0.3, 0.7, 0.6, 0.4, 0.1, 0.6, 0.2];
        foreach (var fit in new[] { Fit(Mean(11), tenths), Fit(TwoColumns([.. Enumerable.Range(0, 11).Select(i => i % 4.0)]), tenths) })
        {
            var bootstrap = PairsBootstrap.ConfidenceIntervals(fit, 199, 8,
                method: BootstrapIntervalMethod.BiasCorrectedAndAccelerated, cancellationToken: token);
            for (var j = 0; j < fit.Rank; j++)
            {
                var expected = Statistics.Bootstrap.ConfidenceIntervalFromReplicates(fit.Coefficients[j],
                    [.. bootstrap.Replicates.Select(refit => refit.Estimates![j])],
                    method: BootstrapIntervalMethod.BiasCorrectedAndAccelerated,
                    jackknife: [.. bootstrap.Jackknife.Select(refit => refit.Estimates![j])]);
                Assert.Equal(expected, bootstrap.Intervals[j]);
            }
        }
    }

    [Fact]
    public void APairsBootstrapOfAMeanKeepsExactTiesWhenItReplacesTheInterval()
    {
        // The larger value occurs 0, 1, 2 or 3 times in 49, 93, 50 and 7 samples. The 93 ties count half.
        // The delete-one means give acceleration 1 / (6 sqrt(6)), so both BCa limits fall in the extreme groups.
        const double Shift = 1e14;
        var fit = Fit(Mean(3), [Shift, Shift, Shift + 1]);
        var result = PairsBootstrap.ConfidenceIntervals(fit, 199, 8, Contrast.Linear(fit.Schema, [2]),
            method: BootstrapIntervalMethod.BiasCorrectedAndAccelerated, cancellationToken: TestContext.Current.CancellationToken);
        var interval = result.Intervals[0];
        Assert.Equal(2 * Math.Sqrt((199.0 * 356 - 214 * 214) / (199 * 198 * 9)), interval.StandardError, 1e-14);
        Assert.Equal(2 * Shift, interval.Lower);
        Assert.Equal(2 * (Shift + 1), interval.Upper);
    }

    [Fact]
    public void AConstantOffsetKeepsTheSpreadOfAPairsBootstrap()
    {
        // The offset takes all the digits of the coefficients that show the spread, but not those of their differences.
        var y = Enumerable.Range(0, 40).Select(i => (double)(i % 5)).ToArray();
        var offset = Enumerable.Repeat(-1e16, 40).ToArray();
        foreach (var design in new[] { Mean(40), TwoColumns([.. Enumerable.Range(0, 40).Select(i => i % 7.0)]) })
        {
            foreach (var method in Enum.GetValues<BootstrapIntervalMethod>())
            {
                BootstrapResult Estimate(double[]? offsets) => PairsBootstrap.ConfidenceIntervals(Fit(design, y, offsets), 99, 8,
                    method: method, cancellationToken: TestContext.Current.CancellationToken).Intervals[0];
                var expected = Estimate(null);
                Assert.InRange(expected.StandardError, 0.1, 1);
                HasInterval(expected, Estimate(offset), 1e16);
            }
        }
    }

    [Fact]
    public void APairsBootstrapOfAMeanNeedsNoResidualDeviation()
    {
        // Without a second row there is no residual deviation. BCa leaves out one of two rows.
        var single = Fit(Mean(1), [1]);
        foreach (var method in new[] { BootstrapIntervalMethod.Percentile, BootstrapIntervalMethod.Basic })
        {
            var result = PairsBootstrap.ConfidenceIntervals(single, 99, 8, method: method,
                cancellationToken: TestContext.Current.CancellationToken);
            Assert.Equal(0, result.Failed);
            Assert.Equal([1, 0, 1, 1], Limits(result.Intervals[0]));
        }

        // In steps of one double the means are 0, 1/2 and 1, with frequencies 18, 53 and 28.
        var next = Math.BitIncrement(1.0);
        var fit = Fit(Mean(2), [1, next]);
        var bootstrap = PairsBootstrap.ConfidenceIntervals(fit, 99, 8, method: BootstrapIntervalMethod.BiasCorrectedAndAccelerated,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(0, bootstrap.FailedJackknife);
        Assert.Equal([next, 1], bootstrap.Jackknife.Select(refit => refit.Estimates![0]));
        Assert.Equal(0.3387774350284213, bootstrap.Intervals[0].StandardError / (next - 1), 1e-14);
        Assert.Equal(1, bootstrap.Intervals[0].Lower);
        Assert.Equal(next, bootstrap.Intervals[0].Upper);

        static double[] Limits(BootstrapResult result) => [result.Estimate, result.StandardError, result.Lower, result.Upper];
    }

    [Fact]
    public void APairsBootstrapRefusesASaturatedRefitThatRoundingChanges()
    {
        // Without one of its three rows, a line passes through the other two. So it has no residuals that show its rounding,
        // which moved a limit by one standard error here.
        double[] noise = [0.75, 0.64, 0.68];
        var near = Fit(Line(0, 3), noise);
        var far = Fit(Line(1e7, 3), [.. noise.Select((value, i) => value + 1e8 * i)]);
        BootstrapResult Estimate(GaussianFit fit, double origin) => PairsBootstrap.ConfidenceIntervals(fit, 3, 1598,
            Contrast.Linear(fit.Schema, [1, origin + 1]), method: BootstrapIntervalMethod.BiasCorrectedAndAccelerated,
            cancellationToken: TestContext.Current.CancellationToken).Intervals[0];
        Assert.True(double.IsFinite(Estimate(near, 0).Lower));
        IsRefused(() => Estimate(far, 1e7));
    }

    [Fact]
    public void APairsBootstrapAcceptsAContrastNearTheLargestDouble()
    {
        // The weight of the scaled column is above the largest double, but the standard error is not.
        var y = Enumerable.Range(0, 100).Select(i => i % 2 == 0 ? 3.0 : -3).ToArray();
        var fit = Fit(new DesignMatrixBuilder().Continuous("one", [.. y.Select(_ => 1.0)]).Build(), y);
        var expected = Bootstrap(fit, null)[0];
        var actual = Bootstrap(fit, Contrast.Linear(fit.Schema, [1e308]))[0];

        // Each coefficient is a sample mean. The 99 sample totals sum to -372 and their squares to 73584.
        var deviation = Math.Sqrt((99.0 * 73584 - 372 * 372) / (99 * 98 * 100 * 100));
        Assert.Equal(deviation, actual.StandardError / 1e308, 1e-14);
        Assert.Equal(-0.513, actual.Lower / 1e308, 1e-14);
        Assert.Equal(0.513, actual.Upper / 1e308, 1e-14);
        Assert.Equal(expected.StandardError, actual.StandardError / 1e308, 1e-12);
        Assert.Equal(expected.Lower, actual.Lower / 1e308, 1e-12);
        Assert.Equal(expected.Upper, actual.Upper / 1e308, 1e-12);

        // The limit for the rounding of the estimate has the same scale.
        var errors = new double[1];
        fit.EstimateDifferences(null, [0], errors);
        var limit = errors[0];
        Assert.InRange(limit, 1e-40, 1e-10);
        foreach (var weight in new[] { 1e308, 1e-200 })
        {
            fit.EstimateDifferences(Contrast.Linear(fit.Schema, [weight]), [0], errors);
            Assert.Equal(1, errors[0] / weight / limit, 1e-9);
        }
    }

    [Fact]
    public void APairsBootstrapAcceptsAGroupWithoutSpread()
    {
        // Only the other groups vary, so nothing but rounding can separate the estimates of the constant group.
        var groups = Enumerable.Range(0, 14).Select(i => i % 3).ToArray();
        var indicators = new DesignMatrixBuilder().Categorical<int>("group", groups, [0, 1, 2], Coding.Indicators()).Build();
        var constant = Fit(indicators, [.. groups.Select((group, i) => group == 2 ? 1.0 : i % 2)]);
        var treatment = new DesignMatrixBuilder().Intercept().Categorical<int>("group", groups, [0, 1, 2]).Build();
        var shifted = Fit(treatment, [.. groups.Select((group, i) => group == 0 ? 0 : i / 13.0)], [.. groups.Select(_ => -1e6)]);
        foreach (var (fit, row, value) in new[] { (constant, 2, 1.0), (shifted, 0, 1e6) })
        {
            var interval = PairsBootstrap.ConfidenceIntervals(fit, 199, 3,
                cancellationToken: TestContext.Current.CancellationToken).Intervals[row];
            Assert.InRange(interval.StandardError, 0, 1e-15 * value);
            Assert.Equal(value, interval.Lower, 1e-15 * value);
            Assert.Equal(value, interval.Upper, 1e-15 * value);
        }
    }

    [Fact]
    public void APairsBootstrapOfCountsDoesNotTakeRoundingForNoSpread()
    {
        // The two terms of the estimate are about 4e8 and cancel. Two refits then often give the same number, although their
        // estimates differ by about 1e-10.
        var t = Enumerable.Range(0, 40).Select(i => 1e9 + i % 2).ToArray();
        var counts = t.Select((_, i) => 1_000_000_000 + i % 2 * 500_000_000 + i % 3).ToArray();
        var fit = GeneralizedLinearModel.FitPoisson(new RegressionSpec(
            new DesignMatrixBuilder().Intercept().Continuous("t", t).Build(), Response.Poisson(counts), Link.Log)).GetFitOrThrow();
        for (var seed = 1ul; seed < 20; seed++)
        {
            IsRefused(() => PairsBootstrap.ConfidenceIntervals(fit, 2, seed, Contrast.Linear(fit.Schema, [1, 1e9]),
                cancellationToken: TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    public void APairsBootstrapOfOneCoefficientAllowsForTheSolver()
    {
        // One coefficient has no terms that cancel, so rounding it does not matter here. But without an intercept the
        // columns nearly repeat each other, and the solver leaves a larger error. Without a trend and an origin, the resampled
        // rows have the same standard errors.
        var near = Fit(Groups(0), Steep(0));
        var mean = Bootstrap(near, Contrast.Linear(near.Schema, [1, 0, 0, -Origin]))[0].StandardError;
        var trend = Bootstrap(near, null)[3].StandardError;
        foreach (var slope in new[] { 1, 1e6, 1e9 })
        {
            var intervals = Bootstrap(Fit(Groups(Origin), Steep(slope)), null);
            Assert.Equal(1, intervals[0].StandardError / mean, 0.001);
            Assert.Equal(1, intervals[3].StandardError / trend, 0.001);
        }

        // The solver subtracts an origin if there is an intercept.
        Assert.Equal(1, Bootstrap(Fit(Groups(Origin, intercept: true), Steep(1e12)), null)[3].StandardError / trend, 0.01);
    }

    [Fact]
    public void APairsBootstrapRefusesRefitsThatNoCorrectionHelps()
    {
        // A sample of the same two rows fits exactly, so the solver cannot tell the noise from rounding. With this slope, the
        // error that it leaves could be larger than 0.01 standard errors.
        var y = Steep(1e10).AsSpan(0, 6).ToArray();
        IsRefused(() => Bootstrap(Fit(Line(100 * Origin, 6), y), null));
        Assert.True(Bootstrap(Fit(Line(0, 6), y), null)[1].StandardError > 0);

        // The groups have means of about 1e21. Rounding changes some of the refits so much that they have no correction.
        IsRefused(() => Bootstrap(Fit(Groups(1000 * Origin), Steep(1e9)), null));
    }

    [Fact]
    public void APairsBootstrapCorrectsNoRefit()
    {
        // The fit is just below the limit, at 0.00999. Without one of its rows, some fits have smaller residuals and are above.
        // Their coefficients must keep the bits that they have without a correction, so that right intervals keep theirs.
        var design = Groups(Origin);
        var fit = Fit(design, Steep(3.49e3));
        Assert.False(fit.IsCorrected);
        var bootstrap = PairsBootstrap.ConfidenceIntervals(fit, 2, 1, method: BootstrapIntervalMethod.BiasCorrectedAndAccelerated,
            cancellationToken: TestContext.Current.CancellationToken);
        var corrected = 0;
        for (var i = 0; i < Count; i++)
        {
            var spec = fit.Specification.SelectRows(Enumerable.Range(0, Count).Where(row => row != i).ToArray());
            corrected += GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow().IsCorrected ? 1 : 0;
            var plain = LeastSquares.Solve<double, double>(spec.Design.AsTensorSpan(), ((GaussianResponse)spec.Response).Values);
            Assert.Equal(plain.Coefficients.ToArray(), bootstrap.Jackknife[i].Estimates!);
        }

        Assert.InRange(corrected, 1, Count - 1);
    }

    [Theory]
    [InlineData(BootstrapIntervalMethod.Percentile)]
    [InlineData(BootstrapIntervalMethod.Basic)]
    [InlineData(BootstrapIntervalMethod.BiasCorrectedAndAccelerated)]
    public void APairsBootstrapKeepsTheSpreadWhenTheOffsetDominatesTheSum(BootstrapIntervalMethod method)
    {
        // The 99 sample totals sum to 7869 and their squares to 632675. A constant offset leaves their
        // variance unchanged even when the sum of the offsets overflows.
        var y = Enumerable.Range(0, Count).Select(i => (double)(i % 5)).ToArray();
        var expected = Math.Sqrt((99.0 * 632675 - 7869 * 7869) / (99 * 98 * Count * Count));
        foreach (var shift in new[] { 1e30, 1e307 })
        {
            var fit = Fit(Mean(Count), y, Enumerable.Repeat(-shift, Count).ToArray());
            var result = PairsBootstrap.ConfidenceIntervals(fit, 99, 8, method: method,
                cancellationToken: TestContext.Current.CancellationToken);
            Assert.Equal(expected, result.Intervals[0].StandardError, 1e-14);
            Assert.Equal(shift, result.Intervals[0].Lower);
            Assert.Equal(shift, result.Intervals[0].Upper);
        }
    }

    [Fact]
    public void APairsBootstrapOfASaturatedFitReportsItsFailures()
    {
        // Rounding leaves a residual, and there are no residual degrees of freedom. A sample that repeats a row has no fit.
        var fit = Fit(new DesignMatrixBuilder().Intercept().Continuous("x", [0.0, 3]).Build(), [1, 2]);
        Assert.False(fit.HasResidualVariance);
        var result = PairsBootstrap.ConfidenceIntervals(fit, 99, 8, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(46, result.Failed);
        Assert.All(result.Intervals, interval => Assert.True(double.IsNaN(interval.StandardError)));
    }

    [Theory]
    [InlineData(BootstrapIntervalMethod.Percentile)]
    [InlineData(BootstrapIntervalMethod.Basic)]
    [InlineData(BootstrapIntervalMethod.BiasCorrectedAndAccelerated)]
    public void APairsBootstrapChecksTheRefits(BootstrapIntervalMethod method)
    {
        // The slope of all the rows is almost zero. Without the first row it is one, and the terms of the contrast are then
        // 4e12 and -4e12. If the origin is much further away, the columns of such a sample are dependent apart from rounding.
        const double Far = 4e12;
        double[] y = [0, .. Enumerable.Range(0, 40).Select(i => i % 2 == 0 ? 1.06 : -0.94)];
        var expected = Interval(Far);
        Assert.True(expected.StandardError > 0.4);
        HasInterval(expected, Interval(0), 0);

        BootstrapResult Interval(double origin)
        {
            double[] x = [-origin, .. Enumerable.Range(0, 40).Select(i => Far - origin + (i % 2 == 0 ? 1 : -1))];
            var fit = Fit(new DesignMatrixBuilder().Intercept().Continuous("x", x).Build(), y);
            return PairsBootstrap.ConfidenceIntervals(fit, 999, 8, Contrast.Linear(fit.Schema, [1, Far - origin - 1]),
                method: method, cancellationToken: TestContext.Current.CancellationToken).Intervals[0];
        }
    }

    [Fact]
    public void APairsBootstrapChecksTermsThatPartlyCancel()
    {
        // The terms are only 59 times the estimate. But that is 1e13, so its last digits are not far below the noise.
        var steps = Enumerable.Range(-20, 41).ToArray();
        double[] y = [.. steps.Select(i => 1e13 + 3e5 * i + i % 3)];
        var expected = Interval(0);
        Assert.Equal(0.1395, expected.StandardError, 1e-4);
        HasInterval(expected with { Estimate = expected.Estimate - 1e13, Lower = expected.Lower - 1e13, Upper = expected.Upper - 1e13 },
            Interval(1e9), 1e13);

        BootstrapResult Interval(double origin)
        {
            var fit = Fit(new DesignMatrixBuilder().Intercept().Continuous("x", [.. steps.Select(i => origin + i)]).Build(), y);
            return PairsBootstrap.ConfidenceIntervals(fit, 999, 8, Contrast.Linear(fit.Schema, [1, origin]),
                cancellationToken: TestContext.Current.CancellationToken).Intervals[0];
        }
    }

    [Theory]
    [InlineData(100, 101)]
    [InlineData(100.1, 101.1)]
    [InlineData(100.1, 100.1)]
    public void APairsBootstrapOfGroupsThatNeverVaryHasNoWidth(double first, double second)
    {
        // Only the third group has noise. The terms are far larger than the standard error, which is zero.
        var y = Steep(0).Select((value, i) => i % 3 == 0 ? first : i % 3 == 1 ? second : value).ToArray();
        var group = Enumerable.Range(0, Count).Select(i => i % 3).ToArray();
        var fit = Fit(new DesignMatrixBuilder().Categorical<int>("group", group, [0, 1, 2], Coding.Indicators()).Build(), y);
        var interval = Bootstrap(fit, Contrast.Linear(fit.Schema, [-1, 1, 0]))[0];
        Assert.Equal(second - first, interval.Lower, 1e-12);
        Assert.Equal(second - first, interval.Upper, 1e-12);
    }

    [Fact]
    public void ALargeResponseInOneRowDoesNotHideRounding()
    {
        // The rounding of the last response is far larger than the noise. It says nothing about the other rows, whose
        // group means have terms that cancel.
        const double Far = 1e7;
        const double Slope = 1e11;
        var y = Steep(Slope);
        y[^1] += Slope * Far;
        var flat = WithoutSlope(y, Slope);
        flat[^1] -= Slope * Far;
        HasInterval(Interval(0, flat), Interval(Origin, y), 20 * Slope);

        static BootstrapResult Interval(double origin, double[] response)
        {
            var fit = Fit(Groups(origin, intercept: true, last: Far), response);
            return Bootstrap(fit, Contrast.Linear(fit.Schema, [1, 0, 0, origin + 20]))[0];
        }
    }

    [Theory]
    [InlineData(8, 2.6031706038245235e-10)]
    [InlineData(2, 1.882542450527117e-10)]
    public void APairsBootstrapOfCountsChecksForSpreadHiddenByRounding(int seed, double expected)
    {
        // A two-group Poisson fit gives the log mean of the even rows at the first predictor value.
        // The references are sample deviations of log(1 + mean(i % 3) / 1e9) over those rows in each draw.
        // With the predictor far from zero the two rounded terms can give ten identical estimates.
        var counts = Enumerable.Range(0, Count).Select(i => 1_000_000_000 + i % 2 * 500_000_000 + i % 3).ToArray();
        Assert.Equal(expected, Interval(0).StandardError, 0.01 * expected);
        IsRefused(() => Interval(1e9));

        BootstrapResult Interval(double origin)
        {
            var t = Enumerable.Range(0, Count).Select(i => origin + i % 2).ToArray();
            var design = new DesignMatrixBuilder().Intercept().Continuous("t", t).Build();
            var fit = GeneralizedLinearModel.Fit(new RegressionSpec(design, Response.Poisson(counts), Link.Log)).GetFitOrThrow();
            return PairsBootstrap.ConfidenceIntervals(fit, 10, (ulong)seed, Contrast.Linear(fit.Schema, [1, origin]),
                cancellationToken: TestContext.Current.CancellationToken).Intervals[0];
        }
    }

    [Fact]
    public void APairsBootstrapOfCountsChecksEachContrast()
    {
        var noise = Enumerable.Range(0, Count).Select(i => 6 * (i * 0.7548776662466927 % 1) - 3).ToArray();
        var counts = noise.Select((value, i) => (int)(Math.Exp(1 + 0.08 * i) + 3 + value)).ToArray();
        var near = Interval(0);
        var far = Interval(Origin);
        Assert.Equal(near.Lower, far.Lower, 0.01 * near.StandardError);
        Assert.Equal(near.Upper, far.Upper, 0.01 * near.StandardError);
        IsRefused(() => Interval(1e14));

        // Both groups have the same count in every row, so the interval has no width.
        var group = Enumerable.Range(0, Count).Select(i => i % 2).ToArray();
        var design = new DesignMatrixBuilder().Categorical<int>("group", group, [0, 1], Coding.Indicators()).Build();
        var constant = FitCounts(design, [.. group.Select(value => value == 0 ? 3 : 5)]);
        var difference = Bootstrap(constant, Contrast.Linear(constant.Schema, [-1, 1]))[0];
        Assert.Equal(Math.Log(5.0 / 3), difference.Lower, 1e-12);
        Assert.Equal(Math.Log(5.0 / 3), difference.Upper, 1e-12);

        BootstrapResult Interval(double origin)
        {
            var time = Enumerable.Range(0, Count).Select(i => origin + i).ToArray();
            var fit = FitCounts(new DesignMatrixBuilder().Intercept().Continuous("t", time).Build(), counts);
            return Bootstrap(fit, Contrast.Linear(fit.Schema, [1, origin + 20]))[0];
        }

        static RegressionFit FitCounts(DesignMatrix design, int[] counts) =>
            GeneralizedLinearModel.Fit(new RegressionSpec(design, Response.Poisson(counts), Link.Log)).GetFitOrThrow();
    }

    [Fact]
    public void PredictorsThatNearlyRepeatEachOtherKeepTheirTests()
    {
        // The two terms are about 1e15 times the noise, and cancel even with an intercept. The condition number of the design
        // is about 1e12, which allows a relative error of about 1e-4.
        var noise = Steep(0);
        var first = Enumerable.Range(0, Count).Select(i => (double)i).ToArray();
        var second = first.Select((x, i) => x + 1e-10 * (i * 0.5698402909980532 % 1)).ToArray();
        var y = noise.Select((value, i) => 1e14 * (second[i] - first[i]) + value).ToArray();
        var both = new DesignMatrixBuilder().Intercept().Continuous("first", first).Continuous("second", second).Build();
        var fit = Fit(both, y);
        Assert.Equal(-0.46982991357495596, fit.GetCoefficientTest(0).Statistic, 1e-3);
        Assert.Equal(1, fit.GetCoefficientTest(1).Statistic / -14665.481404445361, 1e-3);
        Assert.Equal(1, fit.GetCoefficientTest(1).StandardError / 6818981404.061769, 1e-3);

        // FitGaussian refuses closer columns. FitEstimable can keep them, but not if there are more rows.
        var close = first.Select((x, i) => x + 1e-13 * (i * 0.5698402909980532 % 1)).ToArray();
        both = new DesignMatrixBuilder().Intercept().Continuous("first", first.AsSpan(0, 8)).Continuous("second", close.AsSpan(0, 8)).Build();
        var refused = FitAnyway(both, noise[..8]);
        var error = Assert.Throws<InvalidOperationException>(() => refused.GetCoefficientTest(1));
        Assert.Contains("nearly repeat each other, keep only one", error.Message, StringComparison.Ordinal);

        var one = GeneralizedLinearModel.FitGaussian(refused.Specification.Without(both.Schema.Term("second"))).GetFitOrThrow();
        Assert.True(one.GetCoefficientTest(1).StandardError > 0);
    }

    [Fact]
    public void TheQuickLimitIsNeverBelowTheMovement()
    {
        // The limit settles most fits without the inverse of a matrix, so it must not accept a fit that the movement refuses.
        var settled = 0;
        var decided = 0;
        foreach (var design in new[]
        {
            Groups(0), Groups(Origin), Groups(Origin, intercept: true), Groups(-Origin, last: 1e4), Lines(Origin), Lines(0),
        })
        {
            for (var slope = 1e-3; slope < 1e15; slope *= 3)
            {
                var fit = Fit(design, Steep(slope));
                Assert.True(fit.RoundingLimit.Movement >= fit.Movement);
                Assert.True(fit.RoundingLimit.Factor >= fit.Rounding.Factor);
                settled += fit.RoundingLimit.Movement <= RegressionFit.LargestMovement ? 1 : 0;
                decided += fit.RoundingLimit.Movement > RegressionFit.LargestMovement && fit.Movement <= RegressionFit.LargestMovement ? 1 : 0;
                if (fit.Movement <= RegressionFit.LargestMovement)
                {
                    Assert.True(double.IsFinite(fit.GetCoefficientTest(0).Statistic));
                }
                else
                {
                    IsRefused(() => fit.GetCoefficientTest(0));
                }
            }
        }

        // Both ways to accept a fit occur.
        Assert.True(settled > 0);
        Assert.True(decided > 0);
    }

    [Fact]
    public void APairsBootstrapOfAnExactLineHasAnInterval()
    {
        double[] x = [0, 1, 2, 3, 4, 5];
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", x).Build();
        var fit = Fit(design, [.. x.Select(value => 0.3 + 0.7 * value)]);
        var interval = PairsBootstrap.ConfidenceIntervals(fit, 99, 8, Contrast.Linear(fit.Schema, [1, 3]),
            cancellationToken: TestContext.Current.CancellationToken).Intervals[0];
        Assert.Equal(2.4, interval.Lower, 1e-13);
        Assert.Equal(2.4, interval.Upper, 1e-13);
    }

    private static IReadOnlyList<BootstrapResult> Bootstrap(RegressionFit fit, Contrast? contrast) =>
        PairsBootstrap.ConfidenceIntervals(fit, 99, 8, contrast, cancellationToken: TestContext.Current.CancellationToken).Intervals;

    private static void HasUndefinedOrders(DesignMatrix design, double[] response, double statistic, int extreme, int undefined)
    {
        var spec = new RegressionSpec(design, Response.Gaussian(response), Link.Identity);
        var small = GeneralizedLinearModel.Fit(spec.Without(design.Schema.Term("x"))).GetFitOrThrow();
        var test = RegressionPermutationTest.Compare(small, spec, 720, 5, scheme: PermutationScheme.FreedmanLane,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.True(test.IsExact);
        Assert.Equal(statistic, test.Statistic, 1e-9);
        Assert.Equal(extreme, test.Extreme);
        Assert.Equal(undefined, test.Failed);
        Assert.Equal(double.NaN, test.PValue);
    }

    private static DesignMatrix TwoTimes(double[] start, double[] end, double[] x)
    {
        return new DesignMatrixBuilder().Continuous("start", Array.ConvertAll(start, value => 1.75e12 + value))
            .Continuous("end", Array.ConvertAll(end, value => 1.75e12 + value)).Continuous("x", x).Build();
    }

    private static void HasUndecidedOrders(RegressionPermutationTest test, int extreme)
    {
        Assert.NotEqual(0, test.Failed);
        Assert.Equal(double.NaN, test.PValue);
        Assert.InRange((double)extreme / test.Permutations, test.LowerBound, test.UpperBound);
        Assert.Equal(test.Statistic, test.Statistics[0]);
    }

    private static RegressionPermutationTest CompareOrders(DesignMatrix design, string term, double[] response, PermutationScheme scheme)
    {
        var spec = new RegressionSpec(design, Response.Gaussian(response), Link.Identity);
        var small = GeneralizedLinearModel.Fit(spec.Without(design.Schema.Term(term))).GetFitOrThrow();
        return RegressionPermutationTest.Compare(small, spec, 120, 5, scheme: scheme, cancellationToken: TestContext.Current.CancellationToken);
    }

    // Two groups with whole-number responses, which share a slope over time. The test is for the last column.
    private static RegressionPermutationTest CompareFiveRows(double origin, double step, double slope)
    {
        double[] time = [3, 3, 3, 4, 2];
        double[] rest = [7, 8, -1, 6, -3];
        var design = new DesignMatrixBuilder().Continuous("first", [1, 0, 1, 0, 1]).Continuous("second", [0, 1, 0, 1, 0])
            .Continuous("t", Array.ConvertAll(time, value => origin + step * value)).Continuous("x", [2, 0, 1, 1, 0]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian(rest.Zip(time, (a, b) => a + slope * b).ToArray()), Link.Identity);
        var small = GeneralizedLinearModel.Fit(spec.Without(design.Schema.Term("x"))).GetFitOrThrow();
        return RegressionPermutationTest.Compare(small, spec, 120, 5, scheme: PermutationScheme.FreedmanLane,
            cancellationToken: TestContext.Current.CancellationToken);
    }

    // Subtracting a trend whose slope is a whole number leaves the noise and the rounding that the response has.
    private static double[] WithoutSlope(double[] y, double slope) => [.. y.Select((value, i) => value - slope * i)];

    // The interval is that of a response without a trend, moved by what the trend adds. A limit is a double, which can be less
    // exact than 0.01 standard errors.
    private static void HasInterval(BootstrapResult expected, BootstrapResult actual, double trend)
    {
        var error = 0.01 * expected.StandardError;
        var spacing = Math.BitIncrement(Math.Abs(trend)) - Math.Abs(trend);
        Assert.Equal(expected.StandardError, actual.StandardError, error);
        Assert.Equal(expected.Estimate, actual.Estimate - trend, error + spacing);
        Assert.Equal(expected.Lower, actual.Lower - trend, error + spacing);
        Assert.Equal(expected.Upper, actual.Upper - trend, error + spacing);
    }

    private static void IsRefused(Func<object?> test)
    {
        var error = Assert.Throws<InvalidOperationException>(test);
        Assert.Contains("Subtract an origin from each predictor", error.Message, StringComparison.Ordinal);
    }

    private static Contrast Differences(DesignSchema schema)
    {
        var first = schema.Terms[0].Kind == TermKind.Intercept ? 0 : -1;
        return Contrast.Stack(Contrast.Linear(schema, [first, 1, 0, 0]), Contrast.Linear(schema, [first, 0, 1, 0]));
    }

    private static double[] Steep(double slope, double quiet = 1)
    {
        var y = new double[Count];
        for (var i = 0; i < Count; i++)
        {
            var group = i % 3;
            y[i] = slope * i + (4 * (i * 0.7548776662466927 % 1) - 2 + 0.5 * group) * (group == 2 ? 1 : quiet);
        }

        return y;
    }

    private static DesignMatrix Groups(double origin, bool intercept = false, double last = 0, double[]? extra = null)
    {
        var group = Enumerable.Range(0, Count).Select(i => i % 3).ToArray();
        var time = Enumerable.Range(0, Count).Select(i => origin + i).ToArray();
        time[^1] += last;
        var builder = new DesignMatrixBuilder();
        builder = intercept ? builder.Intercept().Categorical<int>("group", group, [0, 1, 2])
            : builder.Categorical<int>("group", group, [0, 1, 2], Coding.Indicators());
        builder.Continuous("t", time);
        return (extra is null ? builder : builder.Continuous("extra", extra)).Build();
    }

    // A line through the first rows after the origin, whose constant the solver does not know to be one.
    private static DesignMatrix Line(double origin, int count) => new DesignMatrixBuilder()
        .Continuous("constant", [.. Enumerable.Repeat(1.0, count)])
        .Continuous("t", [.. Enumerable.Range(0, count).Select(i => origin + i)]).Build();

    private static DesignMatrix Mean(int count) => new DesignMatrixBuilder(count).Intercept().Build();

    private static DesignMatrix TwoColumns(double[] x) => new DesignMatrixBuilder()
        .Continuous<double>("one", [.. x.Select(_ => 1.0)]).Continuous<double>("x", x).Build();

    private static DesignMatrix Lines(double origin)
    {
        var group = Enumerable.Range(0, Count).Select(i => i % 3).ToArray();
        var builder = new DesignMatrixBuilder().Categorical<int>("group", group, [0, 1, 2], Coding.Indicators());
        for (var k = 0; k < 3; k++)
        {
            builder.Continuous($"t{k}", Enumerable.Range(0, Count).Select(i => i % 3 == k ? origin + i : 0).ToArray());
        }

        return builder.Build();
    }

    private static GaussianFit Reload(GaussianFit fit)
    {
        using var stream = new MemoryStream();
        fit.Save(stream);
        stream.Position = 0;
        return GeneralizedLinearModel.Load<GaussianFit>(stream);
    }

    // Fits columns that are too close together for FitGaussian. FitEstimable with a smaller tolerance fits them in this way.
    private static GaussianFit FitAnyway(DesignMatrix design, double[] y)
    {
        var spec = new RegressionSpec(design, Response.Gaussian(y), Link.Identity);
        Assert.IsType<RankDeficient>(GeneralizedLinearModel.FitGaussian(spec).Value);
        return (GaussianFit)GeneralizedLinearModel.FitCore(spec, correct: true, checkColumns: false).GetFitOrThrow();
    }

    private static GaussianFit Fit(DesignMatrix design, double[] y, double[]? offset = null) =>
        GeneralizedLinearModel.FitGaussian(new RegressionSpec(design, Response.Gaussian(y), Link.Identity,
            offset is null ? null : Offset.Fixed(offset))).GetFitOrThrow();
}
