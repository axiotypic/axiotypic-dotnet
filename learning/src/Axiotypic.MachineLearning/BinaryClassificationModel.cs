// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

/// <summary>Base for fitted classifiers that check the shape and values of a feature matrix.</summary>
/// <remarks>A derived class only has to give the log odds. This class turns them into probabilities and labels.</remarks>
public abstract class BinaryClassificationModel : IBinaryClassificationModel
{
    private static readonly object s_nanProbability = new();

    /// <summary>Records the positive width of the training inputs and the rule that picks a label.</summary>
    /// <param name="featureCount">Number of training columns, excluding the intercept.</param>
    /// <param name="labelRule">The labels and the rule for converting a probability to a label.</param>
    protected BinaryClassificationModel(int featureCount, LabelRule labelRule)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(featureCount);
        ArgumentNullException.ThrowIfNull(labelRule);
        FeatureCount = featureCount;
        LabelRule = labelRule;
    }

    /// <inheritdoc/>
    public int FeatureCount { get; }

    /// <inheritdoc/>
    public LabelRule LabelRule { get; }

    /// <inheritdoc/>
    public virtual bool AcceptsMissingFeatures => false;

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have the wrong shape, or a value is not valid.</exception>
    /// <exception cref="OverflowException">A calculation left the range of a double, so a result is not a number.</exception>
    public double[] PredictLogOdds(Tensor<double> features) => Predict(features, Output.LogOdds);

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features or the destination have the wrong shape, they overlap, or a value
    /// is not valid.</exception>
    /// <exception cref="OverflowException">A calculation left the range of a double, so a result is not a number.</exception>
    public void PredictLogOddsInto(in ReadOnlyTensorSpan<double> features, Span<double> destination) =>
        PredictInto(features, destination, Output.LogOdds);

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have the wrong shape, or a value is not valid.</exception>
    /// <exception cref="OverflowException">A calculation left the range of a double, so a result is not a number.</exception>
    public double[] PredictProbabilities(Tensor<double> features) => Predict(features, Output.Probability);

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features or the destination have the wrong shape, they overlap, or a value
    /// is not valid.</exception>
    /// <exception cref="OverflowException">A calculation left the range of a double, so a result is not a number.</exception>
    public void PredictProbabilitiesInto(in ReadOnlyTensorSpan<double> features, Span<double> destination) =>
        PredictInto(features, destination, Output.Probability);

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features have the wrong shape, or a value is not valid.</exception>
    /// <exception cref="OverflowException">A calculation left the range of a double, so a result is not a number.</exception>
    public double[] PredictLabels(Tensor<double> features) => Predict(features, Output.Label);

    /// <inheritdoc/>
    /// <exception cref="ArgumentException">The features or the destination have the wrong shape, they overlap, or a value
    /// is not valid.</exception>
    /// <exception cref="OverflowException">A calculation left the range of a double, so a result is not a number.</exception>
    public void PredictLabelsInto(in ReadOnlyTensorSpan<double> features, Span<double> destination) =>
        PredictInto(features, destination, Output.Label);

    /// <summary>Writes the log odds of the positive label for a nonempty matrix of validated features.</summary>
    /// <remarks>The destination has one element per row and does not overlap the features.</remarks>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <param name="destination">A separate buffer with exactly one element per row, in input order.</param>
    protected abstract void PredictLogOddsCore(in ReadOnlyTensorSpan<double> features, Span<double> destination);

    /// <summary>Writes the probability of the positive label for a nonempty matrix of validated features.</summary>
    /// <remarks>
    /// The destination has one element per row and does not overlap the features. By default this converts the log odds.
    /// Override it if the model knows the probability itself, so that no digits are lost on the way.
    /// </remarks>
    /// <param name="features">One row per observation, with the same columns in the same order as in training.</param>
    /// <param name="destination">A separate buffer with exactly one element per row, in input order.</param>
    protected virtual void PredictProbabilitiesCore(in ReadOnlyTensorSpan<double> features, Span<double> destination)
    {
        PredictLogOddsCore(features, destination);
        LogOdds.ToProbabilities(destination);
    }

    private double[] Predict(Tensor<double> features, Output kind)
    {
        ArgumentNullException.ThrowIfNull(features);
        var view = features.AsReadOnlyTensorSpan();
        var output = new double[DenseData.CheckWidth(view, FeatureCount)];
        DenseData.CheckFeatures(view, acceptsMissingFeatures: AcceptsMissingFeatures);
        PredictChecked(view, output, kind);
        return output;
    }

    private void PredictInto(in ReadOnlyTensorSpan<double> features, Span<double> destination, Output kind)
    {
        if (DenseData.CheckWidth(features, FeatureCount) != destination.Length)
        {
            throw new ArgumentException("Supply one destination element per row.", nameof(destination));
        }

        DenseData.CheckFeatures(features, destination, AcceptsMissingFeatures);
        PredictChecked(features, destination, kind);
    }

    // Validation can identify the source row only after the model has finished writing probabilities.
    internal static bool HasNaNProbability(OverflowException error) => error.Data.Contains(s_nanProbability);

    private void PredictChecked(in ReadOnlyTensorSpan<double> features, Span<double> destination, Output kind)
    {
        if (destination.IsEmpty)
        {
            return;
        }

        if (kind == Output.LogOdds)
        {
            PredictLogOddsCore(features, destination);
        }
        else
        {
            PredictProbabilitiesCore(features, destination);
        }

        // An infinity is a valid log odds, but the difference of two infinities is not a number.
        if (TensorPrimitives.IsNaNAny<double>(destination))
        {
            var error = new OverflowException(
                "A prediction is not a number, because a calculation left the range of a double.");
            if (kind == Output.Probability)
            {
                error.Data[s_nanProbability] = true;
            }

            throw error;
        }

        if (kind == Output.Label)
        {
            LabelRule.Apply(destination);
        }
    }

    private enum Output
    {
        LogOdds,
        Probability,
        Label,
    }
}

internal static class LogOdds
{
    private const int Chunk = 256;

    // Replaces log odds with probabilities. Log odds of 1000 give 1 and of -1000 give 0. NaN stays NaN.
    internal static void ToProbabilities(Span<double> values)
    {
        // The kernel cannot write over its input.
        Span<double> scratch = stackalloc double[Math.Min(values.Length, Chunk)];
        while (!values.IsEmpty)
        {
            var part = values[..Math.Min(values.Length, Chunk)];
            var input = scratch[..part.Length];
            part.CopyTo(input);
            ExponentialKernels.Sigmoid<double>(input, part);
            values = values[part.Length..];
        }
    }

    // The log odds of a share of rows. Exchanging the two counts changes only the sign.
    internal static double FromCounts(double positive, double negative)
    {
        var larger = Math.Max(positive, negative);
        var smaller = Math.Min(positive, negative);

        // Rounding a ratio near 1 would cost its logarithm most of its digits. The difference of the counts is exact.
        var magnitude = larger < 2 * smaller
            ? 2 * Math.Atanh((larger - smaller) / (larger + smaller))
            : Math.Log(larger / smaller);
        return positive < negative ? -magnitude : magnitude;
    }
}
