// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.Json;
using Axiotypic.Modeling;
using static Axiotypic.Bayesian.BatchComparisonReference;

namespace Axiotypic.Bayesian;

/// <summary>Repeats the fits of the Workflow sample to measure how much one run can differ from the reference.</summary>
/// <remarks>The allowances in WorkflowTests come from the spreads that this test prints. It takes about a minute.</remarks>
public sealed class BatchComparisonSimulationTests(ITestOutputHelper output)
{
    private const int Runs = 200;
    private const int Draws = 2000;

    // The sample uses seeds below 300.
    private const ulong FirstSeed = 1_000_000;

    [Fact(Explicit = true)]
    [Trait("Tier", "Acceptance")]
    public void RepeatedFitsAverageToTheReferences()
    {
        var token = TestContext.Current.CancellationToken;
        var runs = new Dictionary<string, (double Value, double Expected)>[Runs];
        Parallel.For(0, Runs, new ParallelOptions { CancellationToken = token }, run =>
            runs[run] = Repeat(FirstSeed + (10 * (ulong)run), token));

        output.WriteLine("quantity, reference, average, standard deviation of one run");
        var failures = new List<string>();
        foreach (var name in runs[0].Keys)
        {
            var values = runs.Select(run => run[name].Value).ToArray();
            var expected = runs[0][name].Expected;
            var mean = values.Average();
            var deviation = Math.Sqrt(values.Sum(value => (value - mean) * (value - mean)) / (Runs - 1));
            var row = string.Create(CultureInfo.InvariantCulture, $"{name}, {expected:F5}, {mean:F5}, {deviation:F5}");
            output.WriteLine(row);
            // Five standard errors of the average. One draw in all the runs covers events that are too rare to occur.
            if (!(Math.Abs(mean - expected) <= (5 * deviation / Math.Sqrt(Runs)) + (1.0 / (Runs * 4 * Draws))))
            {
                failures.Add(row);
            }
        }

        Assert.Empty(failures);
    }

    private static Dictionary<string, (double Value, double Expected)> Repeat(ulong seed, CancellationToken token)
    {
        var values = new Dictionary<string, (double, double)>();
        foreach (var assignment in new[] { "original", "balanced" })
        {
            var expected = Assignment(assignment);
            var scores = new Dictionary<string, PredictiveScore>();
            foreach (var model in new[] { "common", "varying", "separate" })
            {
                scores[model] = Fit(assignment, model, seed, values, token);
                seed += 2;
            }

            Pair("varyingMinusCommon", scores["varying"], scores["common"]);
            Pair("separateMinusVarying", scores["separate"], scores["varying"]);
            // The first batch has one success and the ninth has five.
            foreach (var i in new[] { 0, 8 })
            {
                values[$"{assignment} separateMinusVarying batch {i + 1}"] = (
                    scores["separate"].Pointwise[i].Elpd - scores["varying"].Pointwise[i].Elpd,
                    expected.GetProperty("separate")[i].GetDouble() - Results.GetProperty("varying")[i].GetDouble());
            }

            void Pair(string name, PredictiveScore candidate, PredictiveScore reference)
            {
                var change = ModelComparison.Compare(reference, candidate);
                var pair = expected.GetProperty(name);
                values[$"{assignment} {name}"] = (change.ElpdDifference, pair.GetProperty("difference").GetDouble());
                values[$"{assignment} {name} error"] = (change.StandardError, pair.GetProperty("standardError").GetDouble());
            }
        }

        return values;
    }

    private static PredictiveScore Fit(string assignment, string name, ulong seed,
        Dictionary<string, (double Value, double Expected)> values, CancellationToken token)
    {
        var processes = Processes(assignment);
        var counts = Response.Binomial(Successes, Trials);
        var model = new Model();
        if (name == "varying")
        {
            var mean = model.Parameter("mean", new Beta(2, 2));
            model.Observe("y", BetaBinomial.FromMeanAndConcentration(mean, model.Parameter("size", new LogNormal(1, 1))), counts);
        }
        else if (name == "common")
        {
            model.Observe("y", new Binomial(model.Parameter("rate", new Beta(2, 2))), counts);
        }
        else
        {
            var a = model.Parameter("a", new Beta(2, 2));
            var b = model.Parameter("b", new Beta(2, 2));
            model.Deterministic("difference", Trials * (b - a));
            model.Observe("y", new Binomial(Functions.Gather(Functions.Concat(a, b), processes)), counts);
        }

        var target = model.Compile();
        var options = new NutsOptions(seed) { Chains = 4, Warmup = 500, Draws = Draws, MaxDegreeOfParallelism = 1 };
        var fit = target.Sample(options, cancellationToken: token);
        var draws = target.Simulate(fit, seed + 1, token);
        var score = target.LogLikelihood(fit, "y", token).Loo(token);

        var expected = Assignment(assignment);
        var check = expected.GetProperty("checks").GetProperty(name).GetProperty("posterior");
        var observed = Statistics(i => Successes[i]);
        Add("spread", draws.Probability(draw => At(draw).Spread >= observed.Spread), check.GetProperty("spread"));
        Add("gapAtLeast", draws.Probability(draw => At(draw).Gap >= observed.Gap), check.GetProperty("gapAtLeast"));
        Add("gapAtMost", draws.Probability(draw => At(draw).Gap <= observed.Gap), check.GetProperty("gapAtMost"));
        Add("meanGap", Enumerable.Range(0, 4 * Draws).Average(i => At(draws.GetDraw(i / Draws, i % Draws)).Gap) / 10,
            check.GetProperty("meanGap"));
        if (name == "separate")
        {
            Add("difference", fit["difference"].Summary().Mean, expected.GetProperty("expectedDifference"));
        }

        var scores = (name == "separate" ? expected : Results).GetProperty(name).EnumerateArray().Sum(value => value.GetDouble());
        values[$"{assignment} {name} elpd"] = (score.Elpd, scores);
        values[$"{assignment} {name} warnings"] = (score.WarningCount, 0);
        return score;

        void Add(string quantity, double value, JsonElement reference) =>
            values[$"{assignment} {name} {quantity}"] = (value, reference.GetDouble());

        (double Spread, double Gap) At(JointDraw draw) => Statistics(i => draw["y", i]);

        (double Spread, double Gap) Statistics(Func<int, double> value)
        {
            var rows = Enumerable.Range(0, Successes.Length).ToArray();
            var sum = rows.Sum(value);
            return ((rows.Length * rows.Sum(i => value(i) * value(i))) - (sum * sum),
                Math.Abs(rows.Sum(i => processes[i] == 1 ? value(i) : -value(i))));
        }
    }
}
