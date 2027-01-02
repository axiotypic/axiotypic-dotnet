// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Prepares named predictors and fits a logistic regression for several declared classes.</summary>
/// <remarks>
/// <para>
/// Use <see cref="FeaturePlan.Then(MultinomialLogisticClassifier)"/> when each row has one of several outcomes, for
/// example a visit that is on time, late or missed. For each row the model estimates one probability per class. The
/// probabilities add up to 1.
/// </para>
/// <para>
/// The model gives every class a score: an intercept plus the sum of each encoded value times the slope of that class.
/// The probability of a class is <c>exp(score)</c> divided by the sum of <c>exp(score)</c> over the classes. If one
/// class has a score that is larger by <c>ln(2)</c> than another, it is twice as likely.
/// </para>
/// <para>
/// The loss for a training row is minus the natural logarithm of the probability of the observed class. The classifier
/// minimizes the sum of these losses plus half the penalty strength times the sum of squared slopes. The intercepts have
/// no penalty. Split the rows before fitting so the test rows cannot affect the preparation rules or the classifier.
/// </para>
/// </remarks>
public sealed class FrameMultinomialLogisticPlan
{
    internal FrameMultinomialLogisticPlan(FeaturePlan features, MultinomialLogisticClassifier classifier) =>
        (Features, Classifier) = (features, classifier);

    /// <summary>Gets the rules for preparing the predictors in coefficient order.</summary>
    public FeaturePlan Features { get; }

    /// <summary>Gets the classifier that supplies the penalty and solver settings.</summary>
    public MultinomialLogisticClassifier Classifier { get; }

    /// <summary>Gets the classes in the order of the probability columns. In an exact tie, the first one wins.</summary>
    public ClassLabels Classes => Classifier.Classes;

    /// <summary>Learns the feature rules and fits the classifier on the same rows.</summary>
    /// <param name="train">A nonempty training frame. Extra columns are ignored.</param>
    /// <param name="target">A text column with one of <see cref="Classes"/> in every row. The match is exact, including
    /// case and spaces. Every declared class must occur.</param>
    /// <param name="options">Settings for this fit, or null for defaults.</param>
    /// <param name="splitKey">An optional column reserved for splitting. The predictors, target and split key
    /// must have distinct names. This method uses all supplied rows.</param>
    /// <param name="cancellationToken">A token checked between feature branches and during fitting.</param>
    /// <returns>The fitted encoder and classifier. Neither retains the training rows.</returns>
    /// <example>
    /// Half of the visits are on time at either duration, a quarter are late and a quarter are missed. The hours say
    /// nothing about the outcome, so the probabilities are these shares.
    /// <code language="csharp">
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.MachineLearning;
    /// using Axiotypic.MachineLearning.Modeling;
    /// using Axiotypic.Statistics;
    ///
    /// string[] observed = ["on time", "on time", "late", "missed"];
    /// ReadOnlyDataFrame train =
    /// [
    ///     ReadOnlySeries.Create([1d, 1, 1, 1, 3, 3, 3, 3], "hours"),
    ///     ReadOnlySeries.Create([.. observed, .. observed], "outcome")
    /// ];
    /// var classes = new ClassLabels("late", "missed", "on time");
    /// var plan = Features.Combine(Col.Named&lt;double&gt;("hours").ImputeMean())
    ///     .Then(Classifiers.MultinomialLogistic(classes, penalty: 1));
    /// var fit = plan.Fit(train, Col.Named&lt;string&gt;("outcome"));
    ///
    /// ReadOnlyDataFrame next = [ReadOnlySeries.Create([3d], "hours")];
    /// var probabilities = fit.PredictProbabilities(next);
    /// double late = probabilities[0, 0]; // 0.25
    /// double onTime = probabilities[0, 2]; // 0.5
    /// string label = fit.PredictLabels(next)[0]; // "on time"
    /// </code>
    /// <code language="fsharp">
    /// open System
    /// open Axiotypic.DataFrames
    /// open Axiotypic.MachineLearning
    /// open Axiotypic.MachineLearning.Modeling
    /// open Axiotypic.Statistics
    ///
    /// let observed = [| "on time"; "on time"; "late"; "missed" |]
    ///
    /// let train =
    ///     ReadOnlyDataFrame.Create(
    ///         ReadOnlySeries.Create([| 1.; 1.; 1.; 1.; 3.; 3.; 3.; 3. |], "hours"),
    ///         ReadOnlySeries.Create(Array.append observed observed, "outcome")
    ///     )
    ///
    /// let classes = ClassLabels("late", "missed", "on time")
    ///
    /// let plan =
    ///     Features.Combine(Col.Named&lt;float&gt;("hours").ImputeMean())
    ///         .Then(Classifiers.MultinomialLogistic(classes, penalty = 1.))
    ///
    /// let fit = plan.Fit(train, Col.Named&lt;string&gt;("outcome"))
    /// let next = ReadOnlyDataFrame.Create(ReadOnlySeries.Create([| 3. |], "hours"))
    /// let probabilities = fit.PredictProbabilities next
    /// let onTime = probabilities[ReadOnlySpan&lt;nativeint&gt; [| 0n; 2n |]] // 0.5
    /// let label = fit.PredictLabels(next)[0] // "on time"
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException"><paramref name="train"/> or <paramref name="target"/> is null.</exception>
    /// <exception cref="ArgumentException">The frame is empty, a required column is incompatible, two roles
    /// share a name, a label is missing or unknown, a class has no row, the rows times the classes exceed the
    /// maximum array length, the options are invalid or a feature cannot be prepared.</exception>
    /// <exception cref="OverflowException">The matrix is too large or scaling exceeds the numeric range.</exception>
    /// <exception cref="InvalidOperationException">The classifier could not reach its tolerance or represent
    /// a slope.</exception>
    /// <exception cref="OperationCanceledException">The caller canceled the fit.</exception>
    public FittedFrameMultinomialLogistic Fit(IReadOnlyDataFrame train, ColumnRef<string> target,
        FitOptions? options = null, ColumnRef? splitKey = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(train);
        ArgumentNullException.ThrowIfNull(target);
        cancellationToken.ThrowIfCancellationRequested();
        var run = FitOptions.Resolve(options);
        // Report the original column and row of a wrong label before preparing a potentially large design matrix.
        var index = Features.Bind(train, target, Classes, splitKey, nameof(train), out var labels, out _);
        return Fit(index, labels, run, null, cancellationToken, out _);
    }

    internal FittedFrameMultinomialLogistic Fit(FrameColumnIndex index, ReadOnlySpan<string> labels, FitOptions run,
        int[]? sourceRows, CancellationToken cancellationToken, out DesignMatrix training)
    {
        var encoder = Features.FitAndTransform(index, sourceRows, cancellationToken, out training);
        var model = Classifier.FitSpan(training.AsTensorSpan(), labels, run, cancellationToken);
        return new(encoder, model);
    }
}
