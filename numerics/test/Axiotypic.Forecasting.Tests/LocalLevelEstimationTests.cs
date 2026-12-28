// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Forecasting;

public sealed class LocalLevelEstimationTests
{
    [Fact]
    public void OrthogonalContrastsGiveBothVariances()
    {
        // Differences 5 and -1 give squared orthogonal contrasts 8 and 18.
        // Their variances are Q + R and Q + 3R.
        var estimate = LocalLevelEstimation.Fit([0, 5, 4]);
        Assert.Equal(3, estimate.LevelVariance, 1e-8 + 3e-7);
        Assert.Equal(5, estimate.MeasurementVariance, 1e-8 + 5e-7);
        Assert.Equal(-6.241722249402018, estimate.Model.LogLikelihood, 1e-12);
        Assert.False(estimate.AtBoundary);
        Assert.InRange(estimate.Evaluations, 129, 1024);
    }

    [Theory]
    [InlineData(0, 0, 1.0 / 3)]
    [InlineData(2, 1, 0)]
    public void EitherVarianceCanVanishAtTheMaximum(double last, double q, double r)
    {
        var estimate = LocalLevelEstimation.Fit([0, 1, last]);
        Assert.True(estimate.AtBoundary);
        Assert.Equal(q, estimate.LevelVariance);
        Assert.Equal(r, estimate.MeasurementVariance, 1e-12);
        Assert.Equal(q, estimate.Gain);
    }

