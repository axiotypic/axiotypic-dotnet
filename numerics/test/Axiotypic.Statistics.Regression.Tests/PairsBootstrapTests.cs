// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

public sealed class PairsBootstrapTests
{
    [Fact]
    public void TheTableShowsEachIntervalAndEscapesItsNameOnce()
    {
        const string Name = "a|b\n\u202Ec";
        var x = Enumerable.Range(1, 20).Select(i => (double)i).ToArray();
        var design = new DesignMatrixBuilder().Intercept().Continuous(Name, x).Build();
        var spec = new RegressionSpec(design, Response.Gaussian([.. x.Select(i => i + i % 3)]), Link.Identity);
        var token = TestContext.Current.CancellationToken;
        var result = PairsBootstrap.ConfidenceIntervals(GeneralizedLinearModel.Fit(spec, token).GetFitOrThrow(), 32, 7,
            level: 0.9, method: BootstrapIntervalMethod.Basic, cancellationToken: TestContext.Current.CancellationToken);
        var table = Assert.IsType<TableBlock>(Assert.Single(result.ToContent(new() { MaxDigits = null }).Blocks));
        Assert.Equal("Pairs bootstrap. Repeats: 32. Seed: 7.", table.Title!.ToString());
        Assert.Equal("Method: Basic. Confidence level: 0.9.", Assert.Single(table.Notes).ToString());
        Assert.Equal(2, table.Rows.Length);
        for (var i = 0; i < result.Labels.Count; i++)
        {
            var value = result.Intervals[i];
            Assert.Equal([result.Labels[i], Show(value.Estimate), Show(value.StandardError), Show(value.Lower), Show(value.Upper)],
                table.Rows[i].Select(cell => cell.ToString()));
        }

        var limited = Assert.IsType<TableBlock>(Assert.Single(result.ToContent(new() { MaxRows = 1 }).Blocks));
        Assert.Equal(new OmittedRows(1, 1), limited.OmittedRows);
        Assert.Contains(@"a|b\n\u202Ec", result.ToString(), StringComparison.Ordinal);
        Assert.Contains(@"a\|b\\n\\u202Ec", MarkdownContentWriter.Render(result), StringComparison.Ordinal);
        Assert.Contains(@"a|b\n\u202Ec", HtmlContentWriter.Render(result), StringComparison.Ordinal);

        static string Show(double value) => value.ToString(CultureInfo.InvariantCulture);
    }

