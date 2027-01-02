// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian.Sampling;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Modeling.Plans;
using static Axiotypic.Statistics.Modeling.ReplicationStudy;

namespace Axiotypic.Statistics.Bayesian;

public sealed class BayesianLogitTests
{
    private static readonly CoefficientPrior s_prior = CoefficientPrior.IndependentNormal(0, 1);

    [Fact]
    public void ThePlanHasEverySettingThatChangesTheDraws()
    {
        var method = BayesianLogit.Plan(Nuts, s_prior, new NutsRecipe { Chains = 4, Warmup = 1000, Draws = 2000 }, 0.95, Effect);
        Assert.Equal((Nuts, "nuts-logit", 1, true), (method.Id, method.Kind, method.Version, method.IsRandomized));
        Assert.Equal([Effect], method.EstimandIds);

        // A default is in the plan too, so that a later library with another default draws the same numbers.
        Assert.Equal("adaptMass = true and chains = 4 and draws = 2000 and level = 0.95 and maxDepth = 10 and maxDepthHitsPerChain = 0 and " +
            "maxDivergencesPerChain = 0 and maxEnergyIncrease = 1000 and maxRHat = 1.01 and minEbfmi = 0.3 and minEssPerChain = 100 and " +
            "priorMean = 0 and priorStandardDeviation = 1 and start = 'uniform-minus2-plus2-v1' and targetAcceptance = 0.9 and warmup = 1000",
            method.Settings.ToString());
        var streams = method.FindStreams(7)!;
        Assert.Equal((7ul, RandomStreamOperation.BayesianFit, 4), (streams.Seed, streams.Operation, streams.Count));
    }

    [Fact]
    public void ANewRecipeHasTheDefaultsOfTheSampler()
    {
        var options = new NutsOptions(3);
        Assert.Equal(options, new NutsRecipe().ToOptions(3, -1));
    }

