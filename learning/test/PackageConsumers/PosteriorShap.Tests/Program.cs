// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.MachineLearning.Bayesian;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Modeling;

// Explains the age and group example in docs/shap-plan.md at every draw of its coefficients. The expected values come
// from the logistic function and from sorted lists, and use no schema, prediction or summary of the packages. The checks
// also publish this program trimmed, with Native AOT and for the browser, and every form must print the same lines.
const double Tolerance = 1e-12;

ReadOnlyDataFrame reference =
[
    ReadOnlySeries.Create([8d, 10, 12, 8, 10, 12, 8, 10, 12], "age"),
    ReadOnlySeries.Create(["A", "A", "A", "B", "B", "B", "C", "C", "C"], "group"),
    ReadOnlySeries.Create([2, 3, 4, 3, 5, 7, 4, 6, 8], "hits"),
];
ReadOnlyDataFrame queries = [ReadOnlySeries.Create(["B", "C"], "group"), ReadOnlySeries.Create([12d, 8], "age")];
int[] trials = [1, 25];
var age = Formula.Continuous<double>("age", Center.Mean);
var group = Formula.Categorical("group", Coding.Treatment("A"), ["A", "B", "C"]);
var specification = Formula.Binomial("hits", 10).On(Formula.Intercept + (age * group)).Bind(reference);

CheckFixedDraws();
CheckSmallContributions();
CheckWeightedSummaries();
CheckNamedCoefficients();
CheckPosterior();

void CheckFixedDraws()
{
    // Two chains of three joint draws, in the order intercept, age, B, C, age by B, age by C. The weights sum to 20. No
    // expected value is zero on any scale, because rounding would then decide its sign.
    double[][] draws =
    [
        [-1.0, 0.2, 1.0, 1.5, 0.2, 0.1],
        [-0.4, -0.3, 0.5, 1.0, 0.6, 0.2],
        [-2.0, 0.4, 2.5, 0.2, -0.5, -0.1],
        [0.3, 0.5, -1.0, 0.5, 0.1, 0.2],
        [-1.5, 0.3, 0.1, 0.9, 0.2, -0.4],
        [-0.8, 0.1, 0.9, 1.8, 0.4, 0.7],
    ];
    int[] counts = [1, 3, 2, 6, 4, 4];
    var coefficients = Tensor.Create(draws.SelectMany(draw => draw).ToArray(), [2, 3, 6]);
    var weights = Tensor.Create(counts.Select(count => (double)count).ToArray(), [2, 3]);
    foreach (var scale in (PredictionScale[])
        [PredictionScale.Probability, PredictionScale.LinearPredictor, PredictionScale.ExpectedSuccesses])
    {
        var result = PosteriorShap.ExactFromCoefficients(specification, coefficients, reference, queries, scale, weights,
            trials: scale == PredictionScale.ExpectedSuccesses ? trials : null);
        Require(result.Scale == scale && result.ReferenceCount == 9, "The result must keep its scale and reference.");
        Require(result.InputNames.SequenceEqual(["age", "group"]), "The inputs must follow the formula.");
        Console.WriteLine(scale.ToString());
        for (var query = 0; query < 2; query++)
        {
            var parts = new double[draws.Length][];
            for (var i = 0; i < draws.Length; i++)
            {
                var (chain, draw) = (i / 3, i % 3);
                parts[i] = Explain(draws[i], query, scale);
                Same(counts[i] / 20.0, result.Weights[chain, draw]);
                CheckDraw(parts[i], result, chain, draw, query);
            }

            // The starting value, both contributions and the prediction. Repeating each draw by its count turns the
            // weights into 20 equal draws, so ranks 5 and 15 bound the middle half.
            PosteriorShapSummary[] summaries =
            [
                result.SummarizeBaseValue(query, 0.5),
                result.SummarizeContribution(query, 0, 0.5),
                result.SummarizeContribution(query, 1, 0.5),
                result.SummarizePrediction(query, 0.5),
            ];
            string[] names = ["start", "age", "group", "prediction"];
            for (var part = 0; part < 4; part++)
            {
                double[] repeated =
                    [.. parts.SelectMany((values, i) => Enumerable.Repeat(values[part], counts[i])).Order()];
                Same(repeated.Average(), summaries[part].Mean);
                Same(repeated[4], summaries[part].Lower);
                Same(repeated[14], summaries[part].Upper);
                Same(repeated.Count(value => value > 0) / 20.0, summaries[part].ProbabilityPositive);
                Print($"query {query + 1}, {names[part]}", summaries[part]);
            }

            Same(summaries[3].Mean, summaries[0].Mean + summaries[1].Mean + summaries[2].Mean);
        }
    }
}

