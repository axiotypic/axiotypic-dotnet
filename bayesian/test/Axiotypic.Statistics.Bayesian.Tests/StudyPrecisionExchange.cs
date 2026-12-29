// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Modeling.Plans;
using static Axiotypic.Statistics.Bayesian.ReplicationFixture;
using static Axiotypic.Statistics.Bayesian.StudyPrecisionFixture;

namespace Axiotypic.Statistics.Bayesian;

// Each writer fits both studies. The other process loads the plan, records and posteriors, verifies
// the stored single-study errors and recomputes the independent product and chain jackknife.
internal static class StudyPrecisionExchange
{
    internal static void Save(string folder)
    {
        var plan = Plan();
        using (var file = File.Create(Path.Combine(folder, "precision.plan.json")))
        {
            plan.Save(file);
        }

        var first = FitStudy(BindStudy(plan, false, OriginalSeed, null));
        var second = FitStudy(BindStudy(plan, true, ReplicationSeed, first.Record));
        SaveStudy("original", first.Record, first.Fit.Draws!);
        SaveStudy("replication", second.Record, second.Fit.Draws!);
        File.WriteAllBytes(Path.Combine(folder, "precision.bits"), Results(first.Record, first.Fit.Draws!, second.Record, second.Fit.Draws!));

        void SaveStudy(string name, RunRecord record, Posterior draws)
        {
            using var run = File.Create(Path.Combine(folder, name + ".run"));
            using var file = File.Create(Path.Combine(folder, name + ".posterior"));
            record.Save(run);
            draws.Save(file);
        }
    }

    internal static void Check(string folder)
    {
        var bytes = File.ReadAllBytes(Path.Combine(folder, "precision.plan.json"));
        using var stream = new MemoryStream(bytes);
        var plan = AnalysisPlan.Load(stream);
        using var expected = new MemoryStream();
        Plan().Save(expected);
        Assert.Equal(expected.ToArray(), bytes);
        var (first, a) = Read("original");
        var (second, b) = Read("replication");
        Assert.Equal(File.ReadAllBytes(Path.Combine(folder, "precision.bits")), Results(first, a, second, b));

        (RunRecord, Posterior) Read(string name)
        {
            using var run = File.OpenRead(Path.Combine(folder, name + ".run"));
            using var file = File.OpenRead(Path.Combine(folder, name + ".posterior"));
            var record = RunRecord.Load(run);
            Assert.Empty(PlanDifference.Find(plan, record.Plan));
            return (record, ParameterDraws.Load<Posterior>(file));
        }
    }

    private static byte[] Results(RunRecord first, Posterior a, RunRecord second, Posterior b)
    {
        var change = StudyPrecision.Independent(first, a, second, b, Method);
        Assert.Null(change.Restriction);
        Assert.True(change.MeetsTolerances);
        double[] values = [.. Study(first, a), .. Study(second, b), change.Positive.Estimate, change.Positive.MonteCarloStandardError,
            change.Lower.Estimate, change.Lower.MonteCarloStandardError, change.Upper.Estimate, change.Upper.MonteCarloStandardError];
        return [.. values.SelectMany(BitConverter.GetBytes)];

        static double[] Study(RunRecord record, Posterior posterior)
        {
            var details = record.Effect(Method, ContrastId).Details;
            var theta = posterior["theta"];
            var positive = theta.ProbabilityPrecision(x => x > 0);
            var lower = theta.QuantilePrecision(0.025);
            var upper = theta.QuantilePrecision(0.975);
            return [.. Check("positive", positive), .. Check("lower", lower), .. Check("upper", upper)];

            double[] Check(string name, MonteCarloPrecision precision)
            {
                Assert.Null(precision.Failure);
                Assert.True(details.TryGetNumber(name, out var estimate));
                Assert.True(details.TryGetNumber(name + "Mcse", out var error));
                Assert.Equal(precision.Estimate, estimate);
                Assert.Equal(precision.MonteCarloStandardError, error);
                return [estimate, error];
            }
        }
    }
}
