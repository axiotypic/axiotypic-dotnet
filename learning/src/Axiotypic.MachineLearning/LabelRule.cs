// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics;

namespace Axiotypic.MachineLearning;

/// <summary>The two labels of a yes-or-no outcome, and the rule that picks one of them from a probability.</summary>
/// <remarks>
/// A probability above the threshold gives the positive label. Below it the result is negative. By default a
/// probability of 0.5 or more gives label 1 and a lower probability gives label 0. Two rules are equal if all four
/// values match.
/// </remarks>
/// <example>
/// If 0 means failure and 1 means success, the probability of failure needs a 1 in the encoded targets wherever the
/// original label was 0.
/// <code>
/// using Axiotypic.MachineLearning;
///
/// var failure = new LabelRule(positiveLabel: 0, negativeLabel: 1);
/// double[] labels = [0, 1];
/// double[] observed = failure.EncodeTargets(labels); // [1, 0]
/// double loss = Metrics.BrierScore(observed, [0.8, 0.3]); // (0.2² + 0.3²) / 2 = 0.065
/// </code>
/// In F#, use the same rule to encode observed failures. The decision threshold does not affect the Brier score.
/// <code language="fsharp">
/// open Axiotypic.MachineLearning
///
/// let failure = LabelRule(positiveLabel = 0., negativeLabel = 1.)
/// let observed = failure.EncodeTargets [| 0.; 1. |] // [| 1.; 0. |]
/// let probabilities = [| 0.8; 0.3 |]
/// let loss = Metrics.BrierScore(observed, probabilities) // 0.065
/// </code>
/// </example>
public sealed record LabelRule
{
    /// <summary>Sets both labels, the threshold and what happens at a tie.</summary>
    /// <param name="positiveLabel">The label that the probabilities are about.</param>
    /// <param name="negativeLabel">The other label.</param>
    /// <param name="threshold">The probability that separates the two labels, from 0 to 1.</param>
    /// <param name="tieIsPositive">Whether a probability equal to the threshold gives the positive label.</param>
    /// <exception cref="ArgumentException">The labels are equal, or one is not finite.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The threshold is not from 0 to 1.</exception>
    public LabelRule(double positiveLabel = 1, double negativeLabel = 0, double threshold = 0.5, bool tieIsPositive = true)
    {
        CheckLabel(positiveLabel, nameof(positiveLabel));
        CheckLabel(negativeLabel, nameof(negativeLabel));
        if (positiveLabel == negativeLabel)
        {
            throw new ArgumentException("The two labels must differ.", nameof(negativeLabel));
        }

        if (!(threshold is >= 0 and <= 1))
        {
            throw new ArgumentOutOfRangeException(nameof(threshold), threshold, "The threshold must be from 0 to 1.");
        }

        PositiveLabel = positiveLabel;
        NegativeLabel = negativeLabel;
        Threshold = threshold;
        TieIsPositive = tieIsPositive;
    }

    /// <summary>Gets the label that the probabilities are about.</summary>
    public double PositiveLabel { get; }

    /// <summary>Gets the other label.</summary>
    public double NegativeLabel { get; }

    /// <summary>Gets the probability that separates the two labels.</summary>
    public double Threshold { get; }

    /// <summary>Gets whether a probability equal to the threshold gives the positive label.</summary>
    public bool TieIsPositive { get; }

    /// <summary>Returns a new array with 1 for the positive label and 0 for the negative label, in input order.</summary>
    /// <remarks>Use the result with <see cref="Metrics"/> to score predictions of the positive label. Methods such as
    /// <see cref="Metrics.BrierScoreFromLabels(ReadOnlySpan{double}, ReadOnlySpan{double}, LabelRule)"/> take the
    /// original labels and this rule instead. A set of held-out rows may have only one label. The threshold applies to
    /// predictions, not to these observed labels.</remarks>
    /// <param name="targets">Observed labels in the original coding of this rule.</param>
    /// <exception cref="ArgumentException">A target has neither label. The message names the zero-based row.</exception>
    public double[] EncodeTargets(ReadOnlySpan<double> targets) => EncodeTargets<double>(targets);

    /// <summary>Returns a new array with 1 for the positive label and 0 for the negative label, in input order.</summary>
    /// <remarks>As in <c>FitNumeric</c>, the comparison uses doubles. Conversion can round a target. A
    /// <see cref="BigInteger"/> outside the double range cannot match either label.</remarks>
    /// <typeparam name="T">Numeric type of the observed labels.</typeparam>
    /// <param name="targets">Observed labels in the original coding of this rule.</param>
    /// <exception cref="ArgumentException">A target has neither label. The message names the zero-based row.</exception>
    /// <exception cref="OverflowException">A checked conversion to double overflows.</exception>
    /// <exception cref="NotSupportedException">The number type has no conversion to double.</exception>
    public double[] EncodeTargets<T>(ReadOnlySpan<T> targets) where T : struct, INumberBase<T> =>
        EncodeTargets(targets, nameof(targets));

    internal double[] EncodeTargets<T>(ReadOnlySpan<T> targets, string parameter) where T : struct, INumberBase<T>
    {
        var encoded = new double[targets.Length];
        for (var row = 0; row < targets.Length; row++)
        {
            var label = NumericInput.InRange(targets[row]) ? double.CreateChecked(targets[row]) : double.NaN;
            if (label == PositiveLabel)
            {
                encoded[row] = 1;
            }
            else if (label != NegativeLabel)
            {
                throw new ArgumentException($"Target at row {row} must be {Text(NegativeLabel)} or {Text(PositiveLabel)}.",
                    parameter);
            }
        }

        return encoded;
    }

    // Gets the label that all of these rows have, or null if both labels occur.
    internal string? FindOnlyLabel(int rows, int positiveRows) =>
        positiveRows == 0 ? Text(NegativeLabel) : positiveRows == rows ? Text(PositiveLabel) : null;

    // The labels are common to every plan and fold of a run, but the threshold might not be, so leave it out.
    internal string DescribeLabels() =>
        $"The positive label is {Text(PositiveLabel)} and the negative label is {Text(NegativeLabel)}.";

    internal bool IsPositive(double probability) => TieIsPositive ? probability >= Threshold : probability > Threshold;

    // Replaces each probability with a label.
    internal void Apply(Span<double> probabilities)
    {
        for (var row = 0; row < probabilities.Length; row++)
        {
            probabilities[row] = IsPositive(probabilities[row]) ? PositiveLabel : NegativeLabel;
        }
    }

    private static void CheckLabel(double label, string parameter)
    {
        if (!double.IsFinite(label))
        {
            throw new ArgumentException("A label must be finite.", parameter);
        }
    }

    private static string Text(double label) => label.ToString(CultureInfo.InvariantCulture);
}
