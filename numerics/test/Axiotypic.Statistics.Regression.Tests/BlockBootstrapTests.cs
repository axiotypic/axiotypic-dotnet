// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

public sealed class BlockBootstrapTests
{
    [Theory]
    [InlineData("gaussian", BootstrapIntervalMethod.Percentile)]
    [InlineData("gaussianNoInterceptOffset", BootstrapIntervalMethod.Basic)]
    [InlineData("binomial", BootstrapIntervalMethod.Percentile)]
    [InlineData("poisson", BootstrapIntervalMethod.Basic)]
    public void TheDrawsDoNotDependOnTheThreads(string name, BootstrapIntervalMethod method)
    {
        var token = TestContext.Current.CancellationToken;
        var fit = RobustErrorTests.FitCase(name, ModelReference.Cosine(name));
        var months = CosineErrorTests.Months(fit.ObservationCount);
        var slope = Contrast.ForTerm(fit.Schema.Term("x"));
        var one = Run(1, null);
        var four = Run(4, null);
        var contrast = Run(-1, slope);
        Assert.Equal(0, one.Failed);
        Assert.Equal(one.Intervals, four.Intervals);
        var index = fit.Schema.Term("x").ColumnIndices[0];
        for (var i = 0; i < one.Replicates.Count; i++)
        {
            Assert.Equal(one.Replicates[i].Estimates.ToArray(), four.Replicates[i].Estimates.ToArray());
            Assert.Equal(one.Replicates[i].Estimates[index], contrast.Replicates[i].Estimates[0]);
        }

        Assert.Equal(["x"], contrast.Labels);
        Assert.Equal((method, 7, (int?)7), (one.Intervals[0].Method, one.BlockLength, one.Intervals[0].BlockLength));
        Assert.Equal(new PhiloxStreamRange(64, RandomStreamOperation.RegressionBlockBootstrap, 99), one.Streams);

        // Refit the third sample from its documented stream.
        var random = new Philox(((UInt128)0x424C4F4B << 96) | 64, 2);
        var n = fit.ObservationCount;
        var rows = new int[n];
        for (var i = 0; i < n; i++)
        {
            rows[i] = i % 7 == 0 ? random.NextInt32(n) : (rows[i - 1] + 1) % n;
        }

        var refit = GeneralizedLinearModel.Fit(fit.Specification.SelectRows(rows), token).GetFitOrThrow();
        Assert.Equal(refit.Coefficients.AsReadOnlySpan().ToArray(), one.Replicates[2].Estimates.ToArray());

        BlockBootstrap Run(int threads, Contrast? rowsOfInterest) => BlockBootstrap.ConfidenceIntervals(
            fit, months, 7, 99, 64, rowsOfInterest, method: method, maxDegreeOfParallelism: threads, cancellationToken: token);
    }

    [Fact]
    public void TheTableNamesTheMethodInEveryRow()
    {
        var fit = RobustErrorTests.FitCase("gaussian", ModelReference.Cosine("gaussian"));
        var result = BlockBootstrap.ConfidenceIntervals(fit, CosineErrorTests.Months(120), 10, 99, 1,
            cancellationToken: TestContext.Current.CancellationToken);
        var table = result.ToDataFrame();
        Assert.Equal(["Intercept", "x", "z"], ((IReadOnlySeries<string>)table["term"]!).AsReadOnlySpan().ToArray());
        Assert.Equal(Enumerable.Repeat("Circular block bootstrap", 3),
            ((IReadOnlySeries<string>)table["method"]!).AsReadOnlySpan().ToArray());
        Assert.Equal([10, 10, 10], ((IReadOnlySeries<int>)table["blockLength"]!).AsReadOnlySpan().ToArray());
        Assert.Equal(result.Intervals.Select(interval => interval.Upper),
            ((IReadOnlySeries<double>)table["upper"]!).AsReadOnlySpan().ToArray());
    }

