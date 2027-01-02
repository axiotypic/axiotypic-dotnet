// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Testing;
using static Axiotypic.Statistics.Modeling.PosteriorFiles;
using static Axiotypic.Statistics.Modeling.PredictorFiles;
using static Axiotypic.Statistics.Regression.SavedFitFile;

namespace Axiotypic.Statistics.Modeling;

/// <summary>Checks intervals against values worked out by hand from the files of the other predictor tests.</summary>
public sealed class PredictedIntervalTests
{
    private const double Tolerance = 1e-13;

    // qnorm(0.95) and qt(0.95, 4) in R.
    private const double Normal = 1.6448536269514722;
    private const double Student = 2.131846786326649;

    [Fact]
    public void ABinomialPredictorAppliesTheInverseLinkToBothLimits()
    {
        // At x = 2 the log odds are 4.5. The row (1, 2) times the factor [1, 0; 1, 2] is (3, 4), whose length is 5. At x = -1 the
        // log odds are -1.5 and the row times the factor is (0, -2).
        var predictor = Load(PredictorFiles.BinomialFile());
        ReadOnlyDataFrame frame = [Numbers("x", 2, -1), Counts("n", 10, 4)];
        double[] means = [4.5, -1.5];
        double[] errors = [5, 2];
        var link = predictor.PredictIntervals(frame, 0.9, new PredictionOptions { Scale = PredictionScale.LinearPredictor });
        Assert.Equal((2, 0.9, PredictionScale.LinearPredictor, IntervalKind.Confidence), (link.RowCount, link.Level, link.Scale, link.Kind));
        Check(link, row => (means[row], means[row] - (Normal * errors[row]), means[row] + (Normal * errors[row])));

        var chances = predictor.PredictIntervals(frame, 0.9);
        Assert.Equal(PredictionScale.Probability, chances.Scale);
        Check(chances, row => (Chance(means[row]), Chance(link.Lower[row]), Chance(link.Upper[row])));
        Assert.Equal(predictor.Predict(frame), chances.Means);

        double[] trials = [10, 4];
        var successes = predictor.PredictIntervals(frame, 0.9, new PredictionOptions { Scale = PredictionScale.ExpectedSuccesses });
        Check(successes, row => (trials[row] * chances.Means[row], trials[row] * chances.Lower[row], trials[row] * chances.Upper[row]));

        static double Chance(double logOdds) => 1 / (1 + Math.Exp(-logOdds));
    }

    [Fact]
    public void AnExposureMovesTheIntervalOfACountAndNotThatOfARate()
    {
        // The log of the rate is 0.5 + 2 x = 1 with an error of |(1.25, 0.5)|. An exposure of 3 multiplies all three numbers.
        var predictor = Load(PoissonWithCovariance());
        ReadOnlyDataFrame frame = [Numbers("x", 0.25), ReadOnlySeries.Create([3f], name: "hours")];
        var error = Math.Sqrt((1.25 * 1.25) + 0.25);
        var rates = predictor.PredictIntervals(frame, 0.9, new PredictionOptions { Scale = PredictionScale.Rate });
        Check(rates, _ => (Math.E, Math.Exp(1 - (Normal * error)), Math.Exp(1 + (Normal * error))));
        var counts = predictor.PredictIntervals(frame, 0.9);
        Check(counts, _ => (3 * Math.E, 3 * rates.Lower[0], 3 * rates.Upper[0]));
        var logs = predictor.PredictIntervals(frame, 0.9, new PredictionOptions { Scale = PredictionScale.LinearPredictor });
        Check(logs, _ => (1 + Math.Log(3), 1 + Math.Log(3) - (Normal * error), 1 + Math.Log(3) + (Normal * error)));
    }

    [Fact]
    public void AGaussianPredictorUsesTheStudentDistribution()
    {
        // In the units of the solver, x = 10 is 10 / 2 - 1 = 4. The row (1, 4) times the factor [1, 0; 0.5, 1] is (3, 4), and the
        // residual standard deviation is 2. So the standard error is 10. At x = 2 the row is (1, 0), and the error is 2.
        var predictor = Load(PredictorFiles.GaussianFile());
        ReadOnlyDataFrame frame = [Counts("shift", 3, 0), Numbers("x", 10, 2)];
        double[] means = [15, 8];
        double[] errors = [10, 2];
        foreach (var scale in new PredictionScale?[] { null, PredictionScale.Mean, PredictionScale.LinearPredictor })
        {
            var intervals = predictor.PredictIntervals(frame, 0.9, new PredictionOptions { Scale = scale });
            Assert.Equal((scale ?? PredictionScale.Mean, IntervalKind.Confidence), (intervals.Scale, intervals.Kind));
            Check(intervals, row => (means[row], means[row] - (Student * errors[row]), means[row] + (Student * errors[row])));
        }
    }

