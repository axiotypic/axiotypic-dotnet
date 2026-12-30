// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

// Learns the mean of the first feature in each class. The probability of a class falls with the squared distance to its
// mean, so each prediction depends on the training rows and their labels.
internal sealed class DistanceClassifier(ClassLabels classes, bool acceptsWeights = true)
    : MulticlassClassifier<DistanceModel>(classes)
{
    private int _fits;

    public int Fits => _fits;

    public override bool AcceptsWeights => acceptsWeights;

    // Runs at the start of each fit.
    public Action<CancellationToken>? OnFit { get; init; }

    protected override DistanceModel FitCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<int> targets,
        FitOptions options, CancellationToken cancellationToken)
    {
        var ones = new double[targets.Length];
        Array.Fill(ones, 1);
        return FitMeans(features, targets, ones, cancellationToken);
    }

    protected override DistanceModel FitWeightedCore(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<int> targets,
        ReadOnlySpan<double> weights, FitOptions options, CancellationToken cancellationToken) =>
        acceptsWeights ? FitMeans(features, targets, weights, cancellationToken)
            : base.FitWeightedCore(features, targets, weights, options, cancellationToken);

    private DistanceModel FitMeans(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<int> targets,
        ReadOnlySpan<double> weights, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _fits);
        OnFit?.Invoke(cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        var sums = new double[Classes.Count];
        var totals = new double[Classes.Count];
        for (var row = 0; row < targets.Length; row++)
        {
            sums[targets[row]] += weights[row] * features[row, 0];
            totals[targets[row]] += weights[row];
        }

        return new(Classes, [.. sums.Zip(totals, (sum, total) => sum / total)]);
    }
}

internal sealed class DistanceModel(ClassLabels classes, double[] means) : MulticlassClassificationModel(1, classes)
{
    public double[] Means => means;

    // Gets the number of values in each destination.
    public Action<int>? OnPredict { get; init; }

    protected override void PredictProbabilitiesCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        OnPredict?.Invoke(destination.Length);
        for (var row = 0; row < features.Lengths[0]; row++)
        {
            var output = destination.Slice(row * means.Length, means.Length);
            var total = 0.0;
            for (var k = 0; k < means.Length; k++)
            {
                output[k] = 1 / (1 + Math.Pow(features[row, 0] - means[k], 2));
                total += output[k];
            }

            foreach (ref var value in output)
            {
                value /= total;
            }
        }
    }
}
