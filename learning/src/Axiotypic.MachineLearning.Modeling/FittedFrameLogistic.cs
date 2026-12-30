// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics.Serialization;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>A fitted encoder and a binary logistic classifier for named columns.</summary>
/// <remarks>
/// <para>
/// The fitted rules determine how to fill missing values, scale numbers and handle unseen
/// categories. Supply the original predictors in any order. The target and split key are unnecessary.
/// </para>
/// <para>
/// Choose the result you need. For example, if <see cref="PredictLogOdds"/> gives <c>ln(3)</c>,
/// the odds are 3 to 1. Then <see cref="PredictProbabilities(IReadOnlyDataFrame)"/> gives <c>3 / (3 + 1) = 0.75</c>.
/// With the default rule <see cref="PredictLabels"/> gives 1. A threshold of 0.8 would give 0
/// for the same probability. A call through <see cref="IFramePredictor"/> always returns the
/// positive label's probability (<see cref="PredictionScale.Probability"/>).
/// </para>
/// <para>
/// The methods ending in <c>Into</c> let you reuse an output buffer. They prepare and score
/// the whole frame in temporary storage before copying results, so a failure leaves the buffer unchanged.
/// </para>
/// </remarks>
public sealed class FittedFrameLogistic : IFramePredictor, ISaveWithLabelRule
{
    internal FittedFrameLogistic(FittedFeaturePlan encoder, LogisticClassificationModel model) =>
        (Encoder, Model) = (encoder, model);

    /// <summary>Gets the learned preparation rules and schema in coefficient order.</summary>
    public FittedFeaturePlan Encoder { get; }

    /// <summary>Gets the required columns in encoder order, each with the predictor role.</summary>
    public IReadOnlyList<PredictorInput> Inputs => Encoder.PredictorInputs;

    /// <summary>Gets the classifier for the encoded columns, including its intercept and slopes.</summary>
    public LogisticClassificationModel Model { get; }

    /// <summary>Gets the labels, probability threshold and decision at a tie. Saving preserves all three.</summary>
    public LabelRule LabelRule => Model.LabelRule;

    /// <summary>Gets what the file keeps from training. It contains fitted results only.</summary>
    /// <remarks>The file omits the rows and the target name. Category keys can still identify people.</remarks>
    public SavedTrainingData TrainingData => Model.TrainingData;

    /// <summary>Writes the fitted encoder, classifier and decision rule and leaves the stream open.</summary>
    /// <param name="destination">A writable stream positioned where the file should start.</param>
    /// <param name="limits">File size and dimension limits, or null for the defaults.
    /// Each indicator counts as a separate encoded column.</param>
    /// <remarks>The writer checks support and limits before writing. Text comparisons must be ordinal,
    /// with or without case sensitivity. Check <see cref="TrainingData"/> before sharing the file.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="destination"/> is null.</exception>
    /// <exception cref="NotSupportedException">A step, name or comparer cannot be saved, encoded column
    /// names repeat or a limit is exceeded.</exception>
    public void Save(Stream destination, SavedFileLimits? limits = null) =>
        FramePredictorFormat.Save(destination, this, limits ?? SavedFileLimits.Default, LabelRule);

    void ISaveWithLabelRule.Save(Stream destination, SavedFileLimits limits, LabelRule rule) =>
        FramePredictorFormat.Save(destination, this, limits, rule);

    /// <summary>Reads a fitted classifier from the current position to the end and leaves the stream open.</summary>
    /// <param name="source">A readable stream positioned at the first byte of the saved classifier.</param>
    /// <param name="limits">File size and dimension limits, or null for the defaults.</param>
    /// <returns>A classifier that takes the original predictors in any order without a target column.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="source"/> is null.</exception>
    /// <exception cref="FormatException">The file is invalid, is for another model, has trailing data,
    /// uses an unsupported version or exceeds a limit.</exception>
    public static FittedFrameLogistic Load(Stream source, SavedFileLimits? limits = null) =>
        FramePredictorFormat.LoadLogistic(source, limits ?? SavedFileLimits.Default);

    double[] IFramePredictor.Predict(IReadOnlyDataFrame data) => PredictProbabilities(data);

    void IFramePredictor.PredictInto(IReadOnlyDataFrame data, Span<double> destination) =>
        PredictProbabilitiesInto(data, destination);

    /// <summary>Predicts the log odds of the positive label for each row.</summary>
    /// <param name="data">A frame with the original predictors in any order. Extra columns are ignored.</param>
    /// <returns>One value per row in input order, or an empty array for a compatible frame with no rows.</returns>
    /// <remarks>Zero means equal odds. A positive value means a probability above one half.
    /// The decision threshold affects the predicted label alone.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is null.</exception>
    /// <exception cref="ArgumentException">A predictor is incompatible or the matrix is too large.</exception>
    /// <exception cref="OverflowException">Scaling or prediction exceeds the numeric range.</exception>
    public double[] PredictLogOdds(IReadOnlyDataFrame data) => Predict(data, Output.LogOdds);

