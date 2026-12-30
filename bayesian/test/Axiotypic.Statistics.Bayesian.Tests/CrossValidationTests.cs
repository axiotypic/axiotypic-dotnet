// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class CrossValidationTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;
    private static NutsOptions Short => new(7210) { Chains = 2, Warmup = 100, Draws = 100 };
    private static SamplingCheckOptions SchedulingLimits => new(maxRHat: 10, minEssPerChain: 0, minEbfmi: 0);

    [Fact]
    public void OneFoldPerRowReplaysExactLeaveOneOut()
    {
        var model = Observed([-0.5, 0.1, 0.6, 1.2]);
        var fit = model.Sample(Short with { Seed = 7200 }, cancellationToken: Token);
        var loo = model.LogLikelihood(fit, "y", Token).Loo(Token);
        var report = model.CrossValidate("y", [45, 5, -2, 0], Short, checks: SchedulingLimits, cancellationToken: Token);
        Assert.True(report.IsComplete);
        Assert.Equal([45, 5, -2, 0], report.Attempts.Select(a => a.Fold));
        for (var i = 0; i < report.Attempts.Count; i++)
        {
            var attempt = report.Attempts[i];
            Assert.Equal(Short.Seed + (ulong)i, attempt.Options.Seed);
            Assert.Equal(1, attempt.Options.MaxDegreeOfParallelism);
            var exact = model.LeaveOut(loo, i);
            var training = exact.Training.Sample(attempt.Options, cancellationToken: Token);
            var point = Assert.Single(attempt.Units);
            Assert.Equal(i, point.Unit);
            Assert.Equal(exact.LogPredictiveDensity(training, Token), point.Elpd);
        }

        Assert.Equal(report.Pointwise.Sum(p => p.Elpd!.Value), report.Elpd!.Value, 1e-12);
    }

    [Fact]
    public void AValidationUnitKeepsTheWholeReportForCensoredMeasurements()
    {
        var model = new Model();
        var mean = model.Parameter("m", new Normal(0, 1));
        ValueRange[] data = [ValueRange.Below(1), new(0.25), new(-1), ValueRange.Above(0)];
        model.Observe("y", new Normal(mean, 1), data);
        var report = model.CrossValidate("y", [1, 1, 2, 2], Short, [7, 7, 8, 9], checks: SchedulingLimits, cancellationToken: Token);
        Assert.True(report.IsComplete);
        var mixed = report.Pointwise[0];
        Assert.Equal(data[..2], mixed.ValueRanges);
        Assert.Throws<InvalidOperationException>(() => mixed.Observations);
        Assert.Throws<InvalidOperationException>(() => mixed.NormalLogDensity(0, 1, 0));
        Assert.Null(report.Pointwise[1].ValueRanges);
        Assert.Equal([-1.0], report.Pointwise[1].Observations);
        Assert.Equal(data[3..], report.Pointwise[2].ValueRanges);
    }

    [Fact]
    public void InterleavedUnitsKeepSeparateJointScoresUnderRelabelingAndParallelism()
    {
        double[] y = [-0.8, 0.5, 1.2, -0.6, -0.4, 0.1, 0.8, -0.3];
        var model = Observed(y);
        var serial = model.CrossValidate("y", [7, 8, 7, 8, 7, 8, 7, 8], Short, [2, 5, 3, 4, 2, 5, 3, 4],
            checks: SchedulingLimits, cancellationToken: Token);
        var parallel = model.CrossValidate("y", [-3, 0, -3, 0, -3, 0, -3, 0], Short, [9, 7, 6, 1, 9, 7, 6, 1],
            workers: 2, checks: SchedulingLimits, cancellationToken: Token);
        Assert.True(serial.IsComplete);
        Assert.True(parallel.IsComplete);
        Assert.Equal(serial.Attempts.Select(a => a.Streams), parallel.Attempts.Select(a => a.Streams));
        Assert.Equal(serial.Pointwise.Select(p => p.Elpd), parallel.Pointwise.Select(p => p.Elpd));
        Assert.Equal([2, 5, 3, 4], serial.Pointwise.Select(p => p.Unit));
        Assert.Equal([9, 6], parallel.Attempts[0].Units.Select(p => p.Unit));
        Assert.Equal([2, 6], serial.Pointwise[2].Rows);

        // Replay each training fit. The mean of the product for a pair uses the same draw for both visits.
        foreach (var fold in serial.Attempts)
        {
            var training = Observed(y.Where((_, row) => row % 2 != fold.Fold - 7).ToArray());
            var means = training.Sample(fold.Options, cancellationToken: Token)["mu"].Draws().ToArray();
            foreach (var unit in fold.Units)
            {
                var density = means.Average(mu =>
                {
                    var a = unit.Observations[0] - mu;
                    var b = unit.Observations[1] - mu;
                    return Math.Exp(-0.5 * (a * a + b * b)) / (2 * Math.PI);
                });
                Assert.Equal(Math.Log(density), unit.Elpd!.Value, 1e-12);
            }
        }
    }

    [Fact]
    public void AutomaticScoringPreservesTrialCountsForSeparateUnitsInOneFold()
    {
        var model = new Model();
        var p = model.Parameter("p", new Beta(1, 2));
        model.Observe("hits", new Binomial(p), Response.Binomial([1, 0, 1, 1], [1, 2, 1, 3]));
        var report = model.CrossValidate("hits", [8, 8, 8, 9], Short, [7, 6, 7, 5],
            checks: SchedulingLimits, cancellationToken: Token);
        Assert.True(report.IsComplete);
        var training = new Model();
        var probability = training.Parameter("p", new Beta(1, 2));
        training.Observe("hits", new Binomial(probability), Response.Binomial([1], [3]));
        var draws = training.Sample(report.Attempts[0].Options, cancellationToken: Token)["p"].Draws();
        Assert.Equal(Math.Log(draws.Average(v => v * v)), report.Pointwise[0].Elpd!.Value, 1e-12);
        Assert.Equal(Math.Log(draws.Average(v => (1 - v) * (1 - v))), report.Pointwise[1].Elpd!.Value, 1e-12);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ValidationRejectsRowsOfCategoryCountsBeforeSplitting(bool forecast)
    {
        var model = new Model();
        model.Observe("counts", new DirichletMultinomial(1, 2), Response.Multinomial([[1, 2], [3, 0]]));
        model.IdentifyObservations(new("counts", ["first", "second"], "counts", "past rows"));
        if (forecast)
        {
            Assert.Throws<InvalidOperationException>(() => model.ValidateForecasts("counts", 1, 1, Short,
                rebuild: Rebuild, cancellationToken: Token));
        }
        else
        {
            Assert.Throws<InvalidOperationException>(() => model.CrossValidate("counts", [1, 2], Short,
                rebuild: Rebuild, cancellationToken: Token));
        }

        static ValidationModel Rebuild(ValidationSplit split)
        {
            var training = new Model();
            var law = new Binomial(training.Parameter("p", new Beta(1, 1)));
            return split.Prepare(training, law, law);
        }
    }

    [Fact]
    public void ASharedEffectKeepsSmallDifferencesOnALargeBaseline()
    {
        // At 2^53 the midpoint of the two readings cannot be stored in a double.
        const double origin = 9007199254740992;
        var visits = new ValidationUnit(1, 7, [0, 1], [origin, origin + 2], [0, 1]);
        var expected = -Math.Log(2 * Math.PI) - 0.5 * Math.Log(3) - 4.0 / 3;
        Assert.Equal(expected, visits.NormalLogDensity(origin, 1, 1), 1e-12);
        Assert.Equal(expected, visits.NormalLogDensity(origin + 2, 1, 1), 1e-12);
    }

    [Fact]
    public void ExtremeScalesStillGiveAFiniteJointLogDensity()
    {
        var zero = new ValidationUnit(1, 7, [0, 1], [0, 0], [0, 1]);
        foreach (var scale in new[] { double.Epsilon, double.MaxValue })
        {
            // Factoring out the common scale leaves determinant 3.
            var expected = -Math.Log(2 * Math.PI) - 2 * Math.Log(scale) - 0.5 * Math.Log(3);
            Assert.Equal(expected, zero.NormalLogDensity(0, scale, scale), 1e-12);
        }

        var high = new ValidationUnit(1, 7, [0, 1], [double.MaxValue, -double.MaxValue], [0, 1]);
        var logDensity = -Math.Log(2 * Math.PI) - 2 * Math.Log(double.MaxValue) - 1;
        Assert.Equal(logDensity, high.NormalLogDensity(0, double.MaxValue, 0), 1e-12);
    }

    [Fact]
    public void DifferentVisitMeansShareOneFreshEffectInOriginalRowOrder()
    {
        var unit = new ValidationUnit(7, 9, [0, 2, 4], [4, -1, 2, 0, 6], [0, 0, 1, 0, 2]);
        double[] means = [2, 3, 5];
        // Residuals (2, -1, 1) have squared length 6 and sum 2. For covariance 4I + 9J,
        // the determinant is 4² * 31 and the inverse is (I - 9J/31) / 4, with J all ones.
        var expected = -0.5 * (3 * Math.Log(2 * Math.PI) + Math.Log(16 * 31) + (6 - 36.0 / 31) / 4);
        var score = unit.NormalLogDensity(means, 2, 3);
        Assert.Equal(expected, score, 1e-12);
        var independent = -0.5 * (3 * Math.Log(2 * Math.PI * 13) + 6.0 / 13);
        Assert.True(Math.Abs(independent - score) > 0.1);
        Assert.Equal(-0.5 * (3 * Math.Log(8 * Math.PI) + 1.5), unit.NormalLogDensity(means, 2, 0), 1e-12);
        Assert.Equal(unit.NormalLogDensity(5, 2, 3), unit.NormalLogDensity([5, 5, 5], 2, 3));
        Assert.Throws<ArgumentException>("means", () => unit.NormalLogDensity([0, 1], 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>("means", () => unit.NormalLogDensity([1, double.NaN, 0], 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>("standardDeviation", () => unit.NormalLogDensity(means, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>("groupStandardDeviation", () => unit.NormalLogDensity(means, 1, -1));
    }

    [Fact]
    public void ASharedInterceptChangesTheJointPrediction()
    {
        var report = Observed([2, 2, -1, 1, 0, 0]).CrossValidate("y", [7, 7, 9, 9, 7, 7], Short,
            [1, 1, 2, 2, 3, 3], Joint, checks: SchedulingLimits, cancellationToken: Token);
        Assert.True(report.IsComplete);
        var unit = report.Pointwise[0];
        // The covariance has diagonal 2 and off-diagonal 1. Its eigenvalues are 3 and 1.
        var expected = -Math.Log(2 * Math.PI) - 0.5 * Math.Log(3) - 4.0 / 3;
        Assert.Equal(expected, unit.Elpd!.Value, 1e-12);
        var independent = -Math.Log(4 * Math.PI) - 2;
        Assert.True(Math.Abs(independent - expected) > 0.5);
        Assert.Equal(-Math.Log(2 * Math.PI) - 4, unit.NormalLogDensity(0, 1, 0), 1e-12);
        Assert.Throws<ArgumentOutOfRangeException>(() => unit.NormalLogDensity(0, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => unit.NormalLogDensity(0, 1, -1));

        static ValidationModel Joint(ValidationSplit split)
        {
            var model = new Model();
            var mu = model.Parameter("mu", new Normal(0, 1));
            return split.PrepareJoint(model, new Normal(mu, 1), (_, unit) => unit.NormalLogDensity(0, 1, 1));
        }
    }

    [Fact]
    public void ChangingAWithheldVisitLeavesTheTrainingCenterAndPredictionsUnchanged()
    {
        var first = Run(2);
        var second = Run(4);
        Assert.Equal(0, first.Center);
        Assert.Equal(first.Center, second.Center);
        Assert.Equal(Short.Chains * Short.Draws, first.Predictions.Length);
        Assert.Equal(first.Predictions, second.Predictions);
        Assert.NotEqual(first.Score, second.Score);

        static (double Center, double[] Predictions, double Score) Run(double last)
        {
            double[] y = [-1, 0.2, 1, last];
            var predictions = new List<double>();
            var center = double.NaN;
            var report = Observed(y).CrossValidate("y", [1, 2, 1, 2], Short, [10, 20, 10, 20], split =>
            {
                var offset = split.Training(y).Average();
                var model = new Model();
                var mu = model.Parameter("mu", new Normal(offset, 1));
                return split.PrepareJoint(model, new Normal(mu, 1), (draw, unit) =>
                {
                    if (split.Fold == 2)
                    {
                        center = offset;
                        predictions.Add(draw["mu"]);
                    }

                    return unit.NormalLogDensity(draw["mu"], 1, 0.6);
                });
            }, checks: SchedulingLimits, cancellationToken: Token);
            Assert.True(report.IsComplete);
            return (center, predictions.ToArray(), report.Pointwise[1].Elpd!.Value);
        }
    }

    [Fact]
    public void InvalidPartitionsAndUnsafeDeletionFailBeforeFitting()
    {
        var model = Observed([0, 1, 2, 3]);
        int[] folds = [1, 2, 1, 2];
        Assert.Throws<ArgumentException>(() => model.CrossValidate("y", [1, 2], Short, cancellationToken: Token));
        Assert.Throws<ArgumentException>(() => model.CrossValidate("y", [1, 1, 1, 1], Short, cancellationToken: Token));
        Assert.Throws<ArgumentException>(() => model.CrossValidate("y", folds, Short, [], cancellationToken: Token));
        Assert.Throws<ArgumentException>(() => model.CrossValidate("y", folds, Short, [7, 7, 1, 2], cancellationToken: Token));
        Assert.Throws<OverflowException>(() => model.CrossValidate("y", folds, Short with { Seed = ulong.MaxValue }, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>("options.Draws",
            () => model.CrossValidate("y", folds, Short with { Draws = 0 }, cancellationToken: Token));

        var custom = new Model();
        var mu = custom.Parameter("mu", new Normal(0, 1));
        custom.Observe("y", new Normal(mu, 1), [0, 1, 2, 3]);
        custom.AddLogDensity(-mu * mu);
        Assert.Throws<InvalidOperationException>(() => custom.CrossValidate("y", folds, Short, cancellationToken: Token));

        var process = new Model();
        var level = process.Parameter("level", new Normal(0, 1));
        process.ObserveGaussianProcess("y", [0, 1, 2, 3], [0, 1, 2, 3], 1, 1, 0.5, level);
        Assert.Throws<InvalidOperationException>(() => process.CrossValidate("y", folds, Short, cancellationToken: Token));
    }

    [Fact]
    public void UnavailableDiagnosticsAndScoringFailuresNeverPublishPartialFolds()
    {
        int[] keys = [-1, -1, 5, 5];
        var model = Observed([-0.5, 0.1, 0.6, 1.2]);
        var report = model.CrossValidate("y", keys, Short, rebuild: split =>
        {
            var training = new Model();
            var mu = training.Parameter("mu", new Normal(0, 1));
            return split.PrepareJoint(training, new Normal(mu, 1), (draw, unit) =>
                unit.Unit == 1 ? double.NaN : unit.NormalLogDensity(draw["mu"], 1, 0));
        }, checks: SchedulingLimits, cancellationToken: Token);
        Assert.Null(report.Elpd);
        Assert.Equal(2, report.Completed);
        var failed = report.Attempts[0];
        Assert.Equal(-1, failed.Fold);
        Assert.Equal(RefitStatus.Failed, failed.Status);
        Assert.True(failed.Check!.Passed);
        Assert.IsType<ArithmeticException>(failed.Failure);
        Assert.All(failed.Units, unit => Assert.Null(unit.Elpd));
        Assert.All(report.Attempts[1].Units, unit => Assert.NotNull(unit.Elpd));

        var uncheckedFits = model.CrossValidate("y", keys, Short with { Draws = 2 }, cancellationToken: Token);
        Assert.False(uncheckedFits.IsComplete);
        Assert.All(uncheckedFits.Attempts, attempt =>
        {
            Assert.Equal(RefitStatus.CheckFailed, attempt.Status);
            Assert.NotEmpty(attempt.Check!.Unavailable);
        });
    }

    [Fact]
    public void CancellationPreservesFoldKeysStreamsChecksAndUnstartedUnits()
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var report = Observed([-0.5, 0.1, 0.6, 1.2]).CrossValidate("y", [8, -9, 4, -9], Short,
            checks: SchedulingLimits, progress: item =>
            {
                if (item is { Unit: -9, Status: RefitStatus.Scoring })
                {
                    stop.Cancel();
                }
            }, cancellationToken: stop.Token);
        Assert.Null(report.Elpd);
        Assert.Equal([8, -9, 4], report.Attempts.Select(a => a.Fold));
        Assert.Equal([7210UL, 7211UL, 7212UL], report.Attempts.Select(a => a.Options.Seed));
        Assert.Equal([RefitStatus.Succeeded, RefitStatus.Canceled, RefitStatus.NotStarted], report.Attempts.Select(a => a.Status));
        Assert.True(report.Attempts[1].Check!.Passed);
        Assert.IsAssignableFrom<OperationCanceledException>(report.Attempts[1].Failure);
        Assert.NotNull(report.Pointwise[0].Elpd);
        Assert.All(report.Pointwise.Skip(1), p => Assert.Null(p.Elpd));
    }

    private static Model Observed(double[] data)
    {
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(0, 1));
        model.Observe("y", new Normal(mu, 1), data);
        return model;
    }
}
