// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics;

namespace Axiotypic.MachineLearning;

/// <summary>The two labels of a yes-or-no outcome, and the rule that picks one of them from a probability.</summary>
/// <remarks>
/// A row gets the positive label if its probability is above the threshold, and the negative label if it is below. Two
/// rules are equal if all four values are.
/// </remarks>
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
    /// <remarks>Use the result with <see cref="Metrics"/> to score predictions of the positive label. A set of
    /// held-out rows may have only one label. The threshold applies to predictions, not to these observed labels.</remarks>
    /// <exception cref="ArgumentException">A target has neither label. The message names the zero-based row.</exception>
    public double[] EncodeTargets(ReadOnlySpan<double> targets) => EncodeTargets<double>(targets);

    /// <summary>Returns a new array with 1 for the positive label and 0 for the negative label, in input order.</summary>
    /// <remarks>As in <c>FitNumeric</c>, the comparison uses doubles. Conversion can round a target. A
    /// <see cref="BigInteger"/> outside the double range cannot match either label.</remarks>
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
