// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Bayesian.Samples.Launches;
using Axiotypic.Statistics.Distributions;
using Axiotypic.Statistics.Modeling;
using static Axiotypic.Statistics.Bayesian.LaunchReference;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Omissions from a logit model with six coefficients. This is a synthetic stand-in for the trauma data of C42.</summary>
/// <remarks>
/// The original records do not have clearance, so these 300 are invented. All of them are at the six profiles of the prior.
/// Each chance then keeps a beta posterior of its own, and every result here has an exact value.
/// </remarks>
public sealed class ProfileOmissionTests
{
    private static readonly JsonElement s_design = ReferenceFile.Find(ReferenceFile.Load("probability_priors.json")
        .GetProperty("designs"), "six profiles with an interaction");
    private static readonly double[][] s_anchors = [.. s_design.GetProperty("anchors").EnumerateArray().Select(ReferenceFile.Doubles)];
    private static readonly BetaDistribution[] s_prior = [.. s_design.Numbers("alpha").Zip(s_design.Numbers("beta"), (a, b) =>
        new BetaDistribution(a, b))];
    private static readonly int[] s_trials = [.. Profiles.EnumerateArray().Select(item => item.GetProperty("trials").GetInt32())];
    private static readonly int[] s_events = [.. Profiles.EnumerateArray().Select(item => item.GetProperty("successes").GetInt32())];
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void EveryDeletionMatchesTheExactDivergences()
    {
        Assert.Equal((6, 300), (s_trials.Length, s_trials.Sum()));
        var model = Build();
        var draws = WeightedDraws.Sample(model, SplitT.Fit(model, Peak.Find(model, new double[6])), 20_000, seed: 42);
        Assert.True(draws.IsStable);
        var logEvidence = Enumerable.Range(0, 6).Sum(i => Update(s_prior[i], s_events[i], s_trials[i]).LogEvidence);
        AssertWithin(logEvidence, draws.LogIntegral, draws.RelativeError, "log evidence", ManyErrors);
        for (var profile = 0; profile < 6; profile++)
        {
            var expected = Profiles[profile];
            var (mean, error) = draws.Average(beta => Logistic(Height(beta, profile)));
            AssertWithin(expected.Number("mean"), mean, error, $"profile {profile}", ManyErrors);

            // Records at one profile with the same result are identical, so two deletions cover all of them. Without a record
            // that has the chance f, an average over the rest is a ratio of two averages over all with weights 1 / f.
            for (var outcome = 0; outcome < 2; outcome++)
            {
                double LogChance(double[] beta) => Math.Log(Logistic(outcome == 1 ? Height(beta, profile) : -Height(beta, profile)));
                var (inverse, _) = draws.Average(beta => Math.Exp(-LogChance(beta)));
                var (product, _) = draws.Average(beta => LogChance(beta) * Math.Exp(-LogChance(beta)));
                var deletion = expected.GetProperty("deletions")[outcome];
                var label = $"profile {profile}, outcome {outcome}";

                // The averages below have the right standard error, because they contain the first-order effect of each draw.
                (mean, error) = draws.Average(beta => LogChance(beta) + (Math.Exp(-LogChance(beta)) / inverse));
                AssertWithin(deletion.Number("fullToDeleted"), mean - 1 + Math.Log(inverse), error, label, ManyErrors);
                (_, error) = draws.Average(beta => Math.Exp(-LogChance(beta)) / inverse * (1 + LogChance(beta) - (product / inverse)));
                AssertWithin(deletion.Number("deletedToFull"), -Math.Log(inverse) - (product / inverse), error, label, ManyErrors);
            }
        }
    }