    [Fact]
    public void OnlyObservedValuesCountForEstimation()
    {
        Assert.Throws<ArgumentException>(() => LocalLevelEstimation.Fit([]));
        Assert.Throws<ArgumentException>(() => LocalLevelEstimation.Fit([double.NaN, double.NaN, double.NaN]));
        Assert.Throws<ArgumentException>(() => LocalLevelEstimation.Fit([2, double.NaN, 3, double.NaN]));
        Assert.Throws<ArgumentException>(() => LocalLevelEstimation.Fit([1, 2, double.PositiveInfinity]));
        Assert.Throws<InvalidOperationException>(() => LocalLevelEstimation.Fit([1, double.NaN, 1, 1]));
        Assert.Throws<InvalidOperationException>(() => LocalLevelEstimation.Fit([0, 5, 4], maxEvaluations: 8));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.05)]
    [InlineData(0.5)]
    [InlineData(0.95)]
    [InlineData(1)]
    public void EveryProfilePrefixMatchesTheBatchContrasts(double gain)
    {
        double[] values = [double.NaN, 1, 3, double.NaN, 2, 5, 4, double.NaN, double.NaN, 7, 6, double.NaN];
        var q = gain * gain;
        var r = 1 - gain;
        for (var end = 3; end <= values.Length; end++)
        {
            var history = values[..end];
            var batch = LevelDifferences.Solve(history, q, r);
            var profile = LocalLevelProfile.Evaluate(history, gain);
            var m = history.Count(double.IsFinite) - 1;
            Assert.Equal(m, profile.Count);
            Assert.Equal(batch.Squares, profile.Squares, 1e-12);
            Assert.Equal(batch.LogDeterminant, profile.LogDeterminant, 1e-12);
            Assert.Equal(batch.Squares / m, profile.Scale, 1e-12);

            var model = Assert.IsType<LocalLevelModel>(Forecasters.LocalLevel(q, r).Fit(history));
            Assert.Equal(batch.Level, model.Level, 1e-12);
            Assert.Equal(batch.Variance, model.Variance, 1e-12);
            var constant = (m + 1) * Math.Log(2 * Math.PI);
            Assert.Equal(-0.5 * (constant + batch.LogDeterminant + batch.Squares), model.LogLikelihood, 1e-12);

            var scale = profile.Scale;
            var fitted = LevelDifferences.Solve(history, q * scale, r * scale);
            var expected = -0.5 * (constant + fitted.LogDeterminant + fitted.Squares);
            Assert.Equal(expected, profile.LogLikelihood, 1e-12);
            Assert.Equal((q + r) * scale * (fitted.ChangeScore - fitted.NoiseScore), profile.Score, 1e-12);
        }
    }

    [Fact]
    public void LeadingAndTrailingGapsOnlyChangeTheFinalPrediction()
    {
        double[] values = [1, 3, double.NaN, 2, 5, 4, double.NaN, 7, 6];
        var fit = LocalLevelEstimation.Fit(values);
        var padded = LocalLevelEstimation.Fit([double.NaN, .. values, double.NaN, double.NaN]);
        Assert.Equal(fit.LevelVariance, padded.LevelVariance);
        Assert.Equal(fit.MeasurementVariance, padded.MeasurementVariance);
        Assert.Equal(fit.Model.LogLikelihood, padded.Model.LogLikelihood);
        Assert.Equal(fit.Model.Level, padded.Model.Level);
        Assert.Equal(fit.Model.Variance + 2 * fit.LevelVariance, padded.Model.Variance, 1e-12);
        var batch = LevelDifferences.Solve(values, fit.LevelVariance, fit.MeasurementVariance);
        Assert.Equal(0, batch.NoiseScore, 1e-9);
        Assert.Equal(0, batch.ChangeScore, 1e-9);
        Assert.Equal(batch.Level, fit.Model.Level, 1e-12);
        Assert.Equal(batch.Variance, fit.Model.Variance, 1e-12);
        var saved = fit.Model.Forecast(3).Total.GetInterval(0.9);
        Array.Fill(values, 0.0);
        Assert.Equal(saved, fit.Model.Forecast(3).Total.GetInterval(0.9));
    }

    [Theory]
    [InlineData(1e16)]
    [InlineData(-1e16)]
    public void FittingPreservesSmallChangesAtLargeOffsets(double origin)
    {
        var fit = LocalLevelEstimation.Fit([origin, origin + 10, origin + 8]);
        Assert.Equal(12, fit.LevelVariance, 1e-9);
        Assert.Equal(20, fit.MeasurementVariance, 1e-9);
        Assert.Equal(-6.241722249402018 - 2 * Math.Log(2), fit.Model.LogLikelihood, 1e-12);
    }

    [Theory]
    [InlineData(-537)]
    [InlineData(-490)]
    [InlineData(490)]
    [InlineData(510)]
    public void EstimatedVariancesHaveTheSquareOfTheObservationUnits(int exponent)
    {
        var unit = Math.ScaleB(1, exponent);
        var fit = LocalLevelEstimation.Fit([0, 5 * unit, 4 * unit]);
        Assert.Equal(3, fit.LevelVariance / unit / unit, 1e-9);
        Assert.Equal(5, fit.MeasurementVariance / unit / unit, 1e-9);
        Assert.Equal(-6.241722249402018 - 2 * Math.Log(unit), fit.Model.LogLikelihood, 1e-12);
    }

    [Fact]
    public void AnInteriorMaximumCanBeatALocallyOptimalConstantLevel()
    {
        double[] values = [-3, -2, 7, 4, 6, 7, 1, 5, -6];
        var boundary = LocalLevelProfile.Evaluate(values, 0);
        Assert.True(boundary.Score < 0);
        var fit = LocalLevelEstimation.Fit(values);
        Assert.Equal(11.283763031759321, fit.LevelVariance, 1e-8);
        Assert.Equal(10.902083914246628, fit.MeasurementVariance, 1e-8);
        // Compare the two stationary settings with statsmodels 0.14.6, including R = sample variance at Q = 0.
        Assert.Equal(0.11612248485034016, fit.Model.LogLikelihood - boundary.LogLikelihood, 1e-12);
    }

    [Fact]
    public void NearbyStationaryPointsCanHideTheHigherMaximum()
    {
        // Three roots of the difference-covariance score lie between 0.473 and 0.483.
        double[] values = [0, -0.262463964, 0.702252512, 0.973968525, .. Enumerable.Repeat(double.NaN, 9), 0.865159204];
        var fit = LocalLevelEstimation.Fit(values);
        AssertVariances(fit, 0.07228919010695017, 0.16055388369378354);
        Assert.Equal(-4.973396485849926, fit.Model.LogLikelihood, 1e-12);
    }

    [Fact]
    public void AdjacentPeaksWithoutGapsAreAlsoResolved()
    {
        double[] values = [0, 0.3114914626341116, 0.6865700083912127, -0.1749766916573703, -0.3484920878610762];
        var fit = LocalLevelEstimation.Fit(values);
        AssertVariances(fit, 0.1024061997823964, 0.08457029143527775);
        Assert.Equal(-3.822103943620791, fit.Model.LogLikelihood, 1e-12);
    }

    [Fact]
    public void LongGapsCanPutTheHigherMaximumNearZero()
    {
        var values = new double[100003];
        Array.Fill(values, double.NaN);
        values[0] = 0;
        values[50000] = 7.22526909597473;
        values[50001] = 16.076750678432997;
        values[50002] = 7.225322629650204;
        values[100002] = 2.6766837746681427;
        var fit = LocalLevelEstimation.Fit(values);
        AssertVariances(fit, 0.0000087771461119737, 37.20863425725462);
        Assert.Equal(-14.641882213753648, fit.Model.LogLikelihood, 1e-12);
    }

    [Fact]
    public void SeparatedMaximaWithIndistinguishableLikelihoodsStillFail()
    {
        // Q/(Q+R) = 0 and 0.41119034234 both give a log likelihood of -25.73588808608.
        double[] values = [-3, -2, 7, 4, 4.67004489744303, 7, 1, 5, -6];
        var error = Assert.Throws<InvalidOperationException>(() => LocalLevelEstimation.Fit(values));
        Assert.Contains("competing", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(0, 7)]
    [InlineData(-3, 7)]
    [InlineData(0, 14)]
    public void StationaryConstantLevelIsOneMaximum(double origin, double step)
    {
        // In x = Q/R the derivative is -x / ((1+x)(2x²+6x+3)).
        var fit = LocalLevelEstimation.Fit([origin, origin + step, double.NaN, origin + step]);
        Assert.True(fit.AtBoundary);
        Assert.Equal(0, fit.Gain);
        Assert.Equal(0, fit.LevelVariance);
        Assert.Equal(step * step / 3, fit.MeasurementVariance, 1e-12);
    }

    [Theory]
    [InlineData(-14)]
    [InlineData(-30)]
    public void PositiveMeasurementVarianceSurvivesNearUnitGain(int exponent)
    {
        var first = Math.ScaleB(1, 30);
        var last = Math.ScaleB(1, exponent);
        // The squared orthogonal contrasts are (first ± last)²/2.
        var r = first * last;
        var q = (first * first + last * last) / 2 - 2 * r;
        var fit = LocalLevelEstimation.Fit([first, 0, last]);
        Assert.False(fit.AtBoundary);
        AssertVariances(fit, q, r);
        Assert.Equal(-0.5 * (3 * Math.Log(2 * Math.PI) + Math.Log(q + r) + Math.Log(q + 3 * r) + 2),
            fit.Model.LogLikelihood, 1e-12);
    }

    [Fact]
    public void RoundedSubnormalVariancesCannotChangeTheFittedModel()
    {
        // Q = 6.5 times the smallest subnormal cannot be stored, even though R can.
        var unit = Math.ScaleB(1, -537);
        Assert.Throws<OverflowException>(() => LocalLevelEstimation.Fit([0, 6 * unit, 5 * unit]));
    }

    [Fact]
    public void UnrepresentableVarianceIsDistinctFromAnExactZero()
    {
        Assert.Throws<OverflowException>(() => LocalLevelEstimation.Fit([0, double.Epsilon, 0]));
        Assert.Throws<OverflowException>(() => LocalLevelEstimation.Fit([0, double.MaxValue, 0]));
    }

    private static void AssertVariances(LocalLevelEstimate fit, double q, double r)
    {
        Assert.Equal(q, fit.LevelVariance, 1e-8 + 1e-7 * q);
        Assert.Equal(r, fit.MeasurementVariance, 1e-8 + 1e-7 * r);
    }
}
