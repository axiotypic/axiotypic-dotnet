// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>Specifies how to prepare predictors. Fit a separate encoder on each training split.</summary>
/// <remarks>
/// Start with <see cref="Features.Combine"/>. Call <see cref="Fit"/> to learn an encoder for a numeric
/// design matrix. Use <see cref="Then(RidgeRegressor)"/> to predict a numeric response,
/// <see cref="Then(LogisticClassifier)"/> to classify rows into two groups or
/// <see cref="Then(MultinomialLogisticClassifier)"/> for several groups. The same plan can learn
/// different means and even different column layouts from different training sets.
/// </remarks>
public sealed class FeaturePlan
{
    private readonly Feature[] _features;

    internal FeaturePlan(Feature[] features)
    {
        _features = [.. features];
        Inputs = FrameSchema.Create([.. _features.Select(feature => feature.Source)]);
    }

    /// <summary>Gets the required predictor names and types in branch order. One input can produce several columns.</summary>
    public FrameSchema Inputs { get; }

    /// <summary>Pairs this feature plan with a ridge regressor.</summary>
    /// <param name="regressor">The estimator that supplies the intercept and controls the penalty on coefficients.</param>
    /// <returns>A plan that learns the encoding and fits the regression on the same training rows.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="regressor"/> is null.</exception>
    public FrameRidgePlan Then(RidgeRegressor regressor)
    {
        ArgumentNullException.ThrowIfNull(regressor);
        return new(this, regressor);
    }

    /// <summary>Pairs this feature plan with a binary logistic classifier.</summary>
    /// <param name="classifier">The classifier that supplies the penalty and the label rule.</param>
    /// <returns>A plan that learns the encoding and fits the classifier on the same training rows.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="classifier"/> is null.</exception>
    public FrameLogisticPlan Then(LogisticClassifier classifier)
    {
        ArgumentNullException.ThrowIfNull(classifier);
        return new(this, classifier);
    }

    /// <summary>Pairs this feature plan with a logistic classifier for several declared classes.</summary>
    /// <param name="multinomialClassifier">The classifier that supplies the classes, their order and the penalty.</param>
    /// <returns>A plan that learns the encoding and fits the classifier on the same training rows.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="multinomialClassifier"/> is null.</exception>
    // The name differs from the one for two labels, so that F# can tell the overloads apart by a named argument.
    public FrameMultinomialLogisticPlan Then(MultinomialLogisticClassifier multinomialClassifier)
    {
        ArgumentNullException.ThrowIfNull(multinomialClassifier);
        return new(this, multinomialClassifier);
    }

    /// <summary>Learns the preparation rules and column layout from all the supplied training rows.</summary>
    /// <param name="train">A nonempty frame with each required column present once, in any order. Extra columns are allowed.</param>
    /// <param name="target">Optional response column to check for finite values and exclude from the predictors.</param>
    /// <param name="splitKey">Optional column to reserve for splitting. It must differ from the response and predictors.</param>
    /// <returns>An encoder that keeps the learned rules and layout without retaining the training rows.</returns>
    /// <remarks>
    /// Split the rows before fitting. A mean learned from all rows would let the test set influence
    /// how the training data are prepared. The optional columns only check the names, types and target
    /// values. To fit a model too, first pair the plan with a regressor or classifier.
    /// </remarks>
    /// <example>
    /// Train on two measurements and use their mean to fill a gap. Even a new measurement
    /// of 100 in the same batch leaves the fill value at 2.
    /// <code language="csharp">
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.MachineLearning.Modeling;
    /// using Axiotypic.Statistics;
    ///
    /// var plan = Features.Combine(Col.Named&lt;double&gt;("hours").ImputeMean());
    /// ReadOnlyDataFrame train = [ReadOnlySeries.Create([1d, 3], "hours")];
    /// var encoder = plan.Fit(train);
    ///
    /// ReadOnlyDataFrame visits = [ReadOnlySeries.Create([double.NaN, 100d], "hours")];
    /// var matrix = encoder.Transform(visits);
    /// double filled = matrix[0, 0]; // 2
    /// double recorded = matrix[1, 0]; // 100
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException"><paramref name="train"/> is null.</exception>
    /// <exception cref="ArgumentException">The frame is empty, a required column is missing, ambiguous or of the wrong
    /// type, two roles share a name, a response is nonfinite, or a branch rejects the training values or levels.</exception>
    /// <exception cref="OverflowException">The requested scale or a scaled training value cannot be represented.</exception>
    public FittedFeaturePlan Fit(IReadOnlyDataFrame train, ColumnRef<double>? target = null, ColumnRef? splitKey = null)
    {
        var index = Bind(train, target, splitKey, nameof(train), out _);
        var builder = new DesignMatrixBuilder(index.RowCount);
        var fitted = FitBranches(index, builder, null, default);
        return new(builder.BuildSchema(), fitted);
    }

