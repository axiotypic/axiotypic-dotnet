// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Bayesian.Samples.Launches;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.LaunchReference;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Evidence for three links with the same priors for two chances. This is case C43.</summary>
public sealed class LinkEvidenceTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public static TheoryData<string> LinkNames => Links;

    [Theory]
    [InlineData(-1, 1.09, 1.41)]
    [InlineData(17, 1.17, 1.14)]
    public void TheRatiosMatchTheBookAndTheIntegrals(int omitted, double probitRatio, double cloglogRatio)
    {
        // Without row −1 means every launch. The ratios with every launch are printed to two decimals in the book.
        var evidence = LinkCurve.All.Select((link, i) => Estimate(link, Without(omitted), 25_000, 73 + (ulong)i)).ToArray();
        Assert.All(evidence, item => Assert.True(item.Passed));
        double[] expected = [.. LinkCurve.All.Select(link => Reference(link.Name, omitted))];
        Assert.Equal(probitRatio, expected[1] / expected[0], 0.005);
        Assert.Equal(cloglogRatio, expected[2] / expected[0], 0.005);
        foreach (var (over, under) in new[] { (1, 0), (2, 0), (2, 1) })
        {
            var error = double.Hypot(evidence[over].LogEvidenceStandardError, evidence[under].LogEvidenceStandardError);
            Assert.InRange(error, 0, 0.03);
            AssertWithin(Math.Log(expected[over] / expected[under]), evidence[over].LogEvidence - evidence[under].LogEvidence,
                error, $"link {over} against link {under}");

            // The other order gives the rest of the probability. Prior odds multiply the ratio.
            var ratio = Math.Exp(evidence[over].LogEvidence - evidence[under].LogEvidence);
            var even = evidence[over].ProbabilityAgainst(evidence[under], 0.5)!.Value;
            Assert.Equal(ratio, even / (1 - even), 1e-10);
            Assert.Equal(1 - even, evidence[under].ProbabilityAgainst(evidence[over], 0.5)!.Value, 1e-12);
            var unequal = evidence[over].ProbabilityAgainst(evidence[under], 0.2)!.Value;
            Assert.Equal(ratio / 4, unequal / (1 - unequal), 1e-10);
        }
    }

    [Theory]
    [MemberData(nameof(LinkNames))]
    [Trait("Tier", "Slow")]
    public void EveryDeletionMatchesTheIntegral(string link)
    {
        for (var omitted = 0; omitted < Flights.Length; omitted++)
        {
            var evidence = Estimate(Curve(link), Without(omitted), 10_000, 7300 + (ulong)omitted);
            Assert.True(evidence.Passed);
            AssertWithin(Math.Log(Reference(link, omitted)), evidence.LogEvidence, evidence.LogEvidenceStandardError,
                $"{link} without row {omitted}", ManyErrors);
        }
    }

    [Fact]
    public void TheEvidenceDoesNotDependOnTheUnitsOfTheSlope()
    {
        // The prior is on the chances, so a slope per degree or per ten degrees describes the same lines.
        var model = new Model();
        var degrees = new DesignMatrixBuilder().Intercept()
            .Continuous<double>("degrees", [.. Flights.Select(flight => flight.Temperature - 60.0)]).Build();
        var anchors = new DesignMatrixBuilder().Intercept().Continuous<double>("degrees", [-5, 15]).Build();
        var line = model.Coefficients("line", InducedPrior.Cloglog(ProfileProbabilityPrior.Create(anchors, [.. LaunchModel.Chances.Probabilities])));
        model.Observe("trouble", new Binomial(Functions.InverseCloglog(Functions.Dot(degrees.AsTensorSpan(), line.Values))),
            LaunchModel.Trouble(Flights));
        model.IdentifyObservations(LaunchModel.Target(Flights));
        var evidence = model.Compile().EstimateEvidence(25_000, 5, "identity", cancellationToken: Token);
        AssertWithin(Math.Log(Reference("cloglog", -1)), evidence.LogEvidence, evidence.LogEvidenceStandardError, "slope per degree");
    }

    [Fact]
    public void TooFewUsefulDrawsGiveNoProbability()
    {
        // Many lines from the prior fit the launches badly, so 300 draws are worth about 65 equal ones. The minimum is 100.
        var small = Estimate(LinkCurve.Logit, Flights, 300, 1);
        var large = Estimate(LinkCurve.Probit, Flights, 20_000, 2);
        Assert.False(small.Passed);
        Assert.True(small.LogEvidenceStandardError > 5 * large.LogEvidenceStandardError);
        Assert.True(small.Batches[0].Weights.EffectiveSampleSize < 100);
        Assert.Null(small.ProbabilityAgainst(large, 0.5));
        Assert.Null(large.ProbabilityAgainst(small, 0.5));
    }

    [Fact]
    public void DifferentLaunchesOrEventsCannotBeCompared()
    {
        var all = Estimate(LinkCurve.Logit, Flights, 5000, 1);
        var without = Estimate(LinkCurve.Probit, Without(17), 5000, 2);
        Assert.Throws<ArgumentException>(() => all.ProbabilityAgainst(without, 0.5));

        // The same 23 launches with another definition of trouble. Erosion alone is a different event.
        var other = Estimate(LinkCurve.Probit, Flights, 5000, 3, new ObservationTarget("trouble",
            [.. Flights.Select(flight => flight.Launch)], "erosion alone in at least one O-ring, yes or no", "separate launches"));
        Assert.Throws<ArgumentException>(() => all.ProbabilityAgainst(other, 0.5));

        // Two different launches with the same temperature and result have the same evidence, but they are not the same data.
        var second = Estimate(LinkCurve.Logit, Without(12), 5000, 1);
        var third = Estimate(LinkCurve.Logit, Without(13), 5000, 1);
        Assert.Equal(second.LogEvidence, third.LogEvidence);
        Assert.Throws<ArgumentException>(() => second.ProbabilityAgainst(third, 0.5));
    }

    [Fact]
    public void APriorWithoutATotalOrWithoutItsConstantIsRefused()
    {
        foreach (var (keep55, keep75) in new[] { (false, false), (true, false), (false, true) })
        {
            var partial = LaunchModel.BuildPartial(LinkCurve.Logit, Flights, keep55, keep75).Compile();
            Refuse(partial);
        }

        // This is the stated prior without the constants 1 / B(a, b), so its integral is not the evidence.
        var model = new Model();
        var (low, high) = (model.FreeParameter("low"), model.FreeParameter("high"));
        model.AddLogDensity(Functions.LogLogistic(low) + (0.577 * Functions.LogLogistic(-low))
            + (0.577 * Functions.LogLogistic(high)) + Functions.LogLogistic(-high));
        double[] shares = [.. Flights.Select(flight => (flight.Temperature - 55) / 20.0)];
        model.Observe("trouble", new Binomial(Functions.Logistic(low + ((high - low) * shares))), LaunchModel.Trouble(Flights));
        model.IdentifyObservations(LaunchModel.Target(Flights));
        var compiled = model.Compile();
        Refuse(compiled);

        // Weighted draws cannot see the missing constants. Each is 1 / B(a, b), which is 0.577 here. Without them the total is
        // too large by a factor of 1 / 0.577².
        var draws = WeightedDraws.Sample(compiled, SplitT.Fit(compiled, Peak.Find(compiled, [0, 0])), 10_000, seed: 6);
        AssertWithin(Math.Log(Reference("logit", -1) / (0.577 * 0.577)), draws.LogIntegral, draws.RelativeError, "without constants");

        // Both parts of the prior together are the whole prior, and give the same evidence as one declaration.
        var whole = LaunchModel.BuildPartial(LinkCurve.Logit, Flights, keep55: true, keep75: true).Compile()
            .EstimateEvidence(50_000, 9, "identity", cancellationToken: Token);
        AssertWithin(Math.Log(Reference("logit", -1)), whole.LogEvidence, whole.LogEvidenceStandardError, "both parts");

        static void Refuse(CompiledModel model)
        {
            var error = Assert.Throws<InvalidOperationException>(() => model.EstimateEvidence(1000, 1, "identity"));
            Assert.Equal("Evidence requires proper built-in priors and no custom log factors.", error.Message);
        }
    }

    [Fact]
    public void PredictiveScoresAnswerAnotherQuestion()
    {
        // The evidence predicts all launches from the prior. Loo and Waic predict each launch from the other 22. Both prefer
        // the same link here. Loo makes its lead look larger, so its difference must not stand in for a ratio of evidence.
        Assert.Equal(0.346, Math.Log(Reference("cloglog", -1) / Reference("logit", -1)), 0.0005);
        Assert.Equal(0.519, FromTheOthers("cloglog") - FromTheOthers("logit"), 0.0005);

        var scores = new Dictionary<string, PredictiveScore>();
        foreach (var (link, i) in LinkCurve.All.Select((link, i) => (link, i)))
        {
            var model = LaunchModel.Build(link, Flights).Compile();
            var fit = model.Sample(new NutsOptions(730 + (ulong)i) { Chains = 4, Warmup = 750, Draws = 1500, TargetAcceptance = 0.95 },
                cancellationToken: Token);
            var terms = model.LogLikelihood(fit, "trouble", Token);
            scores[link.Name] = terms.Loo(Token);
            Assert.Equal(FromTheOthers(link.Name), scores[link.Name].Elpd, 0.15);
            Assert.Equal(FromTheOthers(link.Name), terms.Waic(Token).Elpd, 0.3);
        }

        Assert.Equal("cloglog", ModelRanking.Create(scores).Models[0].Name);

        static double FromTheOthers(string link) =>
            Enumerable.Range(0, Flights.Length).Sum(row => Math.Log(Reference(link, -1) / Reference(link, row)));
    }

    private static double Reference(string link, int omitted) => omitted < 0 ? Link(link).Number("evidence")
        : Link(link).Numbers("deletionEvidence")[omitted];

    private static ModelEvidence Estimate(LinkCurve link, Flight[] flights, int draws, ulong seed, ObservationTarget? target = null)
    {
        if (target is null)
        {
            return LaunchModel.Build(link, flights).Compile().EstimateEvidence(draws, seed, "identity", cancellationToken: Token);
        }

        var model = new Model();
        var line = model.Coefficients("line", link.Prior(LaunchModel.Chances)).Values;
        var design = LaunchModel.Rows([.. flights.Select(flight => flight.Temperature)]);
        model.Observe("trouble", new Binomial(link.Chance(Functions.Dot(design.AsTensorSpan(), line))), LaunchModel.Trouble(flights));
        model.IdentifyObservations(target);
        return model.Compile().EstimateEvidence(draws, seed, "identity", cancellationToken: Token);
    }
}
