// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Statistics.Bayesian.Samples.Launches;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.LaunchReference;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>What one launch or one part of the prior adds. These are the sensitivity checks of cases C41 and C44.</summary>
public sealed class OmissionTests
{
    // The omission with the largest effect, which is case 18 of the book.
    private const int Warmest = 17;
    private static readonly NutsOptions s_options = new(1072) { Chains = 4, Warmup = 750, Draws = 1500, TargetAcceptance = 0.95 };
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string> LinkNames => Links;

    public static TheoryData<string, string> Parts => new MatrixTheoryData<string, string>(
        ["logit", "probit", "cloglog"], ["stated", "without 55", "without 75", "flat"]);

    [Theory]
    [MemberData(nameof(LinkNames))]
    [Trait("Tier", "Slow")]
    public void RefitsGiveBothDivergencesWithTheirErrors(string link)
    {
        // Refit every launch for one link, and the warmest and the two identical ones for the others.
        var expected = Link(link);
        var model = LaunchModel.Build(Curve(link), Flights).Compile();
        var full = model.Sample(s_options, cancellationToken: Token);
        var score = model.LogLikelihood(full, "trouble", Token).Loo(Token);
        int[] omissions = link == "logit" ? [.. Enumerable.Range(0, Flights.Length)] : [12, 13, Warmest];
        var found = new Dictionary<int, Omission>();
        foreach (var omitted in omissions)
        {
            var refit = LaunchModel.Rebuild(Curve(link), Flights, score.LeaveOut(omitted));
            var rest = refit.Training.Sample(s_options with { Seed = 2000 + (ulong)omitted }, cancellationToken: Token);
            var label = $"{link} without row {omitted}";
            Assert.True(rest.CheckSampling(null, Token).Passed, label);
            var slope = rest["slope"].Summary(0, 0.9, Token);
            var moved = found[omitted] = Omission.FromFits(full, refit, rest, Flights[omitted].Trouble);
            var errors = moved.StandardErrors!;
            Assert.InRange(errors.AllToRest, 0, 0.02);
            Assert.InRange(errors.RestToAll, 0, 0.04);
            Check("deletionSlope", slope.Mean, slope.MonteCarloStandardError);
            Check("deletionFullToDeleted", moved.AllToRest, errors.AllToRest);
            Check("deletionDeletedToFull", moved.RestToAll, errors.RestToAll);
            Check("deletionPredictedFullToDeleted", moved.PredictedAllToRest, errors.PredictedAllToRest);
            Check("deletionPredictedDeletedToFull", moved.PredictedRestToAll, errors.PredictedRestToAll);

            void Check(string name, double value, double error) =>
                AssertWithin(expected.Numbers(name)[omitted], value, error, $"{label}, {name}", ManyErrors);
        }

        // The two identical launches have different keys and random numbers, so they agree only within their errors.
        var (first, second) = (found[12], found[13]);
        Assert.NotEqual(first.AllToRest, second.AllToRest);
        AssertWithin(first.AllToRest, second.AllToRest,
            double.Hypot(first.StandardErrors!.AllToRest, second.StandardErrors!.AllToRest), "identical launches");
        Assert.Equal(Warmest, found.MaxBy(item => item.Value.AllToRest).Key);
    }

    [Fact]
    public void IdenticalLaunchesHaveTheSameInfluence()
    {
        var grid = FlightIntegral.Create(LinkCurve.Probit, Flights);
        Assert.Equal((Flights[12].Temperature, Flights[12].Trouble), (Flights[13].Temperature, Flights[13].Trouble));
        Assert.Equal(Omission.FromIntegrals(grid.All, grid.Without(12), 12), Omission.FromIntegrals(grid.All, grid.Without(13), 13));
        Assert.NotEqual(Omission.FromIntegrals(grid.All, grid.Without(12), 12), Omission.FromIntegrals(grid.All, grid.Without(11), 11));
    }

