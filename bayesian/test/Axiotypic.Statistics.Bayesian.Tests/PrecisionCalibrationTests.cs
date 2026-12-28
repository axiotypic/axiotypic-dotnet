// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using static Axiotypic.Statistics.Bayesian.ReplicationSimulation;

namespace Axiotypic.Statistics.Bayesian;

public sealed class PrecisionCalibrationTests
{
    // Use phase 0 unchanged. Capture each fit before the harness reduces it to the independent checks.
    // The product of two posteriors has no single chain to which these errors could apply.
    [Fact(Explicit = true)]
    [Trait("Tier", "Acceptance")]
    public void SingleFitErrorsMatchTheSpreadOfSeparateFits()
    {
        var schedule = Schedule();
        Assert.True(Disjoint(schedule));
        var precisions = new Dictionary<ulong, MonteCarloPrecision[]>();
        var runs = schedule.Select(pair => Run(pair, Sample)).ToArray();
        Assert.All(runs, run =>
        {
            Assert.Null(run.Failure);
            Assert.Null(Problem(run.Original));
            Assert.Null(Problem(run.Replication));
        });
        Assert.Equal(2 * Repeats, precisions.Count);
        Check("original", [.. schedule.Select(pair => pair.Original)]);
        Check("replication", [.. schedule.Select(pair => pair.Replication)]);

        Posterior Sample(Model model, NutsOptions options)
        {
            var fit = ReplicationFixture.Sample(model, options);
            var theta = fit["theta"];
            precisions.Add(options.Seed,
            [
                theta.ProbabilityPrecision(x => x > 0),
                theta.QuantilePrecision(0.025),
                theta.QuantilePrecision(0.5),
                theta.QuantilePrecision(0.975),
                theta.StandardDeviationPrecision()
            ]);
            return fit;
        }

        void Check(string cohort, ulong[] seeds)
        {
            string[] names = ["probability", "lower", "median", "upper", "standard deviation"];
            for (var i = 0; i < names.Length; i++)
            {
                var label = $"{cohort} {names[i]}";
                var results = seeds.Select(seed => precisions[seed][i]).ToArray();
                for (var j = 0; j < Repeats; j++)
                {
                    Assert.True(results[j].Failure is null, $"{label}, seed {seeds[j]} failed with {results[j].Failure}");
                }

                var (_, spread, averageError) = Statistics([.. results.Select(x => x.Estimate)]);
                var rms = Math.Sqrt(results.Average(x => x.MonteCarloStandardError * x.MonteCarloStandardError));
                var message = $"{label}, seeds {seeds[0]} to {seeds[^1]}  RMS {rms}, spread {spread}, average error {averageError}";
                TestContext.Current.TestOutputHelper?.WriteLine(message);
                // 32 independent fits give only 31 degrees of freedom for each spread.
                // Allow a factor of two, still well below sqrt(32) for the error of the average.
                Assert.True(rms / spread is >= 0.5 and <= 2, message);
                Assert.Equal(spread / Math.Sqrt(Repeats), averageError);
            }
        }
    }
}
