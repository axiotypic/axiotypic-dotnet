// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;

namespace Axiotypic.Learning;

/// <summary>A fitted classifier for an outcome with two labels.</summary>
/// <remarks>
/// For each row it gives the log odds, the probability and the label. The log odds are the raw score of the model. They
/// can be any number, and zero means that both labels are equally likely. The probability is
/// <c>1 / (1 + exp(-logOdds))</c>. The label follows from the probability by the <see cref="LabelRule"/>.
/// </remarks>
public interface IBinaryClassificationModel
{
    /// <summary>Whether this model accepts NaN for a missing feature. The default is false. Infinities are invalid.</summary>
    bool AcceptsMissingFeatures => false;

    /// <summary>Number of input features, excluding any intercept supplied by the model.</summary>
    int FeatureCount { get; }

    /// <summary>The two labels, and the rule that picks one of them from a probability.</summary>
    LabelRule LabelRule { get; }

    /// <summary>Returns the natural logarithm of the odds of the positive label, in input row order.</summary>
    /// <remarks>They are infinite if the model gives a probability of exactly 0 or 1.</remarks>
    double[] PredictLogOdds(Tensor<double> features);

    /// <summary>Writes the log odds of the positive label to a disjoint destination with one element per row.</summary>
    void PredictLogOddsInto(in ReadOnlyTensorSpan<double> features, Span<double> destination);

    /// <summary>Returns the probability of the positive label, from 0 to 1, in input row order.</summary>
    double[] PredictProbabilities(Tensor<double> features);

    /// <summary>Writes the probability of the positive label to a disjoint destination with one element per row.</summary>
    void PredictProbabilitiesInto(in ReadOnlyTensorSpan<double> features, Span<double> destination);

    /// <summary>Returns the label that the rule picks for each row, in input row order.</summary>
    double[] PredictLabels(Tensor<double> features);

    /// <summary>Writes the label that the rule picks to a disjoint destination with one element per row.</summary>
    void PredictLabelsInto(in ReadOnlyTensorSpan<double> features, Span<double> destination);
}

/// <summary>Base for fitted classifiers that check the shape and values of a feature matrix.</summary>
/// <remarks>A derived class only has to give the log odds. This class turns them into probabilities and labels.</remarks>
public abstract class BinaryClassificationModel : IBinaryClassificationModel
{
    /// <summary>Records the positive width of the training inputs and the rule that picks a label.</summary>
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
    protected abstract void PredictLogOddsCore(in ReadOnlyTensorSpan<double> features, Span<double> destination);

    /// <summary>Writes the probability of the positive label for a nonempty matrix of validated features.</summary>
    /// <remarks>
    /// The destination has one element per row and does not overlap the features. By default this converts the log odds.
    /// Override it if the model knows the probability itself, so that no digits are lost on the way.
    /// </remarks>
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
            throw new OverflowException("A prediction is not a number, because a calculation left the range of a double.");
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
    internal static double FromCounts(int positive, int negative)
    {
        var larger = (double)Math.Max(positive, negative);
        var smaller = (double)Math.Min(positive, negative);

        // Rounding a ratio near 1 would cost its logarithm most of its digits. The difference of the counts is exact.
        var magnitude = larger < 2 * smaller
            ? 2 * Math.Atanh((larger - smaller) / (larger + smaller))
            : Math.Log(larger / smaller);
        return positive < negative ? -magnitude : magnitude;
    }
}