    [Fact]
    public void ADivergenceIsZeroOnlyWithoutAChangeAndDependsOnTheOrder()
    {
        double[] first = [0.2, 0.9], second = [0.4, 0.9];
        Assert.Equal(0, Omission.Predicted(first, first));
        Assert.Equal((0.2 * Math.Log(0.5)) + (0.8 * Math.Log(0.8 / 0.6)), Omission.Predicted(first, second), 1e-15);
        Assert.Equal((0.4 * Math.Log(2)) + (0.6 * Math.Log(0.6 / 0.8)), Omission.Predicted(second, first), 1e-15);
    }

    [Theory]
    [MemberData(nameof(LinkNames))]
    public void StableWeightsAgreeWithTheIntegrals(string link)
    {
        // Loo estimates the chance of each launch from the others by weighting the draws of one fit.
        var expected = Link(link);
        var model = LaunchModel.Build(Curve(link), Flights).Compile();
        var fit = model.Sample(s_options, cancellationToken: Token);
        Assert.True(fit.CheckSampling(null, Token).Passed);
        var score = model.LogLikelihood(fit, "trouble", Token).Loo(Token);
        foreach (var row in score.Pointwise.Where(row => !row.HasWarning))
        {
            // The estimate is one over the average of 1 / f, so its relative error is that of the average.
            double[] inverse = [.. fit["logChance"].Draws(row.Unit).ToArray().Select(value => Math.Exp(-value))];
            var mean = inverse.Average();
            var spread = Math.Sqrt(inverse.Average(value => Math.Pow((value / mean) - 1, 2)));
            var error = spread / Math.Sqrt(fit["logChance"].Summary(row.Unit, 0.9, Token).EffectiveSampleSize);
            var chance = Math.Log(expected.Number("evidence") / expected.Numbers("deletionEvidence")[row.Unit]);
            AssertWithin(chance, row.Elpd, error, $"{link}, row {row.Unit}", ManyErrors);
        }
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void AFlaggedLaunchTakesItsScoreFromACheckedRefit()
    {
        // The weights of the warmest launch are unstable in some short fits. Look for one, because the draws can differ
        // between processors.
        var model = LaunchModel.Build(LinkCurve.Probit, Flights).Compile();
        var score = Enumerable.Range(1, 40).Select(seed =>
        {
            var fit = model.Sample(s_options with { Seed = (ulong)seed * 100, Draws = 100 }, cancellationToken: Token);
            return model.LogLikelihood(fit, "trouble", Token).Loo(Token);
        }).First(result => result.Pointwise[Warmest].HasWarning);

        var report = score.RefitFlagged(s_options with { Seed = 9000 }, split => LaunchModel.Rebuild(LinkCurve.Probit, Flights, split),
            cancellationToken: Token);
        Assert.True(report.IsComplete);
        Assert.Equal(score.Pointwise.Where(row => row.HasWarning).Select(row => row.Unit), report.Attempts.Select(row => row.Original.Unit));
        var attempt = report.Attempts.Single(row => row.Original.Unit == Warmest);
        Assert.True(attempt.Check!.Passed);
        Assert.True(report.Score.Pointwise[Warmest].IsExactRefit);
        Assert.Equal(attempt.Elpd, report.Score.Pointwise[Warmest].Elpd);

        // Bayes' rule gives the spread of the chance f of trouble over the rest: the mean of f² is its mean over the rest
        // times its mean over all. The sampling check requires 100 independent draws' worth from each of the four chains.
        var grid = FlightIntegral.Create(LinkCurve.Probit, Flights);
        var (all, rest) = (grid.All.Chances[Warmest], grid.Without(Warmest).Chances[Warmest]);
        AssertWithin(Math.Log(rest), attempt.Elpd!.Value, Math.Sqrt(((all / rest) - 1) / 400), "warmest launch");

        // Every other launch keeps its first score. A refit that fails leaves the warning in place.
        Assert.Equal(score.Pointwise[0], report.Score.Pointwise[0]);
        var failed = score.RefitFlagged(s_options, _ => throw new InvalidOperationException("The records are not available."),
            cancellationToken: Token);
        Assert.False(failed.IsComplete);
        Assert.All(failed.Attempts, row => Assert.Equal(RefitStatus.Failed, row.Status));
        Assert.Contains("not available", failed.Attempts[0].Failure!.Message, StringComparison.Ordinal);
        Assert.True(failed.Score.Pointwise[Warmest].HasWarning);
        Assert.Equal(score.Pointwise[Warmest].Elpd, failed.Score.Pointwise[Warmest].Elpd);
    }

    [Fact]
    public void OneFailedDeletionLeavesTheOthers()
    {
        // Influence accepts any launch by name, with or without a warning.
        var model = LaunchModel.Build(LinkCurve.Logit, Flights).Compile();
        var fit = model.Sample(s_options, cancellationToken: Token);
        var target = LaunchModel.Target(Flights);
        var report = model.LogLikelihood(fit, "trouble", Token).Loo(Token).Influence(fit, new InfluenceTarget(target, "slope", "log odds per °F"),
            ["14", "21"], s_options with { Seed = 4000 },
            split => split.HeldOutRows[0] == Warmest ? throw new InvalidOperationException("No records for this launch.")
                : LaunchModel.Rebuild(LinkCurve.Logit, Flights, split), cancellationToken: Token);
        Assert.False(report.IsComplete);
        var row = report.Rows.Single(item => item.RowKey == "14");
        AssertWithin(Link("logit").Numbers("deletionSlope")[Array.FindIndex(Flights, flight => flight.Launch == "14")],
            row.Omitted!.Mean, row.Omitted.MonteCarloStandardError, "launch 14");
        row = report.Rows.Single(item => item.RowKey == "21");
        Assert.Equal(RefitStatus.Failed, row.Attempt.Status);
        Assert.Contains("No records", row.Attempt.Failure!.Message, StringComparison.Ordinal);
        Assert.Null(row.Change);

        // The table of the program shows both launches. The failed one has no change and no error.
        using var text = new StringWriter();
        using (var page = new ConsoleContentWriter(text))
        {
            page.WriteTable(report.Rows, new("Launch", item => item.RowKey), new("Refit", item => item.Attempt.Status),
                new("Change", item => item.Change) { Format = "F3" },
                new("Its error", item => Omission.ErrorOfChange(report, item)) { Format = "F3" });
        }

        string[] lines = [.. text.ToString().Split('\n').Select(line => string.Join(' ', line.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Trim())];
        row = report.Rows.Single(item => item.RowKey == "14");
        Assert.Contains(string.Create(CultureInfo.InvariantCulture, $"14 Succeeded {row.Change:F3} {Omission.ErrorOfChange(report, row):F3}"), lines);
        Assert.Contains("21 Failed", lines);
    }

    [Fact]
    public void ARebuiltCenterGivesTheSamePosterior()
    {
        // Center the temperatures at the mean of the launches that remain. Encode the prior and the omitted launch with that
        // same center. The coefficients change, but the slope and the chances must not.
        var model = LaunchModel.Build(LinkCurve.Logit, Flights).Compile();
        var fit = model.Sample(s_options with { Draws = 200 }, cancellationToken: Token);
        var split = model.LogLikelihood(fit, "trouble", Token).Loo(Token).LeaveOut(Warmest);
        int[] temperatures = [.. Flights.Select(flight => flight.Temperature)];
        var training = new DesignMatrixBuilder().Intercept()
            .Continuous<double>("temperature", [.. split.Training(temperatures).Select(value => (double)value)], Center.Mean).Build();
        var schema = training.Schema;
        var center = Assert.IsType<ContinuousInput<double>>(schema.Inputs.Single()).Center;
        Assert.Equal(Without(Warmest).Average(flight => flight.Temperature), center, 1e-12);
        Assert.NotEqual(temperatures.Average(), center, 0.1);

        var rebuilt = new Model();
        var prior = ProfileProbabilityPrior.Create(Encode([55, 75]), [.. LaunchModel.Chances.Probabilities]);
        var line = rebuilt.Coefficients("line", InducedPrior.Logit(prior)).Values;
        var refit = split.Prepare(rebuilt, new Binomial(Chance(training)), new Binomial(Chance(Encode(split.HeldOut(temperatures)))));
        var draws = WeightedDraws.Sample(refit.Training, SplitT.Fit(refit.Training, Peak.Find(refit.Training, [0, 0])), 20_000, seed: 8);
        var expected = Link("logit");
        var (slope, error) = draws.Average(line => line[1]);
        AssertWithin(expected.Numbers("deletionSlope")[Warmest], slope, error, "slope");
        AssertWithin(Math.Log(expected.Numbers("deletionEvidence")[Warmest]), draws.LogIntegral, draws.RelativeError, "log evidence");
        (var chance, error) = draws.Average(line => 1 / (1 + Math.Exp(-line[0] - (line[1] * (75 - center)))));
        AssertWithin(expected.Number("evidence") / expected.Numbers("deletionEvidence")[Warmest], chance, error, "chance of the omitted launch");

        DesignMatrix Encode(int[] rows)
        {
            ReadOnlyDataFrame frame = [ReadOnlySeries.Create([.. rows.Select(row => (double)row)], name: "temperature")];
            return schema.Transform(frame);
        }

        Expr Chance(DesignMatrix rows) => Functions.Logistic(Functions.Dot(rows.AsTensorSpan(), line));
    }

    [Theory]
    [MemberData(nameof(Parts))]
    public void LeavingOutAPartOfThePriorMatchesTheIntegral(string link, string prior)
    {
        var expected = Prior(link, prior);
        var model = LaunchModel.BuildPartial(Curve(link), Flights, keep55: prior is "stated" or "without 75",
            keep75: prior is "stated" or "without 55").Compile();
        var draws = WeightedDraws.Sample(model, SplitT.Fit(model, Peak.Find(model, [0, 0])), 10_000, seed: 31);
        Assert.True(draws.IsStable);
        AssertWithin(Math.Log(expected.Number("integral")), draws.LogIntegral, draws.RelativeError, "log integral");
        var (slope, error) = draws.Average(heights => (heights[1] - heights[0]) / 20);
        AssertWithin(expected.Number("slope"), slope, error, "slope");

        // Predict every launch with the whole prior and with a part of it.
        double Chance(double height) => link switch
        {
            "probit" => NormalDistribution.Standard.CumulativeProbability(height),
            "cloglog" => 1 - Math.Exp(-Math.Exp(height)),
            _ => 1 / (1 + Math.Exp(-height)),
        };
        var stated = FlightIntegral.Create(Curve(link), Flights).All.Chances;
        var part = Flights.Select(flight =>
        {
            var share = (flight.Temperature - 55) / 20.0;
            return draws.Average(heights => Chance(heights[0] + (share * (heights[1] - heights[0]))));
        }).ToArray();
        var margin = part.Zip(stated, (value, p) => (Math.Abs(value.Mean - p) * value.StandardError)
            + (value.StandardError * value.StandardError / 2)).Zip(part, (top, value) => top / (value.Mean * (1 - value.Mean))).Sum();
        AssertWithin(expected.Number("predictedStatedToThis"), Omission.Predicted(stated, [.. part.Select(value => value.Mean)]),
            margin, "predictions");
    }

    [Fact]
    public void AWrongPriorOrAMissingJacobianFailsTheComparison()
    {
        // A comparison that cannot fail shows nothing. Both mistakes below must miss the reference by far.
        var stated = Prior("logit", "stated");
        var uniform = new Model();
        var line = uniform.Coefficients("line", InducedPrior.Logit(ProfileProbabilityPrior.Create(LaunchModel.Rows([55, 75]),
            new BetaDistribution(1, 1), new BetaDistribution(1, 1)))).Values;
        Observe(uniform, line[0], line[1] / 10);
        var (slope, error) = Slope(uniform.Compile(), values => values[1] / 10);
        AssertWithin(Prior("logit", "uniform").Number("slope"), slope, error, "uniform prior");
        Assert.True(Math.Abs(slope - stated.Number("slope")) > 10 * error);

        // The beta density times dp/dx has the powers a and b. Without dp/dx they are a − 1 and b − 1.
        var missing = new Model();
        var (low, high) = (missing.FreeParameter("low"), missing.FreeParameter("high"));
        missing.AddLogDensity(-0.423 * (Functions.LogLogistic(-low) + Functions.LogLogistic(high)));
        Observe(missing, (low + high) / 2, (high - low) / 20);
        (slope, error) = Slope(missing.Compile(), values => (values[1] - values[0]) / 20);
        Assert.True(Math.Abs(slope - stated.Number("slope")) > 10 * error);

        static void Observe(Model model, Expr height, Expr slope)
        {
            double[] steps = [.. Flights.Select(flight => flight.Temperature - 65.0)];
            model.Observe("trouble", new Binomial(Functions.Logistic(height + (slope * steps))), LaunchModel.Trouble(Flights));
        }

        static (double, double) Slope(CompiledModel model, Func<double[], double> quantity) =>
            WeightedDraws.Sample(model, SplitT.Fit(model, Peak.Find(model, [0, 0])), 10_000, seed: 41).Average(quantity);
    }

    [Theory]
    [MemberData(nameof(LinkNames))]
    [Trait("Tier", "Slow")]
    public void ThePriorChecksMatchTheIntegrals(string link)
    {
        // Draw 4000 sets of launches from the prior. Count those that are no likelier than the real one, and their events.
        const int Count = 4000;
        var expected = Link(link);
        var grid = FlightIntegral.Create(Curve(link), Flights);
        var model = LaunchModel.Build(Curve(link), Flights).Compile();
        var check = model.CheckPredictions(model.SamplePrior(Count, 1072, Token), "trouble", 1073, cancellationToken: Token);
        AssertShare(expected.Number("unlikelyData"), check.Statistic(grid.LogEvidence, Token).AtMostObserved);
        var events = check.Statistic(trouble => trouble.ToArray().Sum(), Token);
        Assert.Equal(7, events.Observed);
        var counts = expected.Numbers("priorEvents");
        AssertShare(counts[..8].Sum(), events.AtMostObserved);
        AssertShare(counts[7..].Sum(), events.AtLeastObserved);

        // Both tails count the sets with exactly seven events. The two shares then add up to more than one.
        AssertShare(counts[7], events.AtMostObserved + events.AtLeastObserved - 1);
        Assert.True(events.AtMostObserved + events.AtLeastObserved > 1.05);

        void AssertShare(double chance, double share) =>
            AssertWithin(chance, share, Math.Sqrt(chance * (1 - chance) / Count), link);
    }

    [Theory]
    [MemberData(nameof(LinkNames))]
    public void PosteriorPredictionsMatchTheIntegralsForSeparateReplications(string link)
    {
        var counts = Link(link).Numbers("posteriorEvents");
        var model = LaunchModel.Build(Curve(link), Flights).Compile();
        var fit = model.Sample(s_options, cancellationToken: Token);
        var size = Math.Min(4 * s_options.Draws, fit["chance"].Summaries(0.9, Token).Min(row => row.EffectiveSampleSize));
        var shares = new List<double>();
        foreach (var seed in new ulong[] { 11, 12 })
        {
            var events = model.CheckPredictions(fit, "trouble", seed, cancellationToken: Token).Statistic(trouble => trouble.ToArray().Sum(), Token);
            foreach (var (chance, share) in new[] { (counts[7..].Sum(), events.AtLeastObserved), (counts[..8].Sum(), events.AtMostObserved) })
            {
                AssertWithin(chance, share, Math.Sqrt(chance * (1 - chance) / size), $"{link}, seed {seed}");
                shares.Add(share);
            }
        }

        Assert.NotEqual(shares[0], shares[2]);
    }
}
