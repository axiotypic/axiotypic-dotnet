// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Plans;
using static Axiotypic.Statistics.Bayesian.ReplicationSimulation;
using static Axiotypic.Statistics.Bayesian.StudyPrecisionFixture;

namespace Axiotypic.Statistics.Bayesian;

public sealed class StudyPrecisionCalibrationTests
{
    // Prespecified as in PrecisionCalibrationTests. With 31 degrees of freedom this allows for uncertain
    // tail errors and noisy chain jackknives, while clearly distinguishing a single fit from an average of 32.
    private const double MinimumRatio = 0.5;
    private const double MaximumRatio = 2;

    [Fact(Explicit = true)]
    [Trait("Tier", "Acceptance")]
    public void StudyAndChangeErrorsMatchTheSpreadOfAllIndependentFitPairs()
    {
        var schedule = Schedule();
        Assert.True(Disjoint(schedule));
        var plan = Plan();
        var measured = new Dictionary<ulong, (RunRecord Record, StudyPrecisionFit Fit)>();
        // Supply fresh fits from the adapters to the unchanged release harness. Its product calculation,
        // failure retention, diagnostic gates, seeds and twelve reference checks remain independent of ours.
        var repeats = schedule.Select(pair => Run(pair, (_, options) =>
        {
            var replication = options.Seed == pair.Replication;
            var parent = replication ? measured[pair.Original].Record : null;
            var result = FitStudy(BindStudy(plan, replication, options.Seed, parent));
            measured.Add(options.Seed, result);
            return result.Fit.Draws ?? throw new InvalidOperationException(result.Fit.Outcome.Reason);
        })).ToArray();

        Assert.Equal(Repeats, repeats.Length);
        Assert.All(repeats, repeat => Assert.True(repeat.Failure is null, $"Seed {repeat.Original.Seed}: {repeat.Failure}"));
        var checks = Screen(repeats);
        Assert.Equal(12, checks.Length);
        Assert.All(checks, check => Assert.True(check.Decision == "Pass", check.ToString()));

        var results = schedule.Select(pair =>
        {
            var a = measured[pair.Original];
            var b = measured[pair.Replication];
            var change = StudyPrecision.Independent(a.Record, a.Fit.Draws, b.Record, b.Fit.Draws, Method);
            Assert.Null(change.Restriction);
            return new[] { a.Fit.Precision!, b.Fit.Precision!, change };
        }).ToArray();

        for (var cohort = 0; cohort < 3; cohort++)
        {
            var reports = results.Select(row => row[cohort]).ToArray();
            Check(cohort * 4 + 1, reports.Select(x => x.Positive).ToArray());
            Check(cohort * 4 + 2, reports.Select(x => x.Lower).ToArray());
            Check(cohort * 4 + 3, reports.Select(x => x.Upper).ToArray());
        }

        void Check(int index, StudyError[] errors)
        {
            var check = checks[index];
            for (var i = 0; i < Repeats; i++)
            {
                Assert.True(errors[i].Failure is null, $"{check.Target}, pair {schedule[i]}: {errors[i].Failure}");
                Assert.Equal(repeats[i].Values[index], errors[i].Estimate, 1e-12);
            }

            var rms = Math.Sqrt(errors.Average(error => error.MonteCarloStandardError * error.MonteCarloStandardError));
            var message = $"{check.Target} RMS {rms}, spread {check.Spread}, error of average {check.Error}";
            TestContext.Current.TestOutputHelper?.WriteLine(message);
            Assert.True(rms / check.Spread is >= MinimumRatio and <= MaximumRatio, message);
            Assert.Equal(check.Spread / Math.Sqrt(Repeats), check.Error);
        }
    }
}
