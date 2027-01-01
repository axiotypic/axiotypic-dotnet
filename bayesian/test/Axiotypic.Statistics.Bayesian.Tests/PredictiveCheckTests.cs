// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class PredictiveCheckTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void GroupedChecksReproduceTheClosedOverStatisticAndBothDiscreteTails()
    {
        var model = new Model();
        var p = model.Parameter("p", new Beta(2, 2));
        model.Outcome("earlier", new Normal(0, 1), 2);
        model.Observe("y", new Binomial(p), Response.Binomial([1, 1, 0], [2, 2, 1]));
        string[] keys = ["1", "2", "3"];
        var target = new ObservationTarget("y", keys, "successes", "same trials");
        model.IdentifyObservations(target);
        string[] labels = ["b", "A", "b"];
        var groups = new PredictionGroups(keys, labels);
        keys[0] = "edited";
        labels[0] = "edited";
        var fit = model.Sample(new NutsOptions(20) { Chains = 2, Warmup = 60, Draws = 60 }, cancellationToken: Token);
        var weighted = fit.Reweight(row => row.Draw switch
        {
            0 => double.NegativeInfinity,
            1 => -2000,
            _ => -row["p"],
        }, smooth: false, cancellationToken: Token);
        foreach (var source in new ParameterDraws[] { model.SamplePrior(120, 11, Token), fit, weighted })
        {
            var reference = model.Simulate(source, 19, Token);
            var check = model.CheckPredictions(source, "y", 19, groups, Token);
            Assert.Same(source, check.Simulations.Source);
            Assert.Equal(source.Weights(), check.Simulations.Weights());
            Assert.Equal(19UL, check.Simulations.Seed);
            Assert.Same(target, check.Target);
            Assert.Equal([2, 2, 1], check.Trials);
            Assert.Equal(["1", "2", "3"], groups.RowKeys);
            Assert.Equal(["b", "A", "b"], groups.Labels);
            Assert.False(check.UsesNewGroups);
            Assert.False(check.IsSupplied);

            // The same uniform chooses the observation's place among the tied counts, including itself.
            var raw = check.Pit(29, Token);
            var random = new Philox(29);
            var count = source.Draws * source.Chains;
            var corrected = raw.Select(x => (count * x + random.NextDouble()) / (count + 1)).ToArray();
            var report = check.CheckCalibration(29, cancellationToken: Token);
            Assert.Equal(UniformityTest.PitValues(corrected).PValue, report.PValue);
            Assert.Equal(source is not PriorDraws, report.ToString().Contains("reuses the training data", StringComparison.Ordinal));

            // Start with a statistic that closes over the aligned labels, with no group slicing helper.
            var calls = 0;
            var direct = check.Statistic(values =>
            {
                calls++;
                double total = 0;
                for (var i = 0; i < values.Length; i++)
                {
                    Assert.True(double.IsFinite(values[i]));
                    total += groups.Labels[i] == "b" ? values[i] : -values[i];
                }

                return total;
            }, Token);
            Assert.Equal(1 + source.Weights().Count(w => w > 0), calls);
            var totals = check.ByGroup(Sum, Token);
            Assert.Equal(["b", "A"], totals.Names);
            Assert.Equal(1, totals["b"].Observed);
            Assert.Equal(1, totals["A"].Observed);
            Assert.Throws<ArgumentException>(() => totals["B"]);
            Assert.Throws<ArgumentException>(() => totals.Contrast("b", "absent", (x, y) => x - y, Token));
            var gap = totals.Contrast("b", "A", (b, a) => b - a, Token);
            Assert.Same(check, gap.Check);
            Assert.Equal(["b", "A"], gap.Groups);
            Assert.Equal(0, gap.Observed);
            Assert.Equal(direct.Replicated.Draws(), gap.Replicated.Draws());
            Assert.Equal(source.Chains, gap.Replicated.Chains);
            Assert.Equal(source.Draws, gap.Replicated.DrawsPerChain);
            var rows = gap.Replicated.ByChain();
            for (var c = 0; c < rows.Count; c++)
            {
                for (var d = 0; d < rows[c].Length; d++)
                {
                    Assert.Equal(Difference(reference.GetDraw(c, d)), rows[c][d]);
                }
            }

            Assert.Equal(reference.Probability(d => Difference(d) >= 0), gap.AtLeastObserved);
            Assert.Equal(reference.Probability(d => Difference(d) <= 0), gap.AtMostObserved);
            Assert.Equal(reference.Probability(d => Difference(d) > 0), gap.AboveObserved);
            Assert.Equal(reference.Probability(d => Difference(d) < 0), gap.BelowObserved);
            Assert.True(gap.AtLeastObserved + gap.AtMostObserved > 1);
            Assert.Equal(reference["y"].Summary(1, 0.9, Token).Mean, totals["A"].Replicated.Summary(0, 0.9, Token).Mean);
            var reduced = model.CheckStatistics(source, "y", 19, Sum, groups, Sum, Token);
            Assert.Same(source, reduced.Check.Source);
            Assert.Equal(19UL, reduced.Check.Seed);
            Assert.Same(target, reduced.Check.Target);
            Assert.Equal(check.Trials, reduced.Check.Trials);
            Assert.Equal(totals.Names, reduced.Grouped.Names);
            Same(check.Statistic(Sum, Token), reduced.Pooled);
            Same(totals["A"], reduced.Grouped["A"]);
            Same(totals["b"], reduced.Grouped["b"]);
            Same(gap, reduced.Grouped.Contrast("b", "A", (b, a) => b - a, Token));
        }

        static double Difference(JointDraw row) => row["y", 0] + row["y", 2] - row["y", 1];
    }

    private static void Same(PredictiveStatistic expected, PredictiveStatistic actual)
    {
        Assert.Equal(expected.Groups, actual.Groups);
        Assert.Equal(expected.Observed, actual.Observed);
        Assert.Equal(expected.Replicated.Chains, actual.Replicated.Chains);
        Assert.Equal(expected.Replicated.DrawsPerChain, actual.Replicated.DrawsPerChain);
        Assert.Equal(expected.Replicated.Draws(), actual.Replicated.Draws());
        Assert.Equal(expected.AtLeastObserved, actual.AtLeastObserved);
        Assert.Equal(expected.AtMostObserved, actual.AtMostObserved);
        Assert.Equal(expected.AboveObserved, actual.AboveObserved);
        Assert.Equal(expected.BelowObserved, actual.BelowObserved);
    }

    [Fact]
    public void ReducingAnUpdateReplaysTheBatchStreamAndRequiresItsEvidence()
    {
        var model = new Model();
        model.Parameter("p", new Beta(2, 2));
        var prior = model.SamplePrior(80, 35, Token);
        var first = prior.BeginUpdate();
        first.Observe("first", new Binomial(first.Retain("p")), Response.Binomial([2], 3));
        var parent = first.Update(smooth: false, cancellationToken: Token);
        var batch = parent.BeginUpdate();
        batch.Outcome("earlier", new Normal(0, 1), 3);
        batch.Observe("y", new Binomial(batch.Retain("p")), Response.Binomial([2, 3, 1], 4));
        string[] keys = ["a", "b", "c"];
        var target = new ObservationTarget("y", keys, "successes", "next batch");
        batch.IdentifyObservations(target);
        var groups = new PredictionGroups(keys, ["A", "B", "A"]);
        Assert.Throws<ArgumentException>(() => batch.CheckStatistics(parent, "y", 4, Sum, groups, Sum, Token));
        var updated = batch.Update(smooth: false, cancellationToken: Token);
        var reference = batch.Simulate(updated, 4, Token);
        var otherKeys = new PredictionGroups(["a", "b", "d"], ["A", "B", "A"]);
        Assert.Throws<ArgumentException>("groups", () => batch.CheckStatistics(updated, "y", 4, Sum, otherKeys, Sum, Token));
        var results = batch.CheckStatistics(updated, "y", 4, Sum, groups, Sum, Token);
        Assert.Same(target, results.Check.Target);
        Assert.Same(updated, results.Check.Source);
        Assert.Equal(6, results.Pooled.Observed);
        var gap = results.Grouped.Contrast("A", "B", (a, b) => a - b, Token);
        Assert.Equal(0, gap.Observed);
        for (var d = 0; d < updated.Draws; d++)
        {
            var row = reference.GetDraw(0, d);
            var a = row["y", 0] + row["y", 2];
            Assert.Equal(a + row["y", 1], results.Pooled.Replicated.ChainValues(0)[d, 0]);
            Assert.Equal(a - row["y", 1], gap.Replicated.ChainValues(0)[d, 0]);
        }

        Assert.Equal(reference.Probability(d => d["y", 0] + d["y", 2] >= d["y", 1]), gap.AtLeastObserved);
    }

    [Fact]
    public void ReductionConsumesEachDatasetBeforeGeneratingTheNext()
    {
        var model = new Model();
        model.Parameter("other", new Normal(0, 1));
        var generated = 0;
        var law = new CustomDistribution("counter", DistributionSupport.Real, [], (x, _) => -0.5 * x * x,
            (_, _) => ++generated);
        model.Observe("y", law, [1d, 2]);
        var prior = model.SamplePrior(10, 12, Token);
        using var stop = new CancellationTokenSource();
        var calls = 0;
        Assert.Throws<OperationCanceledException>(() =>
            model.CheckStatistics(prior, "y", 13, values =>
            {
                // The first call is on the observations. A full response matrix would give 20 here.
                Assert.Equal(2 * calls, generated);
                if (++calls == 3)
                {
                    stop.Cancel();
                }

                return Sum(values);
            }, cancellationToken: stop.Token));
        Assert.Equal(4, generated);
    }

    [Fact]
    public void InvalidKeysAndLabelsFailBeforeTheFirstSimulatedValue()
    {
        Assert.Throws<ArgumentException>(() => new PredictionGroups([], []));
        Assert.Throws<ArgumentException>(() => new PredictionGroups(["a", "a"], ["A", "B"]));
        Assert.Throws<ArgumentException>(() => new PredictionGroups(["a", ""], ["A", "B"]));
        Assert.Throws<ArgumentException>(() => new PredictionGroups(["a", null!], ["A", "B"]));
        Assert.Throws<ArgumentException>(() => new PredictionGroups(["a", "b"], ["A"]));
        Assert.Throws<ArgumentException>(() => new PredictionGroups(["a", "b"], ["A", null!]));
        Assert.Throws<ArgumentException>(() => new PredictionGroups(["a", "b"], ["A", " "]));

        var draws = 0;
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(0, 1));
        var law = new CustomDistribution("counter", DistributionSupport.Real, [mu],
            (x, p) => -0.5 * (x - p[0]) * (x - p[0]), (p, _) =>
            {
                draws++;
                return p[0];
            });
        model.Observe("y", law, [5d, 5]);
        var source = model.SamplePrior(3, 17, Token);
        var groups = new PredictionGroups(["a", "A"], ["x", "y"]);
        Assert.Throws<InvalidOperationException>(() => model.CheckPredictions(source, "y", 1, groups, Token));
        model.IdentifyObservations(new ObservationTarget("y", ["a", "A"], "cm", "fixed"));
        foreach (var wrong in new[]
        {
            new PredictionGroups(["A", "a"], ["x", "y"]),
            new PredictionGroups(["a", "b"], ["x", "y"]),
            new PredictionGroups(["a"], ["x"]),
        })
        {
            Assert.Throws<ArgumentException>(() => model.CheckPredictions(source, "y", 1, wrong, Token));
            Assert.Throws<ArgumentException>(() => model.CheckStatistics(source, "y", 1, Sum, wrong, Sum, Token));
        }

        Assert.Throws<ArgumentException>(() => model.CheckStatistics(source, "y", 1, cancellationToken: Token));
        Assert.Throws<ArgumentException>(() => model.CheckStatistics(source, "y", 1, Sum, groups, cancellationToken: Token));
        Assert.Throws<ArgumentException>(() => model.CheckStatistics(source, "y", 1, byGroup: Sum, cancellationToken: Token));
        Assert.Equal(0, draws);
        var check = model.CheckPredictions(source, "y", 1, groups, Token);
        Assert.Equal(6, draws);
        Assert.Equal(1, check.ByGroup(Sum, Token).Contrast("x", "y", (x, y) => x - y, Token).AtLeastObserved);
        var reduced = model.CheckStatistics(source, "y", 1, groups: groups, byGroup: Sum, cancellationToken: Token);
        Assert.Equal(12, draws);
        Assert.False(reduced.Check.HasSimulations);
        Assert.True(check.HasSimulations);
        Assert.Throws<InvalidOperationException>(() => reduced.Pooled);
        Assert.Throws<InvalidOperationException>(() => reduced.Check.Simulations);
        Assert.Throws<InvalidOperationException>(() => reduced.Check.Statistic(Sum, Token));
        Assert.Throws<InvalidOperationException>(() => reduced.Check.ByGroup(Sum, Token));
        var intervals = Assert.Throws<InvalidOperationException>(() => reduced.Check.Intervals(cancellationToken: Token));
        Assert.Contains("did not retain", intervals.Message, StringComparison.Ordinal);
        var pit = Assert.Throws<InvalidOperationException>(() => reduced.Check.Pit(42, Token));
        Assert.Contains("CheckPredictions", pit.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() => reduced.Check.CheckCalibration(42, cancellationToken: Token));
        Assert.Throws<OperationCanceledException>(() => check.CheckCalibration(42, cancellationToken: new CancellationToken(true)));
        Assert.Equal(12, draws);
    }

    [Fact]
    public void UndefinedStatisticsIdentifyTheGroupOrPositiveWeightDraw()
    {
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(0, 1));
        model.Observe("y", new Normal(mu, 1), [1d, 2, 3]);
        model.IdentifyObservations(new ObservationTarget("y", ["a", "b", "c"], "cm", "same sites"));
        var prior = model.SamplePrior(10, 123, Token);
        var source = prior.Reweight(d => d.Draw == 0 ? -2000 : 0, smooth: false, cancellationToken: Token);
        var groups = new PredictionGroups(["a", "b", "c"], ["large", "one", "large"]);
        var check = model.CheckPredictions(source, "y", 1, groups, Token);
        var invalid = Assert.Throws<ArithmeticException>(() =>
            check.ByGroup(x => x.Length == 1 ? double.NaN : x[0], Token));
        Assert.Contains("one", invalid.Message, StringComparison.Ordinal);
        var calls = 0;
        var failure = Assert.Throws<ArithmeticException>(() =>
            check.Statistic(_ => ++calls == 2 ? double.PositiveInfinity : 0, Token));
        Assert.Contains("chain 0, draw 1", failure.Message, StringComparison.Ordinal);
        calls = 0;
        var failed = Assert.Throws<ArithmeticException>(() =>
            model.CheckStatistics(source, "y", 1, groups: groups,
                byGroup: x => ++calls == 4 ? double.NaN : Sum(x), cancellationToken: Token));
        Assert.Contains("one", failed.Message, StringComparison.Ordinal);
        Assert.Contains("chain 0, draw 1", failed.Message, StringComparison.Ordinal);
        var means = check.ByGroup(x => Sum(x) / x.Length, Token);
        Assert.Equal(2, means["large"].Observed);
        Assert.Equal(2, means["one"].Observed);
        Assert.Throws<ArithmeticException>(() => means.Contrast("one", "large", (_, _) => double.NaN, Token));
        using var stop = new CancellationTokenSource();
        calls = 0;
        Assert.Throws<OperationCanceledException>(() =>
            model.CheckStatistics(source, "y", 1, x =>
            {
                if (++calls == 3)
                {
                    stop.Cancel();
                }

                return x[0];
            }, cancellationToken: stop.Token));
        Assert.Equal(3, calls);
        Assert.Throws<OperationCanceledException>(() => model.CheckStatistics(source, "y", 1, Sum, cancellationToken: stop.Token));
        Assert.Throws<OperationCanceledException>(() => check.Statistic(Sum, stop.Token));
    }

    private static double Sum(ReadOnlySpan<double> values)
    {
        double sum = 0;
        foreach (var value in values)
        {
            sum += value;
        }

        return sum;
    }

    [Fact]
    public void ReorderingBothColumnsAndFixedSimulationsPreservesTheContrast()
    {
        var first = Compute(["a", "b", "c"], ["X", "Y", "X"], [2, 2, 3], [1, 4, 2]);
        var second = Compute(["b", "c", "a"], ["Y", "X", "X"], [2, 3, 2], [4, 2, 1]);
        Assert.Equal(3, first.Observed);
        Assert.Equal(first.Observed, second.Observed);
        Assert.Equal(first.Replicated.Draws(), second.Replicated.Draws());
        Assert.All(first.Replicated.Draws(), value => Assert.Equal(-1, value));

        static PredictiveStatistic Compute(string[] keys, string[] labels, double[] observations, double[] simulated)
        {
            var model = new Model();
            model.Parameter("mu", new Normal(0, 1));
            var fixedRows = new CustomDistribution("test rows", DistributionSupport.Real, [Expr.Constant(simulated)],
                (x, p) => -0.5 * (x - p[0]) * (x - p[0]), (p, _) => p[0]);
            model.Outcome("y", fixedRows, keys.Length);
            var draws = model.Simulate(model.SamplePrior(5, 1, Token), 2, Token);
            var target = new ObservationTarget("y", keys, "cm", "fixed simulations");
            var groups = new PredictionGroups(keys, labels);
            Assert.Throws<ArgumentException>(() =>
                PredictiveCheck.FromSimulations(target, observations, draws, ["b", "a", "c"], groups));
            Assert.Throws<ArgumentException>(() =>
                PredictiveCheck.FromSimulations(target, [1, 2], draws, keys, groups));
            var check = PredictiveCheck.FromSimulations(target, observations, draws, keys, groups);
            observations[0] = -100;
            return check.ByGroup(Sum, Token).Contrast("X", "Y", (x, y) => x - y, Token);
        }
    }

    [Fact]
    public void SuppliedRowsUseTheSameFreshEffectWithinEachDraw()
    {
        var design = new DesignMatrixBuilder(3).Intercept().Build();
        var index = GroupIndex.Create(Series.Create(["A", "B", "A"], name: "school"), ["A", "B"]);
        var spec = new RegressionSpec(design, Response.Gaussian([1d, 2, 1]), Link.Identity).WithVarying(index, design);
        var model = new Model();
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        var school = model.GroupEffects("school", spec.Varying[0], GaussianGroupPrior.Diagonal(new HalfNormal(1)));
        model.Observe("training", spec, beta, varying: [school], standardDeviation: 1);
        string[] keys = ["a", "b", "c"];
        model.IdentifyObservations(new ObservationTarget("training", keys, "cm", "fitted schools"));
        var mapping = school.ForPrediction<string>(design, ["C", "D", "C"]);
        model.OutcomeWithNewGroups("future", spec, design, beta, [mapping], standardDeviation: 1);
        var source = model.SamplePrior(32, 42, Token);
        var target = new ObservationTarget("future", keys, "cm", "new schools");
        var groups = new PredictionGroups(keys, ["C", "D", "C"]);
        var means = model.PredictExpectedResponseWithNewGroups(source, 23, Token);
        Assert.Equal(means["future"].Draws(0), means["future"].Draws(2));
        Assert.NotEqual(means["future"].Draws(0), means["future"].Draws(1));
        Assert.Throws<ArgumentException>(() => PredictiveCheck.FromSimulations(target, [1, 2, 3], means, keys, groups));
        var training = model.CheckPredictions(source, "training", 23, groups, Token);
        Assert.False(training.UsesNewGroups);
        var simulations = training.Simulations;
        Assert.NotEqual(simulations["future"].Draws(0), simulations["future"].Draws(2));
        var check = PredictiveCheck.FromSimulations(target, [1, 2, 3], simulations, keys, groups);
        Assert.True(check.IsSupplied);
        Assert.True(check.UsesNewGroups);
        Assert.Same(simulations, check.Simulations);
        var difference = check.ByGroup(x => Sum(x) / x.Length, Token).Contrast("C", "D", (x, y) => x - y, Token);
        var reduced = model.CheckSuppliedStatistics(source, target, [1, 2, 3], keys, 23, Sum, groups, x => Sum(x) / x.Length, Token);
        Assert.True(reduced.Check.UsesNewGroups);
        Assert.True(reduced.Check.IsSupplied);
        Same(check.Statistic(Sum, Token), reduced.Pooled);
        Same(difference, reduced.Grouped.Contrast("C", "D", (x, y) => x - y, Token));
        Assert.Throws<ArgumentException>(() =>
            model.CheckSuppliedStatistics(source, target, [1, 2, 3], ["b", "a", "c"], 23, Sum, groups, Sum, Token));
        Assert.Equal(0, difference.Observed);
        Assert.Equal(simulations.Probability(d => (d["future", 0] + d["future", 2]) / 2 >= d["future", 1]),
            difference.AtLeastObserved);
    }

    [Fact]
    public void ExposureIsPreservedAndUnavailableChecksExplainWhy()
    {
        var model = new Model();
        var design = new DesignMatrixBuilder(2).Intercept().Build();
        var offset = Offset.LogExposure([1d, 2]);
        var spec = new RegressionSpec(design, Response.Poisson([1, 4]), Link.Log, offset);
        var beta = model.Coefficients("beta", design.Schema, new Normal(0, 1));
        model.Observe("counts", spec, beta);
        model.Outcome("next", new Normal(0, 1), 2);
        model.Observe("reported", new Poisson(1), [new CountRange(0, 2)]);
        var prior = model.SamplePrior(10, 45, Token);
        var check = model.CheckPredictions(prior, "counts", 8, cancellationToken: Token);
        Assert.Same(offset, check.Offset);
        var reduced = model.CheckStatistics(prior, "counts", 8, Sum, cancellationToken: Token);
        Assert.Same(offset, reduced.Check.Offset);
        Same(check.Statistic(Sum, Token), reduced.Pooled);
        Assert.True(check.Offset?.IsLogExposure);
        Assert.Equal(5, check.Statistic(Sum, Token).Observed);
        Assert.Throws<InvalidOperationException>(() => check.ByGroup(Sum, Token));
        Assert.Contains("next", Assert.Throws<InvalidOperationException>(() =>
            model.CheckPredictions(prior, "next", 8, cancellationToken: Token)).Message, StringComparison.Ordinal);
        var reported = Assert.Throws<InvalidOperationException>(() =>
            model.CheckPredictions(prior, "reported", 8, cancellationToken: Token));
        Assert.Contains("reported", reported.Message, StringComparison.Ordinal);
        Assert.Contains("reporting rule", reported.Message, StringComparison.Ordinal);
        Assert.Throws<InvalidOperationException>(() =>
            model.CheckStatistics(prior, "reported", 8, Sum, cancellationToken: Token));

        var custom = new Model();
        var x = custom.Parameter("x", new Normal(0, 1));
        custom.ObserveLogLikelihoods("custom", -0.5 * x * x, LikelihoodKind.Density, [0]);
        var message = Assert.Throws<InvalidOperationException>(() =>
            custom.CheckPredictions(custom.SamplePrior(8, 11, Token), "custom", 8, cancellationToken: Token)).Message;
        Assert.Contains("custom", message, StringComparison.Ordinal);
        Assert.Contains("draw function", message, StringComparison.Ordinal);

        var densityOnly = new Model();
        densityOnly.Parameter("p", new Normal(0, 1));
        var law = new CustomDistribution("No generator", DistributionSupport.Real, [], (y, _) => -0.5 * y * y);
        densityOnly.Observe("measured", law, [0d]);
        var failure = Assert.Throws<InvalidOperationException>(() =>
            densityOnly.CheckPredictions(densityOnly.SamplePrior(8, 11, Token), "measured", 8, cancellationToken: Token));
        Assert.Contains("measured", failure.Message, StringComparison.Ordinal);
        Assert.Contains("draw function", failure.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void SuppliedCountsMustFitTheSimulationRowsAndTrials()
    {
        var model = new Model();
        var p = model.Parameter("p", new Beta(2, 2));
        model.Outcome("events", new Poisson(p), 2);
        model.Outcome("hits", new Binomial(p), [0, 4]);
        var draws = model.Simulate(model.SamplePrior(8, 72, Token), 73, Token);
        var events = new ObservationTarget("events", ["a", "b"], "count", "same exposure");
        var hits = new ObservationTarget("hits", ["a", "b"], "count", "same trials");
        Assert.Throws<ArgumentException>(() => PredictiveCheck.FromSimulations(events, [1, 0.5], draws, ["a", "b"]));
        Assert.Throws<ArgumentException>(() => PredictiveCheck.FromSimulations(events, [-1, 1], draws, ["a", "b"]));
        Assert.Throws<ArgumentException>(() => PredictiveCheck.FromSimulations(hits, [1, 1], draws, ["a", "b"]));
        Assert.Throws<ArgumentException>(() => model.CheckSuppliedStatistics(draws.Source, hits,
            [1, 1], ["a", "b"], 73, Sum, cancellationToken: Token));
        var check = PredictiveCheck.FromSimulations(hits, [0, 1], draws, ["a", "b"]);
        Assert.Equal([0, 4], check.Trials);
        Assert.Equal(new CredibleInterval(0, 0, 1)
        {
            Level = 0.9,
            Kind = SummaryInterval.Central,
            QuantileMethod = QuantileMethod.InvertedCdf,
        }, check.Intervals(cancellationToken: Token)[0]);
        var pit = check.Pit(74, Token);
        var rng = new Philox(74);
        Assert.Equal(rng.NextDouble(), pit[0]);
        Assert.Equal(draws.Probability(d => d["hits", 1] == 0) +
            rng.NextDouble() * draws.Probability(d => d["hits", 1] == 1), pit[1]);
        var shorter = new ObservationTarget("hits", ["a"], "count", "same trials");
        Assert.Throws<ArgumentException>(() => PredictiveCheck.FromSimulations(shorter, [0], draws, ["a"]));
    }

    [Fact]
    public void AJointResponseAllowsAPooledStatisticButRefusesScalarGroups()
    {
        var model = new Model();
        var mu = model.Parameter("mu", new Normal(0, 1));
        var distribution = MultivariateNormal.FromFactors(mu, [[1.0], [0.5]], Expr.Constant([1, 1]));
        model.Observe("y", distribution, new ReadOnlyTensorSpan<double>([1, 2, 3, 4], [2, 2]));
        model.IdentifyObservations(new ObservationTarget("y", ["a", "b"], "cm", "joint"));
        var prior = model.SamplePrior(8, 11, Token);
        var check = model.CheckPredictions(prior, "y", 12, cancellationToken: Token);
        Assert.Equal(10, check.Statistic(Sum, Token).Observed);
        var reduced = model.CheckStatistics(prior, "y", 12, Sum, cancellationToken: Token);
        Same(check.Statistic(Sum, Token), reduced.Pooled);
        Assert.Throws<InvalidOperationException>(() => reduced.Grouped);
        var labels = new PredictionGroups(["a", "b"], ["X", "Y"]);
        var failure = Assert.Throws<InvalidOperationException>(() => model.CheckPredictions(prior, "y", 12, labels, Token));
        Assert.Contains("scalar", failure.Message, StringComparison.Ordinal);
    }
}
