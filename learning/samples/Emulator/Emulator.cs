#!/usr/bin/env -S dotnet --
#:project ../../src/Axiotypic.MachineLearning.GaussianProcesses/Axiotypic.MachineLearning.GaussianProcesses.csproj
#:include GrowthStudy.cs
// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Content;
using Axiotypic.MachineLearning;
using Axiotypic.MachineLearning.GaussianProcesses;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.GaussianProcesses;

var design = GrowthStudy.LatinHypercube(rows: 9, settings: 6, seed: 821);
GrowthStudy.CheckStrata(design);
var inputs = GrowthStudy.Cross(design);
double[] sizes = [.. inputs.Select(row => GrowthStudy.Simulate(row))];

// Hold out each row twice, first with all rows at its setting and then with all rows at its time.
double[] settings = [.. Enumerable.Range(0, inputs.Length).Select(row => (double)(row / GrowthStudy.Days.Length + 1))];
double[] days = [.. inputs.Select(row => row[6])];
var bySetting = Holdout(settings);
var byDay = Holdout(days);

// The mean of the other settings at the same time needs no emulator.
var averages = days.Select((day, row) => inputs.Select((_, other) => other)
    .Where(other => days[other] == day && settings[other] != settings[row]).Average(other => sizes[other]));
var baseline = Math.Sqrt(averages.Zip(sizes, (average, size) => Math.Pow(average - size, 2)).Average());
Score[] scores =
[
    Compare("Held-out settings", _ => true, bySetting),
    Compare("Held-out times, 4 to 8", row => days[row] is > 2 and < 10, byDay),
    Compare("Held-out times, 2 and 10", row => days[row] is 2 or 10, byDay),
    new("Mean of the other settings", baseline, IntervalWidth: null, Missed: null, inputs.Length),
];

// A split by row leaves other times of the same setting in the training data.
var byRow = Splits.Repeat(Splits.KFold(folds: 9), 1).Draw(inputs.Length, seed: 1)[0];
var splitByRow = Check(byRow, settings, Fit(byRow.TrainingRows).Standardizer);

// These scales come from all rows, so they already know the held-out setting.
var firstSetting = Splits.Repeat(Splits.GroupKFold(folds: 9, settings, shuffle: false), 1).Draw(inputs.Length, seed: 1)[0];
var scalesFromAllRows = Check(firstSetting, settings, Transforms.Standardize().Fit(GrowthStudy.Matrix(inputs)));

// Measure 40 plants in each of five new fields. Only the growth rate of each plant is unknown. Every rate on the grid is
// equally likely. Compare 95% intervals for the rate that treat the emulator's uncertainty in different ways.
const int Plants = 40;
double[] rates = [.. Enumerable.Range(0, 31).Select(i => 0.2 + 0.01 * i)];
string[] methods = ["Simulator", "Emulator, mean only", "Emulator, separate times", "Emulator, joint times"];
var missed = new int[methods.Length];
var width = new double[methods.Length];
var fields = GrowthStudy.LatinHypercube(rows: 5, settings: 6, seed: 822);
GrowthStudy.CheckStrata(fields);
var random = new Philox(823);
var emulator = Fit([.. Enumerable.Range(0, inputs.Length)]);
foreach (var field in fields)
{
    // The curve of log sizes for each rate, from the simulator and in each reading of the emulator.
    var curves = rates.Select(rate =>
    {
        var rows = GrowthStudy.Cross([field]);
        foreach (var row in rows)
        {
            row[1] = rate;
        }

        var curve = emulator.Model.PredictJointLatent(emulator.Standardizer.Transform(GrowthStudy.Matrix(rows)));
        double[] simulated = [.. rows.Select(row => GrowthStudy.Simulate(row))];
        double[] mean = [.. curve.Mean];
        return (Curve[])[new(simulated, (_, _) => 0), new(mean, (_, _) => 0),
            new(mean, (a, b) => a == b ? curve.Covariance[a, b] : 0), new(mean, (a, b) => curve.Covariance[a, b])];
    }).ToArray();

    for (var plant = 0; plant < Plants; plant++)
    {
        var truth = (int)(random.NextDouble() * rates.Length);
        double[] measured = [.. curves[truth][0].Mean.Select(size => size + Curve.Error * Normal(random))];
        for (var method = 0; method < methods.Length; method++)
        {
            var (lower, upper) = Interval([.. curves.Select(curve => curve[method].LogDensity(measured))]);
            missed[method] += truth < lower || truth > upper ? 1 : 0;
            width[method] += rates[upper] - rates[lower];
        }
    }
}

var count = fields.Length * Plants;
using var page = new ConsoleContentWriter(Console.Out);
page.WriteLine($"The design has {inputs.Length} rows from {design.Length} settings at {GrowthStudy.Days.Length} times.");
page.WriteTable(scores,
    new("Test", score => score.Name),
    new("RMSE", score => score.Error) { Format = "F4" },
    new("Interval width", score => score.IntervalWidth) { Format = "F4" },
    new("Missed", score => score.Missed),
    new("Predictions", score => score.Count));
page.WriteLine(splitByRow);
page.WriteLine(scalesFromAllRows);
page.WriteTable(Enumerable.Range(0, methods.Length),
    new("Method", method => methods[method]),
    new("Interval width", method => width[method] / count) { Format = "F3" },
    new("Missed", method => missed[method]),
    new("Plants", _ => count));