    [Fact]
    public void AFailedRefitMakesTheLimitsUndefined()
    {
        // The last predictor is zero outside one block of rows, and many samples leave that block out.
        var design = new DesignMatrixBuilder().Intercept()
            .Continuous("late", [0d, 0, 0, 0, 0, 0, 0, 0, 0, 0, 1, 2]).Build();
        var fit = GeneralizedLinearModel.FitGaussian(new RegressionSpec(
            design, Response.Gaussian([1d, 3, 2, 5, 4, 6, 2, 1, 4, 3, 5, 8]), Link.Identity)).GetFitOrThrow();
        var result = BlockBootstrap.ConfidenceIntervals(fit, CosineErrorTests.Months(12), 4, 99, 1,
            cancellationToken: TestContext.Current.CancellationToken);
        Assert.InRange(result.Failed, 1, 98);
        Assert.Contains(result.Replicates, replicate => replicate.Status == FitStatus.RankDeficient);
        Assert.True(double.IsNaN(result.Intervals[1].Lower));
    }

    [Fact]
    public void ArgumentsThatCannotWorkAreRefused()
    {
        var token = TestContext.Current.CancellationToken;
        var fit = RobustErrorTests.FitCase("gaussian", ModelReference.Cosine("gaussian"));
        var other = RobustErrorTests.FitCase("gaussian", ModelReference.Cosine("gaussian"));
        Assert.Throws<ArgumentException>("periods", () => Run(fit, 119, 10));
        Assert.Throws<ArgumentOutOfRangeException>("blockLength", () => Run(fit, 120, 61));
        Assert.Throws<ArgumentOutOfRangeException>("blockLength", () => Run(fit, 120, 0));
        Assert.Throws<ArgumentException>("method",
            () => Run(fit, 120, 10, BootstrapIntervalMethod.BiasCorrectedAndAccelerated));
        Assert.Throws<ArgumentOutOfRangeException>("maxDegreeOfParallelism", () => BlockBootstrap.ConfidenceIntervals(fit,
            CosineErrorTests.Months(120), 10, 9, 1, maxDegreeOfParallelism: 0, cancellationToken: token));
        Assert.Throws<ArgumentException>("contrast", () => BlockBootstrap.ConfidenceIntervals(fit,
            CosineErrorTests.Months(120), 10, 9, 1, Contrast.ForTerm(other.Schema.Term("x")), cancellationToken: token));

        using var stream = new MemoryStream();
        fit.Save(stream);
        stream.Position = 0;
        var error = Assert.Throws<InvalidOperationException>(
            () => Run(GeneralizedLinearModel.Load<GaussianFit>(stream), 120, 10));
        Assert.StartsWith("TrainingDataRequired.", error.Message, StringComparison.Ordinal);

        BlockBootstrap Run(RegressionFit from, int months, int length,
            BootstrapIntervalMethod method = BootstrapIntervalMethod.Percentile) => BlockBootstrap.ConfidenceIntervals(
                from, CosineErrorTests.Months(months), length, 9, 1, method: method, cancellationToken: token);
    }

    /// <summary>The bound was set before the first run. The usual intervals hold 65% for the same data.</summary>
    [Fact]
    [Trait("Tier", "Slow")]
    public void BlocksOfMonthsHoldTheSlopeMoreOftenThanTheUsualErrors()
    {
        const int Cases = 1_000;
        const int Count = 120;
        var periods = CosineErrorTests.Months(Count);
        var shares = CoverageSimulation.Run(Cases, 2, random =>
        {
            var fit = CoverageSimulation.FitLine(CoverageSimulation.Autoregression(random, Count, 0.8),
                CoverageSimulation.Autoregression(random, Count, 0.8));
            var blocks = BlockBootstrap.ConfidenceIntervals(fit, periods, 10, 399, random.NextUInt64(), maxDegreeOfParallelism: 1);
            return [fit.GetCoefficientTest(1).GetConfidenceInterval(), (blocks.Intervals[1].Lower, blocks.Intervals[1].Upper)];
        });

        // Four standard errors of a difference between two shares near 70% are at most 8.2 points.
        Assert.True(shares[1] > shares[0] + 0.082, $"The usual errors held {shares[0]:P1}, and blocks {shares[1]:P1}.");
    }
}
