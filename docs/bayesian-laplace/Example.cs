#!/usr/bin/env -S dotnet --
#:property IsPackable=false
#:project ../../bayesian/src/Axiotypic.Statistics.Bayesian/Axiotypic.Statistics.Bayesian.csproj
#:include LaplaceFit.cs
#:include LaplaceWeights.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

// Explore a regression with a Laplace approximation, then check the same compiled model with NUTS.

using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.DataFrames;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Bayesian;
using Axiotypic.Statistics.Distributions;
using LaplaceTrial;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

// Simulated outcomes for 2,000 people with a constant and two predictors.
const int Rows = 2000;
double[] truth = [0.3, -0.3, 0.6];
var random = new Philox(591);
var design = new double[Rows * 3];
var hits = new double[Rows];
for (var i = 0; i < Rows; i++)
{
    double[] row = [1, NormalDistribution.Standard.Sample(random), NormalDistribution.Standard.Sample(random)];
    row.CopyTo(design, 3 * i);
    hits[i] = random.NextDouble() < 1 / (1 + Math.Exp(-TensorPrimitives.Dot<double>(row, truth))) ? 1 : 0;
}

// One model definition serves both methods.
var model = new Model();
var beta = model.Parameter("beta", new Normal(0, 2), new Dimension("coefficient", 3));
var logOdds = Functions.Dot(new ReadOnlyTensorSpan<double>(design, [Rows, 3]), beta);
var y = Expr.Constant(hits);
model.AddLogDensity(Functions.Sum((y * Functions.LogLogistic(logOdds)) + ((1 - y) * Functions.Log1mLogistic(logOdds))));
var compiled = model.Compile();

// Ask for the approximation by name. A failure gives a reason and no fit, so there is nothing to draw from.
var attempt = LaplaceFit.TryFit(compiled);
foreach (var search in attempt.Searches)
{
    Console.WriteLine($"Search: {search.Status} after {search.Evaluations} evaluations, gradient norm {search.GradientNorm:G3}");
}

if (!attempt.Succeeded)
{
    Console.WriteLine($"No fit. {attempt.Failure}: {attempt.Reason}");
    return 1;
}

var fit = attempt.Fit;
Console.WriteLine($"Curvature: relative step change {attempt.Curvature!.StepChange:G3}, " +
    $"reciprocal condition number {attempt.Curvature.ReciprocalCondition:G3}");

// Three new people. The last is far from everyone in the data.
var people = new LogisticPredictions([1, 0, 0, 1, 1, -1, 1, 4, 4], compiled.Parameters[0]);
LaplaceCheck[] checks =
[
    fit.CheckSkew(people.Evaluate, people.Count),
    .. fit.CheckTails(people.Direction(2, fit.CoordinateCount)),
];
Console.WriteLine();
foreach (var check in checks)
{
    Console.WriteLine(check);
}

Console.WriteLine(LaplaceFit.Advice(checks));

// Each row alone needs no draws. An interval for an average over several rows needs joint draws.
var approximate = people.Integrate(fit);
var draws = fit.Draw(4000, seed: 1);
var posterior = compiled.Sample(new NutsOptions(1) { Chains = 4, Warmup = 1000, Draws = 1000 });
var coefficients = Enumerable.Range(0, 3).Select(j => posterior["beta"].Draws(j)).ToArray();
Console.WriteLine();
Console.WriteLine($"Probability of success, mean and 90% interval ({approximate.Method}, then NUTS)");
for (var i = 0; i < people.Count; i++)
{
    var row = people.Row(i).ToArray();
    double[] values = [.. Enumerable.Range(0, coefficients[0].Length)
        .Select(k => LogisticPredictions.Sigmoid(row.Select((x, j) => x * coefficients[j][k]).Sum()))];
    Console.WriteLine($"person {i}  {approximate.Means[i]:P2} ({approximate.Lower[i]:P2} to {approximate.Upper[i]:P2})" +
        $"   {values.Average():P2} ({Stats.Quantile<double>(values, 0.05):P2} to " +
        $"{Stats.Quantile<double>(values, 0.95):P2})");
}

Console.WriteLine();
Console.WriteLine($"Mean, standard deviation, 5% and 95% points of {draws.Count} draws");
foreach (var line in draws.Summary())
{
    Console.WriteLine(line);
}

return 0;
