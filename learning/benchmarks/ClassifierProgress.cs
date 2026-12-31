#!/usr/bin/env -S dotnet --
#:project ../src/Axiotypic.MachineLearning.Trees/Axiotypic.MachineLearning.Trees.csproj
#:include Cancellation/Probe.cs
#:property IsPackable=false
#:property PublishAot=false
#:property AllowUnsafeBlocks=true

// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using Axiotypic.MachineLearning;
using Axiotypic.MachineLearning.Benchmarks;
using Axiotypic.MachineLearning.Trees;
using Axiotypic.Numerics.RandomNumbers;

CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
const int Rows = 8192;
const int Columns = 12;
var random = new Philox(451);
var values = new double[Rows * Columns];
var labels = new double[Rows];
var weights = new double[Rows];
for (var row = 0; row < Rows; row++)
{
    var offset = row * Columns;
    for (var column = 0; column < Columns; column++)
    {
        values[offset + column] = random.NextDouble();
    }

    labels[row] = values[offset] + values[offset + 1] + random.NextDouble() > 1.8 ? 1 : 0;
    weights[row] = row % 7;
}

var x = Tensor.Create(values, [Rows, Columns]);
var plan = TreeClassifiers.BoostedTrees(8, 0.2, positiveWeight: 2, tree: TreeRegressors.RegressionTree(maxLeaves: 8),
    rowShare: 0.8, columnShare: 0.8);
var stopping = plan.StopEarly(Splits.Holdout(0.2), patience: 3,
    scores: [ValidationScore.LogLoss, ValidationScore.AveragePrecision], stopOnAnyScore: true);
string[] modes = ["plain", "unread", "poll"];
Console.Out.WriteLine(Probe.Header);
foreach (var workers in new[] { 1, 4 })
{
    foreach (var early in new[] { false, true })
    {
        // Rotate which mode runs first. Leave the three warm-up groups out of the output.
        for (var group = -3; group < 12; group++)
        {
            var seed = 136901 + group;
            var options = new FitOptions { Seed = (ulong)seed, MaxDegreeOfParallelism = workers };
            for (var i = 0; i < modes.Length; i++)
            {
                var mode = modes[(group + i + modes.Length) % modes.Length];
                var progress = mode == "plain" ? null : new BoostingProgress();
                using var probe = new Probe(false) { Progress = progress };
                var model = probe.Run(Fit, poll: mode == "poll")!;
                var completed = model.EarlyStopping?.Scores[0].Count - 1 ?? plan.Trees;
                if (progress is not null && progress.Read().CompletedTrees != completed)
                {
                    throw new InvalidOperationException("The monitor missed a completed tree.");
                }

                if (group >= 0)
                {
                    probe.Write(Console.Out, (early ? "weighted-" : "fixed-") + mode, Rows, seed, workers);
                }

                BoostedTreesClassificationModel Fit()
                {
                    if (early)
                    {
                        return progress is null ? stopping.FitWeighted(x, labels, weights, options, probe.Token)
                            : stopping.FitWithProgress(x, labels, progress, weights, options, probe.Token);
                    }

                    return progress is null ? plan.Fit(x, labels, options, probe.Token)
                        : plan.FitWithProgress(x, labels, progress, options: options, cancellationToken: probe.Token);
                }
            }
        }
    }
}
