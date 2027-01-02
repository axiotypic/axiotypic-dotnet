// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning.Trees;

// The log loss of two classes, for predictions that are log odds and targets of 1 or 0.
internal sealed class BinaryLogLoss : IBoostingLoss
{
    // Farther out, a curvature could round to 0 and a step could overflow. One label has a probability below 1e-217 there.
    private const double LargestLogOdds = 500;

    internal static BinaryLogLoss Instance { get; } = new();

    public bool UsesMedian => false;

    public bool HasCurvature => true;

    // The log odds of the positive share of the weight. They stay finite even if that share rounds to 0 or 1.
    public double GetCenter(ReadOnlySpan<double> targets, ReadOnlySpan<double> weights) =>
        new BinaryWeights(targets, weights).InitialLogOdds;

    // With the probability p, minus the slope is y − p and the curvature is p(1 − p). Their ratio is 1/p for a positive row and
    // −1/(1 − p) for a negative one. Both follow from exp(−|f|) for the log odds f, without a difference that cancels.
    public bool TryGetSteps(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions, Span<double> steps,
        Span<double> curvatures)
    {
        for (var i = 0; i < predictions.Length; i++)
        {
            curvatures[i] = -Math.Min(Math.Abs(predictions[i]), LargestLogOdds);
        }

        ExponentialKernels.Exp<double>(curvatures, curvatures);
        for (var i = 0; i < predictions.Length; i++)
        {
            var small = curvatures[i];
            var positive = targets[i] == 1;
            var likely = positive == (predictions[i] >= 0);
            var size = 1 + (likely ? small : 1 / small);
            steps[i] = positive ? size : -size;
            curvatures[i] = small / ((1 + small) * (1 + small));
        }

        return true;
    }
}
