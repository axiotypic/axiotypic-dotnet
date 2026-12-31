// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.MachineLearning;

/// <summary>Multinomial logistic regression with a penalty on the squared slopes.</summary>
/// <remarks>
/// <para>
/// Each class has a score, which is an intercept plus a weighted sum of the features. The probabilities of a row are
/// proportional to the exponentials of its scores. The fit minimizes the summed log loss plus half the penalty times the
/// sum of squared slopes of every class. The log loss of a row is the negative logarithm of the probability that the model
/// gives to its class. The loss is a sum over the rows and not a mean, so repeating every row has the same effect as
/// halving the penalty. The intercepts have no penalty.
/// </para>
/// <para>
/// Adding a constant to every score of a row changes no probability, so the scores need a rule. No class is the reference.
/// Instead, the slopes of each feature add up to zero over the classes, and so do the intercepts. The order of the classes
/// therefore has no effect on the fit, apart from rounding and the error that the tolerance allows.
/// </para>
/// <para>
/// With two classes, this is the fit of <see cref="Classifiers.Logistic"/> with half the penalty. The difference between
/// the two slopes of a feature is the slope there.
/// </para>
/// <para>
/// The fit is iterative, so it is approximate. It stops once
/// <see cref="MultinomialLogisticClassificationModel.ErrorBound"/> is at most the tolerance, and throws
/// <see cref="InvalidOperationException"/> if it cannot get there. It works on a scaled copy of the features.
/// </para>
/// <para>
/// It fits dense features, and features that are mostly zero. Both give the same model, apart from the error that the
/// tolerance allows and rounding. For a sparse matrix, the memory grows with the number of stored entries, and with the
/// number of classes times the numbers of rows and columns. The fit never forms a dense matrix. Neither kind of fit accepts
/// row weights.
/// </para>
/// </remarks>
public sealed class MultinomialLogisticClassifier : MulticlassClassifier<MultinomialLogisticClassificationModel>,
    ISparseMulticlassClassifier<MultinomialLogisticClassificationModel>
{
    internal MultinomialLogisticClassifier(ClassLabels classes, double penalty, double tolerance, int maxIterations)
        : base(classes)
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

    /// <summary>Largest <see cref="MultinomialLogisticClassificationModel.ErrorBound"/> that a fit accepts.</summary>
    public double Tolerance { get; }

    /// <summary>Largest number of iterations before a fit fails.</summary>
    public int MaxIterations { get; }

    /// <summary>Fits a new model from one row of sparse features and one label per observation.</summary>
    /// <remarks>
    /// The inputs are borrowed for the call. A column with the same value in every row, including one with no entries, gets
    /// slopes of zero.
    /// </remarks>
    /// <param name="features">The features, with one row per observation and no column for the intercept.</param>
    /// <param name="targets">One declared label per row. Every declared class must occur.</param>
    /// <param name="options">Settings of the run. This fit uses one worker and makes no random choices.</param>
    /// <param name="cancellationToken">Stops the fit between iterations.</param>
    /// <returns>A fitted classifier with the same classes in the same order.</returns>
    /// <exception cref="ArgumentException">There are no rows or no columns, the number of targets differs from the number of
    /// rows, a feature is not finite, a target is not one of the declared classes, or a declared class has no row.</exception>
    /// <exception cref="InvalidOperationException">The fit did not reach the tolerance, or the scale of a feature or a slope
    /// is outside the range of a double.</exception>
    public MultinomialLogisticClassificationModel Fit(SparseMatrix<double> features, string[] targets,
        FitOptions? options = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(features);
        ArgumentNullException.ThrowIfNull(targets);
        cancellationToken.ThrowIfCancellationRequested();
        _ = FitOptions.Resolve(options);
        DenseData.TrainingShape([features.RowCount, features.ColumnCount], targets.Length);
        SparseData.CheckFeatures(features);
        var encoded = MulticlassTargets.EncodeTraining(Classes, targets);
        var model = new MultinomialLogisticSolver(features, encoded, Classes.Count, Penalty, cancellationToken).Solve(this);
        cancellationToken.ThrowIfCancellationRequested();
        return model;
    }

    /// <inheritdoc/>
    protected override MultinomialLogisticClassificationModel FitCore(in ReadOnlyTensorSpan<double> features,
        ReadOnlySpan<int> targets, FitOptions options, CancellationToken cancellationToken)
        => new MultinomialLogisticSolver(features, targets, Classes.Count, Penalty, cancellationToken).Solve(this);
}
