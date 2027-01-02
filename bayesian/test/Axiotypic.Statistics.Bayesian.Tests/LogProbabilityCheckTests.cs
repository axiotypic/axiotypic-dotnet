// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Checks that a custom log probability above zero stops a calculation and names its row.</summary>
public sealed class LogProbabilityCheckTests
{
    private const LikelihoodKind Probability = LikelihoodKind.Probability;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void AProbabilityInPlaceOfItsLogarithmIsRefused()
    {
        var prior = new Model();
        prior.Parameter("p", new Beta(1, 1));
        var expected = prior.Compile().Evaluate([0], new double[1]) + Math.Log(0.5);

        var right = new Model();
        right.ObserveLogLikelihoods("y", Functions.Log(right.Parameter("p", new Beta(1, 1))), Probability, [1], [1]);
        Assert.Equal(expected, right.Compile().Evaluate([0], new double[1]), 12);

        var wrong = new Model();
        wrong.ObserveLogLikelihoods("y", wrong.Parameter("p", new Beta(1, 1)), Probability, [1], [1]);
        var compiled = wrong.Compile();
        var error = Assert.Throws<ArithmeticException>(() => compiled.Evaluate([0], new double[1]));
        Assert.StartsWith("The log probability of row 0 of 'y' is 0.5. ", error.Message, StringComparison.Ordinal);
        Assert.Throws<ArithmeticException>(() =>
            compiled.Evaluate([0], new double[1], new double[compiled.WorkspaceLength]));
    }

    [Fact]
    public void APositiveConstantLeavesTheModelReusable()
    {
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        var before = model.Compile();

        // The total of each is negative.
        foreach (var terms in new[] { Expr.Constant([0.5, -2]), Expr.Constant([1.5, -1]) - 1, Functions.Log(Expr.Constant([2, 0.1])) })
        {
            var error = Assert.Throws<ArgumentException>("logLikelihoods", () =>
                model.ObserveLogLikelihoods("y", terms, Probability, [1, 0]));
            Assert.Contains("row 0 of 'y'", error.Message, StringComparison.Ordinal);
        }

        Assert.Same(before.DensityId, model.Compile().DensityId);
        model.ObserveLogLikelihoods("y", Functions.Concat(0, Functions.LogLogistic(x)), Probability, [1, 0]);
        Assert.Equal(before.Evaluate([0.3], new double[1]) - Math.Log(1 + Math.Exp(-0.3)),
            model.Compile().Evaluate([0.3], new double[1]), 12);
    }

