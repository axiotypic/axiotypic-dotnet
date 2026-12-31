// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

/// <summary>Logistic regression with a penalty on the squared slopes.</summary>
/// <remarks>
/// <para>
/// The log odds of the positive label are an intercept plus a weighted sum of the features. The fit minimizes the summed
/// log loss plus half the penalty times the sum of squared slopes. The log loss of a row is the negative logarithm of the
/// probability that the model gives to its label. The intercept has no penalty. With dense row weights, each loss
/// counts according to its weight. Doubling every weight has the same effect as halving the penalty.
/// </para>
/// <para>
/// The fit is iterative, so it is approximate. It stops once <see cref="LogisticClassificationModel.ErrorBound"/> is at
/// most the tolerance, and throws <see cref="InvalidOperationException"/> if it cannot get there. It works on a scaled
/// copy of the features.
/// </para>
/// <para>
/// It fits dense features, and features that are mostly zero. Both give the same model, apart from the error that the
/// tolerance allows and rounding. For a sparse matrix, the memory grows with the numbers of rows, columns and stored
/// entries. The fit never forms a dense matrix.
/// </para>
/// </remarks>
public sealed class LogisticClassifier : BinaryClassifier<LogisticClassificationModel>,
    ISparseBinaryClassifier<LogisticClassificationModel>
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

    /// <summary>Dense fits accept row weights.</summary>
    public override bool AcceptsWeights => true;

    /// <summary>Fits a new model from one row of sparse features and one label per observation.</summary>
    /// <remarks>
    /// The inputs are borrowed for the call. A column with the same value in every row, including one with no entries,
    /// gets a slope of zero.
    /// </remarks>
    /// <param name="features">The features, with one row per observation and no column for the intercept.</param>
    /// <param name="targets">One of the two labels per row.</param>
    /// <param name="options">Settings of the run. This fit uses one worker and makes no random choices.</param>
    /// <param name="cancellationToken">Stops the fit between iterations.</param>
    /// <exception cref="ArgumentException">There are no rows or no columns, the number of targets differs from the number
    /// of rows, a feature is not finite, a target is not one of the two labels, or all the targets have the same
    /// label.</exception>
    /// <exception cref="InvalidOperationException">The fit did not reach the tolerance, or the scale of a feature or a
    /// slope is outside the range of a double.</exception>
    public LogisticClassificationModel Fit(SparseMatrix<double> features, ReadOnlySpan<double> targets,
        FitOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(features);
        cancellationToken.ThrowIfCancellationRequested();
        _ = FitOptions.Resolve(options);
        DenseData.TrainingShape([features.RowCount, features.ColumnCount], targets.Length);
        SparseData.CheckFeatures(features);
        var model = LogisticSolver.Fit(features, BinaryTargets.EncodeTraining(LabelRule, targets), this, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        return model;
    }

    /// <inheritdoc/>
    protected override LogisticClassificationModel FitCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> targets, FitOptions options, CancellationToken cancellationToken)
        => LogisticSolver.Fit(features, targets, [], this, cancellationToken);

    /// <inheritdoc/>
    protected override LogisticClassificationModel FitWeightedCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<double> targets, ReadOnlySpan<double> weights, FitOptions options, CancellationToken cancellationToken)
        => LogisticSolver.Fit(features, targets, weights, this, cancellationToken);
}
