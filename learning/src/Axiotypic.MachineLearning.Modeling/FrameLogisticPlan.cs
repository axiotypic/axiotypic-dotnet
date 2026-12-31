// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Prepares named predictors and fits a logistic regression for two labels.</summary>
/// <remarks>
/// <para>
/// Use <see cref="FeaturePlan.Then(LogisticClassifier)"/> when the response has two possible values.
/// Choose which outcome to call positive, for example returning for a second visit. For each row
/// the model estimates the probability of that outcome. The label rule turns it into a decision.
/// </para>
/// <para>
/// For a probability <c>p</c>, the odds are <c>p / (1 − p)</c>. The model predicts the natural
/// logarithm of the odds as an intercept plus the sum of each encoded value times its slope.
/// A slope of <c>ln(2)</c> doubles the odds per unit increase with the other encoded values fixed.
/// For example, doubling odds of 1 to 1 gives odds of 2 to 1, raising the probability from
/// one half to two thirds.
/// </para>
/// <para>
/// The loss for a training row is minus the natural logarithm of the probability the model assigns
/// to the observed label. A confident wrong prediction has a large loss. The classifier minimizes
/// the sum of these losses plus half the penalty strength times the sum of squared slopes.
/// The intercept has no penalty. Split the rows before fitting so the test rows cannot affect
/// either the preparation rules or the classifier.
/// </para>
/// </remarks>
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

    /// <summary>Learns the feature rules and fits the classifier on the same rows.
    /// This fit does not support row weights.</summary>
    /// <param name="train">A nonempty training frame. Extra columns are ignored.</param>
    /// <param name="target">A double column containing both labels from <see cref="LabelRule"/> and no other values.</param>
    /// <param name="options">Settings for this fit, or null for defaults.</param>
    /// <param name="splitKey">An optional column reserved for splitting. The predictors, target and split key
    /// must have distinct names. This method uses all supplied rows.</param>
    /// <param name="weights">Leave null. Frame feature preparation does not support fitting weights.</param>
    /// <param name="cancellationToken">A token checked between feature branches and during fitting.</param>
    /// <returns>The fitted encoder and classifier. Neither retains the training rows.</returns>
    /// <example>
    /// Each duration occurs once with each outcome. The fitted probability is one half
    /// at either duration. The rule below assigns an exact tie to the negative label, 0.
    /// <code language="csharp">
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.MachineLearning;
    /// using Axiotypic.MachineLearning.Modeling;
    /// using Axiotypic.Statistics;
    ///
    /// ReadOnlyDataFrame train =
    /// [
    ///     ReadOnlySeries.Create([1d, 1, 3, 3], "hours"),
    ///     ReadOnlySeries.Create([0d, 1, 0, 1], "returned")
    /// ];
    /// var rule = new LabelRule(tieIsPositive: false);
    /// var plan = Features.Combine(Col.Named&lt;double&gt;("hours").ImputeMean())
    ///     .Then(Classifiers.Logistic(penalty: 1, labelRule: rule));
    /// var fit = plan.Fit(train, Col.Named&lt;double&gt;("returned"));
    ///
    /// ReadOnlyDataFrame next = [ReadOnlySeries.Create([3d], "hours")];
    /// double logOdds = fit.PredictLogOdds(next)[0]; // 0
    /// double probability = fit.PredictProbabilities(next)[0]; // 0.5
    /// double label = fit.PredictLabels(next)[0]; // 0
    /// </code>
    /// </example>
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