// Learns the scales and picks the kernel from the training rows alone.
FittedPipeline<ExactGaussianProcessModel> Fit(IReadOnlyList<int> rows)
{
    var x = GrowthStudy.Matrix([.. rows.Select(row => inputs[row])]);
    double[] y = [.. rows.Select(row => sizes[row])];

    // A log size of 1 is 2.7 g, and two standard deviations either way reach from 0.4 g to 20 g. One standard deviation of
    // an input can change the log size by about 0.5. The simulator has no noise. The small variance keeps the fit stable.
    double[] means = [1, 0, 0, 0, 0, 0, 0, 0];
    double[] variances = [1, 0.25, 0.25, 0.25, 0.25, 0.25, 0.25, 0.25];
    var trend = LinearTrend.Independent(means, variances);
    var candidates =
        from variance in (double[])[0.01, 0.1, 1]
        from acrossSettings in (double[])[2, 4, 8]
        from acrossTime in (double[])[1, 2, 4]
        let kernel = Kernels.SquaredExponential(variance, acrossSettings).OnColumns([0, 1, 2, 3, 4, 5])
            * Kernels.SquaredExponential(1, acrossTime).OnColumns([6])
        let regressor = GaussianProcessRegressors.Exact(kernel, noiseVariance: 1e-6, trend)
        select Pipeline.Start(Transforms.Standardize()).Then(regressor).Fit(x, y);
    return candidates.MaxBy(candidate => candidate.Model.LogMarginalLikelihood)!;
}

(double Mean, double Deviation)[] Holdout(double[] groups)
{
    var predictions = new (double, double)[inputs.Length];
    var folds = groups.Distinct().Count();
    foreach (var split in Splits.Repeat(Splits.GroupKFold(folds, groups, shuffle: false), 1).Draw(inputs.Length, seed: 1))
    {
        var model = Fit(split.TrainingRows);
        GrowthStudy.CheckHoldout(inputs, split, groups, model.Standardizer);
        var query = GrowthStudy.Matrix([.. split.TestRows.Select(row => inputs[row])]);
        var marginals = model.Model.PredictLatent(model.Standardizer.Transform(query));
        for (var i = 0; i < split.TestRows.Count; i++)
        {
            predictions[split.TestRows[i]] = (marginals.Mean[i], Math.Sqrt(marginals.Variance[i]));
        }
    }

    return predictions;
}

Score Compare(string name, Func<int, bool> include, (double Mean, double Deviation)[] predictions)
{
    int[] rows = [.. Enumerable.Range(0, inputs.Length).Where(include)];
    var error = Math.Sqrt(rows.Average(row => Math.Pow(predictions[row].Mean - sizes[row], 2)));
    var missed = rows.Count(row => Math.Abs(predictions[row].Mean - sizes[row]) > 1.96 * predictions[row].Deviation);
    var width = rows.Average(row => 2 * 1.96 * predictions[row].Deviation);
    return new(name, error, width, missed, rows.Length);
}

string Check(RowSplit split, double[] groups, FittedStandardizer scales)
{
    try
    {
        GrowthStudy.CheckHoldout(inputs, split, groups, scales);
        return "Accepted";
    }
    catch (InvalidOperationException problem)
    {
        return $"Rejected: {problem.Message}";
    }
}

// The positions of the rates that cut off 2.5% of the probability at each end.
static (int Lower, int Upper) Interval(double[] logs)
{
    var greatest = logs.Max();
    double[] weights = [.. logs.Select(value => Math.Exp(value - greatest))];
    var total = weights.Sum();
    var (lower, upper, below) = (-1, -1, 0.0);
    for (var i = 0; upper < 0; i++)
    {
        below += weights[i] / total;
        lower = lower < 0 && below >= 0.025 ? i : lower;
        upper = below >= 0.975 ? i : upper;
    }

    return (lower, upper);
}

static double Normal(Philox random) =>
    Math.Sqrt(-2 * Math.Log(1 - random.NextDouble())) * Math.Cos(2 * Math.PI * random.NextDouble());

/// <summary>Errors in log size. The baseline has no intervals, so its width and miss count are absent.</summary>
internal sealed record Score(string Name, double Error, double? IntervalWidth, int? Missed, int Count);

/// <summary>A normal distribution of the log sizes at the five times, and the measurement error on top of it.</summary>
internal sealed class Curve
{
    /// <summary>The standard deviation of the error in one measured log size.</summary>
    public const double Error = 0.05;

    private readonly CholeskyFactorization _factor;

    public Curve(double[] mean, Func<int, int, double> covariance)
    {
        var n = mean.Length;
        var total = new double[n * n];
        for (var i = 0; i < total.Length; i++)
        {
            total[i] = covariance(i / n, i % n) + (i / n == i % n ? Error * Error : 0);
        }

        Mean = mean;
        _factor = CholeskyFactorization.Create(new ReadOnlyTensorSpan<double>(total, [n, n]));
    }

    public double[] Mean { get; }

    /// <summary>The log density of five measurements, without the constant.</summary>
    public double LogDensity(double[] measured)
    {
        double[] residual = [.. measured.Zip(Mean, (value, mean) => value - mean)];
        return -0.5 * (_factor.LogDeterminant() + residual.Zip(_factor.Solve(residual), (a, b) => a * b).Sum());
    }
}