// The four means for a query, with each reference row's age and group kept or replaced. The two orders of replacing them
// give each contribution. The answer holds the starting value, the contributions of age and group, and the prediction.
double[] Explain(double[] beta, int query, PredictionScale scale)
{
    double Predict(double years, int level)
    {
        var logOdds = beta[0] + (level == 0 ? 0 : beta[level + 1])
            + ((beta[1] + (level == 0 ? 0 : beta[level + 3])) * (years - 10));
        var probability = 1 / (1 + Math.Exp(-logOdds));
        return scale switch
        {
            PredictionScale.LinearPredictor => logOdds,
            PredictionScale.ExpectedSuccesses => trials[query] * probability,
            _ => probability,
        };
    }

    double[] ages = [8, 10, 12];
    int[] levels = [0, 1, 2];
    var (years, level) = query == 0 ? (12.0, 1) : (8.0, 2);
    var neither = levels.Average(other => ages.Average(old => Predict(old, other)));
    var ageOnly = levels.Average(other => Predict(years, other));
    var groupOnly = ages.Average(old => Predict(old, level));
    var both = Predict(years, level);
    return [neither, (ageOnly - neither + both - groupOnly) / 2, (groupOnly - neither + both - ageOnly) / 2, both];
}

static void CheckDraw(double[] expected, PosteriorShapResult result, int chain, int draw, int query)
{
    var start = result.BaseValues[chain, draw, query];
    var first = result.Values[chain, draw, query, 0];
    var second = result.Values[chain, draw, query, 1];
    var prediction = result.Predictions[chain, draw, query];
    Same(expected[0], start);
    Same(expected[1], first);
    Same(expected[2], second);
    Same(expected[3], prediction);
    Same(prediction, start + first + second);
}

void CheckSmallContributions()
{
    // Doubles near 2^53 are two apart. The mean of the two reference rows falls between them, one from each prediction.
    const double Left = 9_007_199_254_740_994;
    ReadOnlyDataFrame rows = [ReadOnlySeries.Create([Left, Left + 2], "x")];
    var slopes = Tensor.Create<double>([0, 1, 0, -1, 0, 1], [1, 3, 2]);
    var result = PosteriorShap.ExactFromCoefficients(Line(), slopes, rows, rows, PredictionScale.Mean);
    double[] signs = [1, -1, 1];
    for (var draw = 0; draw < 3; draw++)
    {
        Exactly(-signs[draw], result.Values[0, draw, 0, 0]);
        Exactly(signs[draw], result.Values[0, draw, 1, 0]);
    }

    Same(2.0 / 3, result.SummarizeContribution(1, 0).ProbabilityPositive);
    Console.WriteLine("a contribution of 1 between predictions of 2^53: kept");

    // The large draws cancel, and the small one must remain in all 120 orders. The weights of the second set sum to eight.
    CheckOrders([1, 2, -3, 5e-40, 0], [1, 1, 1, 1, 1], 1e-40);
    CheckOrders([2e16, 1, -1e16, -1, 4e-40], [1, 1, 2, 1, 3], 1.5e-40);
    Exactly(1, Intercepts([1e16, -9_999_999_999_999_998]).SummarizePrediction(0).Mean);
    Console.WriteLine("a small mean between large draws: kept");
}

