// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian.Samples.Launches;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.LaunchReference;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Weighted draws from a split t distribution. These are the integration checks of cases C43 and C44.</summary>
public sealed class SplitTTests
{
    public static TheoryData<string> LinkNames => Links;

    [Theory]
    [MemberData(nameof(LinkNames))]
    public void AConjugateExampleHasTheExactTotal(string link)
    {
        // All the data are at the two temperatures of the prior. Each chance then has a beta posterior for every link.
        var (model, posterior, logEvidence) = Conjugate(link);
        var draws = WeightedDraws.Sample(model, SplitT.Fit(model, Peak.Find(model, [0, 0])), 20_000, seed: 1067);
        Assert.True(draws.IsStable);
        AssertWithin(logEvidence, draws.LogIntegral, draws.RelativeError, "log evidence");
        for (var i = 0; i < 2; i++)
        {
            var side = i == 0 ? -1 : 1;
            var (mean, error) = draws.Average(line => Chance(link, line[0] + (side * line[1])));
            AssertWithin(posterior[i].Mean, mean, error, $"chance {i}");
        }
    }

    [Fact]
    public void ThePeakAndItsCurvatureMatchTheBetaDistribution()
    {
        // The density of the log odds of a Beta(a, b) chance is p^a (1 − p)^b / B(a, b). The change of variable adds one to
        // each power. The peak is at p = a / (a + b), and the curvature there is a b / (a + b).
        var (model, posterior, logEvidence) = Conjugate("logit");
        var peak = Peak.Find(model, [0, 0]);
        var (low, high) = (peak.Position[0] - peak.Position[1], peak.Position[0] + peak.Position[1]);
        Assert.Equal(posterior[0].Mean, Chance("logit", low), 1e-9);
        Assert.Equal(posterior[1].Mean, Chance("logit", high), 1e-9);

        // The model uses the mean of the two log odds and half their difference, which doubles the density.
        var expected = logEvidence + Math.Log(2);
        var laplace = logEvidence;
        foreach (var beta in posterior)
        {
            var (a, b) = (beta.Alpha, beta.Beta);
            var top = (a * Math.Log(a / (a + b))) + (b * Math.Log(b / (a + b))) - LogBeta(a, b);
            expected += top;
            laplace += top + (0.5 * Math.Log(2 * Math.PI * (a + b) / (a * b)));
        }

        Assert.Equal(expected, peak.LogDensity, 1e-10);
        Assert.Equal(laplace, peak.LogLaplaceIntegral, 1e-6);

        // The normal approximation is not exact here. The weighted draws must tell the two apart.
        var draws = WeightedDraws.Sample(model, SplitT.Fit(model, peak), 50_000, seed: 3);
        Assert.True(Math.Abs(draws.LogIntegral - laplace) > 3 * Errors * draws.RelativeError);
    }

    [Fact]
    public void ASymmetricTargetGetsEqualSides()
    {
        // The target is a normal with correlated coordinates, so its total and its curvature are known.
        var model = new Model();
        var first = model.Parameter("first", new Normal(1, 2));
        model.Parameter("second", new Normal(first, 0.5));
        var compiled = model.Compile();
        var peak = Peak.Find(compiled, [0, 0]);
        Assert.Equal(0, peak.LogLaplaceIntegral, 1e-6);
        var split = SplitT.Fit(compiled, peak);

        // On a normal the best width is at the first step: δ / √(ν (exp(δ² / (ν + 2)) − 1)) with δ = 0.5 and ν = 6.
        var width = 0.5 / Math.Sqrt(6 * (Math.Exp(0.25 / 8) - 1));
        foreach (var side in split.Below.Concat(split.Above))
        {
            Assert.Equal(width, side, 1e-5);
        }

        var even = SplitT.Even(peak, 6, width);
        var (left, right) = (new double[2], new double[2]);
        var (one, other) = (new Philox(5), new Philox(5));
        for (var i = 0; i < 100; i++)
        {
            Assert.Equal(split.Draw(one, left), even.Draw(other, right), 1e-4);
            Assert.Equal(left[0], right[0], 1e-3);
            Assert.Equal(left[1], right[1], 1e-3);
        }
    }

