// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling.Formulas;
using static Axiotypic.Statistics.Modeling.Formulas.SeriesFormula;

namespace Axiotypic.Statistics.Bayesian;

public sealed class SampleWithRepairsTests
{
    private const ParameterCoordinates Values = ParameterCoordinates.Values;
    private const ParameterCoordinates Standardized = ParameterCoordinates.Standardized;

    private static readonly double[] s_effects = [28, 8, -3, 7, -1, 1, 18, 12];
    private static readonly double[] s_errors = [15, 10, 16, 11, 9, 11, 10, 18];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The eight schools. Their errors are large, so the standardized form suits them. With small errors the values do.
    private static Model Schools(ParameterCoordinates form, double precision = 1)
    {
        var model = new Model();
        var mean = model.Parameter("mean", new Normal(0, 10));
        var spread = model.Parameter("spread", new HalfNormal(10));
        var school = model.Parameter("school", new Normal(mean, spread), new Dimension("school", 8), form);
        model.Observe("effect", new Normal(school, Expr.Constant([.. s_errors.Select(error => error / precision)])), s_effects);
        return model;
    }

    // Swapping the signs of both parameters changes nothing, so the posterior has two equal regions.
    private static Model Signs()
    {
        var model = new Model();
        var (a, b) = (model.Parameter("a", new Normal(0, 2)), model.Parameter("b", new Normal(0, 2)));
        model.Observe("y", new Normal(a * b * Expr.Constant([1, 2, 3, 4]), 1), [3, 6, 10, 12]);
        return model;
    }

    [Theory]
    [InlineData(Values, 1)]
    [InlineData(Standardized, 200)]
    public void AHierarchyInItsSlowerFormEndsInAPass(ParameterCoordinates form, double precision)
    {
        var result = Schools(form, precision).SampleWithRepairs(new NutsOptions(1), cancellationToken: Token);
        Assert.True(result.Passed, result.ToString());
        Assert.Equal(RepairOutcome.Passed, result.Outcome);
        Assert.True(result.Check.Passed);
        Assert.Equal(2, result.Attempts.Count);
        var (first, second) = (result.Attempts[0], result.Attempts[1]);
        Assert.Null(first.Parent);
        Assert.Equal(RepairChange.None, first.Change);
        Assert.False(first.Passed);
        Assert.NotEmpty(first.Warnings);
        Assert.Equal(form, first.Coordinates["school"]);
        Assert.Same(second, result.Kept);
        Assert.Equal(0, second.Parent);
        Assert.Equal(RepairChange.Coordinates, second.Change);
        Assert.NotEqual(form, second.Coordinates["school"]);
        Assert.Equal(first.Options, second.Options);
        Assert.Empty(second.Warnings);
        Assert.Equal(CountSteps(result.Fit), second.LeapfrogSteps);

        // The model that declares the other form itself gives the same posterior, and the draws keep the names of this model.
        var expected = Schools(second.Coordinates["school"], precision).Sample(new NutsOptions(2), cancellationToken: Token);
        foreach (var name in (string[])["mean", "spread", "school"])
        {
            var (actual, reference) = (result.Fit[name].Summary(0), expected[name].Summary(0));
            var error = Math.Sqrt(Math.Pow(actual.MonteCarloStandardError, 2) + Math.Pow(reference.MonteCarloStandardError, 2));
            Assert.InRange(actual.Mean - reference.Mean, -5 * error, 5 * error);
        }

        Assert.Equal(form == Standardized, result.Fit.Variables.Any(variable => variable.Name == "school.z"));
    }

    private static long CountSteps(Posterior fit) => Enumerable.Range(0, fit.Chains)
        .Sum(chain => fit.Warmup(chain)!.LeapfrogSteps + fit.Statistics(chain).ToArray().Sum(draw => (long)draw.LeapfrogSteps));