    /// <summary>Writes the log odds of the positive label for each row in input order.</summary>
    /// <param name="data">A frame with the original predictors in any order. It may have zero rows.</param>
    /// <param name="destination">One element per row, separate from the numeric predictors.
    /// A failed prediction leaves the destination unchanged.</param>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is null.</exception>
    /// <exception cref="ArgumentException">The data cannot be encoded, the destination length is wrong
    /// or the destination overlaps a predictor.</exception>
    /// <exception cref="OverflowException">Scaling or prediction exceeds the numeric range.</exception>
    public void PredictLogOddsInto(IReadOnlyDataFrame data, Span<double> destination) =>
        PredictInto(data, destination, Output.LogOdds);

    /// <summary>Predicts the probability of the positive label for each row.</summary>
    /// <param name="data">A frame with the original predictors in any order. Extra columns are ignored.</param>
    /// <returns>One value per row in input order, or an empty array for a compatible frame with no rows.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is null.</exception>
    /// <exception cref="ArgumentException">A predictor is incompatible or the matrix is too large.</exception>
    /// <exception cref="OverflowException">Scaling or prediction exceeds the numeric range.</exception>
    public double[] PredictProbabilities(IReadOnlyDataFrame data) => Predict(data, Output.Probabilities);

    /// <summary>Writes the probability of the positive label for each row in input order.</summary>
    /// <param name="data">A frame with the original predictors in any order. It may have zero rows.</param>
    /// <param name="destination">One element per row, separate from the numeric predictors.
    /// A failed prediction leaves the destination unchanged.</param>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is null.</exception>
    /// <exception cref="ArgumentException">The data cannot be encoded, the destination length is wrong
    /// or the destination overlaps a predictor.</exception>
    /// <exception cref="OverflowException">Scaling or prediction exceeds the numeric range.</exception>
    public void PredictProbabilitiesInto(IReadOnlyDataFrame data, Span<double> destination) =>
        PredictInto(data, destination, Output.Probabilities);

    /// <summary>Predicts the label chosen by the fitted threshold and tie rule for each row.</summary>
    /// <param name="data">A frame with the original predictors in any order. Extra columns are ignored.</param>
    /// <returns>One value per row in input order, or an empty array for a compatible frame with no rows.</returns>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is null.</exception>
    /// <exception cref="ArgumentException">A predictor is incompatible or the matrix is too large.</exception>
    /// <exception cref="OverflowException">Scaling or prediction exceeds the numeric range.</exception>
    public double[] PredictLabels(IReadOnlyDataFrame data) => Predict(data, Output.Labels);

    /// <summary>Writes the label chosen by the fitted threshold and tie rule for each row in input order.</summary>
    /// <param name="data">A frame with the original predictors in any order. It may have zero rows.</param>
    /// <param name="destination">One element per row, separate from the numeric predictors.
    /// A failed prediction leaves the destination unchanged.</param>
    /// <exception cref="ArgumentNullException"><paramref name="data"/> is null.</exception>
    /// <exception cref="ArgumentException">The data cannot be encoded, the destination length is wrong
    /// or the destination overlaps a predictor.</exception>
    /// <exception cref="OverflowException">Scaling or prediction exceeds the numeric range.</exception>
    public void PredictLabelsInto(IReadOnlyDataFrame data, Span<double> destination) =>
        PredictInto(data, destination, Output.Labels);

    private double[] Predict(IReadOnlyDataFrame data, Output output)
    {
        ArgumentNullException.ThrowIfNull(data);
        return Predict(new FrameColumnIndex(data), output, default);
    }

    private void PredictInto(IReadOnlyDataFrame data, Span<double> destination, Output output)
    {
        ArgumentNullException.ThrowIfNull(data);
        var frame = new FrameColumnIndex(data);
        if (frame.RowCount != destination.Length)
        {
            throw new ArgumentException("Supply one destination element per row.", nameof(destination));
        }

        Predict(frame, output, destination).CopyTo(destination);
    }

    internal double[] PredictProbabilities(IReadOnlyDataFrame data, int[] sourceRows) =>
        Predict(new FrameColumnIndex(data), Output.Probabilities, default, sourceRows);

    private double[] Predict(FrameColumnIndex frame, Output output, ReadOnlySpan<double> destination,
        int[]? sourceRows = null)
    {
        var (matrix, predictions) = Encoder.Encode(frame, sourceRows, destination);
        var features = matrix.AsTensorSpan();
        switch (output)
        {
            case Output.LogOdds:
                Model.PredictLogOddsInto(features, predictions);
                break;
            case Output.Probabilities:
                Model.PredictProbabilitiesInto(features, predictions);
                break;
            case Output.Labels:
                Model.PredictLabelsInto(features, predictions);
                break;
        }

        return predictions;
    }

    private enum Output
    {
        LogOdds,
        Probabilities,
        Labels,
    }
}