    [Theory]
    [InlineData("logit", 6)]
    [InlineData("cloglog", 3)]
    public void EachCornerHasTheDensityOfItsOwnWidths(string link, double freedom)
    {
        var model = LaunchModel.Build(Curve(link), Flights).Compile();
        var peak = Peak.Find(model, [0, 0]);
        var split = SplitT.Fit(model, peak, freedom);
        Assert.Contains(split.Below.Zip(split.Above), pair => Math.Max(pair.First / pair.Second, pair.Second / pair.First) > 1.02);

        // Write the density from its definition, and find the coordinates along the axes by solving two equations.
        var (a, b) = (peak.Axes[0], peak.Axes[1]);
        var area = (a[0] * b[1]) - (a[1] * b[0]);
        var random = new Philox(9);
        var position = new double[2];
        var corners = new HashSet<(bool, bool)>();
        for (var i = 0; i < 200; i++)
        {
            var reported = split.Draw(random, position);
            var (x, y) = (position[0] - peak.Position[0], position[1] - peak.Position[1]);
            var (u, v) = (((x * b[1]) - (y * b[0])) / area, ((y * a[0]) - (x * a[1])) / area);
            corners.Add((u < 0, v < 0));
            var (first, second) = (u < 0 ? split.Below[0] : split.Above[0], v < 0 ? split.Below[1] : split.Above[1]);
            var distance = Math.Pow(u / first, 2) + Math.Pow(v / second, 2);
            var expected = -Math.Log(2 * Math.PI * Math.Abs(area) * first * second)
                - ((freedom + 2) / 2 * Math.Log(1 + (distance / freedom)));
            Assert.Equal(expected, reported, 1e-10);
        }

        Assert.Equal(4, corners.Count);
    }

    [Theory]
    [MemberData(nameof(LinkNames))]
    public void TheLaunchesMatchTheIntegrals(string link) => CheckLaunches(link, [-1, 17]);

    [Theory]
    [MemberData(nameof(LinkNames))]
    [Trait("Tier", "Slow")]
    public void EveryDeletionMatchesTheIntegrals(string link) => CheckLaunches(link, [.. Enumerable.Range(0, Flights.Length)]);

    [Theory]
    [MemberData(nameof(LinkNames))]
    public void AFlatPriorHasAPosteriorButNoEvidence(string link)
    {
        // The integral over the heights at 55 and 75 °F is finite. So is one over a height and a slope. They differ by the
        // choice of units alone, while the mean slope does not change.
        var expected = Prior(link, "flat");
        var heights = LaunchModel.BuildPartial(Curve(link), Flights, keep55: false, keep75: false).Compile();
        Check(heights, line => (line[1] - line[0]) / 20, 1);
        Check(Line(perDegrees: 1), line => line[1], 1.0 / 20);
        Check(Line(perDegrees: 10), line => line[1] / 10, 1.0 / 2);

        void Check(CompiledModel model, Func<double[], double> slope, double scale)
        {
            var draws = WeightedDraws.Sample(model, SplitT.Fit(model, Peak.Find(model, [0, 0])), 10_000, seed: 21);
            Assert.True(draws.IsStable);
            AssertWithin(Math.Log(expected.Number("integral") * scale), draws.LogIntegral, draws.RelativeError, $"{link}, integral");
            var (mean, error) = draws.Average(slope);
            AssertWithin(expected.Number("slope"), mean, error, $"{link}, slope");
            Assert.Throws<InvalidOperationException>(() => model.EstimateEvidence(1000, 1, "identity"));
        }

        CompiledModel Line(double perDegrees)
        {
            var model = new Model();
            var height = model.FreeParameter("height");
            var slope = model.FreeParameter("slope");
            double[] steps = [.. Flights.Select(flight => (flight.Temperature - 65) / perDegrees)];
            model.Observe("trouble", new Binomial(Curve(link).Chance(height + (slope * steps))), LaunchModel.Trouble(Flights));
            return model.Compile();
        }
    }