    [Fact]
    public void AFitThatPassesAtOnceIsAnOrdinaryFit()
    {
        var model = new Model();
        model.Observe("y", new Normal(model.Parameter("mean", new Normal(0, 5), new Dimension("site", 3)), 1), [1.2, -0.3, 0.4]);
        var options = new NutsOptions(1);
        var result = model.SampleWithRepairs(options, cancellationToken: Token);
        Assert.True(result.Passed);
        Assert.Same(result.Kept, Assert.Single(result.Attempts));
        Assert.Equal(model.Sample(options, cancellationToken: Token)["mean"].ToArray(2), result.Fit["mean"].ToArray(2));
        Assert.StartsWith("The first fit passed every check, so nothing changed.\n", result.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void SeparateRegionsAreNotSolved()
    {
        var result = Signs().SampleWithRepairs(new NutsOptions(1), cancellationToken: Token);
        Assert.False(result.Passed);
        Assert.Equal(RepairOutcome.NoChangeLeft, result.Outcome);
        Assert.Same(result.Kept, Assert.Single(result.Attempts));
        var error = Assert.Throws<SamplingCheckException>(result.ThrowIfFailed);
        Assert.Contains("No fit passed, and no allowed change is left that suits the warnings.", error.Message, StringComparison.Ordinal);
    }

    // Only the sum of the two has data, so the sampler moves along a long ridge. No setting or form cures that.
    [Fact]
    public void AnUnidentifiedModelIsNotSolved()
    {
        var model = new Model();
        var (a, b) = (model.Parameter("a", new Normal(0, 1000)), model.Parameter("b", new Normal(0, 1000)));
        model.Observe("y", new Normal(a + b, 1), [1.1, 0.4, 1.3, 0.8, 1.2, 0.6, 0.9, 1.0]);
        var result = model.SampleWithRepairs(new NutsOptions(1) { Warmup = 200, Draws = 200 }, cancellationToken: Token);
        Assert.Equal(RepairOutcome.NoChangeLeft, result.Outcome);
        Assert.Equal([RepairChange.None, RepairChange.MaxDepth], result.Attempts.Select(attempt => attempt.Change));
        Assert.Equal(12, result.Attempts[1].Options.MaxDepth);
        Assert.Throws<SamplingCheckException>(result.ThrowIfFailed);
    }

    [Fact]
    public void APolicyCanRuleOutEitherKindOfChange()
    {
        var model = Schools(Values);
        var brief = new NutsOptions(1) { Warmup = 250, Draws = 250 };
        var settings = model.SampleWithRepairs(brief, new RepairPolicy { AllowCoordinates = false, MaxAttempts = 2 }, Token);
        Assert.False(settings.Passed);
        Assert.Equal([RepairChange.None, RepairChange.TargetAcceptance], settings.Attempts.Select(attempt => attempt.Change));
        Assert.Equal(0.99, settings.Attempts[1].Options.TargetAcceptance);
        Assert.All(settings.Attempts, attempt => Assert.Equal(Values, attempt.Coordinates["school"]));

        var options = new NutsOptions(1) { Warmup = 10, Draws = 100 };
        var coordinates = model.SampleWithRepairs(options, new RepairPolicy { AllowSettings = false }, Token);
        Assert.All(coordinates.Attempts, attempt => Assert.Equal(options, attempt.Options));
        Assert.Equal(RepairChange.Coordinates, coordinates.Attempts[1].Change);

        var neither = model.SampleWithRepairs(brief, new RepairPolicy { AllowSettings = false, AllowCoordinates = false }, Token);
        Assert.Equal(RepairOutcome.NoChangeLeft, neither.Outcome);
        Assert.Single(neither.Attempts);
    }

    [Fact]
    public void ALimitEndsTheSeries()
    {
        var model = Schools(Values);
        var one = model.SampleWithRepairs(new NutsOptions(1), new RepairPolicy { MaxAttempts = 1 }, Token);
        Assert.Equal(RepairOutcome.LimitReached, one.Outcome);
        Assert.Single(one.Attempts);

        var none = model.SampleWithRepairs(new NutsOptions(1), new RepairPolicy { MaxRelativeWork = 0 }, Token);
        Assert.Equal(RepairOutcome.LimitReached, none.Outcome);
        Assert.Single(none.Attempts);

        // The second fit would pass, but it reaches the limit first. The series keeps the record of it, and the first fit.
        var little = model.SampleWithRepairs(new NutsOptions(1), new RepairPolicy { MaxRelativeWork = 0.1 }, Token);
        Assert.Equal(RepairOutcome.LimitReached, little.Outcome);
        Assert.Equal(2, little.Attempts.Count);
        Assert.Same(little.Attempts[0], little.Kept);
        var stopped = little.Attempts[1];
        Assert.Equal("The fit reached the limit on its work.", stopped.Failure!.Message);
        Assert.Equal((long)(0.1 * little.Attempts[0].LeapfrogSteps), stopped.LeapfrogSteps);
        Assert.False(stopped.Passed);
        Assert.True(double.IsNaN(stopped.LowestEffectiveSampleSize));
        Assert.Contains("stopped (WorkLimitException)", little.ToString(), StringComparison.Ordinal);
    }

    // The last change that the policy allows stops at the limit. Nothing is left to try, but more work could still have helped.
    [Fact]
    public void TheLastChangeCanReachTheLimit()
    {
        var policy = new RepairPolicy { AllowSettings = false, MaxRelativeWork = 0.1 };
        var result = Schools(Values).SampleWithRepairs(new NutsOptions(1), policy, Token);
        Assert.Equal("The fit reached the limit on its work.", result.Attempts[1].Failure?.Message);
        Assert.Equal(RepairOutcome.LimitReached, result.Outcome);
    }

    // Each fit needs a few gradients before its first step, to find a starting point and a step size. They count as work too.
    [Fact]
    public void EveryGradientOfARepairCountsTowardTheLimit()
    {
        // The second repair of this series is stopped halfway, whatever the first one took.
        var options = new NutsOptions(1) { Warmup = 10, Draws = 50 };
        var steps = Schools(Values).SampleWithRepairs(options, cancellationToken: Token).Attempts.Select(attempt => attempt.LeapfrogSteps).ToArray();
        var limit = steps[1] + (steps[2] / 2);
        var policy = new RepairPolicy { MaxRelativeWork = (limit + 0.5) / (25.0 * steps[0]) };
        var result = Schools(Values).SampleWithRepairs(options, policy, Token);
        Assert.Equal(RepairOutcome.LimitReached, result.Outcome);
        Assert.Equal(3, result.Attempts.Count);
        Assert.Equal(steps[1], result.Attempts[1].LeapfrogSteps);
        Assert.InRange(result.Attempts[2].LeapfrogSteps, limit - steps[1] - 200, limit - steps[1] - 4);
        Assert.Equal(limit, result.Attempts.Sum(attempt => attempt.Work));
    }

    // No run can pass with so few warm-up steps, so that change comes first and stays.
    [Fact]
    public void ARunThatIsTooShortGrowsToTheDefaultLength()
    {
        var result = Schools(Standardized).SampleWithRepairs(new NutsOptions(1) { Warmup = 10, Draws = 50 }, cancellationToken: Token);
        Assert.True(result.Passed, result.ToString());
        Assert.Equal(RepairChange.Warmup, result.Attempts[1].Change);
        Assert.Equal((500, 50), (result.Attempts[1].Options.Warmup, result.Attempts[1].Options.Draws));
        Assert.DoesNotContain(result.Attempts.Skip(2), attempt => attempt.Options.Warmup < 500);
        Assert.Contains(result.Attempts, attempt => attempt is { Change: RepairChange.Length, Options: { Warmup: 2000, Draws: 1000 } });
        Assert.All(result.Attempts, attempt => Assert.Equal(1UL, attempt.Options.Seed));
    }

    // Here the second fit has divergences that the first did not show, and fewer effective draws. It must still replace the first.
    [Fact]
    public void ALongerWarmupStaysEvenIfTheFitLooksWorse()
    {
        var result = Schools(Values).SampleWithRepairs(new NutsOptions(1) { Warmup = 10, Draws = 50 }, cancellationToken: Token);
        Assert.Equal(RepairChange.Warmup, result.Attempts[1].Change);
        Assert.True(result.Attempts.Count > 2, result.ToString());
        Assert.All(result.Attempts.Skip(1), attempt => Assert.True(attempt.Options.Warmup >= 500));
        Assert.All(result.Attempts.Skip(2), attempt => Assert.True(attempt.Parent > 0));
    }

    // With many rows in each group, the group means suit the sampler, and the default form is slow.
    [Fact]
    public void GroupEffectsChangeForm()
    {
        const int Groups = 10, Rows = 1000;
        var random = new Philox(6);
        double Next() => NormalDistribution.Standard.Sample(random);
        double[] level = [.. Enumerable.Range(0, Groups).Select(_ => 2 * Next())];
        var group = Series.Create([.. Enumerable.Range(0, Rows).Select(i => $"g{i % Groups}")], name: "group",
            categories: new CategorySet<string>([.. Enumerable.Range(0, Groups).Select(i => $"g{i}")]));
        var y = Series.Create([.. Enumerable.Range(0, Rows).Select(i => 1 + level[i % Groups] + Next())], name: "y");
        var spec = Gaussian(y).On(Intercept + Varying(Intercept, group));
        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 5));
        var effects = model.GroupEffects("group", spec.Varying[0], GaussianGroupPrior.Diagonal(new HalfNormal(5)));
        model.Observe("y", spec, beta, 1, varying: [effects]);
        var result = model.SampleWithRepairs(new NutsOptions(1), cancellationToken: Token);
        Assert.True(result.Passed, result.ToString());
        Assert.False(result.Attempts[0].Passed);
        Assert.Contains("declare group with GroupCoordinates.GroupMeans", result.ToString(), StringComparison.Ordinal);
    }

