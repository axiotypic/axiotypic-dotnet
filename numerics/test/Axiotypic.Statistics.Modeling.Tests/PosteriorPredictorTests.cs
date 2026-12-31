// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using static Axiotypic.Statistics.Modeling.PosteriorFiles;
using static Axiotypic.Statistics.Modeling.PredictorFiles;
using static Axiotypic.Statistics.Regression.SavedFitFile;

namespace Axiotypic.Statistics.Modeling;

/// <summary>Checks predictions from draws against values worked out by hand from the files in <see cref="PosteriorFiles"/>.</summary>
public sealed class PosteriorPredictorTests
{
    private const double Tolerance = 1e-14;

    [Fact]
    public void AGaussianPosteriorPredictsInEveryDraw()
    {
        // At x = 0.5 and a shift of 10, the means are 1 + 1 + 10 and 3 + 2 + 10.
        var predictor = Load(PosteriorFiles.GaussianFile());
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create([0.5, -1], name: "x"), ReadOnlySeries.Create([10, 0], name: "shift")];
        Assert.Equal([13.5, -1], predictor.Predict(frame));
        Assert.Equal([13.5, -1], predictor.Predict(frame, PredictionScale.LinearPredictor));
        var draws = predictor.PredictDraws(frame);
        Assert.Equal((2, 2, PredictionScale.Mean), (draws.RowCount, draws.DrawCount, draws.Scale));
        Assert.Equal([12d, 15], draws.Row(0));
        Assert.Equal([-1d, -1], draws.Row(1));
        Assert.Equal([0.5, 0.5], draws.Weights());
        Assert.Throws<ArgumentOutOfRangeException>("row", () => draws.Row(2).Length);
        Assert.Throws<ArgumentOutOfRangeException>("row", () => draws.Row(-1).Length);
    }

    [Fact]
    public void APoissonPosteriorAveragesTheCountsAndNotTheirLogs()
    {
        // At x = 0.25 the logs of the rate are 1 and -0.25. An exposure of 3 multiplies each rate by 3. The average of the
        // rates e and e^-0.25 is above the rate e^0.375 at the average log.
        var predictor = Load(PosteriorFiles.PoissonFile());
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create([0.25], name: "x"), ReadOnlySeries.Create([3f], name: "hours")];
        Check([5.24562391729567516], predictor.Predict(frame));
        Check([1.74854130576522505], predictor.Predict(frame, PredictionScale.Rate));
        Check([1.47361228866810969], predictor.Predict(frame, PredictionScale.LinearPredictor));
        Check([8.15484548537713571, 2.33640234921421460], predictor.PredictDraws(frame).Row(0));
        Check([2.71828182845904524, 0.77880078307140487], predictor.PredictDraws(frame, PredictionScale.Rate).Row(0));
        Check([2.09861228866810969, 0.84861228866810969], predictor.PredictDraws(frame, PredictionScale.LinearPredictor).Row(0));
    }

    [Fact]
    public void AGroupedPosteriorUsesTheEffectsAndTheWeightOfEachDraw()
    {
        // For b and 1 at x = 2, the log odds are 4.5 + 2 + 0.25 = 6.75 and 1 + 0 + 1 = 2.
        // For a and 2 at x = -1, they are -1.5 - 1 - 0.5 = -3 and -2 - 0.25 - 1 = -3.25.
        var predictor = Load(GroupedFile());
        ReadOnlyDataFrame frame =
        [
            ReadOnlySeries.Create(["b", "a"], name: "g"), ReadOnlySeries.Create([1, 2], name: "h"),
            ReadOnlySeries.Create([2d, -1], name: "x"), ReadOnlySeries.Create([10, 3], name: "n"),
        ];
        var logOdds = predictor.PredictDraws(frame, PredictionScale.LinearPredictor);
        Assert.Equal([6.75, 2], logOdds.Row(0));
        Assert.Equal([-3, -3.25], logOdds.Row(1));
        Assert.Equal([0.25, 0.75], logOdds.Weights());
        Assert.Equal([3.1875, -3.1875], predictor.Predict(frame, PredictionScale.LinearPredictor));

        var draws = predictor.PredictDraws(frame);
        Assert.Equal(PredictionScale.Probability, draws.Scale);
        Check([0.998830489734944485, 0.880797077977882444], draws.Row(0));
        Check([0.0474258731775667809, 0.0373268873441294602], draws.Row(1));
        Check([0.910305430917147954, 0.0398516338024887904], predictor.Predict(frame));
        Check([9.10305430917147954, 0.119554901407466371], predictor.Predict(frame, PredictionScale.ExpectedSuccesses));
        Check([9.98830489734944485, 8.80797077977882444], predictor.PredictDraws(frame, PredictionScale.ExpectedSuccesses).Row(0));

        // A caller cannot change the weights of the predictor.
        draws.Weights()[0] = 9;
        Assert.Equal([0.25, 0.75], predictor.PredictDraws(frame).Weights());
    }

    [Theory]
    // The products of the two large numbers cancel, and leave half of 1.
    [InlineData(new[] { 1e17, 1, -1e17 }, new[] { 0.25, 0.5, 0.25 }, 0.5)]
    // An average cannot be outside the range of its numbers, whatever the rounding of the weights.
    [InlineData(new[] { 0.7, 0.7, 0.7 }, new[] { 0.1, 0.2, 0.7000000001 }, 0.7)]
    [InlineData(new[] { double.MaxValue, double.MaxValue }, new[] { 0.25, 0.7500000001 }, double.MaxValue)]
    // Each product rounds to zero, but together they give seven eighths of the smallest positive double.
    [InlineData(new[] { 0d, double.Epsilon, double.Epsilon }, new[] { 0.125, 0.4375, 0.4375 }, double.Epsilon)]
    public void AWeightedAverageKeepsItsDigits(double[] values, double[] weights, double expected)
    {
        ArgumentNullException.ThrowIfNull(weights);
        Assert.Equal(expected, Weighted(weights).Average(values, PredictionScale.Mean));
    }

    [Theory]
    [InlineData(1e17, 1d)]
    [InlineData(double.MaxValue, double.MaxValue)] // The first two terms overflow when added.
    public void TheMeanOfThreeDrawsKeepsTheTermLeftAfterCancellation(double first, double middle)
    {
        var content = Replace(PosteriorFiles.Gaussian, "\"draws\":2", "\"draws\":3");
        var arrays = PosteriorFiles.GaussianArrays();
        arrays["coefficients"] = (new[] { first, 0, middle, 0, -first, 0 }, [3, 2]);
        arrays["residualScale"] = (new[] { 1d, 1, 1 }, [3]);
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create([0d], name: "x"), ReadOnlySeries.Create([0], name: "shift")];
        Assert.Equal([middle / 3], Load(Wrap(content, arrays)).Predict(frame));
    }

    [Fact]
    public void ALongRowCanAlsoLoseItsSmallestDrawToCancellation()
    {
        var values = new double[32];
        (values[0], values[8], values[16]) = (1e17, 1, -1e17);
        var posterior = Weighted(values) with { Weights = null };
        Assert.Equal(1d / values.Length, posterior.Average(values, PredictionScale.LinearPredictor));
    }

    [Fact]
    public void AWeightedAverageCanFitWhenAProductOverflows()
    {
        // The weights sum to 1 + 2^-31, within the allowance of the file. The two products sum to MaxValue.
        var extra = Math.ScaleB(1, -32);
        var posterior = Weighted([1 + extra, extra]);
        Assert.Equal(double.MaxValue / (1 + (2 * extra)), posterior.Average([double.MaxValue, -double.MaxValue], PredictionScale.Mean));
    }

    [Fact]
    public void AWeightedAverageOfProbabilitiesIsAtMostOne()
    {
        // Fourteen draws have twice the weight of the last one.
        var weights = Enumerable.Range(0, 15).Select(i => (i < 14 ? 1 : 0.5) / 14.5).ToArray();
        Assert.Equal(1, Weighted(weights).Average([.. Enumerable.Repeat(1d, 15)], PredictionScale.Probability));
    }

    private static PredictorPosterior Weighted(double[] weights) => new()
    {
        DrawCount = weights.Length,
        UseDoublePrecision = true,
        Coefficients = PredictorNumbers.Create(new double[weights.Length], useDoublePrecision: true),
        Weights = weights,
        Checks = new PosteriorChecks(0, null, null, null, isModelProved: true),
    };

    [Fact]
    public void AMissingNumberGivesNaNInEveryDraw()
    {
        var predictor = Load(PosteriorFiles.PoissonFile());
        ReadOnlyDataFrame frame =
            [ReadOnlySeries.Create([double.NaN, 0.25, 0.25], name: "x"), ReadOnlySeries.Create([1, float.NaN, 1], name: "hours")];
        Assert.Equal([true, true, false], predictor.Predict(frame).Select(double.IsNaN));
        var draws = predictor.PredictDraws(frame);
        Assert.Equal([double.NaN, double.NaN], draws.Row(0));
        Assert.Equal([double.NaN, double.NaN], draws.Row(1));
        Check([2.71828182845904524, 0.77880078307140487], draws.Row(2));
        Assert.Equal([double.NaN, double.NaN], predictor.PredictDraws(frame, PredictionScale.Rate).Row(0));
        Check([2.71828182845904524, 0.77880078307140487], predictor.PredictDraws(frame, PredictionScale.Rate).Row(1));
    }

    [Fact]
    public void AnOverflowInOneDrawNamesTheRow()
    {
        // The first draw has the log count 0.5 + 2 * 400, and the second only 399.5.
        var poisson = Load(PosteriorFiles.PoissonFile());
        ReadOnlyDataFrame counts = [ReadOnlySeries.Create([0d, 400], name: "x"), ReadOnlySeries.Create([1f, 1], name: "hours")];
        Assert.Equal("The prediction overflowed at row 1.", Assert.Throws<OverflowException>(() => poisson.Predict(counts)).Message);
        Assert.Equal("The prediction overflowed at row 1.", Assert.Throws<OverflowException>(() => poisson.PredictDraws(counts)).Message);

        var gaussian = Load(PosteriorFiles.GaussianFile());
        ReadOnlyDataFrame means = [ReadOnlySeries.Create([1e308], name: "x"), ReadOnlySeries.Create([0], name: "shift")];
        Assert.Equal("The predictor overflowed at row 0.", Assert.Throws<OverflowException>(() => gaussian.Predict(means)).Message);
    }

    [Fact]
    public void OnlyAPosteriorHasDraws()
    {
        var gaussian = Load(PosteriorFiles.GaussianFile());
        Assert.Equal((PredictorSource.Posterior, 2, false, false),
            (gaussian.Source, gaussian.DrawCount, gaussian.HasCovariance, gaussian.IsSingular));
        Assert.Equal((3, 1.25, 40.5, 30d, true), Checks(gaussian));
        Assert.Equal((0, null, null, null, true), Checks(Load(PosteriorFiles.PoissonFile())));
        Assert.Equal((0, double.PositiveInfinity, null, null, false), Checks(Load(GroupedFile())));

        var estimate = Load(PredictorFiles.PoissonFile());
        Assert.Equal((PredictorSource.Estimate, 0), (estimate.Source, estimate.DrawCount));
        Assert.Null(estimate.PosteriorChecks);
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create([0.25], name: "x"), ReadOnlySeries.Create([1f], name: "hours")];
        Assert.Contains("Use Predict.", Assert.Throws<InvalidOperationException>(() => estimate.PredictDraws(frame)).Message,
            StringComparison.Ordinal);
        Assert.Throws<ArgumentNullException>("data", () => gaussian.PredictDraws(null!));
        Assert.Throws<ArgumentException>("scale", () => gaussian.PredictDraws(frame, PredictionScale.Rate));

        static (int, double?, double?, double?, bool) Checks(RegressionPredictor predictor)
        {
            var checks = predictor.PosteriorChecks!;
            return (checks.Divergences, checks.RankNormalizedRHat, checks.BulkEffectiveSampleSize, checks.TailEffectiveSampleSize,
                checks.IsModelProved);
        }
    }

    [Fact]
    public void AFrameWithoutRowsGivesNoPredictions()
    {
        var predictor = Load(PosteriorFiles.PoissonFile());
        ReadOnlyDataFrame frame = [ReadOnlySeries.Create<double>([], name: "x"), ReadOnlySeries.Create<float>([], name: "hours")];
        Assert.Empty(predictor.Predict(frame));
        Assert.Equal((0, 2), (predictor.PredictDraws(frame).RowCount, predictor.PredictDraws(frame).DrawCount));
    }

    [Theory]
    [InlineData("UnknownField", "\"draws\":2", "\"draws\":2,\"covarianceFactor\":1")]
    [InlineData("UnknownField", "\"draws\":2", "\"draws\":2,\"residualScale\":1")]
    [InlineData("UnknownField", "\"divergences\":0", "\"divergences\":0,\"singular\":true")]
    [InlineData("MissingField", "\"draws\":2,", "")]
    [InlineData("InvalidValue", "\"draws\":2", "\"draws\":0")]
    [InlineData("InvalidValue", "\"draws\":2", "\"draws\":-2")]
    [InlineData("InvalidValue", "\"draws\":2", "\"draws\":2.5")]
    [InlineData("DimensionMismatch", "\"draws\":2", "\"draws\":4")]
    [InlineData("UnknownType", "\"elementType\":\"float32\"", "\"elementType\":\"float16\"")]
    [InlineData("UnknownType", "\"elementType\":\"float32\"", "\"elementType\":\"float64\"")] // The arrays have the other type.
    [InlineData("MissingField", "\"checks\":{\"divergences\":0,\"rHat\":\"Infinity\",\"modelProved\":false},", "")]
    [InlineData("MissingField", "\"divergences\":0,", "")]
    [InlineData("InvalidValue", "\"divergences\":0", "\"divergences\":-1")]
    [InlineData("InvalidValue", "\"rHat\":\"Infinity\"", "\"rHat\":\"NaN\"")]
    [InlineData("InvalidValue", "\"rHat\":\"Infinity\"", "\"rHat\":-1")]
    [InlineData("InvalidValue", "\"rHat\":\"Infinity\"", "\"bulkEffectiveSampleSize\":\"Infinity\"")]
    [InlineData("InvalidValue", "\"rHat\":\"Infinity\"", "\"tailEffectiveSampleSize\":-4")]
    [InlineData("MissingField", ",\"modelProved\":false", "")]
    [InlineData("InvalidValue", "\"modelProved\":false", "\"modelProved\":0")]
    [InlineData("MissingField", ",\"factor\":{\"array\":\"varying.1.factor\"}", "")]
    [InlineData("MissingField", "\"effects\":{\"array\":\"varying.1.effects\"},", "")]
    [InlineData("DimensionMismatch", ",{\"effects\":{\"array\":\"varying.1.effects\"},\"factor\":{\"array\":\"varying.1.factor\"}}", "")]
    [InlineData("InvalidReference", "\"weights\":{\"array\":\"weights\"},", "")] // Nothing uses the array.
    public void ABadPosteriorFileFailsWithANamedError(string word, string old, string replacement)
    {
        var changed = Replace(Grouped, old, replacement);
        var arrays = GroupedArrays();
        foreach (var name in arrays.Keys.Where(name => word != "InvalidReference" && !changed.Contains($"\"{name}\"", StringComparison.Ordinal)).ToArray())
        {
            arrays.Remove(name);
        }

        AssertWord(word, Wrap(changed, arrays));
    }

    [Fact]
    public void EachNumberOfAPosteriorHasARange()
    {
        Fails(PosteriorFiles.GaussianArrays, PosteriorFiles.Gaussian, "coefficients", 3, double.NaN);
        Fails(PosteriorFiles.GaussianArrays, PosteriorFiles.Gaussian, "residualScale", 1, -1d);
        Fails(PosteriorFiles.GaussianArrays, PosteriorFiles.Gaussian, "residualScale", 1, double.PositiveInfinity);
        Fails(GroupedArrays, Grouped, "varying.0.effects", 11, float.NaN);
        Fails(GroupedArrays, Grouped, "varying.0.factor", 5, float.PositiveInfinity);
        Fails(GroupedArrays, Grouped, "varying.0.factor", 3, -2f); // The first diagonal entry of the second draw.
        Fails(GroupedArrays, Grouped, "varying.0.factor", 5, -0.5f); // The last one.
        Fails(GroupedArrays, Grouped, "weights", 0, 0d);
        Fails(GroupedArrays, Grouped, "weights", 0, -0.25);
        Fails(GroupedArrays, Grouped, "weights", 0, 0.25 + 1e-8); // The sum is not 1.

        // A file leaves out equal weights.
        var arrays = GroupedArrays();
        arrays["weights"] = (new[] { 0.5, 0.5 }, [2]);
        AssertWord("InvalidValue", Wrap(Grouped, arrays));

        // A diagonal covariance has zeros off the diagonal.
        var diagonal = Replace(Grouped, "\"covariance\":\"unstructured\"", "\"covariance\":\"diagonal\"");
        Fails(GroupedArrays, diagonal, "varying.0.factor", 0, 1f);
        arrays = GroupedArrays();
        arrays["varying.0.factor"] = (new[] { 1f, 0, 2, 2, 0, 0.5f }, [2, 3]);
        Assert.Equal(2, Load(Wrap(diagonal, arrays)).DrawCount);

        static void Fails<T>(Func<Dictionary<string, (Array Values, int[] Shape)>> create, string content, string array, int index, T value)
        {
            var arrays = create();
            ((T[])arrays[array].Values)[index] = value;
            AssertWord("InvalidValue", Wrap(content, arrays));
        }
    }

    [Fact]
    public void TheWeightCheckIncludesTheSmallestDraws()
    {
        // The excess over 1 is 1.000002e-9. Adding each small weight directly to 1 would lose all thirty.
        var weights = Enumerable.Repeat(1e-16, 32).ToArray();
        weights[0] = 1;
        weights[^1] = 9.99999e-10;
        var content = Replace(PosteriorFiles.Poisson, "\"draws\":2", "\"draws\":32,\"weights\":{\"array\":\"weights\"}");
        var arrays = PosteriorFiles.PoissonArrays();
        arrays["coefficients"] = (new float[64], [32, 2]);
        arrays["weights"] = (weights, [32]);
        AssertWord("InvalidValue", Wrap(content, arrays));

        weights[^1] = 9.99995e-10;
        Assert.Equal(32, Load(Wrap(content, arrays)).DrawCount);
    }

    [Fact]
    public void TheFactorLengthChecksTheSizeAfterHalving()
    {
        // 65,535 rows have 2^31 - 2^15 entries. One more row would take the length past Int32.MaxValue.
        Assert.Equal(2_147_450_880, PredictorPosterior.TriangleLength(65_535));
        Assert.Throws<OverflowException>(() => PredictorPosterior.TriangleLength(65_536));
    }

    [Fact]
    public void SinglePrecisionThatOverflowsNamesTheOption()
    {
        Assert.Equal(1e39, PredictorNumbers.Create([1e39], useDoublePrecision: true)[0]);
        var error = Assert.Throws<OverflowException>(() => PredictorNumbers.Create([1, -1e39], useDoublePrecision: false));
        Assert.Contains("PredictorOptions.UseDoublePrecision", error.Message, StringComparison.Ordinal);
    }

    private static void Check(ReadOnlySpan<double> expected, ReadOnlySpan<double> actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        for (var i = 0; i < expected.Length; i++)
        {
            Assert.Equal(expected[i], actual[i], Tolerance * Math.Max(1, Math.Abs(expected[i])));
        }
    }

    private static void AssertWord(string word, byte[] bytes) =>
        Assert.StartsWith(word + ". ", Assert.Throws<FormatException>(() => Load(bytes)).Message, StringComparison.Ordinal);
}