    [Fact]
    public void ATooNarrowProposalFailsItsCheck()
    {
        var model = LaunchModel.Build(LinkCurve.Logit, Flights).Compile();
        var peak = Peak.Find(model, [0, 0]);
        var narrow = SplitT.Even(peak, width: 0.15);
        var draws = WeightedDraws.Sample(model, narrow, 2000, seed: 1);
        Assert.False(draws.IsStable);
        var error = Assert.Throws<InvalidOperationException>(() => WeightedDraws.ToPrecision(model, narrow, 0.01, seed: 1));
        Assert.StartsWith("The weights are unstable. 2000 draws are worth ", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void ShortTailsGiveWrongAnswersThatCanPassTheCheck()
    {
        // The target has three degrees of freedom. A proposal with 200 has tails like a normal, and rarely goes far enough.
        // Most of its runs then miss the far draws, and also miss the error that those draws would cause.
        var model = new Model();
        model.Parameter("first", new StudentT(3, 0, 1));
        model.Parameter("second", new StudentT(3, 0, 1));
        var compiled = model.Compile();
        var peak = Peak.Find(compiled, [0.1, -0.1]);
        var shortTails = Run(SplitT.Even(peak, degreesOfFreedom: 200));
        var longTails = Run(SplitT.Fit(compiled, peak, degreesOfFreedom: 3));
        Assert.All(longTails, run => Assert.True(run.IsStable && !Misses(run)));

        // A miss by four correct standard errors has a chance of 1 in 16,000. Even three in 50 runs show wrong errors.
        Assert.InRange(shortTails.Count(Misses), 3, 50);
        Assert.Contains(shortTails, run => run.IsStable && Misses(run));

        WeightedDraws[] Run(SplitT proposal) =>
            [.. Enumerable.Range(0, 50).Select(seed => WeightedDraws.Sample(compiled, proposal, 2000, seed))];

        // The density of the model has every constant, so the log of its total is zero.
        static bool Misses(WeightedDraws run) => Math.Abs(run.LogIntegral) > Errors * run.RelativeError;
    }

    [Fact]
    public void APointThatIsNotAPeakIsRefused()
    {
        // In turn: a valley between two peaks, a top without curvature, an endless climb, and a ridge.
        var error = Assert.Throws<InvalidOperationException>(() => Find(x => (x * x) - (x * x * x * x), 0));
        Assert.Equal("The density does not fall in every direction from this point. The smallest curvature is -2.", error.Message);
        Assert.Throws<InvalidOperationException>(() => Find(x => -(x * x * x * x), 0));
        error = Assert.Throws<InvalidOperationException>(() => Find(x => x, 0));
        Assert.StartsWith("The search for the peak stopped early: ", error.Message, StringComparison.Ordinal);

        var ridge = new Model();
        var (first, second) = (ridge.FreeParameter("first"), ridge.FreeParameter("second"));
        ridge.AddLogDensity(-((first + second) * (first + second)));
        Assert.Throws<InvalidOperationException>(() => Peak.Find(ridge.Compile(), [1, 1]));

        // From the right, the climb ends on the lower of two peaks. The other peak is six steps away or less.
        var lower = Compile(x => Functions.LogSumExp(Functions.Concat(-2 * x * x, 1 - (2 * (x - 2) * (x - 2)))));
        var peak = Peak.Find(lower, [-0.2]);
        Assert.InRange(peak.Position[0], -0.1, 0.1);
        error = Assert.Throws<InvalidOperationException>(() => SplitT.Fit(lower, peak));
        Assert.Equal("The density is higher beside the peak than at it.", error.Message);

        static Peak Find(Func<Expr, Expr> logDensity, double start) => Peak.Find(Compile(logDensity), [start]);

        static CompiledModel Compile(Func<Expr, Expr> logDensity)
        {
            var model = new Model();
            model.AddLogDensity(logDensity(model.FreeParameter("x")));
            return model.Compile();
        }
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void RepeatedRunsVaryAsMuchAsTheyReport()
    {
        // Case C44 starts from 500 draws and compares 5000. The spread over 100 runs has a relative error near 7%.
        var model = LaunchModel.Build(LinkCurve.Logit, Flights).Compile();
        var proposal = SplitT.Fit(model, Peak.Find(model, [0, 0]));
        var pilots = Repeat(500);
        var larger = Repeat(5000);
        Assert.InRange(pilots / larger / Math.Sqrt(10), 0.6, 1.4);

        double Repeat(int count)
        {
            const int Runs = 100;
            var runs = Enumerable.Range(0, Runs).Select(i => WeightedDraws.Sample(model, proposal, count, 10_000 + i)).ToArray();
            double[] totals = [.. runs.Select(run => Math.Exp(run.LogIntegral) / Link("logit").Number("evidence"))];
            var mean = totals.Average();
            var spread = Math.Sqrt(totals.Sum(total => Math.Pow(total - mean, 2)) / (Runs - 1));
            var reported = Math.Sqrt(runs.Average(run => run.RelativeError * run.RelativeError));
            Assert.InRange(spread / reported, 0.72, 1.28);
            AssertWithin(1, mean, spread / Math.Sqrt(Runs), $"{count} draws");
            return spread;
        }
    }

    [Fact]
    public void ThePilotSetsTheSizeOfTheMainRun()
    {
        // The worked numbers of case C44: 500 draws with an error of 4.4% need 4.84 times as many for 2%, and the later
        // step from 2500 to 10000 draws halves the error.
        Assert.Equal(2420, WeightedDraws.DrawsNeeded(500, 0.044, 0.02));
        Assert.Equal(10_000, WeightedDraws.DrawsNeeded(2500, 0.02, 0.01));
        Assert.Equal(0.014, 0.044 * Math.Sqrt(500.0 / 5000), 0.0005);

        var model = LaunchModel.Build(LinkCurve.Probit, Flights).Compile();
        var proposal = SplitT.Fit(model, Peak.Find(model, [0, 0]));
        var draws = WeightedDraws.ToPrecision(model, proposal, 0.01, seed: 7, pilotDraws: 1000);
        var pilot = WeightedDraws.Sample(model, proposal, 1000, seed: 7);
        Assert.InRange(pilot.RelativeError, 0.01, 0.05);
        Assert.InRange(draws.RelativeError, 0, 0.01);
        Assert.Equal((int)(1.1 * WeightedDraws.DrawsNeeded(1000, pilot.RelativeError, 0.01)), draws.Count);
        AssertWithin(Math.Log(Link("probit").Number("evidence")), draws.LogIntegral, draws.RelativeError, "log evidence");

        var error = Assert.Throws<InvalidOperationException>(() =>
            WeightedDraws.ToPrecision(model, proposal, 0.0001, seed: 7, pilotDraws: 1000));
        Assert.StartsWith("The main run for a relative error of 0.01% takes ", error.Message, StringComparison.Ordinal);
        Assert.EndsWith("and the limit is 200000.", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void EqualWeightsHaveAlmostNoErrorAndMeetAnyTarget()
    {
        // The proposal is the target itself, so rounding is the only difference between the weights.
        var model = new Model();
        model.Parameter("x", new StudentT(6, 0, 1));
        var compiled = model.Compile();
        var peak = Peak.Find(compiled, [0]);
        var proposal = SplitT.Even(peak, 6, 1 / Math.Abs(peak.Axes[0][0]));
        foreach (var seed in Enumerable.Range(1, 20))
        {
            var draws = WeightedDraws.Sample(compiled, proposal, 2000, seed);
            Assert.True(draws.IsStable);
            Assert.InRange(draws.RelativeError, 0, 1e-12);
            Assert.InRange(draws.EffectiveSize, 2000 * (1 - 1e-12), 2000);
            Assert.Equal(0, draws.LogIntegral, 1e-9);
        }

        Assert.Equal(2000, WeightedDraws.ToPrecision(compiled, proposal, 0.005, seed: 1).Count);
        Assert.Equal(0, WeightedDraws.DrawsNeeded(500, 0, 0.01));
        Assert.Throws<ArgumentOutOfRangeException>("pilotError", () => WeightedDraws.DrawsNeeded(500, -1, 0.01));
    }

    [Theory]
    [InlineData(0.1, 1000)]
    [InlineData(1e-6, 200_000)]
    [InlineData(1e-200, 200_000)]
    public void TheMainRunNeverTakesMoreDrawsThanTheLimit(double target, int limit)
    {
        // The pilot of 2000 draws is the least that the main run can take. A tiny target needs more than an int can count.
        var model = LaunchModel.Build(LinkCurve.Logit, Flights).Compile();
        var proposal = SplitT.Fit(model, Peak.Find(model, [0, 0]));
        var error = Assert.Throws<InvalidOperationException>(() =>
            WeightedDraws.ToPrecision(model, proposal, target, seed: 1, maximumDraws: limit));
        Assert.EndsWith($"and the limit is {limit}.", error.Message, StringComparison.Ordinal);
    }

    // Without row −1 means every launch.
    private static void CheckLaunches(string link, int[] omissions)
    {
        var expected = Link(link);
        foreach (var omitted in omissions)
        {
            var model = LaunchModel.Build(Curve(link), Without(omitted)).Compile();
            var draws = WeightedDraws.Sample(model, SplitT.Fit(model, Peak.Find(model, [0, 0])), 10_000, seed: 100 + omitted);
            var evidence = omitted < 0 ? expected.Number("evidence") : expected.Numbers("deletionEvidence")[omitted];
            var slope = omitted < 0 ? expected.Number("slope") : expected.Numbers("deletionSlope")[omitted];
            var label = $"{link} without row {omitted}";
            Assert.True(draws.IsStable, label);
            Assert.InRange(draws.RelativeError, 0, 0.02);
            AssertWithin(Math.Log(evidence), draws.LogIntegral, draws.RelativeError, $"{label}, log evidence", ManyErrors);
            var (mean, error) = draws.Average(line => line[1] / 10);
            AssertWithin(slope, mean, error, $"{label}, slope", ManyErrors);
        }
    }

    private static double Chance(string link, double height) => link switch
    {
        "probit" => NormalDistribution.Standard.CumulativeProbability(height),
        "cloglog" => -Math.Exp(-Math.Exp(height)) + 1,
        _ => 1 / (1 + Math.Exp(-height)),
    };

    // Seven of twenty and three of four launches with trouble, all at the two temperatures of the prior.
    private static (CompiledModel Model, BetaDistribution[] Posterior, double LogEvidence) Conjugate(string link)
    {
        BetaDistribution[] prior = [new(2, 3), new(1.5, 0.8)];
        int[] trials = [20, 4], trouble = [7, 3];
        var design = LaunchModel.Rows([55, 75]);
        var model = new Model();
        var line = model.Coefficients("line", Curve(link).Prior(ProfileProbabilityPrior.Create(design, prior))).Values;
        model.Observe("trouble", new Binomial(Curve(link).Chance(Functions.Dot(design.AsTensorSpan(), line))),
            Response.Binomial(trouble, trials));
        var updates = prior.Select((beta, i) => Update(beta, trouble[i], trials[i])).ToArray();
        return (model.Compile(), [.. updates.Select(item => item.Posterior)], updates.Sum(item => item.LogEvidence));
    }
}