    // Group effects take their name as a prefix, so a parameter or other group effects can have the same one.
    [Theory]
    [InlineData("level", "level")]
    [InlineData("school", "school")]
    public void DeclarationsCanShareAName(string parameter, string expected)
    {
        double[] x = [-1, 0.5, 1, -0.5, 2, -2];
        var school = Series.Create(["a", "a", "b", "b", "c", "c"], name: "school", categories: new CategorySet<string>(["a", "b", "c"]));
        var spec = Gaussian(Series.Create([1.2, 0.3, 0.9, 1.4, 2.1, -0.2], name: "y")).On(Intercept + Varying(Intercept, school)
            + Varying(Effect(Series.Create(x, name: "x")), school));
        var model = new Model();
        var level = model.Parameter(parameter, new Normal(model.Parameter("mean", new Normal(0, 1)), 1));
        var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(level, 1));
        var prior = GaussianGroupPrior.Diagonal(new HalfNormal(1));
        model.Observe("y", spec, beta, 1,
            varying: [model.GroupEffects("school", spec.Varying[0], prior), model.GroupEffects("school", spec.Varying[1], prior)]);
        var policy = new RepairPolicy { AllowCoordinates = false, AllowSettings = false };
        var result = model.SampleWithRepairs(new NutsOptions(1) { Warmup = 50, Draws = 50 }, policy, Token);
        Assert.Equal(["beta", expected, "school.intercept.effect", "school.slope.effect"],
            result.Attempts[0].Coordinates.Keys.Order(StringComparer.Ordinal));
    }

    // The regression has no common slope, so the slopes of the groups vary around zero. With so little noise, the first fit fails
    // for any seed: over 20 seeds, its lowest effective sample size was at most 335, where the checks need 400.
    [Fact]
    public void GroupSlopesWithoutACommonSlopeChangeForm()
    {
        const int Groups = 10, Rows = 200;
        const double Noise = 0.05;
        var random = new Philox(6);
        double Next() => NormalDistribution.Standard.Sample(random);
        double[] slopes = [.. Enumerable.Range(0, Groups).Select(_ => 2 * Next())];
        double[] x = [.. Enumerable.Range(0, Rows).Select(_ => Next())];
        var group = Series.Create([.. Enumerable.Range(0, Rows).Select(i => $"g{i % Groups}")], name: "group",
            categories: new CategorySet<string>([.. Enumerable.Range(0, Groups).Select(i => $"g{i}")]));
        var y = Series.Create([.. Enumerable.Range(0, Rows).Select(i => 1 + (slopes[i % Groups] * x[i]) + (Noise * Next()))], name: "y");
        var spec = Gaussian(y).On(Intercept + Varying(Effect(Series.Create(x, name: "x")), group));
        var model = new Model();
        var beta = model.Coefficients("beta", spec.Design.Schema, new Normal(0, 5));
        var effects = model.GroupEffects("group", spec.Varying[0], GaussianGroupPrior.Diagonal(new HalfNormal(5)));
        model.Observe("y", spec, beta, Noise, varying: [effects]);
        var result = model.SampleWithRepairs(new NutsOptions(1), cancellationToken: Token);
        Assert.Contains("group", result.Attempts[0].Coordinates.Keys);
        Assert.True(result.Passed, result.ToString());
        Assert.False(result.Attempts[0].Passed);
        Assert.Contains("declare group with GroupCoordinates.GroupMeans", result.ToString(), StringComparison.Ordinal);
    }

    // The people have much data and the items little. Each starts in the form that does not suit it.
    [Fact]
    public void SeveralDeclarationsChangeTogether()
    {
        const int People = 12, Items = 8;
        var random = new Philox(5);
        double Next() => NormalDistribution.Standard.Sample(random);
        double[] people = [.. Enumerable.Range(0, People).Select(_ => 3 * Next())];
        int[] person = [.. Enumerable.Range(0, People * Items).Select(i => i % People)], item = [.. Enumerable.Range(0, People * Items).Select(i => i / People)];
        double[] y = [.. person.Select(p => people[p] + Next())];
        var model = new Model();
        var mean = model.Parameter("mean", new Normal(0, 5));
        var between = model.Parameter("between", new HalfNormal(5));
        var level = model.Parameter("person", new Normal(mean, between), new Dimension("person", People), Standardized);
        var effect = model.ZeroSumEffects("item", model.Parameter("spread", new HalfNormal(0.2)), new Dimension("item", Items), ZeroSumCoordinates.EffectScale);
        model.Observe("y", new Normal(level[person] + effect[item], 1), y);
        var result = model.SampleWithRepairs(new NutsOptions(1), cancellationToken: Token);
        Assert.True(result.Passed, result.ToString());
        Assert.Equal((Values, Standardized), (result.Attempts[1].Coordinates["person"], result.Attempts[1].Coordinates["item"]));
        Assert.Contains("person as Values, item as StandardNormal (from fit 1)", result.ToString(), StringComparison.Ordinal);
        Assert.Contains("declare person with ParameterCoordinates.Values, and declare item with ZeroSumCoordinates.StandardNormal",
            result.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public void APassMustCoverEveryRegionThatAChainFound()
    {
        var (low, same, high) = (Fit(0, 1), Fit(0, 2), Fit(4, 3));
        Assert.False(ChainRegion.IsMissed(same, ChainRegion.Find(low)));
        Assert.True(ChainRegion.IsMissed(high, ChainRegion.Find(low)));
        Assert.True(ChainRegion.IsMissed(low, ChainRegion.Find(high)));
        Assert.True(ChainRegion.IsMissed(low, [.. ChainRegion.Find(low), ChainRegion.Find(high)[2]]));

        // A chain that stuck on its way to the posterior has a far lower density, so it shows no region.
        Assert.False(ChainRegion.IsMissed(low, ChainRegion.Find(high).Select(region => region with { LogDensity = region.LogDensity - 30 })));

        static Posterior Fit(double mean, ulong seed)
        {
            var model = new Model();
            model.Parameter("other", new Normal(0, 1));
            model.Parameter("x", new Normal(mean, 0.5));
            return model.Sample(new NutsOptions(seed), cancellationToken: Token);
        }
    }

    [Fact]
    public void TheReportShowsEveryFit()
    {
        var result = Schools(Values).SampleWithRepairs(new NutsOptions(1), cancellationToken: Token);
        var lines = result.ToString().Split('\n');
        Assert.Equal("Fit 2 passed every check.", lines[0]);
        Assert.Matches("^  1  none +.*divergences", lines[4]);
        Assert.Matches(@"^  2  school as Standardized \(from fit 1\) +none +\d+ +[\d,]+$", lines[5]);
        Assert.Equal("To start from this fit next time, declare school with ParameterCoordinates.Standardized.", lines[7]);
        var shortened = Content.TextContentWriter.Render(result.ToContent(new Content.ContentOptions { MaxRows = 1 }));
        Assert.Contains("  1  none ", shortened, StringComparison.Ordinal);
        Assert.DoesNotContain("(from fit 1)", shortened, StringComparison.Ordinal);
    }

    // The checks of this fit pass, but the series must not.
    [Fact]
    public void AMissedRegionIsNotAPass()
    {
        var passed = Schools(Values).SampleWithRepairs(new NutsOptions(1), cancellationToken: Token);
        var missed = new RepairedFit(passed.Fit, passed.Check, RepairOutcome.RegionMissed, passed.Kept, [.. passed.Attempts], []);
        Assert.True(missed.Check.Passed);
        Assert.False(missed.Passed);
        Assert.StartsWith("Fit 2 passed every check, but it never reached a region where an earlier fit had draws.\n", missed.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("To start from this fit", missed.ToString(), StringComparison.Ordinal);
        Assert.Throws<SamplingCheckException>(missed.ThrowIfFailed);
    }

    [Fact]
    public void StartingValuesApplyToEveryFit()
    {
        var model = Schools(Values);
        var start = new Dictionary<string, double[]> { ["school"] = s_effects, ["spread"] = [8] };
        var result = model.SampleWithRepairs(new NutsOptions(1), [start], cancellationToken: Token);
        Assert.True(result.Passed, result.ToString());
        Assert.True(result.Attempts.Count > 1);
        var unknown = Assert.Throws<ArgumentException>(() => model.SampleWithRepairs(new NutsOptions(1),
            [new Dictionary<string, double[]> { ["scool"] = s_effects }], cancellationToken: Token));
        Assert.Equal("startingValues", unknown.ParamName);
    }

    [Fact]
    public void InvalidRequestsAreRefused()
    {
        var model = Schools(Values);
        Assert.Throws<ArgumentNullException>("options", () => model.SampleWithRepairs(null!, cancellationToken: Token));
        Assert.Throws<ArgumentException>("options", () => model.SampleWithRepairs(new NutsOptions(1) { Chains = 1 }, cancellationToken: Token));
        Assert.Throws<ArgumentOutOfRangeException>("policy.MaxAttempts",
            () => model.SampleWithRepairs(new NutsOptions(1), new RepairPolicy { MaxAttempts = 0 }, Token));
        Assert.Throws<ArgumentOutOfRangeException>("policy.MaxRelativeWork",
            () => model.SampleWithRepairs(new NutsOptions(1), new RepairPolicy { MaxRelativeWork = double.NaN }, Token));
        Assert.Throws<ArgumentNullException>("policy.Checks",
            () => model.SampleWithRepairs(new NutsOptions(1), new RepairPolicy { Checks = null! }, Token));
        using var source = new CancellationTokenSource();
        source.Cancel();
        Assert.ThrowsAny<OperationCanceledException>(() => model.SampleWithRepairs(new NutsOptions(1), cancellationToken: source.Token));
    }

    // An error in the first fit has the same cause as in Sample, so the caller sees the same exception.
    [Fact]
    public void AnErrorInTheFirstFitReachesTheCaller()
    {
        var model = new Model();
        var x = model.Parameter("x", new Normal(0, 1));
        model.AddLogDensity(Functions.Log(-Functions.Exp(x)));
        var expected = Assert.Throws<ArgumentException>(() => model.Sample(new NutsOptions(1), cancellationToken: Token));
        var actual = Assert.Throws<ArgumentException>(() => model.SampleWithRepairs(new NutsOptions(1), cancellationToken: Token));
        Assert.Equal(expected.Message, actual.Message);
    }
}