    [Fact]
    public void APlanRefusesSettingsThatCannotRun()
    {
        Assert.Throws<ArgumentNullException>("prior", () => Make(null!, new(), 0.95));
        Assert.Throws<ArgumentNullException>("recipe", () => Make(s_prior, null!, 0.95));
        Assert.Throws<ArgumentOutOfRangeException>("level", () => Make(s_prior, new(), 1));
        Assert.Throws<ArgumentOutOfRangeException>("level", () => Make(s_prior, new(), double.NaN));
        Assert.Throws<ArgumentException>("estimandIds", () => BayesianLogit.Plan(Nuts, s_prior, new(), 0.95));
        Assert.Throws<ArgumentNullException>("Checks", () => Make(s_prior, new() { Checks = null! }, 0.95));
        foreach (var (name, recipe) in new (string, NutsRecipe)[]
        {
            ("Chains", new() { Chains = 0 }), ("Warmup", new() { Warmup = 0 }), ("Draws", new() { Draws = 0 }),
            ("TargetAcceptance", new() { TargetAcceptance = 1 }), ("TargetAcceptance", new() { TargetAcceptance = double.NaN }),
            ("InitialStepSize", new() { InitialStepSize = 0 }), ("InitialStepSize", new() { InitialStepSize = double.PositiveInfinity }),
            ("MaxDepth", new() { MaxDepth = 0 }), ("MaxDepth", new() { MaxDepth = 31 }),
            ("MaxEnergyIncrease", new() { MaxEnergyIncrease = 0 }), ("MaxEnergyIncrease", new() { MaxEnergyIncrease = double.NaN }),
        })
        {
            Assert.Throws<ArgumentOutOfRangeException>(name, () => Make(s_prior, recipe, 0.95));
        }

        Assert.Throws<ArgumentOutOfRangeException>("mean", () => CoefficientPrior.IndependentNormal(double.NaN, 1));
        Assert.Throws<ArgumentOutOfRangeException>("standardDeviation", () => CoefficientPrior.IndependentNormal(0, 0));
        Assert.Throws<ArgumentOutOfRangeException>("standardDeviation", () => CoefficientPrior.IndependentNormal(0, double.PositiveInfinity));

        static MethodSpec Make(CoefficientPrior prior, NutsRecipe recipe, double level) => BayesianLogit.Plan(Nuts, prior, recipe, level, Effect);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void ASmallChangeOfThePriorMovesTheEstimateAsAnotherPriorWould()
    {
        // prior_scales.py integrates over a grid with the prior that each power gives. The two shifts are about 0.0026.
        var reference = ReferenceFile.Load("prior_scales.json");
        var mean = reference.GetProperty("posteriors").EnumerateArray()
            .Single(item => item.GetProperty("standardDeviation").GetDouble() == 1).GetProperty("mean").GetDouble();
        var shifts = reference.GetProperty("priorPowers").EnumerateArray()
            .ToDictionary(item => item.GetProperty("power").GetDouble(), item => item.GetProperty("mean").GetDouble() - mean);

        var token = TestContext.Current.CancellationToken;
        var result = Run(Bind(Method()));
        var sensitivity = result.Sensitivity(token);
        Assert.True(sensitivity.WeakerPrior.UpdateDiagnostics.WeightCheck.Passed && sensitivity.StrongerPrior.UpdateDiagnostics.WeightCheck.Passed);

        // Both means come from the same draws, so most of the simulation error cancels. What is left is about 0.0002.
        var estimate = result.Outcome.Effects[0].Estimate;
        Assert.Equal(shifts[0.99], sensitivity.WeakerPrior[BayesianLogit.Estimands].Summary(0, 0.95, token).Mean - estimate, 0.001);
        Assert.Equal(shifts[1.01], sensitivity.StrongerPrior[BayesianLogit.Estimands].Summary(0, 0.95, token).Mean - estimate, 0.001);
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(false)]
    [InlineData(true)]
    public void BothStudiesGiveTheReferencePosterior(bool isReplication)
    {
        // replication.R integrates over a grid without random numbers. The columns are the mean, P(> 0) and the interval.
        var reference = File.ReadLines(Path.Combine(AppContext.BaseDirectory, "ReferenceValues", "replication.csv"))
            .Select(line => line.Split(',')).Single(cells => cells[0] == (isReplication ? "main-replication" : "main-original"))
            .Skip(1).Select(cell => double.Parse(cell, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        var bound = Bind(Method(), isReplication ? Replication : Original, isReplication ? ReplicationRequest : OriginalRequest);
        var result = Run(bound);
        Assert.True(result.Check!.Passed);

        var record = Save(bound, result.Outcome);
        var effect = record.Effect(Nuts, Effect);
        Assert.Equal((EstimateKind.PosteriorMean, 0.95), (effect.Kind, effect.Level));
        Near(reference[0], effect.Estimate, "estimateSimulationError");
        Near(reference[1], Number(effect.Details, "probabilityPositive"), "probabilitySimulationError");
        Near(reference[2], effect.Lower, "lowerSimulationError");
        Near(reference[3], effect.Upper, "upperSimulationError");

        // Each error belongs to its own number.
        var draws = result.Posterior![BayesianLogit.Estimands];
        Assert.Equal(draws.QuantilePrecision(0.025).MonteCarloStandardError, Number(effect.Details, "lowerSimulationError"), 1e-12);
        Assert.Equal(draws.QuantilePrecision(0.975).MonteCarloStandardError, Number(effect.Details, "upperSimulationError"), 1e-12);
        Assert.Equal(draws.ProbabilityPrecision(value => value > 0).MonteCarloStandardError, Number(effect.Details, "probabilitySimulationError"), 1e-12);

        // B minus A at age 12 is the coefficient of B plus two times that of B with age. Its prior variance is 1 + 4.
        Assert.Equal(0, Number(effect.Details, "impliedPriorMean"));
        Assert.Equal(Math.Sqrt(5), Number(effect.Details, "impliedPriorStandardDeviation"), 1e-12);
        Assert.InRange(Number(effect.Details, "posteriorStandardDeviation"), 0.2, 1);
        Assert.InRange(Number(effect.Details, "rHat"), 0.99, 1.01);
        Assert.True(Number(effect.Details, "bulkEss") >= 400 && Number(effect.Details, "tailEss") >= 400);

        var details = record.Outcomes[0].Details;
        Assert.True(details.TryGetText("samplingCheck", out var check) && check == "passed");
        Assert.Equal((0, 0), (Number(details, "divergences"), Number(details, "maximumDepthHits")));
        Assert.DoesNotContain("samplingProblems", details.Names);

        // Five standard errors. The upper limits keep a wrong error from hiding a wrong estimate.
        void Near(double expected, double actual, string error)
        {
            var size = Number(effect.Details, error);
            Assert.InRange(size, 1e-5, 0.06);
            Assert.InRange(actual, expected - (5 * size), expected + (5 * size));
        }
    }

    [Fact]
    public void EachSettingOfThePlanReachesTheSampler()
    {
        var recipe = new NutsRecipe
        {
            Chains = 3,
            Warmup = 120,
            Draws = 70,
            AdaptMass = false,
            TargetAcceptance = 0.7,
            InitialStepSize = 0.25,
            MaxDepth = 6,
            MaxEnergyIncrease = 500,
            Checks = new SamplingCheckOptions(1.5, 2, 0.1, 9, 8),
        };
        var bound = Bind(Load(BayesianLogit.Plan(Nuts, CoefficientPrior.IndependentNormal(0.5, 2), recipe, 0.8, Effect)));
        var result = Run(bound, 2);
        Assert.Equal(new NutsOptions(4101)
        {
            Chains = 3,
            Warmup = 120,
            Draws = 70,
            AdaptMass = false,
            TargetAcceptance = 0.7,
            InitialStepSize = 0.25,
            MaxDepth = 6,
            MaxEnergyIncrease = 500,
            MaxDegreeOfParallelism = 2,
        }, result.Sampling!.Options);
        var limits = BayesianLogit.Read(bound.Plan, Nuts).Recipe.Checks;
        Assert.Equal((1.5, 2, 0.1, 9, 8),
            (limits.MaxRHat, limits.MinEssPerChain, limits.MinEbfmi, limits.MaxDivergencesPerChain, limits.MaxDepthHitsPerChain));
        var effect = result.Outcome.Effects[0];
        Assert.Equal(0.8, effect.Level);

        // An interval of 0.8 leaves out a tenth of the draws at each end.
        var draws = result.Posterior![BayesianLogit.Estimands];
        Assert.Equal(draws.Quantile(0.1), effect.Lower, 1e-12);
        Assert.Equal(draws.Quantile(0.9), effect.Upper, 1e-12);
        Assert.Equal(0.5 * 3, Number(effect.Details, "impliedPriorMean"), 1e-12);
        Assert.Equal(2 * Math.Sqrt(5), Number(effect.Details, "impliedPriorStandardDeviation"), 1e-12);
    }

    [Fact]
    public void TheSameSeedGivesTheSameDrawsWithAnyNumberOfWorkersAndAfterAReload()
    {
        var method = Method(warmup: 50, draws: 50);
        var first = Run(Bind(method), 1);
        foreach (var workers in new[] { 4, -1 })
        {
            var again = Run(Bind(Load(method)), workers);
            Assert.Equal(first.Posterior![BayesianLogit.Coefficients].Draws(3), again.Posterior![BayesianLogit.Coefficients].Draws(3));
            Assert.Equal(first.Posterior[BayesianLogit.Estimands].Draws(), again.Posterior[BayesianLogit.Estimands].Draws());
            Assert.Equal(first.Outcome.Effects[0].ToString(), again.Outcome.Effects[0].ToString());
            Assert.Equal(first.Outcome.Effects[0].Details.ToString(), again.Outcome.Effects[0].Details.ToString());
        }

        var other = Run(Bind(method, Original, OriginalRequestWith(4102)));
        Assert.NotEqual(first.Outcome.Effects[0].Estimate, other.Outcome.Effects[0].Estimate);
    }

    [Fact]
    public void EachEstimandHasItsOwnDrawsWhateverItsName()
    {
        // The model has variables with the first two names.
        var names = new[] { "successes", "coefficients", Effect };
        var plan = AnalysisPlan.Create("p", Formula(Center.At(10))).WithUnit("age", "year").WithSample(ReplicationStudy.Plan().Sample!)
            .WithEstimand(Estimand.LogOddsRatio(names[1], At(12, "C"), At(12, "A")))
            .WithEstimand(Estimand.LogOddsRatio(names[0], At(12, "C"), At(12, "B")))
            .WithEstimand(ReplicationStudy.Plan().Estimands[0])
            .WithMethod(BayesianLogit.Plan(Nuts, s_prior, new() { Warmup = 200, Draws = 200 }, 0.95, names));
        var result = Run(plan.Bind(Data(Original), OriginalRequest));
        Assert.Equal(names, result.Outcome.Effects.Select(effect => effect.EstimandId));
        var draws = result.Posterior![BayesianLogit.Estimands];
        Assert.Equal(names, draws.Dimension!.ElementNames);

        // The columns are the intercept, age, B, C, age with B and age with C, and age has its center at 10.
        var beta = result.Posterior[BayesianLogit.Coefficients];
        double[][] weights = [[0, 0, -1, 1, -2, 2], [0, 0, 0, 1, 0, 2], [0, 0, 1, 0, 2, 0]];
        for (var i = 0; i < names.Length; i++)
        {
            var actual = draws.Draws(i);
            for (var draw = 0; draw < actual.Length; draw++)
            {
                Assert.Equal(Enumerable.Range(0, 6).Sum(column => weights[i][column] * beta.Draws(column)[draw]), actual[draw], 1e-12);
            }

            Assert.Equal(actual.Average(), result.Outcome.Effects[i].Estimate, 1e-12);
            Assert.Equal(actual.Count(value => value > 0) / (double)actual.Length, Number(result.Outcome.Effects[i].Details, "probabilityPositive"), 1e-12);
        }
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [InlineData(0, 1)]
    [InlineData(1.5, 0.5)]
    public void AStudyWithoutAGroupStillHasAnEstimate(double mean, double deviation)
    {
        // The design has two columns of zeros, which WaldLogit cannot fit.
        var cells = Original.Where(cell => cell.Group != "C").ToArray();
        var request = RunRequest.Original(4101).WithExpectedGrid(BinomialGrid.Create(["A", "B"], [8, 10, 12], 10));
        var prior = CoefficientPrior.IndependentNormal(mean, deviation);
        var bound = Bind(BayesianLogit.Plan(Nuts, prior, new() { Warmup = 1000, Draws = 2000 }, 0.95, Effect), cells, request);
        Assert.Empty(bound.Notes);
        var result = Run(bound);
        Assert.True(result.Check!.Passed);
        Assert.True(Save(bound, result.Outcome).MethodSucceeded(Nuts));

        // Nobody in C was observed, so the draws of its two coefficients come from the prior.
        var beta = result.Posterior![BayesianLogit.Coefficients];
        foreach (var column in new[] { 3, 5 })
        {
            var summary = beta.Summary(column, 0.9, TestContext.Current.CancellationToken);
            Assert.InRange(summary.MonteCarloStandardError, 0, 0.03 * deviation);
            Assert.InRange(summary.Mean - mean, -5 * summary.MonteCarloStandardError, 5 * summary.MonteCarloStandardError);
            Assert.InRange(summary.StandardDeviation / deviation, 0.93, 1.07);
        }
    }

    [Fact]
    public void AReusedSeedBlocksTheMethodBeforeItDraws()
    {
        var first = Bind(Method(warmup: 100, draws: 100));
        var original = Save(first, Run(first).Outcome);
        var request = RunRequest.Replicate(original, 4101, "Other schools").WithExpectedGrid(ReplicationRequest.ExpectedGrid!);
        var bound = Bind(Method(warmup: 100, draws: 100), Replication, request);

        // It does not even look at a token that is canceled already.
        var result = BayesianLogit.Run(bound, Nuts, cancellationToken: new CancellationToken(canceled: true));
        Assert.Equal(MethodStatus.Blocked, result.Outcome.Status);
        Assert.StartsWith("StreamOverlap: ", result.Outcome.Reason, StringComparison.Ordinal);
        AssertNoDraws(result);
        Assert.Null(result.Sampling);
        Assert.False(Save(bound, result.Outcome).MethodSucceeded(Nuts));

        var other = Bind(Method(warmup: 100, draws: 100), Replication,
            RunRequest.Replicate(original, 9203, "Other schools").WithExpectedGrid(ReplicationRequest.ExpectedGrid!));
        Assert.Equal(MethodStatus.Succeeded, Run(other).Outcome.Status);
    }

    [Fact]
    public void AnEarlierRunWithUnknownStreamsBlocksTheMethodBeforeItDraws()
    {
        // The plan of another program does not say which random numbers its method drew. A replication has the same plan.
        var plan = PlanWith(Method().WithUnknownStreams());
        var first = plan.Bind(Data(Original, "original"), OriginalRequest);
        var original = Save(first, MethodOutcome.Failed(first, Nuts, "Another program ran this method."));
        var bound = plan.Bind(Data(Replication, "replication"),
            RunRequest.Replicate(original, 9203, "Other schools").WithExpectedGrid(ReplicationRequest.ExpectedGrid!));

        var result = BayesianLogit.Run(bound, Nuts, cancellationToken: new CancellationToken(canceled: true));
        Assert.Equal(MethodStatus.Blocked, result.Outcome.Status);
        Assert.StartsWith("StreamIdentityUnknown: ", result.Outcome.Reason, StringComparison.Ordinal);
        AssertNoDraws(result);
        Assert.Null(result.Sampling);
        Assert.Equal(result.Outcome.Reason, Save(bound, result.Outcome).Outcomes[0].Reason);
    }

    [Fact]
    public async Task ACanceledSamplerIsRecordedAsCanceled()
    {
        var bound = Bind(Method());
        Check(BayesianLogit.Run(bound, Nuts, cancellationToken: new CancellationToken(canceled: true)), bound);

        // This warm-up would take hours, so only the token can end it. The timer needs a thread from the pool, so run
        // the only worker on a thread outside the pool.
        var slow = Bind(Method(warmup: int.MaxValue, draws: 1));
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var run = Task.Factory.StartNew(() => BayesianLogit.Run(slow, Nuts, 1, stop.Token),
            TestContext.Current.CancellationToken, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        stop.CancelAfter(TimeSpan.FromMilliseconds(200));
        Check(await run.ConfigureAwait(true), slow);

        static void Check(BayesianLogitResult result, BoundAnalysis bound)
        {
            AssertNoDraws(result);
            Assert.Null(result.Sampling);
            Assert.Equal(MethodStatus.Canceled, Save(bound, result.Outcome).Outcomes[0].Status);
        }
    }

    [Fact]
    public void ASamplerThatCannotStartOrStopsEarlyFails()
    {
        // The square of the distance from this prior mean is too large for a double.
        var bound = Bind(BayesianLogit.Plan(Nuts, CoefficientPrior.IndependentNormal(1e200, 1), new() { Warmup = 10, Draws = 10 }, 0.95, Effect));
        var result = Run(bound);
        AssertNoDraws(result);
        Assert.False(result.Sampling!.Succeeded);
        var outcome = Save(bound, result.Outcome).Outcomes[0];
        Assert.Equal((MethodStatus.Failed, "Chain 0 found no valid starting point in 100 tries. Check the size of the inputs and of the prior."),
            (outcome.Status, outcome.Reason));

        // Each chain starts, and then its first step is too long for the warm-up to adapt.
        var stopped = Run(Bind(BayesianLogit.Plan(Nuts, s_prior, new() { Warmup = 10, Draws = 10, InitialStepSize = double.MaxValue }, 0.95, Effect)));
        AssertNoDraws(stopped);
        Assert.Equal(MethodStatus.Failed, stopped.Outcome.Status);
        Assert.StartsWith("The sampler stopped. ", stopped.Outcome.Reason, StringComparison.Ordinal);
        Assert.All(stopped.Sampling!.Chains, chain => Assert.NotEmpty(chain.Attempts));
    }

    [Fact]
    public void AFailedCheckKeepsTheEstimateAndSaysWhatWasWrong()
    {
        var strict = Bind(Method(warmup: 50, draws: 50));
        var result = Run(strict);
        Assert.False(result.Check!.Passed);
        var outcome = Save(strict, result.Outcome).Outcomes[0];
        Assert.Equal(MethodStatus.Succeeded, outcome.Status);
        Assert.True(outcome.Details.TryGetText("samplingCheck", out var check) && check == "failed");
        Assert.True(outcome.Details.TryGetText("samplingProblems", out var problems));
        Assert.Contains(result.Check.Findings[0].ToString(), problems, StringComparison.Ordinal);
        var count = result.Check.Findings.Count + result.Check.Unavailable.Count;
        Assert.True(count > 5);
        Assert.EndsWith($" {count - 5} more.", problems, StringComparison.Ordinal);

        // The limits are in the plan. The same draws pass with others.
        var loose = Run(Bind(BayesianLogit.Plan(Nuts, s_prior,
            new() { Warmup = 50, Draws = 50, Checks = new SamplingCheckOptions(2, 1, 0, 50, 50) }, 0.95, Effect)));
        Assert.True(loose.Check!.Passed);
        Assert.Equal(outcome.Effects[0].Estimate, loose.Outcome.Effects[0].Estimate);
    }

    // The limits in the plan pass everything else, so the record fails only for the number of steps.
    [Theory]
    [InlineData(19, true, "failed")]
    [InlineData(20, true, "passed")]
    [InlineData(19, false, "passed")]
    public void AWarmupTooShortForTheScalesFailsTheCheckInTheRecord(int warmup, bool adaptMass, string status)
    {
        var bound = Bind(BayesianLogit.Plan(Nuts, s_prior,
            new() { Warmup = warmup, AdaptMass = adaptMass, Draws = 50, Checks = new SamplingCheckOptions(100, 0, 0, 50, 50) }, 0.95, Effect));
        var result = Run(bound);
        var outcome = Save(bound, result.Outcome).Outcomes[0];
        Assert.Equal(MethodStatus.Succeeded, outcome.Status);
        Assert.True(outcome.Details.TryGetText("samplingCheck", out var check));
        Assert.Equal(status, check);
        Assert.Equal(status == "failed", outcome.Details.TryGetText("samplingProblems", out var problems));
        if (status == "failed")
        {
            Assert.Equal(Assert.Single(result.Check!.Findings).ToString(), problems);
            Assert.StartsWith("Each chain  warm-up steps 19 (minimum 20).", problems, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void AMeasureThatDoesNotExistIsSavedAsText()
    {
        var bound = Bind(BayesianLogit.Plan(Nuts, s_prior, new() { Chains = 1, Warmup = 20, Draws = 1 }, 0.95, Effect));
        var result = Run(bound);
        Assert.False(result.Check!.Passed);
        var effect = Save(bound, result.Outcome).Effect(Nuts, Effect);
        Assert.Equal((effect.Estimate, effect.Estimate), (effect.Lower, effect.Upper));
        foreach (var name in new[] { "posteriorStandardDeviation", "rHat", "bulkEss", "tailEss", "estimateSimulationError" })
        {
            Assert.True(effect.Details.TryGetText(name, out var text) && text == "undefined", name);
        }

        foreach (var name in new[] { "lowerSimulationError", "upperSimulationError", "probabilitySimulationError" })
        {
            Assert.True(effect.Details.TryGetText(name, out var text) && text == nameof(PrecisionFailure.InsufficientDraws), name);
        }
    }

    [Fact]
    public void AReplayFromTheSavedSamplingRecordGivesTheDrawsOfTheRun()
    {
        var bound = Bind(Method(warmup: 50, draws: 50));
        var first = Run(bound, 1);
        var original = Save(bound, first.Outcome);
        var again = original.Plan.Bind(Data(Original, "original"), RunRequest.Replay(original));
        var replay = Replay(again, original, Load(first.Sampling!), 4);
        Assert.Equal(first.Posterior![BayesianLogit.Coefficients].Draws(3), replay.Posterior![BayesianLogit.Coefficients].Draws(3));
        Assert.Equal(first.Sampling!.Chains.Select(chain => chain.Warmup!.StepSize), replay.Sampling!.Chains.Select(chain => chain.Warmup!.StepSize));

        // The details have both fingerprints, so the replay made the same starts, warm-up and draws.
        Assert.Equal(first.Outcome.Details.ToString(), replay.Outcome.Details.ToString());
        Assert.Equal(ReplayResult.Match, ReplayComparison.Compare(original, Save(again, replay.Outcome)).Result);

        // The replay has the same model too, so it gives the same score.
        Assert.Equal(Scores(first), Scores(replay));

        static double[] Scores(BayesianLogitResult result)
        {
            var token = TestContext.Current.CancellationToken;
            return [.. result.LogLikelihood(token).Loo(token).Pointwise.Select(row => row.Elpd)];
        }
    }

    [Fact]
    public void AFailedRunFailsAgainFromItsSamplingRecord()
    {
        var bound = Bind(BayesianLogit.Plan(Nuts, CoefficientPrior.IndependentNormal(1e200, 1), new() { Warmup = 10, Draws = 10 }, 0.95, Effect));
        var first = Run(bound);
        var original = Save(bound, first.Outcome);
        var replay = Replay(original.Plan.Bind(Data(Original, "original"), RunRequest.Replay(original)), original, Load(first.Sampling!));
        AssertNoDraws(replay);
        Assert.Equal((MethodStatus.Failed, first.Outcome.Reason), (replay.Outcome.Status, replay.Outcome.Reason));
        Assert.Equal(100, replay.Sampling!.Chains[0].Attempts.Length);
        Assert.Throws<InvalidOperationException>(() => replay.LogLikelihood(TestContext.Current.CancellationToken));
    }

    [Fact]
    public void TheSamplingRecordOfAnotherTargetBlocksTheReplay()
    {
        const string Elsewhere = "The sampling record is not that of the original run.";
        const string Target = "The sampling record is that of another target.";
        const string Settings = "The sampling record has another seed, other settings or another number of coefficients";
        var recipe = new NutsRecipe { Warmup = 50, Draws = 50 };
        var bound = Bind(Method(warmup: 50, draws: 50));
        var first = Run(bound);
        var original = Save(bound, first.Outcome);

        // Each of these targets has the same number of coefficients. Its record has the same settings and the same accepted starts.
        var otherRows = Original.Select((cell, i) => i == 0 ? cell with { Successes = cell.Successes + 1 } : cell).ToArray();
        foreach (var other in new[]
        {
            Run(Bind(Method(warmup: 50, draws: 50), otherRows, OriginalRequest)),
            Run(Bind(BayesianLogit.Plan(Nuts, CoefficientPrior.IndependentNormal(0, 1.5), recipe, 0.95, Effect))),
        })
        {
            Assert.Equal(first.Sampling!.Options, other.Sampling!.Options);
            Assert.Equal(first.Sampling.Chains.Select(chain => chain.Attempts.Single().Position.ToArray()),
                other.Sampling.Chains.Select(chain => chain.Attempts.Single().Position.ToArray()));
            AssertBlocked(Target, other.Sampling);

            // The file is not that of the run even if someone writes the right target in it.
            AssertBlocked(Elsewhere, other.Sampling.WithTarget(first.Sampling.Target!));
        }

        // One number of one chain differs in its last bit.
        var chains = first.Sampling!.Chains;
        var warmup = chains[2].Warmup!;
        foreach (var changed in new[]
        {
            warmup with { InitialStepSize = Math.BitIncrement(warmup.InitialStepSize) },
            warmup with { StepSize = Math.BitIncrement(warmup.StepSize) },
            warmup with { InverseMass = warmup.InverseMass.SetItem(5, Math.BitIncrement(warmup.InverseMass[5])) },
            warmup with { MassUpdates = warmup.MassUpdates + 1 },
            warmup with { MeanAcceptance = Math.BitDecrement(warmup.MeanAcceptance) },
            warmup with { Divergences = warmup.Divergences + 1 },
            warmup with { MaximumDepthHits = warmup.MaximumDepthHits + 1 },
            warmup with { LeapfrogSteps = warmup.LeapfrogSteps + 1 },
        })
        {
            AssertBlocked(Elsewhere, Copy(chains.SetItem(2, chains[2] with { Warmup = changed })));
        }

        var start = chains[3].Attempts[0];
        foreach (var attempts in new StartAttempt[][]
        {
            [start with { Position = start.Position.SetItem(0, Math.BitIncrement(start.Position[0])) }],
            [start with { Status = StartStatus.NonfiniteDensity }],
            [start, start],
        })
        {
            AssertBlocked(Elsewhere, Copy(chains.SetItem(3, chains[3] with { Attempts = [.. attempts] })));
        }

        AssertBlocked(Elsewhere, Copy(chains.SetItem(0, chains[1]).SetItem(1, chains[0])));
        Assert.Equal(MethodStatus.Succeeded, Replay(Again(), original, Copy(chains)).Outcome.Status);

        AssertBlocked(Settings, Run(Bind(Method(warmup: 50, draws: 50), Original, OriginalRequestWith(4102))).Sampling!);
        AssertBlocked(Settings, Run(Bind(Method(warmup: 50, draws: 51))).Sampling!);

        // The number of workers changes no draw.
        Assert.Equal(MethodStatus.Succeeded, Replay(Again(), original, Run(bound, 2).Sampling!).Outcome.Status);

        BoundAnalysis Again() => original.Plan.Bind(Data(Original, "original"), RunRequest.Replay(original));

        SamplingRecord Copy(System.Collections.Immutable.ImmutableArray<SamplingChainRecord> changed) =>
            new(new SamplingData(first.Sampling!.Options, 1, 6, InferenceStreams.Scheme, InferenceOperation.Fit, 0, 0, 4, SamplingData.Generated, [], changed, true,
                first.Sampling.Target));

        void AssertBlocked(string reason, SamplingRecord sampling)
        {
            // It does not even look at a token that is canceled already.
            var study = Again();
            var result = BayesianLogit.Replay(study, original, Nuts, sampling, cancellationToken: new CancellationToken(canceled: true));
            AssertNoDraws(result);
            Assert.Null(result.Sampling);
            var saved = Save(study, result.Outcome);
            Assert.Equal(MethodStatus.Blocked, saved.Outcomes[0].Status);
            Assert.StartsWith(reason, saved.Outcomes[0].Reason, StringComparison.Ordinal);
            Assert.Equal(ReplayResult.Inconclusive, ReplayComparison.Compare(original, saved).Result);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnotherTargetWithTheSameStartsAndWarmUpBlocksTheReplay(bool starts)
    {
        // The only warm-up step reaches the depth limit with acceptance 1 for each target. Or each target rejects every start.
        var recipe = new NutsRecipe { Chains = 1, Warmup = 1, Draws = 20, InitialStepSize = 0.01, MaxDepth = 1 };
        var mean = starts ? 0 : 1e200;
        var bound = Bind(With(mean, 1));
        var first = Run(bound, 1);
        var original = Save(bound, first.Outcome);
        Assert.Equal(starts, first.Sampling!.Succeeded);
        var otherRows = Original.Select((cell, i) => i == 0 ? cell with { Successes = cell.Successes + 1 } : cell).ToArray();
        foreach (var other in new[] { Bind(With(mean, 1), otherRows), Bind(With(mean, 1.5)) })
        {
            var sampling = Run(other, 1).Sampling!;
            Assert.Equal(JsonSerializer.Serialize(first.Sampling.Chains), JsonSerializer.Serialize(sampling.Chains));
            var study = original.Plan.Bind(Data(Original, "original"), RunRequest.Replay(original));
            var result = BayesianLogit.Replay(study, original, Nuts, Load(sampling), 1, new CancellationToken(canceled: true));
            Assert.Equal(MethodStatus.Blocked, result.Outcome.Status);
            Assert.StartsWith("The sampling record is that of another target.", result.Outcome.Reason, StringComparison.Ordinal);
            Assert.Null(result.Sampling);
        }

        var again = original.Plan.Bind(Data(Original, "original"), RunRequest.Replay(original));
        Assert.Equal(first.Outcome.Status, Replay(again, original, Load(first.Sampling), 1).Outcome.Status);

        MethodSpec With(double priorMean, double deviation) =>
            BayesianLogit.Plan(Nuts, CoefficientPrior.IndependentNormal(priorMean, deviation), recipe, 0.95, Effect);
    }

    [Fact]
    public void TheNameOfATargetCoversItsRowsFormulaAndPrior()
    {
        var age = Modeling.Formula.Continuous<double>("age", Center.At(10));
        var group = Modeling.Formula.Categorical("group", Coding.Treatment("A"), ["A", "B", "C"]);
        var name = Name(Modeling.Formula.Intercept + age * group);

        // Saved files have this name. If this fails, give the rule in LogitTarget a new name and the file a new version.
        Assert.Equal("logit-target-v1:0fea8f3e5f5f348db28a45e6ef2ab506b5d7f7e1ddbe8ca78d19cdf8c9e8e4fd", name);
        Assert.True(LogitTarget.IsValid(name));

        // None of these changes the posterior.
        var method = Method(warmup: 5, draws: 5);
        Assert.Equal(name, LogitTarget.Identify(Bind(method, Original, OriginalRequestWith(1)), s_prior));
        Assert.Equal(name, Name(Modeling.Formula.Intercept + age * group, prior: CoefficientPrior.IndependentNormal(-0.0, 1)));

        // A learned center is also 10 here, but the plan does not say so.
        string[] others =
        [
            Name(Modeling.Formula.Intercept + age + group), Name(age * group), Name(Modeling.Formula.Intercept + group * age),
            Name(Modeling.Formula.Intercept + Modeling.Formula.Continuous<double>("age", Center.At(10.5)) * group),
            Name(Modeling.Formula.Intercept + Modeling.Formula.Continuous<double>("age", Center.Mean) * group),
            Name(Modeling.Formula.Intercept + Modeling.Formula.Continuous<double>("age", Center.At(10), Scale.By(2)) * group),
            Name(Modeling.Formula.Intercept + age * Modeling.Formula.Categorical("group", Coding.Treatment("B"), ["A", "B", "C"])),
            Name(Modeling.Formula.Intercept + age * Modeling.Formula.Categorical("group", Coding.Treatment("A"), ["A", "C", "B"])),
            Name(Modeling.Formula.Intercept + age * Modeling.Formula.Categorical("group", Coding.Sum(), ["A", "B", "C"])),
            Name(Modeling.Formula.Intercept + age * group, prior: CoefficientPrior.IndependentNormal(0.1, 1)),
            Name(Modeling.Formula.Intercept + age * group, prior: CoefficientPrior.IndependentNormal(0, Math.BitIncrement(1.0))),
            Name(Modeling.Formula.Intercept + age * group, [Original[1], Original[0], .. Original[2..]]),
            Name(Modeling.Formula.Intercept + age * group, [Original[0] with { Id = "x" }, .. Original[1..]]),
            Name(Modeling.Formula.Intercept + age * group, [Original[0] with { Age = 8.5 }, .. Original[1..]]),
            Name(Modeling.Formula.Intercept + age * group, [Original[0] with { Successes = 3 }, .. Original[1..]]),
            Name(Modeling.Formula.Intercept + age * group, [Original[0] with { Trials = 11 }, .. Original[1..]]),
        ];
        Assert.Equal(others.Length + 1, others.Append(name).Distinct(StringComparer.Ordinal).Count());

        string Name(TermSet terms, Cell[]? cells = null, CoefficientPrior? prior = null) => LogitTarget.Identify(
            AnalysisPlan.Create("q", Modeling.Formula.Binomial("successes", "trials").On(terms)).WithUnit("age", "year").WithSample(SampleRule.RequireComplete("cell"))
                .WithEstimand(ReplicationStudy.Plan().Estimands[0]).WithMethod(Method()).Bind(Data(cells ?? Original), RunRequest.Original(1)), prior ?? s_prior);
    }

    [Fact]
    public void ARunWithAnotherEarlierStudyOrGridIsNotTheOneThatTheStudyRepeats()
    {
        var method = Method(warmup: 20, draws: 20);
        var parent = SaveRun(Bind(method));
        var standalone = Bind(method, Replication, RunRequest.Original(9203).WithExpectedGrid(ReplicationRequest.ExpectedGrid!));
        var alone = Run(standalone);
        var original = Save(standalone, alone.Outcome);
        var replicate = RunRequest.Replicate(parent, 9203, "Other schools").WithExpectedGrid(ReplicationRequest.ExpectedGrid!);
        var replication = SaveRun(Bind(method, Replication, replicate));
        var again = replication.Plan.Bind(Data(Replication, "other"), RunRequest.Replay(replication));
        Assert.Throws<ArgumentException>("original", () => Replay(again, original, alone.Sampling!));

        // It does not matter that the plan blocks the method, or that only the grid differs.
        var blocked = SaveRun(Bind(method, Replication, RunRequest.Replicate(parent, 4101, "Other schools").WithExpectedGrid(ReplicationRequest.ExpectedGrid!)));
        Assert.Equal(MethodStatus.Blocked, blocked.Outcomes[0].Status);
        var sameSeed = Bind(method, Replication, RunRequest.Original(4101).WithExpectedGrid(ReplicationRequest.ExpectedGrid!));
        var blockedAgain = blocked.Plan.Bind(Data(Replication, "other"), RunRequest.Replay(blocked));
        Assert.Throws<ArgumentException>("original", () => Replay(blockedAgain, SaveRun(sameSeed), alone.Sampling!));
        var aloneAgain = original.Plan.Bind(Data(Replication, "other"), RunRequest.Replay(original));
        var reordered = RunRequest.Original(9203).WithExpectedGrid(BinomialGrid.Create(["A", "B", "C"], [14, 12, 10], 20));
        Assert.Throws<ArgumentException>("original", () => Replay(aloneAgain, SaveRun(Bind(method, Replication, reordered)), alone.Sampling!));
        Assert.Equal(MethodStatus.Succeeded, Replay(aloneAgain, original, alone.Sampling!).Outcome.Status);

        RunRecord SaveRun(BoundAnalysis bound) => Save(bound, Run(bound).Outcome);
    }

    [Fact]
    public void ASamplingRecordThatTheRunCannotVerifyBlocksTheReplay()
    {
        var bound = Bind(Method(warmup: 20, draws: 20));
        var first = Run(bound);

        // An older library saved the draws' fingerprint only, and another program can save what it likes.
        const string Missing = "The original run has no fingerprint of its sampling record";
        AssertBlocked(Missing, first.Sampling!, Estimated(MethodValues.Empty));
        AssertBlocked(Missing, first.Sampling!, MethodOutcome.Canceled(bound, Nuts));

        // The plan says how each chain starts, and how many coefficients it has.
        const string Settings = "The sampling record has another seed, other settings or another number of coefficients";
        var token = TestContext.Current.CancellationToken;
        var options = first.Sampling!.Options;
        var supplied = NutsSampler.SampleRecorded(new StandardNormalDensity(6), options, [new double[6], new double[6], new double[6], new double[6]], token).Record;
        var narrow = NutsSampler.SampleRecorded(new StandardNormalDensity(5), options, cancellationToken: token).Record;
        foreach (var other in new[] { supplied, narrow })
        {
            AssertBlocked(Settings, other, Estimated(MethodValues.Empty.With("samplingRecordSha256", SamplingFingerprint.Compute(other))));
        }

        // The sampler alone does not know which plan and rows its target has, and neither did an older library.
        var unnamed = NutsSampler.SampleRecorded(new StandardNormalDensity(6), options, cancellationToken: token).Record;
        AssertBlocked("The sampling record does not say which target it came from", unnamed,
            Estimated(MethodValues.Empty.With("samplingRecordSha256", SamplingFingerprint.Compute(unnamed))));

        MethodOutcome Estimated(MethodValues details) => MethodOutcome.Succeeded(bound, Nuts, [.. first.Outcome.Effects], details);

        void AssertBlocked(string reason, SamplingRecord sampling, MethodOutcome outcome)
        {
            var original = Save(bound, outcome);
            var result = Replay(bound.Plan.Bind(bound.Data, RunRequest.Replay(original)), original, sampling);
            Assert.Equal(MethodStatus.Blocked, result.Outcome.Status);
            Assert.StartsWith(reason, result.Outcome.Reason, StringComparison.Ordinal);
            Assert.Null(result.Sampling);
        }
    }

    [Fact]
    public void AReplayNeedsTheRecordThatTheStudyWasBoundWith()
    {
        var method = Method(warmup: 20, draws: 20);
        var bound = Bind(method);
        var first = Run(bound);
        var original = Save(bound, first.Outcome);
        var sampling = first.Sampling!;
        var again = original.Plan.Bind(Data(Original, "original"), RunRequest.Replay(original));

        Assert.Throws<ArgumentException>("original", () => Replay(bound, original, sampling));
        foreach (var other in new[]
        {
            Bind(method, Original, OriginalRequest), Bind(method, request: OriginalRequestWith(4102)), Bind(Method(warmup: 20, draws: 21)),
            PlanWith(method).Bind(Data([Original[0] with { Successes = 3 }, .. Original[1..]], "original"), OriginalRequest),
        })
        {
            Assert.Throws<ArgumentException>("original", () => Replay(again, Save(other, MethodOutcome.Failed(other, Nuts, "x")), sampling));
        }

        Assert.Throws<ArgumentNullException>("bound", () => Replay(null!, original, sampling));
        Assert.Throws<ArgumentNullException>("original", () => Replay(again, null!, sampling));
        Assert.Throws<ArgumentNullException>("sampling", () => Replay(again, original, null!));
        Assert.Throws<ArgumentOutOfRangeException>("maxDegreeOfParallelism", () => Replay(again, original, sampling, 0));
        var token = TestContext.Current.CancellationToken;
        Assert.Throws<ArgumentNullException>("methodId", () => BayesianLogit.Replay(again, original, null!, sampling, cancellationToken: token));
        Assert.Throws<ArgumentException>("methodId", () => BayesianLogit.Replay(again, original, "x", sampling, cancellationToken: token));
        Assert.Equal(MethodStatus.Canceled, BayesianLogit.Replay(again, original, Nuts, sampling,
            cancellationToken: new CancellationToken(canceled: true)).Outcome.Status);
    }

    [Fact]
    public void AReplayOfABlockedMethodStaysBlocked()
    {
        var method = Method(warmup: 20, draws: 20);
        var first = Bind(method);
        var result = Run(first);
        var bound = Bind(method, Replication, RunRequest.Replicate(Save(first, result.Outcome), 4101, "Other schools").WithExpectedGrid(ReplicationRequest.ExpectedGrid!));
        var record = Save(bound, Run(bound).Outcome);
        var replay = Replay(record.Plan.Bind(Data(Replication, "other"), RunRequest.Replay(record)), record, result.Sampling!);
        Assert.Equal((MethodStatus.Blocked, record.Outcomes[0].Reason), (replay.Outcome.Status, replay.Outcome.Reason));
        Assert.StartsWith("StreamOverlap: ", replay.Outcome.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void APlanThatAsksForTooManyDrawsFailsBeforeItMakesRoomForThem()
    {
        var bound = Bind(Method(draws: int.MaxValue));
        AssertTooMany(Run(bound));

        // No sampler can make this record, but a program can put its fingerprint in a run.
        var options = BayesianLogit.Read(bound.Plan, Nuts).Recipe.ToOptions(4101, -1);
        var chain = new SamplingChainRecord([new([0, 0, 0, 0, 0, 0], StartStatus.Accepted)], null);
        var sampling = new SamplingRecord(new SamplingData(options, 1, 6, InferenceStreams.Scheme, InferenceOperation.Fit, 0, 0, 4,
            SamplingData.Generated, [], [chain, chain, chain, chain], false, LogitTarget.Identify(bound, s_prior)));
        var details = MethodValues.Empty.With("samplingRecordSha256", SamplingFingerprint.Compute(sampling));
        var original = Save(bound, MethodOutcome.Failed(bound, Nuts, "x", details));
        AssertTooMany(Replay(bound.Plan.Bind(bound.Data, RunRequest.Replay(original)), original, sampling));

        static void AssertTooMany(BayesianLogitResult result)
        {
            Assert.Equal((MethodStatus.Failed, "The plan asks for more draws than an array can hold."), (result.Outcome.Status, result.Outcome.Reason));
            Assert.Null(result.Sampling);
        }
    }

    [Fact]
    public void AMethodThatThisLibraryDoesNotKnowIsRefused()
    {
        var known = Method().Settings;
        AssertUnknown("version 2", MethodSpec.Create(Nuts, BayesianLogit.Kind, 2, Effect).WithSettings(known).WithStreams(RandomStreamOperation.BayesianFit, 4));
        AssertUnknown("setting 'a\\u001Bb'", With(known.With("a\u001bb", 1)));
        AssertUnknown("random streams", MethodSpec.Create(Nuts, BayesianLogit.Kind, 1, Effect).WithSettings(known));
        AssertUnknown("random streams", MethodSpec.Create(Nuts, BayesianLogit.Kind, 1, Effect).WithSettings(known).WithUnknownStreams());
        AssertUnknown("random streams", MethodSpec.Create(Nuts, BayesianLogit.Kind, 1, Effect).WithSettings(known).WithStreams(RandomStreamOperation.BayesianFit, 3));
        AssertUnknown("random streams", MethodSpec.Create(Nuts, BayesianLogit.Kind, 1, Effect).WithSettings(known).WithStreams(RandomStreamOperation.BayesianUpdate, 4));
        foreach (var (name, value) in new[]
        {
            ("level", 1d), ("priorStandardDeviation", 0), ("chains", 0), ("chains", 1.5), ("warmup", 0), ("draws", 1e10), ("targetAcceptance", 1), ("initialStepSize", 0),
            ("maxDepth", 0), ("maxDepth", 31), ("maxEnergyIncrease", 0), ("maxRHat", 0.9), ("minEssPerChain", -1), ("minEbfmi", -1), ("maxDivergencesPerChain", -1),
            ("maxDepthHitsPerChain", 0.5), ("adaptMass", 1), ("start", 1),
        })
        {
            AssertUnknown($"'{name}'", With(known.With(name, value)));
        }

        AssertUnknown("'start'", With(known.With("start", "zero")));
        AssertUnknown("names its own code", Method().WithCode(MethodCode.Create("s", "1", "f")));
        foreach (var name in known.Names)
        {
            AssertUnknown($"'{name}'", With(known.Names.Where(other => other != name).Aggregate(MethodValues.Empty, Copy)));
        }

        var bound = Bind(Method());
        Assert.Throws<ArgumentException>("methodId", () => BayesianLogit.Run(bound, "x", cancellationToken: TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentNullException>("bound", () => BayesianLogit.Run(null!, Nuts, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentNullException>("methodId", () => BayesianLogit.Run(bound, null!, cancellationToken: TestContext.Current.CancellationToken));
        Assert.Throws<ArgumentOutOfRangeException>("maxDegreeOfParallelism", () => BayesianLogit.Run(bound, Nuts, 0, TestContext.Current.CancellationToken));
        var wald = ReplicationStudy.Plan().Bind(Data(Original), OriginalRequest);
        Assert.Throws<ArgumentException>("methodId", () => BayesianLogit.Run(wald, Wald, cancellationToken: TestContext.Current.CancellationToken));

        MethodValues Copy(MethodValues values, string name) => known.TryGetNumber(name, out var number) ? values.With(name, number)
            : known.TryGetText(name, out var text) ? values.With(name, text)
            : known.TryGetBoolean(name, out var flag) ? values.With(name, flag) : values;

        static MethodSpec With(MethodValues settings) =>
            MethodSpec.Create(Nuts, BayesianLogit.Kind, 1, Effect).WithSettings(settings).WithStreams(RandomStreamOperation.BayesianFit, 4);

        static void AssertUnknown(string words, MethodSpec method)
        {
            var bound = Bind(method);
            var error = Assert.Throws<NotSupportedException>(() => BayesianLogit.Run(bound, Nuts, cancellationToken: TestContext.Current.CancellationToken));
            Assert.Contains(words, error.Message, StringComparison.Ordinal);
        }
    }

    private static MethodSpec Method(int warmup = 1000, int draws = 2000) =>
        BayesianLogit.Plan(Nuts, s_prior, new() { Warmup = warmup, Draws = draws }, 0.95, Effect);

    private static AnalysisPlan PlanWith(MethodSpec method) =>
        AnalysisPlan.Create("p", Formula(Center.At(10))).WithUnit("age", "year").WithSample(ReplicationStudy.Plan().Sample!)
            .WithEstimand(ReplicationStudy.Plan().Estimands[0]).WithMethod(method);

    private static BoundAnalysis Bind(MethodSpec method, Cell[]? cells = null, RunRequest? request = null) =>
        PlanWith(method).Bind(Data(cells ?? Original, cells == null ? "original" : "other"), request ?? OriginalRequest);

    private static RunRequest OriginalRequestWith(ulong seed) => RunRequest.Original(seed).WithExpectedGrid(OriginalRequest.ExpectedGrid!);

    private static BayesianLogitResult Run(BoundAnalysis bound, int workers = -1) =>
        BayesianLogit.Run(bound, Nuts, workers, TestContext.Current.CancellationToken);

    private static BayesianLogitResult Replay(BoundAnalysis bound, RunRecord original, SamplingRecord sampling, int workers = -1) =>
        BayesianLogit.Replay(bound, original, Nuts, sampling, workers, TestContext.Current.CancellationToken);

    private static SamplingRecord Load(SamplingRecord sampling)
    {
        using var stream = new MemoryStream();
        sampling.Save(stream);
        stream.Position = 0;
        return SamplingRecord.Load(stream);
    }

    private static MethodSpec Load(MethodSpec method)
    {
        using var stream = new MemoryStream();
        PlanWith(method).Save(stream);
        stream.Position = 0;
        return AnalysisPlan.Load(stream).Methods[0];
    }

    private static double Number(MethodValues values, string name)
    {
        Assert.True(values.TryGetNumber(name, out var value), name);
        return value;
    }

    private static void AssertNoDraws(BayesianLogitResult result)
    {
        Assert.Null(result.Posterior);
        Assert.Null(result.Check);
        Assert.Empty(result.Outcome.Effects);
    }

    private static RunRecord Save(BoundAnalysis bound, MethodOutcome outcome)
    {
        var run = bound.StartRun();
        run.Record(outcome);
        using var stream = new MemoryStream();
        run.Finish().Save(stream);
        stream.Position = 0;
        return RunRecord.Load(stream);
    }
}