    [Theory]
    [InlineData(BootstrapIntervalMethod.Percentile)]
    [InlineData(BootstrapIntervalMethod.Basic)]
    [InlineData(BootstrapIntervalMethod.BiasCorrectedAndAccelerated)]
    public void EveryCoefficientAndContrastUsesTheSameSampleOfRows(BootstrapIntervalMethod method)
    {
        var token = TestContext.Current.CancellationToken;
        var x = Enumerable.Range(1, 16).Select(i => (double)i).ToArray();
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", x, center: Center.Mean).Build();
        var offset = Offset.Fixed(x);
        var values = x.Select(v => 4 + 3 * v + v % 3).ToArray();
        var spec = new RegressionSpec(design, Response.Gaussian(values), Link.Identity, offset);
        var fit = GeneralizedLinearModel.Fit(spec, token).GetFitOrThrow();
        var contrast = Contrast.Stack(Contrast.ForColumn(fit.Schema.Columns[0]), Contrast.Difference(design, 15, 0));
        var joint = PairsBootstrap.ConfidenceIntervals(fit, 199, 64, contrast, method: method, maxDegreeOfParallelism: 4,
            cancellationToken: token);
        var serial = PairsBootstrap.ConfidenceIntervals(fit, 199, 64, contrast, method: method, maxDegreeOfParallelism: 1,
            cancellationToken: token);
        var coefficients = PairsBootstrap.ConfidenceIntervals(fit, 199, 64, method: method, cancellationToken: token);
        Assert.Equal(0, joint.Failed);
        Assert.Equal(contrast.Labels, joint.Labels);
        Assert.Equal(["Intercept", "x"], coefficients.Labels);
        Assert.Equal(method == BootstrapIntervalMethod.BiasCorrectedAndAccelerated ? x.Length : 0, joint.Jackknife.Count);
        CheckIntervals(joint, contrast.Evaluate(fit.Coefficients));
        CheckIntervals(coefficients, fit.Coefficients.AsReadOnlySpan());

        void CheckIntervals(PairsBootstrap result, ReadOnlySpan<double> estimates)
        {
            Assert.Equal(estimates.Length, result.Intervals.Count);
            for (var j = 0; j < estimates.Length; j++)
            {
                var column = result.Replicates.Select(r => r.Estimates[j]).ToArray();
                var deleted = result.Jackknife.Select(r => r.Estimates[j]).ToArray();
                var expected = Bootstrap.ConfidenceIntervalFromReplicates(estimates[j], column,
                    method: method, jackknife: deleted);
                Assert.True(double.IsFinite(expected.Lower) && double.IsFinite(expected.Upper));
                Assert.Equal(expected, result.Intervals[j]);
            }
        }

        Assert.Equal(serial.Intervals.ToArray(), joint.Intervals.ToArray());
        for (var i = 0; i < joint.Replicates.Count; i++)
        {
            var actual = joint.Replicates[i].Estimates;
            Assert.Equal(serial.Replicates[i].Estimates.ToArray(), actual.ToArray());
            Assert.Equal(coefficients.Replicates[i].Estimates[0], actual[0]);
            Assert.Equal(15 * coefficients.Replicates[i].Estimates[1], actual[1], 11);
        }

        var rng = new Philox(((UInt128)0x50414952 << 96) | 64, 0);
        var ids = Enumerable.Range(0, x.Length).Select(_ => rng.NextInt32(x.Length)).ToArray();
        var meanX = ids.Average(i => x[i]);
        var meanY = ids.Average(i => values[i] - x[i]);
        var slope = ids.Sum(i => (x[i] - meanX) * (values[i] - x[i] - meanY)) /
            ids.Sum(i => Math.Pow(x[i] - meanX, 2));
        Assert.Equal(slope, coefficients.Replicates[0].Estimates[1], 12);
        Assert.Equal(meanY + (x.Average() - meanX) * slope, coefficients.Replicates[0].Estimates[0], 12);
    }

    [Theory]
    [InlineData(BootstrapIntervalMethod.Percentile)]
    [InlineData(BootstrapIntervalMethod.Basic)]
    [InlineData(BootstrapIntervalMethod.BiasCorrectedAndAccelerated)]
    public void GroupedLogitAndPoissonIntervalsKeepTheirDenominators(BootstrapIntervalMethod method)
    {
        var token = TestContext.Current.CancellationToken;
        int[] counts = [2, 6, 3, 8, 4, 12, 7, 6];
        int[] sizes = [5, 9, 11, 13, 15, 16, 24, 22];
        var design = new DesignMatrixBuilder(counts.Length).Intercept().Build();
        var logit = new RegressionSpec(design, Response.Binomial(counts, sizes), Link.Logit);
        var rate = new RegressionSpec(design, Response.Poisson(counts), Link.Log, Offset.LogExposure<int>(sizes));
        foreach (var spec in new[] { logit, rate })
        {
            var fit = GeneralizedLinearModel.Fit(spec, token).GetFitOrThrow();
            var result = PairsBootstrap.ConfidenceIntervals(fit, 199, 37, method: method, cancellationToken: token);
            Assert.Equal(0, result.Failed);
            Assert.Equal(0, result.FailedJackknife);
            var interval = Assert.Single(result.Intervals);
            Assert.Equal(method, interval.Method);
            Assert.True(interval.Lower < interval.Estimate && interval.Estimate < interval.Upper);
            double Estimate(int hits, int size) => Math.Log((double)hits / (spec == logit ? size - hits : size));
            for (var i = 0; i < result.Replicates.Count; i++)
            {
                var rng = new Philox(((UInt128)0x50414952 << 96) | 37, (uint)i);
                var rows = Enumerable.Range(0, counts.Length).Select(_ => rng.NextInt32(counts.Length)).ToArray();
                var expected = Estimate(rows.Sum(j => counts[j]), rows.Sum(j => sizes[j]));
                Assert.Equal(expected, result.Replicates[i].Estimates[0], 9);
            }

            if (method == BootstrapIntervalMethod.BiasCorrectedAndAccelerated)
            {
                Assert.Equal(counts.Length, result.Jackknife.Count);
                for (var i = 0; i < counts.Length; i++)
                {
                    var expected = Estimate(counts.Sum() - counts[i], sizes.Sum() - sizes[i]);
                    Assert.Equal(expected, result.Jackknife[i].Estimates[0], 9);
                }
            }
        }
    }

