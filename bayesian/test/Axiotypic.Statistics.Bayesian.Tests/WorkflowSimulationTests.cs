// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text.Json;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Repeats the fits of the Workflow sample and compares their averages with exact results.</summary>
/// <remarks>
/// It prints how much one run varies, which the allowances in WorkflowTests must cover. It takes about a minute.
/// ReferenceValues/README.md says how a Python script calculates the exact results.
/// </remarks>
public sealed class WorkflowSimulationTests(ITestOutputHelper output)
{
    private const int Runs = 200;

    // The settings of the sample. Its seeds are below 100.
    private const int Chains = 4;
    private const int Draws = 2000;
    private const ulong FirstSeed = 1_000_000;

    private static readonly JsonElement s_results = ReferenceFile.Load("batch_comparison.json");
    private static readonly int[] s_successes = [.. s_results.GetProperty("successes").EnumerateArray().Select(y => y.GetInt32())];

    [Fact(Explicit = true)]
    [Trait("Tier", "Acceptance")]
    public void RepeatedFitsAverageToTheExactResults()
    {
        var token = TestContext.Current.CancellationToken;
        var runs = new Dictionary<string, (double Value, double Exact)>[Runs];
        Parallel.For(0, Runs, new ParallelOptions { CancellationToken = token }, run =>
            runs[run] = Repeat(FirstSeed + (100 * (ulong)run), token));

        output.WriteLine("quantity, exact, average, standard deviation of one run");
        var failures = new List<string>();
        foreach (var (name, (_, exact)) in runs[0])
        {
            var values = runs.Select(run => run[name].Value).ToArray();
            var mean = values.Average();
            var deviation = Math.Sqrt(values.Sum(value => (value - mean) * (value - mean)) / (Runs - 1));
            var row = string.Create(CultureInfo.InvariantCulture, $"{name}, {exact:G6}, {mean:G6}, {deviation:G3}");
            output.WriteLine(row);
            // An event with a chance near 1e-6 may never occur, and then the runs show no variation. For a share, use at
            // least the standard error that its exact value gives. One more draw allows for even rarer events.
            const double Total = Runs * Chains * Draws;
            var error = deviation / Math.Sqrt(Runs);
            if (name.Contains(" prior ", StringComparison.Ordinal) || name.Contains(" posterior ", StringComparison.Ordinal))
            {
                error = Math.Max(error, Math.Sqrt(Math.Max(0, exact * (1 - exact)) / Total));
            }

            if (!(Math.Abs(mean - exact) <= (5 * error) + (1 / Total)))
            {
                failures.Add(row);
            }
        }

        Assert.Empty(failures);
    }

    private static Dictionary<string, (double Value, double Exact)> Repeat(ulong seed, CancellationToken token)
    {
        var values = new Dictionary<string, (double, double)>();
        foreach (var assignment in s_results.GetProperty("assignments").EnumerateObject())
        {
            var common = Fit(assignment, "common", seed + 10, values, token);
            var varying = Fit(assignment, "varying", seed + 20, values, token);
            var separate = Fit(assignment, "separate", seed + 30, values, token);
            Pair("varyingMinusCommon", common, varying);
            Pair("separateMinusVarying", varying, separate);
            // New seeds give the second set of labels its own random numbers.
            seed += 50;

            void Pair(string name, PredictiveScore reference, PredictiveScore candidate)
            {
                var change = ModelComparison.Compare(reference, candidate);
                var exact = assignment.Value.GetProperty(name);
                values[$"{assignment.Name} {name}"] = (change.ElpdDifference, exact.GetProperty("difference").GetDouble());
                values[$"{assignment.Name} {name} error"] =
                    (change.StandardError, exact.GetProperty("standardError").GetDouble());
            }
        }

        return values;
    }

    private static PredictiveScore Fit(JsonProperty assignment, string name, ulong seed,
        Dictionary<string, (double Value, double Exact)> values, CancellationToken token)
    {
        var group = assignment.Value.GetProperty("labels").GetString()!.Select(label => label - 'A').ToArray();
        var counts = Response.Binomial(s_successes, 10);
        var model = new Model();
        if (name == "common")
        {
            model.Observe("y", new Binomial(model.Parameter("p", new Beta(2, 2))), counts);
        }
        else if (name == "varying")
        {
            var mean = model.Parameter("mean", new Beta(2, 2));
            var size = model.Parameter("size", new LogNormal(1, 1));
            model.Observe("y", BetaBinomial.FromMeanAndConcentration(mean, size), counts);
        }
        else
        {
            var a = model.Parameter("a", new Beta(2, 2));
            var b = model.Parameter("b", new Beta(2, 2));
            model.Deterministic("difference", 10 * (b - a));
            model.Observe("y", new Binomial(Functions.Gather(Functions.Concat(a, b), group)), counts);
        }

        var target = model.Compile();
        var fit = target.Sample(new NutsOptions(seed + 2)
        {
            Chains = Chains,
            Warmup = 500,
            Draws = Draws,
            TargetAcceptance = 0.8,
            MaxDegreeOfParallelism = 1,
        }, cancellationToken: token);
        var score = target.LogLikelihood(fit, "y", token).Loo(token);
        Add("elpd", score.Elpd, assignment.Value.GetProperty("elpd").GetProperty(name));
        if (name == "separate")
        {
            Add("difference", fit["difference"].Summary(0, 0.9, token).Mean, assignment.Value.GetProperty("expectedDifference"));
        }

        var shares = assignment.Value.GetProperty("shares").GetProperty(name);
        Check("prior", target.Simulate(target.SamplePrior(Chains * Draws, seed, token), seed + 1, token));
        Check("posterior", target.Simulate(fit, seed + 3, token));
        return score;

        void Add(string quantity, double value, JsonElement exact) =>
            values[$"{assignment.Name} {name} {quantity}"] = (value, exact.GetDouble());

        void Check(string stage, Predictions draws)
        {
            var observed = Statistics(i => s_successes[i]);
            var exact = shares.GetProperty(stage);
            Add($"{stage} spread", draws.Probability(d => Statistics(i => d["y", i]).Spread >= observed.Spread),
                exact.GetProperty("spread"));
            Add($"{stage} gapAtLeast", draws.Probability(d => Statistics(i => d["y", i]).Gap >= observed.Gap),
                exact.GetProperty("gapAtLeast"));
            Add($"{stage} gapAtMost", draws.Probability(d => Statistics(i => d["y", i]).Gap <= observed.Gap),
                exact.GetProperty("gapAtMost"));
        }

        // Whole-number multiples of the variance and of the gap between the means keep ties exact.
        (double Spread, double Gap) Statistics(Func<int, double> value)
        {
            double sum = 0, squares = 0, difference = 0;
            for (var i = 0; i < group.Length; i++)
            {
                var y = value(i);
                sum += y;
                squares += y * y;
                difference += group[i] == 1 ? y : -y;
            }

            return ((group.Length * squares) - (sum * sum), Math.Abs(difference));
        }
    }
}