static void CheckOrders(double[] values, double[] weights, double expected)
{
    foreach (var order in Orders([0, 1, 2, 3, 4]))
    {
        double[] draws = [.. order.Select(i => values[i])];
        var mean = Intercepts(draws, [.. order.Select(i => weights[i])]).SummarizePrediction(0).Mean;
        Require(Math.Abs(mean - expected) <= 1e-55, $"The mean of {string.Join(", ", draws)} is {mean:R}.");
    }

    static IEnumerable<int[]> Orders(int[] items) => items.Length == 0 ? [[]]
        : items.SelectMany(item => Orders([.. items.Where(other => other != item)]), (item, rest) => (int[])[item, .. rest]);
}

void CheckWeightedSummaries()
{
    // The worked example in the package guide. The lines 4 - x and 1 + 2x start at 3 and predict 1 and 7.
    ReadOnlyDataFrame rows = [ReadOnlySeries.Create([0d, 2], "x")];
    ReadOnlyDataFrame query = [ReadOnlySeries.Create([3d], "x")];
    var lines = Tensor.Create<double>([4, -1, 1, 2], [1, 2, 2]);
    var result = PosteriorShap.ExactFromCoefficients(
        Line(), lines, rows, query, PredictionScale.Mean, Tensor.Create<double>([1, 3], [1, 2]));
    var effect = result.SummarizeContribution(row: 0, input: 0, level: 0.5);
    Same(3, result.SummarizeBaseValue(0).Mean);
    Same(2.5, effect.Mean);
    Exactly(-2, effect.Lower);
    Exactly(4, effect.Upper);
    Same(0.75, effect.ProbabilityPositive);
    Same(5.5, result.SummarizePrediction(0).Mean);
    Require(effect.QuantileMethod == QuantileMethod.InvertedCdf, "The endpoints must be draws.");
    Console.Write(result);

    // The upper probability rounds to one, so the endpoint is the last value with a positive weight, however small.
    var tail = Math.ScaleB(1, -53);
    var rare = Intercepts([2, 1, 0, 3], [tail, 0.5 - tail, 0.5, 0]).SummarizePrediction(0, Math.BitDecrement(1));
    Exactly(0, rare.Lower);
    Exactly(2, rare.Upper);
    Same(0.5, rare.ProbabilityPositive);
    Print("a rare draw", rare);
}

void CheckNamedCoefficients()
{
    // The named block must keep each joint draw and the weights of its source. These few draws describe no posterior.
    var posterior = Sample(new NutsOptions(42) { Chains = 2, Warmup = 40, Draws = 7 });
    var source = posterior.Reweight(draw => Math.Log(1 + draw.Chain + draw.Draw), smooth: false);
    var result = PosteriorShap.Exact(
        specification, source, "beta", reference, queries, PredictionScale.Probability);
    for (var chain = 0; chain < 2; chain++)
    {
        for (var draw = 0; draw < 7; draw++)
        {
            // The weights 1 to 7 and 2 to 8 sum to 63.
            Same((1 + chain + draw) / 63.0, result.Weights[chain, draw]);
            var joint = source.GetDraw(chain, draw);
            double[] beta = [.. Enumerable.Range(0, 6).Select(i => joint["beta", i])];
            for (var query = 0; query < 2; query++)
            {
                CheckDraw(Explain(beta, query, PredictionScale.Probability), result, chain, draw, query);
            }
        }
    }

    Console.WriteLine("named coefficients: 14 weighted draws");
}