    [Fact]
    public void APosteriorWithoutWeightsInterpolatesBetweenItsDraws()
    {
        // At x = 0.5 and a shift of 10, the two draws have the means 12 and 15. At x = -1 both have -1.
        var predictor = Load(PosteriorFiles.GaussianFile());
        ReadOnlyDataFrame frame = [Numbers("x", 0.5, -1), Counts("shift", 10, 0)];
        var intervals = predictor.PredictIntervals(frame, 0.9);
        Assert.Equal((IntervalKind.Credible, 0.9, PredictionScale.Mean), (intervals.Kind, intervals.Level, intervals.Scale));
        Check(intervals, row => row == 0 ? (13.5, 12.15, 14.85) : (-1, -1, -1));
    }

    [Fact]
    public void APosteriorWithWeightsUsesTheFirstDrawThatReachesTheProbability()
    {
        // The log odds are 6.75 and 2, with the weights 0.25 and 0.75. A level of 0.5 needs the draws at 0.25 and 0.75, which are
        // both 2. The average of 3.1875 is then outside the limits. The second row finds weights that the first one has sorted.
        var predictor = Load(GroupedFile());
        ReadOnlyDataFrame frame =
        [
            ReadOnlySeries.Create(["b", "b"], name: "g"), Counts("h", 1, 1), Numbers("x", 2, 2), Counts("n", 10, 10),
        ];
        var options = new PredictionOptions { Scale = PredictionScale.LinearPredictor };
        Check(predictor.PredictIntervals(frame, 0.9, options), _ => (3.1875, 2, 6.75));
        Check(predictor.PredictIntervals(frame, 0.5, options), _ => (3.1875, 2, 2));
        var chances = predictor.PredictIntervals(frame, 0.9);
        Check(chances, _ => (0.910305430917147954, 0.880797077977882444, 0.998830489734944485));
        Assert.Equal(predictor.Predict(frame), chances.Means);
    }

    [Fact]
    public void EqualWeightsInAFileStillCountAsWeights()
    {
        // The log odds are 6.75 and 2. With weights, each limit is one of them. Without weights, each is a quarter of the way from
        // one to the other.
        var arrays = GroupedArrays();
        arrays["weights"] = (new[] { 0.5, 0.5 }, [2]);
        ReadOnlyDataFrame frame =
        [
            ReadOnlySeries.Create(["b"], name: "g"), Counts("h", 1), Numbers("x", 2), Counts("n", 10),
        ];
        var options = new PredictionOptions { Scale = PredictionScale.LinearPredictor };
        Check(Load(Wrap(Grouped, arrays)).PredictIntervals(frame, 0.5, options), _ => (4.375, 2, 6.75));

        arrays.Remove("weights");
        var withoutWeights = Replace(Grouped, "\"weights\":{\"array\":\"weights\"},", "");
        Check(Load(Wrap(withoutWeights, arrays)).PredictIntervals(frame, 0.5, options), _ => (4.375, 3.1875, 5.5625));
    }

    [Fact]
    public void OneDrawIsTheMeanAndBothLimits()
    {
        var content = Replace(PosteriorFiles.Gaussian, "\"draws\":2", "\"draws\":1");
        var arrays = PosteriorFiles.GaussianArrays();
        arrays["coefficients"] = (new[] { 1d, 2 }, [1, 2]);
        arrays["residualScale"] = (new[] { 0.5 }, [1]);
        ReadOnlyDataFrame frame = [Numbers("x", 0.1, double.NaN), Counts("shift", 0, 0)];
        var intervals = Load(Wrap(content, arrays)).PredictIntervals(frame, 0.9);
        Assert.Equal([1.2, double.NaN], intervals.Means);
        Assert.Equal([1.2, double.NaN], intervals.Lower);
        Assert.Equal([1.2, double.NaN], intervals.Upper);
    }