    internal FrameColumnIndex Bind(IReadOnlyDataFrame train, ColumnRef<double>? target, ColumnRef? splitKey,
        string parameterName, out ReadOnlySpan<double> response, ReadOnlySeries[]? predictors = null)
    {
        var index = BindColumns(train, target, splitKey, parameterName, predictors);
        response = default;
        if (target is not null)
        {
            response = index.Values(target, parameterName);
            for (var row = 0; row < response.Length; row++)
            {
                if (!double.IsFinite(response[row]))
                {
                    throw new ArgumentException($"Target '{target.Name}' must be finite at row {row}.", parameterName);
                }
            }
        }

        return index;
    }

    // Also gives the position of each row's class. Every declared class occurs.
    internal FrameColumnIndex Bind(IReadOnlyDataFrame train, ColumnRef<string> target, ClassLabels classes,
        ColumnRef? splitKey, string parameterName, out ReadOnlySpan<string> labels, out int[] observed,
        ReadOnlySeries[]? predictors = null)
    {
        var index = BindColumns(train, target, splitKey, parameterName, predictors);
        labels = index.Values(target, parameterName);
        if ((long)labels.Length * classes.Count > Array.MaxLength)
        {
            // Validation keeps a probability for each row and class. Check before it starts to report progress.
            throw new ArgumentException("The classes times the rows exceed the maximum array length.", parameterName);
        }

        observed = new int[labels.Length];
        for (var row = 0; row < observed.Length; row++)
        {
            // A cell can be null. An unknown label can be data about a person, so the message does not repeat it.
            if (labels[row] is not { } label)
            {
                throw new ArgumentException($"Target '{target.Name}' has no label at row {row}.", parameterName);
            }

            observed[row] = classes.IndexOf(label);
            if (observed[row] < 0)
            {
                throw new ArgumentException($"Target '{target.Name}' has an unknown label at row {row}.", parameterName);
            }
        }

        MulticlassTargets.CheckEveryClass(classes, observed, null, parameterName, hasWeights: false);
        return index;
    }

    private FrameColumnIndex BindColumns(IReadOnlyDataFrame train, ColumnRef? target, ColumnRef? splitKey,
        string parameterName, ReadOnlySeries[]? predictors)
    {
        ArgumentNullException.ThrowIfNull(train, parameterName);
        if (target is not null && target.Name == splitKey?.Name)
        {
            throw new ArgumentException($"The target '{target.Name}' cannot also be the split key.", nameof(splitKey));
        }

        var index = new FrameColumnIndex(train);
        ArgumentOutOfRangeException.ThrowIfZero(index.RowCount, parameterName);
        for (var i = 0; i < Inputs.Fields.Count; i++)
        {
            var field = Inputs.Fields[i];
            if (field.Name == target?.Name || field.Name == splitKey?.Name)
            {
                throw new ArgumentException($"Predictor '{field.Name}' cannot also be a target or split key.", parameterName);
            }

            var position = index.Require(field, parameterName);
            if (predictors is not null)
            {
                predictors[i] = DataFrameExtensions.View(index, position);
            }
        }

        if (splitKey is not null)
        {
            index.Require(splitKey, parameterName);
        }

        return index;
    }

    internal FittedFeaturePlan FitAndTransform(FrameColumnIndex index, int[]? sourceRows,
        CancellationToken cancellationToken, out DesignMatrix training)
    {
        // Encode the prepared columns once. The estimator supplies its own intercept.
        var builder = new DesignMatrixBuilder(index.RowCount);
        var branches = FitBranches(index, builder, sourceRows, cancellationToken);
        cancellationToken.ThrowIfCancellationRequested();
        training = builder.Build();
        return new(training.Schema, branches);
    }

    private FittedFeature[] FitBranches(FrameColumnIndex index, DesignMatrixBuilder builder, int[]? sourceRows,
        CancellationToken cancellationToken) =>
        Array.ConvertAll(_features, feature =>
        {
            cancellationToken.ThrowIfCancellationRequested();
            return feature.Fit(index, builder, sourceRows);
        });
}
