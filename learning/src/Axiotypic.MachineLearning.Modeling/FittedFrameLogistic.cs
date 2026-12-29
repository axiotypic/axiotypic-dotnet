// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;

namespace Axiotypic.MachineLearning.Modeling;

/// <summary>A fitted encoder and a binary logistic classifier for named columns.</summary>
/// <remarks>Prediction requires only the predictors. The fitted rules determine how to fill missing
/// values, scale numbers and handle unseen categories. The target and split key are unnecessary.</remarks>
public sealed class FittedFrameLogistic
{
    internal FittedFrameLogistic(FittedFeaturePlan encoder, LogisticClassificationModel model) =>
        (Encoder, Model) = (encoder, model);

    /// <summary>Gets the learned preparation rules and schema in coefficient order.</summary>
    public FittedFeaturePlan Encoder { get; }

    /// <summary>Gets the classifier for the encoded columns, including its intercept and slopes.</summary>
    public LogisticClassificationModel Model { get; }

    /// <summary>Gets the labels, threshold and decision at a tie used during prediction.</summary>
    public LabelRule LabelRule => Model.LabelRule;

    /// <summary>Predicts the log odds of the positive label for each row.</summary>
    /// <param name="data">A frame with the original predictors in any order. Extra columns are ignored.</param>
    /// <returns>One value per row in input order, or an empty array for a compatible frame with no rows.</returns>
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
