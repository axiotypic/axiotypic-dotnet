// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Security.Cryptography;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Bayesian.Sampling;

namespace Axiotypic.Statistics.Bayesian;

public sealed class MoveTuningTests
{
    private const int Draws = 2500;

    // The standard error of a mean of 2500 draws is 0.02 standard deviations. That of a standard deviation is about 1.4%
    // for a normal variable and 2.8% for an exponential one. The bounds leave room for at least three of them.
    private const double MeanBound = 0.1;
    private const double DeviationBound = 0.1;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    [Trait("Tier", "Slow")]
    public void ANewParameterHasItsKnownPosterior()
    {
        const double Error = 0.001;
        var group = Prior(43).BeginUpdate();
        var center = group.Retain("c");
        group.Observe("y", new Normal(group.Parameter("e", new Normal(center, 1)), Error), [2.5]);
        var weighted = group.Update(2, cancellationToken: Token);
        Assert.True(weighted.UpdateDiagnostics.RefitRecommended);
        var moved = group.ResampleAndMove(weighted, 16, cancellationToken: Token);
        // Before the observation, e has mean 0 and variance 2.
        var precision = 1 / (2 + (Error * Error));
        AssertMoments(moved["e"], 2 * 2.5 * precision, Error * Math.Sqrt(2 * precision));
        Assert.Equal(weighted.Resample(cancellationToken: Token).Ancestors, moved.Ancestors);
        var tuning = Tuning(moved);
        Assert.True(tuning.Succeeded);
        Assert.Null(tuning.Warning);
        Assert.Equal(800, tuning.Transitions);
        Assert.InRange(tuning.DistinctStarts, 2, 8);
        Assert.InRange(moved.MoveDiagnostics!.MeanAcceptance, 0.7, 0.97);
        Assert.Equal(0, moved.MoveDiagnostics.Divergences);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void ScalesThatDifferByAThousandAreBothRight()
    {
        var group = Prior(44).BeginUpdate();
        group.Retain("c");
        group.Parameter("wide", new Normal(0, 1));
        group.Observe("y", new Normal(group.Parameter("narrow", new Normal(0, 1)), 0.001), [0.7]);
        var moved = group.ResampleAndMove(group.Update(2, cancellationToken: Token), 10, cancellationToken: Token);
        var precision = 1 / (1 + 1e-6);
        AssertMoments(moved["wide"], 0, 1);
        AssertMoments(moved["narrow"], 0.7 * precision, 0.001 * Math.Sqrt(precision));
        var scales = Tuning(moved).Scales;
        Assert.Equal([("wide", 0), ("narrow", 0)], scales.Select(scale => (scale.Parameter, scale.Element)));
        Assert.InRange(scales[0].Value, 0.6, 1.6);
        Assert.InRange(scales[1].Value, 0.0006, 0.0016);
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void StronglyCorrelatedParametersHaveTheirKnownPosterior()
    {
        const double Error = 0.05;
        var group = Prior(45).BeginUpdate();
        group.Retain("c");
        var first = group.Parameter("first", new Normal(0, 1));
        var second = group.Parameter("second", new Normal(0, 1));
        group.Observe("total", new Normal(first + second, Error), [1.0]);
        var moved = group.ResampleAndMove(group.Update(2, cancellationToken: Token), 10, cancellationToken: Token);
        // The posterior correlation is -1 / (1 + Error²), about -0.998.
        var gain = 1 / (2 + (Error * Error));
        AssertMoments(moved["first"], gain, Math.Sqrt(1 - gain));
        AssertMoments(moved["second"], gain, Math.Sqrt(1 - gain));
        var sums = moved["first"].Draws().Zip(moved["second"].Draws(), (a, b) => a + b).ToArray();
        AssertMoments(sums, 2 * gain, Error * Math.Sqrt(2 * gain));
    }

    [Fact]
    public void AParameterNearItsBoundHasItsKnownPosterior()
    {
        const double Rate = 200;
        var group = Prior(46).BeginUpdate();
        group.Retain("c");
        var scale = group.Parameter("scale", new HalfNormal(1));
        group.AddLogLikelihood(-Rate * scale);
        var moved = group.ResampleAndMove(group.Update(2, cancellationToken: Token), 10, cancellationToken: Token);
        // Midpoint sums of the density exp(-x²/2 - 200x) out to 40 of its standard deviations.
        double mass = 0, sum = 0, squares = 0;
        for (var i = 0; i < 200_000; i++)
        {
            var x = (i + 0.5) * 1e-6;
            var density = Math.Exp((-0.5 * x * x) - (Rate * x));
            mass += density;
            sum += density * x;
            squares += density * x * x;
        }

        var mean = sum / mass;
        AssertMoments(moved["scale"], mean, Math.Sqrt((squares / mass) - (mean * mean)));
        // The scale describes the logarithm, whose standard deviation for an exponential variable is π / √6.
        Assert.InRange(Tuning(moved).Scales[0].Value / (Math.PI / Math.Sqrt(6)), 0.6, 1.6);
    }

    [Fact]
    public void CopiesOfOneAncestorSpreadToTheKnownPosterior()
    {
        var group = Prior(47).BeginUpdate();
        group.Retain("c");
        group.Observe("y", new Normal(group.Parameter("e", new Normal(0, 1)), 0.001), [4.0]);
        var moved = group.ResampleAndMove(group.Update(cancellationToken: Token), 10, cancellationToken: Token);
        Assert.Equal(1, moved.ResamplingDiagnostics.DistinctAncestors);
        var precision = 1 / (1 + 1e-6);
        AssertMoments(moved["e"], 4 * precision, 0.001 * Math.Sqrt(precision));
        var tuning = Tuning(moved);
        Assert.True(tuning.Succeeded);
        Assert.Equal(1, tuning.DistinctStarts);
        Assert.Contains("same draw", tuning.Warning, StringComparison.Ordinal);
        Assert.True(moved.UpdateDiagnostics.RefitRecommended);
    }

    // The fitted row fixes one parameter almost completely. Its spread over all rows is a thousand times too wide for a move.
    [Fact]
    public void AScaleDescribesAMoveWithTheFittedRowHeld()
    {
        var group = Prior(48).BeginUpdate();
        var center = group.Retain("c");
        group.Parameter("free", new Normal(0, 1));
        group.Parameter("tied", new Normal(center, 0.001));
        var moved = group.ResampleAndMove(group.Update(cancellationToken: Token), 4, cancellationToken: Token);
        Assert.InRange(Tuning(moved).Scales[1].Value, 0.0006, 0.0016);
        AssertMoments(moved["free"], 0, 1);
    }

    // The replay takes the reported settings and never changes them, so it fails if tuning goes on during these moves,
    // if they use another random stream, or if they start anywhere but at the ancestors.
    [Fact]
    public void RecordedMovesUseTheReportedSettingsThroughout()
    {
        const int Moves = 3;
        var group = Prior(49, 60).BeginUpdate();
        group.Retain("c");
        group.Parameter("wide", new Normal(0, 1));
        group.Observe("y", new Normal(group.Parameter("narrow", new Normal(0, 1)), 0.01), [0.7]);
        var weighted = group.Update(4, cancellationToken: Token);
        var moved = group.ResampleAndMove(weighted, Moves, seed: 5, cancellationToken: Token);
        var tuning = Tuning(moved);
        var integrator = new LeapfrogIntegrator(new WideAndNarrow(),
            tuning.Scales.Select(scale => scale.Value * scale.Value).ToArray());
        var trajectory = new NutsTrajectory(integrator, moved.MoveDiagnostics!.StepSize, moved.MoveDiagnostics.MaxDepth);
        var rng = InferenceStreams.Create(5, InferenceOperation.Move, weighted.UpdateCount, 0);
        var acceptance = 0.0;
        for (var draw = 0; draw < moved.Draws; draw++)
        {
            var start = weighted.GetDraw(0, moved.Ancestors[draw]);
            var state = integrator.CreateState([start["wide"], start["narrow"]], [0, 0]);
            for (var move = 0; move < Moves; move++)
            {
                var transition = trajectory.Transition(state, rng, Token);
                state = transition.State;
                acceptance += transition.MeanAcceptance;

                // Nothing depends on the fitted row, so the call accepts every candidate after two uniform values.
                _ = rng.NextDouble();
                _ = rng.NextDouble();
            }

            Assert.Equal(state.Position[0], moved.GetDraw(0, draw)["wide"], 1e-9);
            Assert.Equal(state.Position[1], moved.GetDraw(0, draw)["narrow"], 1e-9);
        }

        Assert.Equal(acceptance / (Moves * moved.Draws), moved.MoveDiagnostics.MeanAcceptance, 1e-9);
    }

    // A leapfrog step reaches a new position, so a position that comes back shows an evaluation that starts something:
    // the 8 tuning runs, a check of the accepted step after each of the 3 searches, and for each recorded sweep its
    // start and the candidate for its fitted row. The two changes of the scales would add 8 each.
    [Fact]
    public void ANewScaleNeverEvaluatesTheDensityOfTheTuningRuns()
    {
        var positions = new List<double>();
        var group = Prior(58, 60).BeginUpdate();
        var effect = group.Parameter("e", new Normal(group.Retain("c"), 1));
        group.AddLogLikelihood(Functions.Custom("log likelihood", [effect], 1,
            (inputs, result, _) =>
            {
                positions.Add(inputs[0][0]);
                result[0] = -2 * inputs[0][0] * inputs[0][0];
            },
            (inputs, _, slope, derivatives, _) => derivatives[0][0] -= 4 * slope[0] * inputs[0][0]));
        var weighted = group.Update(cancellationToken: Token);
        positions.Clear();
        var moved = group.ResampleAndMove(weighted, 1, cancellationToken: Token);
        var tuning = Tuning(moved);
        Assert.True(tuning.Succeeded);
        Assert.Equal(800, tuning.Transitions);
        Assert.Equal(MoveTuning.Runs + 3 + (2 * moved.Draws), positions.Count - positions.Distinct().Count());
    }

    // The random number that picks the starts comes from the stream after the last chain, and not from a recorded one.
    [Fact]
    public void TuningHasItsOwnRandomStream()
    {
        var group = Prior(56, 60).BeginUpdate();
        group.Observe("y", new Normal(group.Parameter("e", new Normal(group.Retain("c"), 1)), 0.2), [1.5]);
        var weighted = group.Update(cancellationToken: Token);
        var actual = Enumerable.Range(1, 20).Select(seed => Tuning(
            group.ResampleAndMove(weighted, 1, seed: (ulong)seed, cancellationToken: Token)).DistinctStarts).ToArray();
        Assert.Equal(Starts(weighted.Chains), actual);
        Assert.NotEqual(Starts(0), actual);

        int[] Starts(int stream) => [.. Enumerable.Range(1, 20).Select(seed =>
        {
            // With one chain, both methods select the same draws.
            var ancestors = weighted.Resample((ulong)seed, Token).Ancestors;
            var offset = InferenceStreams.Create((ulong)seed, InferenceOperation.Move, weighted.UpdateCount, stream).NextDouble();
            return Enumerable.Range(0, 8).Select(i => ancestors[(int)((i + offset) * ancestors.Count / 8)]).Distinct().Count();
        })];
    }

    // Recorded with the code from before tuning existed. One random number more or fewer changes the first digits of the
    // last draws. A normal draw takes a logarithm, which another platform can round differently, and the tolerance allows
    // for that.
    [Fact]
    public void AFixedStepSizeGivesTheRecordedDraws()
    {
        var (group, weighted) = FixedExample();
        var moved = group.ResampleAndMove(weighted, 3, 0.05, seed: 11, cancellationToken: Token);
        Assert.Null(moved.MoveDiagnostics!.Tuning);
        Assert.Equal(0.05, moved.MoveDiagnostics.StepSize);
        AssertDraws(moved["c"], [-0.006768380840161775, -0.4363688733794041, 0.9692459710246059, 0.6147475106668179], 0.7862550493374235);
        AssertDraws(moved["e"], [1.4841202237084479, 1.3777426439908902, 1.5985944429538912, 1.5855063026920755], 1.493468476218717);
        Assert.Equal(0.9833459356436072, moved.MoveDiagnostics.MeanAcceptance, 1e-9);
    }

    // Recorded with the code from before the transitions reused their states. The runs cross both changes of scale.
    [Fact]
    public void TuningGivesTheRecordedSettingsAndDraws()
    {
        var (group, weighted) = FixedExample();
        var moved = group.ResampleAndMove(weighted, 3, seed: 11, cancellationToken: Token);
        var tuning = Tuning(moved);
        Assert.True(tuning.Succeeded);
        Assert.Equal(800, tuning.Transitions);
        Assert.Equal(21, tuning.Divergences);
        Assert.Equal(0.771009209180732, tuning.MeanAcceptance, 1e-9);
        Assert.Equal(0.1026724696510389, Assert.Single(tuning.Scales).Value, 1e-9);
        Assert.Equal(1.3229138883445568, moved.MoveDiagnostics!.StepSize, 1e-9);
        Assert.Equal(0.8372701550053872, moved.MoveDiagnostics.MeanAcceptance, 1e-9);
        AssertDraws(moved["c"], [0.59944186132037, 0.16985388310387434, 1.2668017464211185, 0.44836736037282166], 0.8149046237694272);
        AssertDraws(moved["e"], [1.3916245880394384, 1.3737788856176407, 1.4571713721805626, 1.6241530139673168], 1.4902858696374182);
    }

    [Fact]
    public async Task TheSameSeedGivesTheSameDrawsForAnyNumberOfThreads()
    {
        var runs = new List<ResampledPosterior>();
        foreach (var threads in (int[])[1, 2, 4])
        {
            var model = new Model();
            var center = model.Parameter("c", new Normal(0, 1));
            model.Observe("x", new Normal(center, 1), [0.3, -0.2, 0.4]);
            var fit = model.Sample(new NutsOptions(50) { Chains = 4, Warmup = 50, Draws = 50, MaxDegreeOfParallelism = threads },
                cancellationToken: Token);
            var (group, weighted) = Expand(fit);
            runs.AddRange(await Task.WhenAll(Enumerable.Range(0, threads)
                .Select(_ => Task.Run(() => group.ResampleAndMove(weighted, 2, cancellationToken: Token), Token))));
        }

        Assert.All(runs, run =>
        {
            Assert.Equal(Hash(runs[0]), Hash(run));
            Assert.Equal(runs[0].MoveDiagnostics, run.MoveDiagnostics);
            Assert.Equal(runs[0].MoveDiagnostics!.GetHashCode(), run.MoveDiagnostics!.GetHashCode());
        });
        Assert.Equal(7, runs.Count);

        static (UpdateModel Group, UpdatedPosterior Weighted) Expand(Posterior fit)
        {
            var group = fit.BeginUpdate();
            group.Observe("y", new Normal(group.Parameter("e", new Normal(group.Retain("c"), 1)), 0.1), [1.5]);
            return (group, group.Update(2, cancellationToken: Token));
        }
    }

    [Fact]
    public void AnotherSeedGivesOtherDrawsAndSettings()
    {
        var (group, weighted) = FixedExample();
        var first = group.ResampleAndMove(weighted, 1, seed: 1, cancellationToken: Token);
        var second = group.ResampleAndMove(weighted, 1, seed: 2, cancellationToken: Token);
        Assert.NotEqual(Hash(first), Hash(second));
        Assert.NotEqual(first.MoveDiagnostics, second.MoveDiagnostics);
        Assert.NotEqual(Tuning(first).Scales, Tuning(second).Scales);
    }

    [Fact]
    public void MovesThatAreAllRefusedGiveCopiesAndKeepTheWarning()
    {
        var prior = Prior(51, 1);
        var group = prior.BeginUpdate();
        var value = Update(group, 0)["e"].Draws()[0];

        // The log likelihood is finite at the draw itself, and has no value one rounding step away.
        group = prior.BeginUpdate();
        var weighted = Update(group, value);
        Assert.True(weighted.UpdateDiagnostics.RefitRecommended);
        Assert.False(weighted.UpdateDiagnostics.EarlierWeightFailure);
        var moved = group.ResampleAndMove(weighted, 3, cancellationToken: Token);
        var tuning = Tuning(moved);
        Assert.False(tuning.Succeeded);
        Assert.StartsWith("Tuning found no step size that moves every new parameter.", tuning.Warning, StringComparison.Ordinal);
        Assert.Equal(0, moved.MoveDiagnostics!.MeanAcceptance);
        Assert.Equal([value], moved["e"].Draws());
        Assert.True(moved.UpdateDiagnostics.RefitRecommended);
        var next = moved.Reweight(_ => 0, cancellationToken: Token);
        Assert.True(next.UpdateDiagnostics.EarlierWeightFailure);
        Assert.True(next.UpdateDiagnostics.RefitRecommended);

        static UpdatedPosterior Update(UpdateModel group, double center)
        {
            group.Retain("c");
            var gap = group.Parameter("e", new Normal(0, 1)) - center;
            group.AddLogLikelihood(center == 0 ? 0 * gap : Functions.Log(1e-300 - (gap * gap)));
            return group.Update(cancellationToken: Token);
        }
    }

    // In three quarters of the fitted rows, the prior is narrower than one rounding step, so no step size moves e there.
    // The first run is stuck with seeds 1 and 4 but not with seed 3. A second parameter can move in every row.
    [Theory]
    [InlineData(3, false)]
    [InlineData(1, false)]
    [InlineData(4, false)]
    [InlineData(3, true)]
    [InlineData(4, true)]
    public void RunsThatNeverMoveDoNotShrinkTheStepSizeOfTheOthers(ulong seed, bool second)
    {
        var prior = Prior(seed, 400);
        var cut = prior["c"].Draws().Order().ElementAt(300);
        var group = prior.BeginUpdate();
        var center = group.Retain("c");
        var stuck = Functions.Logistic(1e6 * (cut - center));
        // In the other rows its standard deviation is 0.01, far below its spread over all rows.
        group.Parameter("e", new Normal(3 + center, 0.01 * Functions.Exp(-50 * stuck)));
        if (second)
        {
            group.Parameter("f", new Normal(0, 1));
        }

        var weighted = group.Update(cancellationToken: Token);
        var moved = group.ResampleAndMove(weighted, 5, cancellationToken: Token);
        Assert.False(Tuning(moved).Succeeded);
        Assert.InRange(Tuning(moved).Scales[0].Value, 0.005, 0.02);
        Assert.StartsWith("Tuning found no step size", Tuning(moved).Warning, StringComparison.Ordinal);
        double[] centers = moved["c"].Draws(), before = weighted["e"].Draws(), after = moved["e"].Draws();
        var free = Enumerable.Range(0, moved.Draws).Where(i => centers[i] > cut).ToArray();
        Assert.NotEmpty(free);
        Assert.InRange(free.Average(i => Math.Abs(after[i] - before[moved.Ancestors[i]])), 0.003, 0.03);
    }

    // No events in a new group, with an exposure of 10,000. The posterior of its log rate e lies near -8, far below every
    // weighted draw. The tuning runs get there, but their step size is far too large for the steep slope at the starts.
    [Fact]
    public void RecordedMovesThatLeaveTheDrawsInPlaceAreAFailure()
    {
        var group = Prior(3, 1000).BeginUpdate();
        var effect = group.Parameter("e", new Normal(group.Retain("c"), 1));
        group.AddLogLikelihood(-10_000 * Functions.Exp(effect));
        var weighted = group.Update(cancellationToken: Token);
        Assert.True(weighted.UpdateDiagnostics.RefitRecommended);
        var moved = group.ResampleAndMove(weighted, 10, cancellationToken: Token);
        double[] before = weighted["e"].Draws(), after = moved["e"].Draws();
        Assert.InRange(after.Where((value, i) => value == before[moved.Ancestors[i]]).Count(), 501, 1000);
        Assert.False(Tuning(moved).Succeeded);
        Assert.Contains("Refit the model with the new parameters", Tuning(moved).Warning, StringComparison.Ordinal);

        // Another update cannot lose the failed check.
        Assert.True(moved.UpdateDiagnostics.RefitRecommended);
        var next = moved.Reweight(_ => 0, cancellationToken: Token);
        Assert.True(next.UpdateDiagnostics.WeightCheck.Passed);
        Assert.True(next.UpdateDiagnostics.EarlierWeightFailure);
        Assert.True(next.UpdateDiagnostics.RefitRecommended);
        Assert.True(next.Reweight(_ => 0, cancellationToken: Token).UpdateDiagnostics.RefitRecommended);
    }

    // In the rows below the cut, the prior is narrower than one rounding step, so those draws never move, and no other row
    // takes them. With this seed, at most one tuning run starts in such a row, so only the recorded sweeps can show it.
    [Theory]
    [InlineData(2, 140, false)]
    [InlineData(2, 80, true)]
    public void MoreThanAQuarterOfTheDrawsInPlaceIsAFailure(ulong seed, int stuck, bool succeeded)
    {
        var prior = Prior(seed, 400);
        var ordered = prior["c"].Draws().Order().ToArray();
        var group = prior.BeginUpdate();
        var center = group.Retain("c");
        var below = Functions.Logistic(1e12 * ((0.5 * (ordered[stuck - 1] + ordered[stuck])) - center));
        group.Parameter("e", new Normal(3 + center, 0.01 * Functions.Exp(-50 * below)));
        var weighted = group.Update(cancellationToken: Token);
        var moved = group.ResampleAndMove(weighted, 5, cancellationToken: Token);
        double[] before = weighted["e"].Draws(), after = moved["e"].Draws();
        Assert.Equal(stuck, after.Where((value, i) => value == before[moved.Ancestors[i]]).Count());
        Assert.Equal(800, Tuning(moved).Transitions);
        Assert.Equal(succeeded, Tuning(moved).Succeeded);
        Assert.Equal(succeeded, Tuning(moved).Warning is null);
    }

    // At a depth of one, a single sweep that works keeps about a sixth of the draws in place.
    [Fact]
    public void OneShortSweepThatWorksIsNoFailure()
    {
        var group = Prior(57).BeginUpdate();
        group.Parameter("e", new Normal(group.Retain("c"), 1));
        var weighted = group.Update(cancellationToken: Token);
        var moved = group.ResampleAndMove(weighted, 1, maxDepth: 1, cancellationToken: Token);
        double[] before = weighted["e"].Draws(), after = moved["e"].Draws();
        Assert.InRange(after.Where((value, i) => value == before[moved.Ancestors[i]]).Count() / (double)Draws, 0.1, 0.25);
        Assert.True(Tuning(moved).Succeeded);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(10)]
    [InlineData(4000)]
    public void EveryStartIsADrawForAnyRandomOffset(int draws)
    {
        // The largest value below one. Added to 7, it rounds to 8.
        foreach (var offset in (double[])[0, 0.5, Math.BitDecrement(1.0)])
        {
            Assert.All(Enumerable.Range(0, MoveTuning.Runs), run =>
                Assert.InRange(MoveTuning.StartIndex(run, offset, draws), run * draws / MoveTuning.Runs, draws - 1));
        }
    }

    [Fact]
    public void OneDrawCanStillBeMoved()
    {
        var group = Prior(52, 1).BeginUpdate();
        group.Retain("c");
        group.Observe("y", new Normal(group.Parameter("e", new Normal(0, 1)), 0.1), [0.5]);
        var weighted = group.Update(cancellationToken: Token);
        var moved = group.ResampleAndMove(weighted, 5, cancellationToken: Token);
        Assert.True(Tuning(moved).Succeeded);
        Assert.Contains("same draw", Tuning(moved).Warning, StringComparison.Ordinal);
        Assert.NotEqual(weighted["e"].Draws(), moved["e"].Draws());
        Assert.InRange(Tuning(moved).Scales[0].Value, 0.06, 0.16);
        Assert.True(moved.UpdateDiagnostics.RefitRecommended);
    }

    // The same model with a fixed step size, which nothing tunes. At 0.1 every draw moves. At 0.5 and 1 none does.
    [Theory]
    [InlineData(0.1, false)]
    [InlineData(0.5, true)]
    [InlineData(1, true)]
    public void AFixedStepThatLeavesTheDrawsInPlaceKeepsTheFailedWeightCheck(double step, bool copies)
    {
        var group = Prior(3, 1000).BeginUpdate();
        var effect = group.Parameter("e", new Normal(group.Retain("c"), 1));
        group.AddLogLikelihood(-10_000 * Functions.Exp(effect));
        var weighted = group.Update(cancellationToken: Token);
        Assert.True(weighted.UpdateDiagnostics.RefitRecommended);
        var moved = group.ResampleAndMove(weighted, 10, step, cancellationToken: Token);
        double[] before = weighted["e"].Draws(), after = moved["e"].Draws();
        Assert.Equal(copies ? 1000 : 0, after.Where((value, i) => value == before[moved.Ancestors[i]]).Count());
        foreach (var draws in new[] { moved, SavedPosteriorFiles.Reload(moved) })
        {
            var next = draws.Reweight(_ => 0, cancellationToken: Token);
            Assert.True(next.UpdateDiagnostics.WeightCheck.Passed);
            Assert.Equal(copies, next.UpdateDiagnostics.EarlierWeightFailure);
            Assert.Equal(copies, next.UpdateDiagnostics.RefitRecommended);
        }
    }

    [Fact]
    public void NoValidStartThrowsAndLeavesTheWeightedDraws()
    {
        var group = Prior(53, 50).BeginUpdate();
        group.AddLogLikelihood(1 / (1 + Functions.Exp(group.Parameter("e", new Normal(800, 1)))));
        var weighted = group.Update(cancellationToken: Token);
        var before = weighted.UpdateDiagnostics;
        var error = Assert.Throws<InvalidOperationException>(() => group.ResampleAndMove(weighted, 1, cancellationToken: Token));
        Assert.Contains("No finite conditional starting state", error.Message, StringComparison.Ordinal);
        Assert.Same(before, weighted.UpdateDiagnostics);
    }

    [Fact]
    public void AnEarlierFailureOfTheWeightsStaysAfterTuning()
    {
        var failed = Prior(54).Reweight(draw => 60 * draw["c"], cancellationToken: Token);
        Assert.True(failed.UpdateDiagnostics.RefitRecommended);
        var group = failed.Resample(cancellationToken: Token).BeginUpdate();
        group.Retain("c");
        group.Parameter("e", new Normal(0, 1));
        var weighted = group.Update(cancellationToken: Token);
        Assert.True(weighted.UpdateDiagnostics.EarlierWeightFailure);
        var moved = group.ResampleAndMove(weighted, 1, cancellationToken: Token);
        Assert.True(Tuning(moved).Succeeded);
        Assert.True(moved.UpdateDiagnostics.EarlierWeightFailure);
        Assert.True(moved.Reweight(_ => 0, cancellationToken: Token).UpdateDiagnostics.EarlierWeightFailure);
    }

    [Fact]
    public void CancellationStopsTheCall()
    {
        var (group, weighted) = FixedExample();
        Assert.Throws<OperationCanceledException>(() =>
            group.ResampleAndMove(weighted, 1, cancellationToken: new CancellationToken(true)));
    }

    // With new states, every transition would allocate at least two: where it starts and where a step ends.
    [Fact]
    public void MoreSweepsAllocateLessThanOneStateForEachTransition()
    {
        var (group, weighted) = WideExample();
        var transitions = 20 * weighted.Draws;
        var extra = Bytes(21) - Bytes(1);
        Assert.True(extra < transitions * StateBytes, $"{transitions} more transitions allocated {extra} more bytes.");

        long Bytes(int moves) => AllocationCounter.Allocated(
            () => group.ResampleAndMove(weighted, moves, 0.1, maxDepth: 3, cancellationToken: Token));
    }

    // At this depth each of the eight runs keeps at most four states for each of the three masses, so 96 in all. New
    // states for the 800 transitions would be at least 1600. The limit leaves room for the rest of the call.
    [Fact]
    public void TuningAllocatesLessThanOneStateForEachTransition()
    {
        var (group, weighted) = WideExample();
        Assert.Equal(800, Tuning(Move()).Transitions);
        Assert.InRange(AllocationCounter.Allocated(Move), 1, 800 * StateBytes);

        ResampledPosterior Move() => group.ResampleAndMove(weighted, 1, maxDepth: 1, cancellationToken: Token);
    }

    private const int WideCoordinates = 16;

    // A state holds a position, a momentum and a gradient, each twice.
    private const long StateBytes = 6 * sizeof(double) * WideCoordinates;

    private static (UpdateModel Group, UpdatedPosterior Weighted) WideExample()
    {
        var group = Prior(58, 10).BeginUpdate();
        var center = group.Retain("c");
        for (var i = 0; i < WideCoordinates; i++)
        {
            group.Parameter($"e{i}", new Normal(center, 1));
        }

        return (group, group.Update(cancellationToken: Token));
    }

    private static PriorDraws Prior(ulong seed, int draws = Draws)
    {
        var model = new Model();
        model.Parameter("c", new Normal(0, 1));
        return model.SamplePrior(draws, seed, Token);
    }

    private static (UpdateModel Group, UpdatedPosterior Weighted) FixedExample()
    {
        var group = Prior(55, 200).BeginUpdate();
        group.Observe("y", new Normal(group.Parameter("e", new Normal(group.Retain("c"), 1)), 0.1), [1.5]);
        return (group, group.Update(2, cancellationToken: Token));
    }

    private static MoveTuning Tuning(ResampledPosterior moved) => Assert.IsType<MoveTuning>(moved.MoveDiagnostics?.Tuning);

    private static string Hash(ResampledPosterior moved)
    {
        double[] values = [.. moved["c"].Draws(), .. moved["e"].Draws()];
        return Convert.ToHexStringLower(SHA256.HashData(values.SelectMany(BitConverter.GetBytes).ToArray()));
    }

    private static void AssertDraws(VariableDraws variable, double[] firstAndLast, double mean)
    {
        var draws = variable.Draws();
        Assert.Equal(firstAndLast, [draws[0], draws[1], draws[^2], draws[^1]], (a, b) => Math.Abs(a - b) < 1e-9);
        Assert.Equal(mean, draws.Average(), 1e-9);
    }

    private static void AssertMoments(VariableDraws variable, double mean, double deviation) =>
        AssertMoments(variable.Draws(), mean, deviation);

    private static void AssertMoments(double[] values, double mean, double deviation)
    {
        var center = values.Average();
        var spread = Math.Sqrt(values.Sum(value => (value - center) * (value - center)) / (values.Length - 1));
        Assert.InRange((center - mean) / deviation, -MeanBound, MeanBound);
        Assert.InRange(spread / deviation, 1 - DeviationBound, 1 + DeviationBound);
    }

    // wide ~ N(0, 1), narrow ~ N(0, 1) and 0.7 ~ N(narrow, 0.01), without the constants.
    private sealed class WideAndNarrow : ILogDensity
    {
        public int CoordinateCount => 2;

        public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
        {
            var error = (0.7 - position[1]) / 0.01;
            gradient[0] = -position[0];
            gradient[1] = -position[1] + (error / 0.01);
            return -0.5 * ((position[0] * position[0]) + (position[1] * position[1]) + (error * error));
        }
    }
}
