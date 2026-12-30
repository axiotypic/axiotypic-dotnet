// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Prepares named predictors and fits a logistic regression for two labels.</summary>
/// <remarks>The classifier fits an intercept and one slope per encoded column. The penalty applies
/// only to the slopes. Choose the training rows before fitting so the test rows cannot affect either step.</remarks>
public sealed class FrameLogisticPlan
{
    internal FrameLogisticPlan(FeaturePlan features, LogisticClassifier classifier) =>
        (Features, Classifier) = (features, classifier);

    /// <summary>Gets the rules for preparing the predictors in coefficient order.</summary>
    public FeaturePlan Features { get; }

    /// <summary>Gets the classifier that supplies the penalty and solver settings.</summary>
    public LogisticClassifier Classifier { get; }

    /// <summary>Gets the labels, threshold and decision at a tie.</summary>
    public LabelRule LabelRule => Classifier.LabelRule;

    /// <summary>Learns the feature rules and fits the classifier on the same rows.</summary>
    /// <param name="train">A nonempty training frame. Extra columns are ignored.</param>
    /// <param name="target">The outcome column. Both labels must occur and no other value is allowed.</param>
    /// <param name="options">Settings for this fit, or null for defaults.</param>
    /// <param name="splitKey">An optional column reserved for splitting. This method does not split rows.</param>
    /// <param name="weights">Leave null. Frame feature preparation does not support fitting weights.</param>
    /// <param name="cancellationToken">A token checked between feature branches and during fitting.</param>
    /// <returns>The fitted encoder and classifier. Neither retains the training rows.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="train"/> or <paramref name="target"/> is null.</exception>
    /// <exception cref="ArgumentException">The frame is empty, a required column is incompatible, two roles
    /// share a name, the labels or options are invalid or a feature cannot be prepared.</exception>
    /// <exception cref="NotSupportedException">The caller requested a weighted fit.</exception>
    /// <exception cref="OverflowException">The matrix is too large or scaling exceeds the numeric range.</exception>
    /// <exception cref="InvalidOperationException">The classifier could not reach its tolerance or represent
    /// a feature scale or slope.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the fit.</exception>
    public FittedFrameLogistic Fit(IReadOnlyDataFrame train, ColumnRef<double> target, FitOptions? options = null,
        ColumnRef? splitKey = null, ColumnRef<double>? weights = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(train);
        ArgumentNullException.ThrowIfNull(target);
        cancellationToken.ThrowIfCancellationRequested();
        if (weights is not null)
        {
            throw new NotSupportedException("Frame feature preparation does not support fitting weights.");
        }

        var run = FitOptions.Resolve(options);
        var index = Features.Bind(train, target, splitKey, nameof(train), out var labels);
        // Report the original column and row before preparing a potentially large design matrix.
        var invalid = labels.IndexOfAnyExcept(LabelRule.PositiveLabel, LabelRule.NegativeLabel);
        if (invalid >= 0)
        {
            throw new ArgumentException($"Target '{target.Name}' has an unknown label at row {invalid}.", nameof(train));
        }

        if (!labels.ContainsAnyExcept(labels[0]))
        {
            throw new ArgumentException($"Target '{target.Name}' must contain both labels.", nameof(train));
        }

        return Fit(index, labels, run, null, cancellationToken, out _);
    }

    internal FittedFrameLogistic Fit(FrameColumnIndex index, ReadOnlySpan<double> labels, FitOptions run,
        int[]? sourceRows, CancellationToken cancellationToken, out DesignMatrix training)
    {
        var encoder = Features.FitAndTransform(index, sourceRows, cancellationToken, out training);
        var model = Classifier.FitSpan(training.AsTensorSpan(), labels, run, cancellationToken);
        return new(encoder, model);
    }
}
