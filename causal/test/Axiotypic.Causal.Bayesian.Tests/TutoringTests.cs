// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using Axiotypic.Causal.Modeling;
using Axiotypic.DataFrames;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Causal.Bayesian;

public sealed class TutoringTests
{
    [Fact]
    [Trait("Tier", "Slow")]
    public void EveryDrawUsesPairedPredictionsAndBothMomentsAgreeWithNumericalIntegration()
    {
        using var file = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "ReferenceValues", "tutoring.json")));
        var example = file.RootElement.GetProperty("cases")[0];
        var comparison = Compare(example.GetProperty("data"));
        var prior = example.GetProperty("prior");
        var normal = new Normal(prior.GetProperty("mean").GetDouble(), prior.GetProperty("standardDeviation").GetDouble());
        var options = new NutsOptions(8128) { Chains = 4, Warmup = 500, Draws = 1000 };
        var output = TestContext.Current.TestOutputHelper;
        output?.WriteLine($"Seed {options.Seed}.");
        var result = comparison.SampleLogistic(normal, options, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Same(comparison, result.Comparison);
        Assert.Same(comparison.Plan.Report, result.Report);
        Assert.Equal(ModelResult.Pass, result.Report.Result);
        var posterior = result.Posterior;
        Assert.Same(comparison.Plan.Specification.Design.Schema, posterior["beta"].Schema);
        Assert.Same(posterior.Sampler, result.SamplerDiagnostics);
        Assert.Equal(options, posterior.Options);
        Assert.Equal(0, posterior.Divergences);
        Assert.Equal(0, posterior.MaximumDepthHits);
        var sampling = posterior.CheckSampling(null, TestContext.Current.CancellationToken);
        Assert.True(sampling.Passed, sampling.ToString());
        Assert.True(posterior["difference"].IsDeterministic);
        CheckDraws(posterior);

        var rows = result.Summary;
        Assert.Equal([EffectMeasure.ControlProbability, EffectMeasure.TreatedProbability, EffectMeasure.ProbabilityDifference],
            rows.Select(row => row.Measure));
        Assert.All(rows, row =>
        {
            Assert.Equal("tutoring = 1", row.Treated);
            Assert.Equal("tutoring = 0", row.Control);
            Assert.Equal("All 200 training rows, equally weighted", row.Target);
        });
        Assert.Equal(posterior["control"].Draws().Average(), rows[0].Value, 1e-12);
        Assert.Equal(posterior["treated"].Draws().Average(), rows[1].Value, 1e-12);
        var difference = posterior["difference"];
        Assert.Equal(difference.Draws().Average(), rows[2].Value, 1e-12);
        Assert.Equal(EffectInterval.None, rows[0].Interval);
        Assert.Equal(EffectInterval.None, rows[1].Interval);
        Assert.Equal(EffectInterval.Credible, rows[2].Interval);
        Assert.Equal(difference.Quantile(0.025), rows[2].Lower!.Value, 1e-12);
        Assert.Equal(difference.Quantile(0.975), rows[2].Upper!.Value, 1e-12);

        // A summary of the same draws has the same limits and says how it chose them. Its tail of (1 - 0.95) / 2 is not
        // exactly 0.025 in double precision, so the last digit can differ.
        var central = difference.Summary(0, 0.95, TestContext.Current.CancellationToken);
        Assert.Equal(central.Lower, rows[2].Lower!.Value, 1e-12);
        Assert.Equal(central.Upper, rows[2].Upper!.Value, 1e-12);
        Assert.Equal((0.95, SummaryInterval.Central, QuantileMethod.Linear),
            (central.IntervalLevel, central.IntervalKind, central.QuantileMethod));
        Assert.Contains("central 95% credible interval", result.ToString(), StringComparison.Ordinal);
        Assert.Contains("(Linear)", result.ToString(), StringComparison.Ordinal);

        // The integration reference fixes the two comparisons and their simultaneous tolerance.
        double multiple = example.GetProperty("comparison").GetProperty("multiple").GetDouble();
        var chains = difference.ByChain();
        CheckMoment("difference", chains);
        CheckMoment("differenceSquared", [.. chains.Select(chain => chain.Select(x => x * x).ToArray())]);

        void CheckMoment(string name, IReadOnlyList<double[]> values)
        {
            var reference = example.GetProperty(name);
            double[] draws = [.. values.SelectMany(chain => chain)];
            double mean = Stats.Mean<double>(draws);
            double size = ChainDiagnostics.EffectiveSampleSize(values);
            double rHat = ChainDiagnostics.RankNormalizedRHat(values);
            double error = Stats.StandardDeviation<double>(draws) / Math.Sqrt(size);
            double bound = reference.GetProperty("meanBound").GetDouble();
            double combined = Math.Sqrt(error * error + bound * bound);
            double distance = Math.Abs(mean - reference.GetProperty("mean").GetDouble()) / combined;
            output?.WriteLine($"{name} mean {mean}, ESS {size}, R-hat {rHat}, distance {distance} combined errors.");
            Assert.True(double.IsFinite(size) && size > 0);
            Assert.InRange(rHat, 0, 1.01);
            Assert.InRange(distance, 0, multiple);
        }
    }

    private static void CheckDraws(Posterior posterior)
    {
        // Each stratum has 100 students. The four cell logits follow directly from the interaction formula.
        for (int chain = 0; chain < posterior.Chains; chain++)
        {
            for (int i = 0; i < posterior.Draws; i++)
            {
                var draw = posterior.GetDraw(chain, i);
                double intercept = draw["beta", 0];
                double treatment = draw["beta", 1];
                double prior = draw["beta", 2];
                double interaction = draw["beta", 3];
                double control = (Probability(intercept) + Probability(intercept + prior)) / 2;
                double treated = (Probability(intercept + treatment) + Probability(intercept + treatment + prior + interaction)) / 2;
                Assert.Equal(control, draw["control"], 1e-12);
                Assert.Equal(treated, draw["treated"], 1e-12);
                Assert.Equal(treated - control, draw["difference"], 1e-12);
            }
        }

        static double Probability(double logOdds) => 1 / (1 + Math.Exp(-logOdds));
    }

    private static OutcomeComparison Compare(JsonElement data)
    {
        var builder = new DagBuilder();
        var prior = builder.Observed("prior");
        var tutoring = builder.Observed("tutoring");
        var passed = builder.Observed("passed");
        var graph = builder.Arrow(prior, tutoring).Arrow(prior, passed).Arrow(tutoring, passed).Build();
        var counts = data.GetProperty("total");
        var rows = (from cell in Enumerable.Range(0, counts.GetArrayLength())
                    from row in Enumerable.Range(0, counts[cell].GetInt32())
                    select (Prior: data.GetProperty("prior")[cell].GetInt32(),
                        Tutoring: data.GetProperty("tutoring")[cell].GetInt32(),
                        Passed: row < data.GetProperty("passed")[cell].GetInt32() ? 1 : 0)).ToArray();
        DataFrame students = [
            Series.Create(rows.Select(r => r.Prior).ToArray(), name: "prior"),
            Series.Create(rows.Select(r => r.Tutoring).ToArray(), name: "tutoring"),
            Series.Create(rows.Select(r => r.Passed).ToArray(), name: "passed")
        ];
        var terms = Formula.Continuous<int>("tutoring") * Formula.Continuous<int>("prior");
        var recipe = Formula.Bernoulli("passed").On(Formula.Intercept + terms);
        var binding = graph.TotalEffect(tutoring, passed).AdjustFor(prior).BindOutcome(recipe, students);
        return binding.RequirePlan().Compare(treated: 1, control: 0);
    }
}
