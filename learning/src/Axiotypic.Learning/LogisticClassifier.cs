// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Learning;

/// <summary>Logistic regression with a penalty on the squared slopes.</summary>
/// <remarks>
/// <para>
/// The log odds of the positive label are an intercept plus a weighted sum of the features. The fit minimizes the summed
/// log loss plus half the penalty times the sum of squared slopes. The log loss of a row is the negative logarithm of the
/// probability that the model gives to its label. The intercept has no penalty.
/// </para>
/// <para>
/// The fit is iterative, so it is approximate. It stops once <see cref="LogisticClassificationModel.ErrorBound"/> is at
/// most the tolerance, and throws <see cref="InvalidOperationException"/> if it cannot get there. It works on a scaled
/// copy of the features.
/// </para>
/// </remarks>
public sealed class LogisticClassifier : BinaryClassifier<LogisticClassificationModel>
{
    internal LogisticClassifier(double penalty, LabelRule? labelRule, double tolerance, int maxIterations) : base(labelRule)
    {
        if (!double.IsFinite(penalty) || penalty <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(penalty), penalty, "The penalty must be finite and positive.");
        }

        if (!(tolerance > 0 && tolerance < 1))
        {
            throw new ArgumentOutOfRangeException(nameof(tolerance), tolerance, "The tolerance must be between 0 and 1.");
        }

        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxIterations);
        Penalty = penalty;
        Tolerance = tolerance;
        MaxIterations = maxIterations;
    }

    /// <summary>Multiplier for half the sum of squared slopes.</summary>
    public double Penalty { get; }

    /// <summary>Largest <see cref="LogisticClassificationModel.ErrorBound"/> that a fit accepts.</summary>
    public double Tolerance { get; }

    /// <summary>Largest number of iterations before a fit fails.</summary>
    public int MaxIterations { get; }

    /// <inheritdoc/>
    protected override LogisticClassificationModel FitCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> targets, FitOptions options, CancellationToken cancellationToken)
        => LogisticSolver.Fit(features, targets, this, cancellationToken);
}