void CheckPosterior()
{
    // The PosteriorShap sample describes the numerical integration behind these percentages. See eng/README.md for the
    // limits. If a check fails, look for the cause. Another seed would hide it.
    var posterior = Sample(new NutsOptions(42) { Chains = 4, Warmup = 500, Draws = 1000 });
    Require(posterior.CheckSampling().Passed, posterior.CheckSampling().ToString());
    Require(posterior.Divergences == 0 && posterior.MaximumDepthHits == 0, "The sampler had difficulty.");
    var result = PosteriorShap.Exact(
        specification, posterior, "beta", reference, queries.SliceRows(0, 1), PredictionScale.Probability);
    Moment("start", 46.89385, result.SummarizeBaseValue(0), Chains((chain, draw) => result.BaseValues[chain, draw, 0]));
    var years = result.SummarizeContribution(0, 0);
    Moment("age", 18.25109, years, Chains((chain, draw) => result.Values[chain, draw, 0, 0]));
    var level = result.SummarizeContribution(0, 1);
    Moment("group", 4.12664, level, Chains((chain, draw) => result.Values[chain, draw, 0, 1]));
    Moment("prediction", 69.27158, result.SummarizePrediction(0),
        Chains((chain, draw) => result.Predictions[chain, draw, 0]));
    Require(years.Lower > 0, "Age raises the prediction in most draws.");
    Require(level.Lower < 0 && level.Upper > 0, "The contribution of group can have either sign.");

    static double[][] Chains(Func<int, int, double> value) =>
        [.. Enumerable.Range(0, 4).Select(chain => Enumerable.Range(0, 1000).Select(draw => value(chain, draw)).ToArray())];
}

static void Moment(string name, double expected, PosteriorShapSummary summary, double[][] chains)
{
    double[] draws = [.. chains.SelectMany(chain => chain).Order()];
    Same(draws.Average(), summary.Mean);

    // (1 - 0.95) / 2 is slightly above 0.025 in double precision, so the lower endpoint is draw 101 and not 100.
    Exactly(draws[100], summary.Lower);
    Exactly(draws[3899], summary.Upper);
    var error = Stats.StandardDeviation<double>(draws) / Math.Sqrt(ChainDiagnostics.EffectiveSampleSize(chains));
    var distance = Math.Abs((100 * summary.Mean) - expected);
    Require(ChainDiagnostics.RankNormalizedRHat(chains) <= 1.01, $"The chains disagree about {name}.");
    Require(distance <= (400 * error) + 5e-6, $"{name}: {distance:R} percentage points from the integral.");
    Console.WriteLine($"posterior {name}: agrees with numerical integration");
}

Posterior Sample(NutsOptions options)
{
    var model = new Model();
    var beta = model.Coefficients("beta", specification.Design.Schema, new Normal(0, 2));
    model.Observe("hits", specification, beta);
    return model.Sample(options);
}

static RegressionSpec Line()
{
    ReadOnlyDataFrame rows = [ReadOnlySeries.Create([0d, 2], "x"), ReadOnlySeries.Create([1d, 5], "y")];
    return Formula.Gaussian("y").On(Formula.Intercept + Formula.Continuous<double>("x")).Bind(rows);
}

static PosteriorShapResult Intercepts(double[] values, double[]? weights = null)
{
    // Without an input, the prediction of each draw is its intercept.
    ReadOnlyDataFrame rows = [ReadOnlySeries.Create([1d, 5], "y")];
    return PosteriorShap.ExactFromCoefficients(
        Formula.Gaussian("y").On(Formula.Intercept).Bind(rows),
        Tensor.Create(values, [1, values.Length, 1]),
        rows,
        rows,
        PredictionScale.Mean,
        weights is null ? null : Tensor.Create(weights, [1, weights.Length]));
}

static void Print(string label, PosteriorShapSummary summary) =>
    Console.WriteLine(string.Create(CultureInfo.InvariantCulture,
        $"{label}: {summary.Mean:F6} [{summary.Lower:F6}, {summary.Upper:F6}] {summary.ProbabilityPositive:F2}"));

// The comparison is false for NaN, so NaN fails too.
static void Same(double expected, double actual) =>
    Require(Math.Abs(actual - expected) <= Tolerance, $"Expected {expected:R}, found {actual:R}.");

static void Exactly(double expected, double actual) =>
    Require(actual == expected, $"Expected {expected:R}, found {actual:R}.");

static void Require(bool condition, string message)
{
    if (!condition)
    {
        throw new InvalidOperationException(message);
    }
}