    [Fact]
    public void AMissingValueGivesNaNForItsRowAlone()
    {
        ReadOnlyDataFrame counts = [Numbers("x", 0.25, double.NaN, 0.25), ReadOnlySeries.Create([1, 1, float.NaN], name: "hours")];
        ReadOnlyDataFrame means = [Numbers("x", 0.25, double.NaN, 0.5), Counts("shift", 1, 1, 1)];
        Missing(Load(PoissonWithCovariance()).PredictIntervals(counts, 0.9), false, true, true);
        Missing(Load(PoissonWithCovariance()).PredictIntervals(counts, 0.9, new PredictionOptions { Scale = PredictionScale.Rate }),
            false, true, false);
        Missing(Load(PosteriorFiles.PoissonFile()).PredictIntervals(counts, 0.9), false, true, true);
        Missing(Load(PredictorFiles.GaussianFile()).PredictIntervals(means, 0.9), false, true, false);

        static void Missing(PredictedIntervals intervals, params bool[] expected)
        {
            for (var row = 0; row < expected.Length; row++)
            {
                Assert.Equal((expected[row], expected[row], expected[row]),
                    (double.IsNaN(intervals.Means[row]), double.IsNaN(intervals.Lower[row]), double.IsNaN(intervals.Upper[row])));
            }
        }
    }