    [Fact]
    public void RoundingInEachResponseIsDiscountedByItsLeverage()
    {
        // The columns are perpendicular to (1, 1, -1), so I - H projects onto that vector.
        // Each diagonal of I - H is therefore 1/3. None of the responses is a whole number.
        var design = new DesignMatrixBuilder().Continuous("x", [1, 0, 1]).Continuous("z", [0, 1, 1]).Build();
        double[] responses = [0.125, 0.25, 0.5];
        var spec = new RegressionSpec(design, Response.Gaussian(responses), Link.Identity);
        var sizes = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow().GetRoundedSizes();
        for (var i = 0; i < responses.Length; i++)
        {
            Assert.Equal(responses[i] / 3, sizes[i], 1e-15);
        }
    }

    [Fact]
    public void ASaturatedGaussianFitReportsFailedDeleteOneFits()
    {
        var design = new DesignMatrixBuilder().Intercept().Continuous("x", [0, 1]).Build();
        var spec = new RegressionSpec(design, Response.Gaussian([1, 2]), Link.Identity);
        var fit = GeneralizedLinearModel.FitGaussian(spec).GetFitOrThrow();
        var result = PairsBootstrap.ConfidenceIntervals(fit, 20, 7,
            method: BootstrapIntervalMethod.BiasCorrectedAndAccelerated, cancellationToken: TestContext.Current.CancellationToken);
        Assert.Equal(2, result.FailedJackknife);
        Assert.All(result.Jackknife, row => Assert.Equal(FitStatus.RankDeficient, row.Status));
        Assert.All(result.Intervals, interval => Assert.True(double.IsNaN(interval.Lower) && double.IsNaN(interval.Upper)));
    }

    [Fact]
    public void MissingCategoryFailsInPlaceIncludingDeleteOneFits()
    {
        var token = TestContext.Current.CancellationToken;
        var design = new DesignMatrixBuilder().Intercept()
            .Categorical<string>("g", ["a", "a", "a", "b"], levels: ["a", "b"], coding: Coding.Treatment("a")).Build();
        var spec = new RegressionSpec(design, Response.Gaussian([1, 2, 3, 6]), Link.Identity);
        var fit = GeneralizedLinearModel.Fit(spec, token).GetFitOrThrow();
        var result = PairsBootstrap.ConfidenceIntervals(fit, 100, 282,
            method: BootstrapIntervalMethod.BiasCorrectedAndAccelerated, cancellationToken: token);
        Assert.Equal(100, result.Replicates.Count);
        Assert.InRange(result.Failed, 1, 99);
        Assert.Equal(result.Failed, result.Replicates.Count(x => x.Status == FitStatus.RankDeficient));
        Assert.Equal(1, result.FailedJackknife);
        Assert.Equal(FitStatus.RankDeficient, result.Jackknife[3].Status);
        var content = result.ToContent(ContentOptions.Default);
        var warnings = content.Blocks.OfType<CalloutBlock>().ToArray();
        Assert.All(warnings, warning => Assert.Equal(CalloutKind.Warning, warning.Kind));
        Assert.Equal([FormattableString.Invariant($"Failed bootstrap refits: {result.Failed}. Standard errors and limits are unavailable."),
            "Failed delete-one refits: 1. The BCa limits are unavailable."], warnings.Select(warning => warning.Text.ToString()));
        Assert.DoesNotContain("NaN", result.ToString(), StringComparison.Ordinal);
        Assert.True(result.Jackknife[3].Estimates.IsEmpty);
        Assert.All(result.Intervals, i => Assert.True(double.IsNaN(i.Lower) &&
            double.IsNaN(i.Upper) && double.IsNaN(i.StandardError)));
    }