    [Fact]
    public void ATotalCannotHideAPositiveRow()
    {
        var model = new Model();
        var x = model.FreeParameter("x");
        model.ObserveLogLikelihoods("y", Functions.Concat(-2, x), Probability, [1, 0]);
        var compiled = model.Compile();
        var gradient = new double[1];

        Assert.Equal(-2.5, compiled.Evaluate([-0.5], gradient));
        Assert.Equal(1, gradient[0]);
        Assert.Equal(-2, compiled.Evaluate([0], gradient));
        var error = Assert.Throws<ArithmeticException>(() => compiled.Evaluate([0.5], gradient));
        Assert.Contains("row 1 of 'y' is 0.5.", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void APositiveLogDensityIsValid()
    {
        var model = new Model();
        var x = model.FreeParameter("x");
        model.ObserveLogLikelihoods("constant", Expr.Constant([0.5, -2]), LikelihoodKind.Density, [1, 0]);
        model.ObserveLogLikelihoods("y", x, LikelihoodKind.Density, [1]);
        Assert.Equal(1.5, model.Compile().Evaluate([3], new double[1]));
    }

    // A smaller excess can come from rounding. The model neither refuses it nor changes it.
    [Fact]
    public void ATermKeepsAnExcessThatRoundingCanExplain()
    {
        const double excess = LogProbabilityCheck.Tolerance;
        var model = new Model();
        var x = model.FreeParameter("x");
        model.ObserveLogLikelihoods("constant", excess, Probability, [1]);
        model.ObserveLogLikelihoods("y", x, Probability, [1]);
        var compiled = model.Compile();
        Assert.Equal(2 * excess, compiled.Evaluate([excess], new double[1]));
        var error = Assert.Throws<ArithmeticException>(() => compiled.Evaluate([Math.BitIncrement(excess)], new double[1]));
        Assert.Contains(FormattableString.Invariant($"is {Math.BitIncrement(excess):R}. The limit is 1E-06,"),
            error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void AnOverflowStillRejectsThePosition()
    {
        var model = new Model();
        var x = model.FreeParameter("x");
        model.ObserveLogLikelihoods("y", Functions.Concat(Functions.Exp(x) - 5, x - 2000), Probability, [1, 0]);
        Assert.Equal(double.NegativeInfinity, model.Compile().Evaluate([1000], new double[1]));
    }

    // The workers take the rows in parts and can reach a later row first.
    [Fact]
    public void AnyNumberOfWorkersHasTheSameOutcome()
    {
        const int rows = 40_000;
        var slopes = new double[rows];
        var offsets = new double[rows];
        Array.Fill(offsets, -3);
        slopes[12_345] = slopes[23_456] = slopes[39_999] = 1;
        var model = new Model();
        var x = model.FreeParameter("x");
        // The exponentials only add work, so that several workers are worth their cost.
        var terms = (x * slopes) + offsets - Functions.Exp(Functions.Exp(x * new double[rows]) - 1);
        model.ObserveLogLikelihoods("y", terms, Probability, new double[rows]);
        var compiled = model.Compile();
        Assert.True(compiled.RepaysWorkers);

        foreach (var workers in new[] { 1, 2, 8 })
        {
            Assert.Equal((-4.0 * rows) + 3, compiled.Evaluate([1], new double[1], workers, out _), 1e-6);
            var error = Assert.Throws<ArithmeticException>(() => compiled.Evaluate([5], new double[1], workers, out _));
            Assert.Contains("row 12345 of 'y' is 1.", error.Message, StringComparison.Ordinal);
        }
    }

    // One worker stops at the first part that has no value, before it reaches the positive row.
    [Fact]
    public void AnyNumberOfWorkersRejectsAnEarlierRowWithoutAValue()
    {
        const int rows = 40_000;
        var limits = new double[rows];
        var offsets = new double[rows];
        Array.Fill(limits, 100);
        limits[0] = 4;
        offsets[^1] = 200;
        var model = new Model();
        var x = model.FreeParameter("x");
        var terms = Functions.Log((limits - x) / 200) + offsets;
        model.ObserveLogLikelihoods("y", terms, Probability, new double[rows]);
        var compiled = model.Compile();
        Assert.True(compiled.RepaysWorkers);

        foreach (var workers in new[] { 1, 2, 8 })
        {
            Assert.Equal(double.NegativeInfinity, compiled.Evaluate([5], new double[1], workers, out _));
        }
    }

    [Fact]
    public void AFitAndABestFitStop()
    {
        var model = new Model();
        model.ObserveLogLikelihoods("y", model.Parameter("p", new Beta(1, 1)), Probability, [1], [1]);
        var options = new NutsOptions(1829) { Chains = 1, Warmup = 20, Draws = 20 };
        AssertNamesRow(Record.Exception(() => model.Sample(options, cancellationToken: Token)), "row 0 of 'y'");
        AssertNamesRow(Record.Exception(() => model.Sample(options, [[0.0]], Token)), "row 0 of 'y'");
        AssertNamesRow(Record.Exception(() => model.FitMaximumLikelihood(new BestFitOptions(1829), cancellationToken: Token)), "row 0 of 'y'");
    }

    [Fact]
    public void AnUpdateStops()
    {
        var model = new Model();
        model.Parameter("p", new Beta(1, 1));
        var prior = model.SamplePrior(20, 1829, Token);
        var batch = prior.BeginUpdate();
        var p = batch.Retain("p");
        Assert.Throws<ArgumentException>("logLikelihoods", () =>
            batch.ObserveLogLikelihoods("new", Expr.Constant([0.5, -2]), Probability, [1, 0]));
        batch.ObserveLogLikelihoods("new", Functions.Concat(-2, p), Probability, [0, 1]);
        var error = Assert.Throws<ArithmeticException>(() => batch.Update(cancellationToken: Token));
        Assert.Contains("row 1 of 'new'", error.Message, StringComparison.Ordinal);
    }

    // A fit checks the same rows as a score, so change the function between them.
    [Fact]
    public void APointwiseScoreStops()
    {
        var excess = 0.0;
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        var terms = Functions.Custom("terms", [x], 2, (_, result, _) => (result[0], result[1]) = (-2, excess), (_, _, _, _, _) => { });
        model.ObserveLogLikelihoods("y", terms, Probability, [1, 0]);
        var fit = model.Sample(new NutsOptions(1829) { Chains = 1, Warmup = 20, Draws = 20 }, cancellationToken: Token);
        Assert.Equal(0, model.LogLikelihood(fit, "y", Token).AsTensorSpan()[0, 0, 1]);
        excess = 0.5;
        var error = Assert.Throws<ArithmeticException>(() => model.LogLikelihood(fit, "y", Token));
        Assert.Contains("row 1 of 'y' is 0.5.", error.Message, StringComparison.Ordinal);
    }

    // A refit reads only some of the rows. The error must still name the row that the caller declared.
    [Fact]
    public void ASelectionNamesTheOriginalRow()
    {
        var model = new Model();
        var x = model.FreeParameter("x");
        model.ObserveLogLikelihoods("y", x * new double[] { 1, -1, 1, -1, 1 }, Probability, new double[5]);
        var once = SelectedRows.Take(model.LastObservation.Terms, [1, 3, 4]);
        var twice = SelectedRows.Take(once, [0, 2]);
        var check = twice.Unnamed.Check!;
        Assert.Null(check.FindError([-1, 0]));
        Assert.Contains("row 4 of 'y'", check.FindError([-1, 0.5]), StringComparison.Ordinal);
        Assert.Contains("row 3 of 'y'", once.Unnamed.Check!.FindError([0.5], 1), StringComparison.Ordinal);
    }

    // The last two rows are certain, but for a rounding error. A fit accepts that, so the score of a refit must too.
    [Theory]
    [InlineData(new[] { 0, 0, 1, 2 })]
    [InlineData(new[] { 0, 0, 1, 1 })]
    public void AHeldOutRowKeepsAnExcessThatRoundingCanExplain(int[] folds)
    {
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        var terms = Functions.Concat(Functions.LogLogistic(x), Functions.LogLogistic(-x), Expr.Constant([1e-9, 1e-9]));
        model.ObserveLogLikelihoods("y", terms, Probability, [1, 0, 0, 0]);
        var options = new NutsOptions(1829) { Chains = 2, Warmup = 100, Draws = 100 };
        var limits = new SamplingCheckOptions(maxRHat: 10, minEssPerChain: 0, minEbfmi: 0);
        var report = model.CrossValidate("y", folds, options, HeldOutInputHandling.KeepAsFitted, checks: limits, cancellationToken: Token);
        Assert.True(report.IsComplete, string.Join(' ', report.Attempts.Select(attempt => attempt.Failure?.Message)));
        Assert.Equal([0, 0], report.Pointwise.Skip(2).Select(unit => unit.Elpd!.Value));
    }

    [Fact]
    public void AnAverageOverGroupsKeepsTheRowsOfTheCheck()
    {
        var model = new Model();
        var effect = model.Parameter("effect", new Normal(0, 1), new Dimension("group", 2));
        var logOdds = effect[[0, 1, 1]];
        var hits = Functions.LogLogistic(logOdds * new double[] { 1, -1, 1 });
        model.ObserveLogLikelihoods("y", hits, Probability, [1, 0, 1], [1, 1, 1]);
        var reference = new Model();
        var other = reference.Parameter("effect", new Normal(0, 1), new Dimension("group", 2));
        reference.Observe("y", new Binomial(Functions.Logistic(other[[0, 1, 1]])), Response.Binomial([1, 0, 1], 1));
        var options = new NutsOptions(1829) { Chains = 1, Warmup = 50, Draws = 10 };

        // Neither average depends on the draw, because the prior has no parameters.
        var actual = model.LogLikelihood(model.Sample(options, cancellationToken: Token), "y", "effect", Token);
        var expected = reference.LogLikelihood(reference.Sample(options, cancellationToken: Token), "y", "effect", Token);
        Assert.Equal(expected.AsTensorSpan()[0, 0, 0], actual.AsTensorSpan()[0, 0, 0], 1e-6);
        Assert.Equal(expected.AsTensorSpan()[0, 0, 1], actual.AsTensorSpan()[0, 0, 1], 1e-6);
    }

    [Fact]
    public void ACustomCountDistributionHasTheSameCheck()
    {
        var counts = Response.Poisson([0, 2]);
        var model = new Model();
        var rate = model.Parameter("rate", new Exponential(1));
        Assert.Throws<ArgumentException>("distribution", () => model.Observe("y",
            new CustomCountDistribution("Constant", [rate], (_, _) => Expr.Constant([0.5, -2])), counts));
        model.Observe("y", new CustomCountDistribution("No factorials", [rate],
            (y, p) => (Functions.Log(p[0]) * Expr.Constant(y.Counts)) - (p[0] * Expr.Constant([1.0, 0.1]))), counts);
        var error = Assert.Throws<ArithmeticException>(() => model.Compile().Evaluate([1], new double[1]));
        Assert.Contains("row 1 of 'y'", error.Message, StringComparison.Ordinal);
    }

    // The total of a mixture can hide a positive term of one component.
    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ACustomComponentIsCheckedBeforeItIsCombined(bool isRange, bool isMixture)
    {
        var counts = Response.Poisson([0, 1]);
        var model = new Model();
        var p = model.Parameter("p", new Beta(1, 1));
        var constant = new CustomCountDistribution("Constant", [p], (_, _) => Expr.Constant([-2, 0.5]));
        var refused = Assert.Throws<ArgumentException>("counts", () => Terms(constant));
        Assert.Contains("row 1 of 'Constant' is 0.5.", refused.Message, StringComparison.Ordinal);

        var terms = Terms(new CustomCountDistribution("Bad", [p], (_, inputs) => Functions.Concat(-2, inputs[0])));
        if (isMixture)
        {
            terms = Functions.LogAddExp(Math.Log(0.25) + terms, Math.Log(0.75) + new Poisson(1).LogProbabilities(counts));
            model.ObserveLogLikelihoods("y", terms, Probability, [0, 1]);
        }
        else
        {
            model.AddLogDensity(Functions.Sum(terms));
        }

        var error = Assert.Throws<ArithmeticException>(() => model.Compile().Evaluate([0], new double[1]));
        Assert.Contains("row 1 of 'Bad' is 0.5.", error.Message, StringComparison.Ordinal);

        Expr Terms(CustomCountDistribution distribution) => isRange
            ? distribution.LogProbabilities([new CountRange(0), new CountRange(1)]) : distribution.LogProbabilities(counts);
    }

    // Without the names, a dimension with the same names in another order would label the wrong elements.
    [Fact]
    public void TheCheckKeepsTheNamesOfTheElements()
    {
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1), new Dimension("site", ["north", "south"]));
        var distribution = new CustomCountDistribution("Custom", [x], (_, inputs) => Functions.LogLogistic(inputs[0]));
        var terms = distribution.LogProbabilities(Response.Poisson([0, 1]));
        Assert.Throws<ArgumentException>("dimension", () =>
            model.Deterministic("terms", terms, new Dimension("site", ["south", "north"])));
        model.Deterministic("terms", terms, new Dimension("site", ["north", "south"]));
    }

    // The component gives a positive count no probability. The other component still explains it. The larger number of rows
    // is evaluated in blocks.
    [Theory]
    [InlineData(6)]
    [InlineData(6000)]
    public void AnImpossibleCustomComponentHasNoWeight(int rows)
    {
        var counts = Response.Poisson([.. Enumerable.Range(0, rows).Select(row => row % 3)]);
        var (actual, expected) = (new double[2], new double[2]);
        var value = Compile(isCustom: true).Evaluate([0.4, -0.3], actual);
        Assert.True(double.IsFinite(value));
        Assert.Equal(Compile(isCustom: false).Evaluate([0.4, -0.3], expected), value);
        Assert.Equal(expected, actual);

        CompiledModel Compile(bool isCustom)
        {
            var model = new Model();
            var weight = Functions.Logistic(model.FreeParameter("weight"));
            var rate = Functions.Exp(model.FreeParameter("log rate"));
            var idle = isCustom ? new CustomCountDistribution("Idle", [rate], Idle).LogProbabilities(counts) : Idle(counts, [rate]);
            var terms = Functions.LogAddExp(Functions.Log(weight) + idle,
                Functions.Log(1 - weight) + new Poisson(rate).LogProbabilities(counts));
            model.ObserveLogLikelihoods("y", terms, Probability, [.. counts.Counts.ToArray().Select(count => (double)count)]);
            return model.Compile();
        }

        // A zero has the probability exp(-rate / 10), and no other count is possible.
        static Expr Idle(PoissonResponse counts, IReadOnlyList<Expr> inputs)
        {
            var isZero = Expr.Constant([.. counts.Counts.ToArray().Select(count => count == 0 ? 1.0 : 0)]);
            return Functions.Log(Functions.Exp(-0.1 * inputs[0]) * isZero);
        }
    }

    // Each row is within the limit, but their total is not. The score of a refit is zero, so an estimate of it must be too.
    [Fact]
    public void AGroupHasTheSameScoreWithAndWithoutARefit()
    {
        const int rows = 10_000;
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        var certain = new double[rows];
        Array.Fill(certain, LogProbabilityCheck.Tolerance);
        model.ObserveLogLikelihoods("y", Functions.Concat(Expr.Constant(certain), Functions.LogLogistic(-x)), Probability,
            new double[rows + 1]);
        var fit = model.Sample(new NutsOptions(1829) { Chains = 2, Warmup = 100, Draws = 100 }, cancellationToken: Token);
        var groups = new int[rows + 1];
        groups[^1] = 1;
        var likelihood = model.LogLikelihood(fit, "y", Token).ByGroup(groups);
        Assert.Equal(0.01, likelihood.AsTensorSpan()[0, 0, 0], 1e-12);

        var loo = likelihood.Loo(Token);
        var refit = model.LeaveOut(loo, 0, HeldOutInputHandling.KeepAsFitted);
        Assert.Equal(0, refit.LogPredictiveDensity(refit.Training.Sample(new NutsOptions(1829) { Chains = 2, Warmup = 100, Draws = 100 },
            cancellationToken: Token), Token));
        foreach (var score in new[] { loo, likelihood.Waic(Token), loo.WithExactRefits(new Dictionary<int, double> { [0] = 0 }) })
        {
            Assert.Equal(0, score.Pointwise[0].Elpd);
            Assert.Equal(0, score.Pointwise[0].EffectiveParameters);
            Assert.True(score.Pointwise[1].Elpd < 0);
        }
    }

    [Fact]
    public void AScoreKeepsAPositiveLogDensity()
    {
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        model.ObserveLogLikelihoods("y", Functions.Concat(0.5, Functions.LogLogistic(x)), LikelihoodKind.Density, [0, 0]);
        var fit = model.Sample(new NutsOptions(1829) { Chains = 1, Warmup = 20, Draws = 20 }, cancellationToken: Token);
        var likelihood = model.LogLikelihood(fit, "y", Token);
        Assert.Equal(0.5, likelihood.Loo(Token).Pointwise[0].Elpd, 1e-12);
        Assert.Equal(0.5, likelihood.Waic(Token).Pointwise[0].Elpd, 1e-12);
    }

    private static void AssertNamesRow(Exception? error, string row)
    {
        var inner = error is AggregateException several ? several.InnerExceptions[0] : error;
        Assert.Contains(row, Assert.IsType<ArithmeticException>(inner).Message, StringComparison.Ordinal);
    }
}