    [Fact]
    public void AFrameWithoutRowsGivesNoIntervals()
    {
        foreach (var file in new[] { PredictorFiles.GaussianFile(), PosteriorFiles.GaussianFile() })
        {
            var intervals = Load(file).PredictIntervals(new ReadOnlyDataFrame([Numbers("x"), Counts("shift")]), 0.9);
            Assert.Equal((0, 0, 0, 0), (intervals.RowCount, intervals.Means.Length, intervals.Lower.Length, intervals.Upper.Length));
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(-0.1)]
    [InlineData(95)]
    [InlineData(double.NaN)]
    public void ALevelLiesBetweenZeroAndOne(double level)
    {
        // The level comes first, so each predictor gives the same error, even one that has no intervals.
        foreach (var file in new[] { PredictorFiles.GaussianFile(), PredictorFiles.BinomialFile(), MixedFile(), GroupedFile() })
        {
            Assert.Throws<ArgumentOutOfRangeException>(nameof(level), () => Load(file).PredictIntervals(ReadOnlyDataFrame.Empty, level));
        }
    }

    [Fact]
    public void AMixedFitSaysWhyItHasNoIntervals()
    {
        var predictor = Load(MixedFile());
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create(["a"], name: "g"), Numbers("x", 3)];
        Assert.Single(predictor.Predict(frame));
        var error = Assert.Throws<InvalidOperationException>(() => predictor.PredictIntervals(frame, 0.9));
        Assert.Contains("leaves out the uncertainty of the group effects", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void APredictorWithoutCovarianceSaysHowToKeepIt()
    {
        ReadOnlyDataFrame frame = [Numbers("x", 1), Counts("shift", 0), ReadOnlySeries.Create([1f], name: "hours")];
        Refuses("PredictorOptions.IncludeCovariance", PredictorFiles.PoissonFile());

        // A Gaussian file has the residual scale if the fit could estimate it, so the two causes differ.
        var scaleOnly = Replace(PredictorFiles.Gaussian, ",\"degreesOfFreedom\":4,\"residualNorm\":1,\"residualExponent\":2", "");
        scaleOnly = Replace(scaleOnly, ",\"covarianceFactor\":{\"array\":\"covarianceFactor\"}", "");
        var arrays = PredictorFiles.GaussianArrays();
        arrays.Remove("covarianceFactor");
        Refuses("PredictorOptions.IncludeCovariance", Wrap(scaleOnly, arrays));
        Refuses("no residual degrees of freedom", Wrap(Replace(scaleOnly, ",\"residualScale\":2", ""), arrays));

        void Refuses(string expected, byte[] file)
        {
            var predictor = Load(file);
            Assert.False(predictor.HasCovariance);
            Assert.Single(predictor.Predict(frame));
            var error = Assert.Throws<InvalidOperationException>(() => predictor.PredictIntervals(frame, 0.9));
            Assert.Contains(expected, error.Message, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void ArgumentsAreCheckedByName()
    {
        var predictor = Load(PredictorFiles.GaussianFile());
        ReadOnlyDataFrame frame = [Numbers("x", 1), Counts("shift", 0)];
        Assert.Throws<ArgumentNullException>("data", () => predictor.PredictIntervals(null!, 0.9));
        Assert.Throws<ArgumentException>("options",
            () => predictor.PredictIntervals(frame, 0.9, new PredictionOptions { Scale = PredictionScale.Rate }));
        Assert.Throws<ArgumentException>("data", () => predictor.PredictIntervals(new ReadOnlyDataFrame([Numbers("x", 1)]), 0.9));
    }

    [Fact]
    public void OnlyTheUpperLimitOfACountCanBeInfinite()
    {
        // The log of the rate is 0.5 + 2 * 300 with an error of about 671. The mean e^600.5 fits in a double.
        var predictor = Load(PoissonWithCovariance());
        ReadOnlyDataFrame frame = [Numbers("x", 300), ReadOnlySeries.Create([1f], name: "hours")];
        var intervals = predictor.PredictIntervals(frame, 0.9);
        Assert.Equal(double.PositiveInfinity, intervals.Upper[0]);
        Assert.True(intervals.Lower[0] is > 0 and < 1e-200 && double.IsFinite(intervals.Means[0]));

        ReadOnlyDataFrame large = [Numbers("x", 0, 400), ReadOnlySeries.Create([1f, 1], name: "hours")];
        foreach (var file in new[] { PoissonWithCovariance(), PosteriorFiles.PoissonFile() })
        {
            Assert.Equal("The prediction overflowed at row 1.",
                Assert.Throws<OverflowException>(() => Load(file).PredictIntervals(large, 0.9)).Message);
        }
    }

    [Fact]
    public void ManyThreadsCanUseOnePredictor()
    {
        ReadOnlyDataFrame frame = [Numbers("x", 0.5, 10), Counts("shift", 10, 3)];
        foreach (var file in new[] { PredictorFiles.GaussianFile(), PosteriorFiles.GaussianFile() })
        {
            var predictor = Load(file);
            var expected = Load(file).PredictIntervals(frame, 0.9);
            Parallel.For(0, 200, _ =>
            {
                var actual = predictor.PredictIntervals(frame, 0.9);
                Assert.Equal(expected.Lower, actual.Lower);
                Assert.Equal(expected.Upper, actual.Upper);
            });
        }
    }

    // The result has three numbers for each row, and the encoded frame has a few more. A call that kept the draws would take
    // 16 KiB for each row.
    [Fact]
    public void APosteriorKeepsNoDrawsOfARow()
    {
        const int Draws = 2048;
        var content = Replace(PosteriorFiles.Gaussian, "\"draws\":2", $"\"draws\":{Draws}");
        var arrays = PosteriorFiles.GaussianArrays();
        arrays["coefficients"] = (Enumerable.Range(0, 2 * Draws).Select(i => Math.Sin(i)).ToArray(), [Draws, 2]);
        arrays["residualScale"] = (Enumerable.Repeat(1d, Draws).ToArray(), [Draws]);
        var predictor = Load(Wrap(content, arrays));
        var (small, large) = (Measure(1), Measure(101));
        Assert.InRange(large - small, 100 * 3 * sizeof(double), 100 * 10 * sizeof(double));

        long Measure(int rows)
        {
            ReadOnlyDataFrame frame = [Numbers("x", new double[rows]), Counts("shift", new int[rows])];
            predictor.PredictIntervals(frame, 0.9);
            return AllocationCounter.Allocated(() => predictor.PredictIntervals(frame, 0.9));
        }
    }

    private static byte[] PoissonWithCovariance()
    {
        var content = Replace(PredictorFiles.Poisson, ",\"libraryVersion\"",
            ",\"covarianceFactor\":{\"array\":\"covarianceFactor\"},\"libraryVersion\"");
        var arrays = PredictorFiles.PoissonArrays();
        arrays["covarianceFactor"] = (new[] { 1d, 0, 1, 2 }, [2, 2]);
        return Wrap(content, arrays);
    }

    private static ReadOnlySeries<double> Numbers(string name, params double[] values) => ReadOnlySeries.Create(values, name: name);

    private static ReadOnlySeries<int> Counts(string name, params int[] values) => ReadOnlySeries.Create(values, name: name);

    private static void Check(PredictedIntervals intervals, Func<int, (double Mean, double Lower, double Upper)> expected)
    {
        for (var row = 0; row < intervals.RowCount; row++)
        {
            var (mean, lower, upper) = expected(row);
            Assert.Equal(mean, intervals.Means[row], Tolerance * Math.Max(1, Math.Abs(mean)));
            Assert.Equal(lower, intervals.Lower[row], Tolerance * Math.Max(1, Math.Abs(lower)));
            Assert.Equal(upper, intervals.Upper[row], Tolerance * Math.Max(1, Math.Abs(upper)));
        }
    }
}