    [Fact]
    public void BernoulliSeparationIsRetainedInBootstrapAndJackknifeOrder()
    {
        var token = TestContext.Current.CancellationToken;
        var spec = new RegressionSpec(new DesignMatrixBuilder(4).Intercept().Build(),
            Response.Bernoulli([0, 0, 0, 1]), Link.Logit);
        var result = PairsBootstrap.ConfidenceIntervals(GeneralizedLinearModel.Fit(spec, token).GetFitOrThrow(), 100, 7,
            method: BootstrapIntervalMethod.BiasCorrectedAndAccelerated,
            cancellationToken: token);
        Assert.InRange(result.Failed, 1, 99);
        Assert.Equal(result.Failed, result.Replicates.Count(x => x.Status == FitStatus.Separated));
        Assert.Equal(1, result.FailedJackknife);
        Assert.Equal(FitStatus.Separated, result.Jackknife[3].Status);
        Assert.True(double.IsNaN(result.Intervals[0].Lower));
    }

    [Fact]
    public void OneSidedLimitMatchesTheCorrespondingTwoSidedQuantile()
    {
        var token = TestContext.Current.CancellationToken;
        var spec = new RegressionSpec(new DesignMatrixBuilder(5).Intercept().Build(),
            Response.Gaussian([1, 3, 4, 7, 10]), Link.Identity);
        var fit = GeneralizedLinearModel.Fit(spec, token).GetFitOrThrow();
        var both = PairsBootstrap.ConfidenceIntervals(fit, 99, 159, level: 0.9, cancellationToken: token);
        var greater = PairsBootstrap.ConfidenceIntervals(fit, 99, 159, level: 0.95,
            alternative: AlternativeHypothesis.Greater, cancellationToken: token);
        Assert.Equal(both.Intervals[0].Lower, greater.Intervals[0].Lower, 12);
        Assert.Equal(double.PositiveInfinity, greater.Intervals[0].Upper);
    }

    [Fact]
    public void InvalidRequestsAndCancellationFailBeforeSampling()
    {
        var token = TestContext.Current.CancellationToken;
        var design = new DesignMatrixBuilder(3).Intercept().Build();
        var spec = new RegressionSpec(design, Response.Gaussian([1, 2, 3]), Link.Identity);
        var fit = GeneralizedLinearModel.Fit(spec, token).GetFitOrThrow();
        var wrong = Contrast.ForColumn(new DesignMatrixBuilder(3).Intercept().Build().Schema.Columns[0]);
        Assert.Throws<ArgumentException>("contrast", () =>
            PairsBootstrap.ConfidenceIntervals(fit, 10, 1, wrong, cancellationToken: token));
        Assert.Throws<ArgumentOutOfRangeException>(() => PairsBootstrap.ConfidenceIntervals(fit, 1, 1, cancellationToken: token));
        Assert.Throws<ArgumentOutOfRangeException>(() => PairsBootstrap.ConfidenceIntervals(fit, 10, 1, level: 1, cancellationToken: token));
        Assert.Throws<OperationCanceledException>(() => PairsBootstrap.ConfidenceIntervals(fit, 10, 1,
            cancellationToken: new CancellationToken(true)));
    }
}
