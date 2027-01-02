// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.MachineLearning.Trees;

// What a boosting run needs to know about a loss.
internal interface IBoostingLoss
{
    // Whether each leaf moves its rows by the median of their errors and not by what the tree learned.
    bool UsesMedian { get; }

    // Whether the slope of the loss changes at a rate that differs between rows, so that each step needs a weight of its own.
    bool HasCurvature { get; }

    // The best constant prediction for targets with positive weights, or for targets that all count once.
    double GetCenter(ReadOnlySpan<double> targets, ReadOnlySpan<double> weights);

    // Writes what the next tree learns: how far to move each prediction. With curvature, that is minus the slope of the loss
    // divided by its curvature, and the curvature is also the weight of the row in the tree. Without, the curvatures are empty.
    // Workers call this for different rows at the same time. Returns false if a step is outside the finite double range.
    bool TryGetSteps(ReadOnlySpan<double> targets, ReadOnlySpan<double> predictions, Span<double> steps, Span<double> curvatures);
}