    [Fact]
    public void WithoutTheirPriorTheChancesFollowTheRecords()
    {
        // Leave out each profile of the prior in turn, and then all six. A chance without a prior has the observed share as
        // its mean, and the others do not change.
        for (var omitted = 0; omitted <= 6; omitted++)
        {
            var model = BuildPartial(omitted);
            var draws = WeightedDraws.Sample(model, SplitT.Fit(model, Peak.Find(model, new double[6])), 10_000, seed: 50 + omitted);
            Assert.True(draws.IsStable);
            for (var profile = 0; profile < 6; profile++)
            {
                var (mean, error) = draws.Average(heights => Logistic(heights[profile]));
                var isFree = omitted == 6 || omitted == profile;
                AssertWithin(Profiles[profile].Number(isFree ? "withoutPrior" : "mean"), mean, error,
                    $"without {omitted}, profile {profile}", ManyErrors);
            }

            Assert.Throws<InvalidOperationException>(() => model.EstimateEvidence(1000, 1, "identity", cancellationToken: TestContext.Current.CancellationToken));
        }
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void ARefitWithoutOneOfThe300RecordsMatchesTheExactAnswer()
    {
        // Leave out the record with the largest effect: one of only five events among 40 records.
        var (profile, record) = (4, s_trials[..4].Sum());
        var options = new NutsOptions(4200) { Chains = 4, Warmup = 1000, Draws = 1500, TargetAcceptance = 0.9 };
        var (profiles, events) = Records();
        var (model, beta) = Declare();
        model.Observe("event", new Binomial(Chance(profiles, beta)), Response.Binomial(events, 1));
        var fit = model.Sample(options, cancellationToken: Token);
        Assert.True(fit.CheckSampling(null, Token).Passed);
        var score = model.LogLikelihood(fit, "event", Token).Loo(Token);
        Assert.Equal(300, score.Pointwise.Count);

        // Each record has its own row in the design. The library cannot tell which rows of an expression to drop, so its
        // automatic deletion refuses, and the caller rebuilds the model.
        Assert.Throws<InvalidOperationException>(() => model.LeaveOut(score, record));
        var split = score.LeaveOut(record);
        Assert.Equal([(profile, 1)], split.HeldOut(profiles).Zip(split.HeldOut(events)));
        (var smaller, beta) = Declare();
        var refit = split.Prepare(smaller, new Binomial(Chance(split.Training(profiles), beta)),
            new Binomial(Chance(split.HeldOut(profiles), beta)));
        var rest = refit.Training.Sample(options with { Seed = 4300 }, cancellationToken: Token);
        Assert.True(rest.CheckSampling(null, Token).Passed);
        var expected = Profiles[profile].GetProperty("deletions")[1];
        var chance = rest["chance"].Summary(profile, 0.9, Token);
        AssertWithin(expected.Number("mean"), chance.Mean, chance.MonteCarloStandardError, "mean without the record");
        Assert.Equal(Math.Log(chance.Mean), refit.LogPredictiveDensity(rest, Token), 1e-10);

        var before = fit["logChance"].Summary(profile, 0.9, Token);
        var after = rest["logChance"].Summary(profile, 0.9, Token);
        var relative = chance.MonteCarloStandardError / chance.Mean;
        AssertWithin(expected.Number("fullToDeleted"), before.Mean - Math.Log(chance.Mean),
            double.Hypot(before.MonteCarloStandardError, relative), "all to rest");
        AssertWithin(expected.Number("deletedToFull"), Math.Log(chance.Mean) - after.Mean,
            after.MonteCarloStandardError + relative, "rest to all");
    }

    private static double Logistic(double height) => 1 / (1 + Math.Exp(-height));

    private static double Height(double[] beta, int profile) => beta.Zip(s_anchors[profile], (b, x) => b * x).Sum();

    // The columns are an intercept, three measurements, an injury type and the product of age and type. The
    // prior is on the chances, so the units of the columns do not matter.
    private static DesignMatrix Rows(IReadOnlyList<int> profiles)
    {
        var builder = new DesignMatrixBuilder().Intercept();
        foreach (var column in Enumerable.Range(1, 5))
        {
            builder = builder.Continuous<double>($"x{column}", [.. profiles.Select(profile => s_anchors[profile][column])]);
        }

        return builder.Build();
    }

    private static Expr Coefficients(Model model) =>
        model.Coefficients("beta", InducedPrior.Logit(ProfileProbabilityPrior.Create(Rows([0, 1, 2, 3, 4, 5]), s_prior))).Values;

    private static Expr Chance(IReadOnlyList<int> profiles, Expr beta) =>
        Functions.Logistic(Functions.Dot(Rows(profiles).AsTensorSpan(), beta));

    // One row for each of the 300 records, with the events of each profile first.
    private static (int[] Profiles, int[] Events) Records()
    {
        int[] profiles = [.. s_trials.SelectMany((count, profile) => Enumerable.Repeat(profile, count))];
        int[] events = [.. s_trials.SelectMany((count, profile) => Enumerable.Range(0, count).Select(i => i < s_events[profile] ? 1 : 0))];
        return (profiles, events);
    }

    private static (Model Model, Expr Beta) Declare()
    {
        var model = new Model();
        var beta = Coefficients(model);
        var chance = model.Deterministic("chance", Chance([0, 1, 2, 3, 4, 5], beta));
        model.Deterministic("logChance", Functions.Log(chance));
        return (model, beta);
    }

    private static CompiledModel Build()
    {
        var model = new Model();
        var beta = Coefficients(model);
        model.Observe("events", new Binomial(Chance([0, 1, 2, 3, 4, 5], beta)), Response.Binomial(s_events, s_trials));
        return model.Compile();
    }

    // Declare the height of the line at each profile. One of them, or all if the number is 6, has no prior.
    private static CompiledModel BuildPartial(int omitted)
    {
        var constant = new DesignMatrixBuilder().Continuous<double>("constant", [1]).Build();
        var model = new Model();
        var heights = Functions.Concat([.. Enumerable.Range(0, 6).Select(i => omitted == 6 || omitted == i
            ? model.FreeParameter($"height{i}")
            : model.Coefficients($"height{i}", InducedPrior.Logit(ProfileProbabilityPrior.Create(constant, s_prior[i]))).Values[0])]);
        model.Observe("events", new Binomial(Functions.Logistic(heights)), Response.Binomial(s_events, s_trials));
        return model.Compile();
    }
}
