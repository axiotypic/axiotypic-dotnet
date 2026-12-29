// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian.Samples.Simulations;

public sealed class SimulationTests
{
    [Fact]
    public void CalibrationGeneratorMatchesTheJointLaw()
    {
        // E[p] = 1/4, E[p^2] = 1/12 and E[k | p] = 4p. Integrating
        // Binomial(4, p) against Beta(2, 6) gives probabilities below.
        const int count = 20000;
        var data = Enumerable.Range(0, count).Select(i => Generator.Generate(Scenario.Calibration, (ulong)i)).ToArray();
        Assert.InRange(data.Average(x => x.Truth), 0.244, 0.256);
        Assert.InRange(data.Average(x => x.Truth * x.Truth), 0.079, 0.088);
        Assert.InRange(data.Average(x => x.Truth * x.Successes[0]), 0.314, 0.352);
        int[] weights = [126, 112, 63, 24, 5];
        for (var k = 0; k < weights.Length; k++)
        {
            var frequency = data.Count(x => x.Successes[0] == k) / (double)count;
            Assert.InRange(Math.Abs(frequency - (weights[k] / 330.0)), 0, 0.016);
        }
    }

    [Fact]
    public void TiesUseAllAndOnlyTheTiedPositions()
    {
        var ranks = Enumerable.Range(0, 3000).Select(i => Experiments.Rank(1, [0, 1, 1, 2], (ulong)i)).ToArray();
        Assert.All(ranks, rank => Assert.InRange(rank, 1, 3));
        for (var rank = 1; rank <= 3; rank++)
        {
            Assert.InRange(ranks.Count(x => x == rank), 860, 1140);
        }

        Assert.Throws<InvalidOperationException>(() => Experiments.Rank(1, [double.NaN], 1));
    }

    [Fact]
    public void EnumerationAccountsForShrinkageAndWeakInformation()
    {
        var regular = Experiments.Exact(0.3, 12);
        var weak = Experiments.Exact(0.60, 2);
        // The posterior mean is (2 + k) / (8 + n). Only two successes
        // put 0.60 in the central interval, with probability 0.60 squared.
        Assert.Equal(-0.02, regular.Bias, 12);
        Assert.Equal(-0.28, weak.Bias, 12);
        Assert.True(weak.Width > regular.Width);
        Assert.Equal(0.36, weak.Coverage, 12);
    }

    [Fact]
    public void TutoringSeparatesWhoReceivesHelpFromHowTheyRespond()
    {
        var random = Generator.Tutoring(new Philox(31), false, false);
        var targeted = Generator.Tutoring(new Philox(31), true, false);
        var curved = Generator.Tutoring(new Philox(31), true, true);
        Assert.Equal(random.Probabilities.ToArray(), targeted.Probabilities.ToArray());
        Assert.Equal(random.Truth, targeted.Truth);
        Assert.True(targeted.Trials[1] > random.Trials[1]);
        Assert.True(targeted.Trials[5] < random.Trials[5]);
        Assert.Equal(targeted.Trials.ToArray(), curved.Trials.ToArray());
        Assert.True(curved.Probabilities[2] > targeted.Probabilities[2]);
        Assert.True(curved.Probabilities[3] > targeted.Probabilities[3]);
        Assert.Equal(targeted.Probabilities[5], curved.Probabilities[5]);
    }

    [Fact(Explicit = true)]
    [Trait("Tier", "Acceptance")]
    public void FullExperimentChecksRecoveryAndDetectsBothBrokenFits()
    {
        var results = Experiments.Run(Experiments.Plan(true), Candidates.Rate, Candidates.Tutoring,
            TestContext.Current.CancellationToken);
        Assert.All(results, row => Assert.Equal(Outcome.Completed, row.Outcome));
        foreach (var scenario in new[] { Scenario.Recovery, Scenario.Weak })
        {
            var rows = results.Where(r => r.Job.Id.Scenario == scenario).ToArray();
            Assert.Equal(Experiments.RecoveryCount, rows.Length);
            var data = rows[0].Job.Data;
            var exact = Experiments.Exact(data.Truth, data.Trials[0]);
            var actual = Report.Recovery(rows);
            Assert.InRange(Math.Abs(actual.Bias - exact.Bias), 0, 0.045);
            Assert.InRange(Math.Abs(actual.Width - exact.Width), 0, 0.04);
            Assert.InRange(Math.Abs(actual.Coverage - exact.Coverage), 0, 0.13);
        }

        var (lower, upper) = Experiments.Limits(Experiments.CalibrationCount);
        foreach (var candidate in new[] { Candidate.Rate, Candidate.IgnoreData, Candidate.OmitJacobian })
        {
            var group = results.Where(r => r.Job.Id.Scenario == Scenario.Calibration && r.Job.Id.Candidate == candidate)
                .Select(r => r.Estimate!).ToArray();
            Assert.Equal(Experiments.CalibrationCount, group.Length);
            Assert.Equal(candidate == Candidate.OmitJacobian, Outside(group.Select(x => x.ParameterRank!.Value)));
            if (candidate != Candidate.OmitJacobian)
            {
                Assert.Equal(candidate == Candidate.IgnoreData, Outside(group.Select(x => x.LikelihoodRank!.Value)));
            }
        }

        bool Outside(IEnumerable<int> ranks) => Experiments.Histogram(ranks).Any(n => n < lower || n > upper);
    }
}
