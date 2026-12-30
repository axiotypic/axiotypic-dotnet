// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

// The rules for a matrix with one row per observation and one column per class.
internal static class ProbabilityRows
{
    // Probabilities in single precision still pass, and so do fewer than 20 rounded to six decimals, which are each at
    // most 5e-7 away. Scores that are not one distribution, such as those of separate binary models, do not.
    internal const double SumTolerance = 1e-5;

    // Returns the number of rows, which can be zero.
    internal static int CheckShape(in ReadOnlyTensorSpan<double> probabilities, int classes, string parameter)
    {
        if (probabilities.Rank != 2 || probabilities.Lengths[1] != classes)
        {
            throw new ArgumentException($"Supply a matrix with one row per observation and {classes} columns, one for each "
                + "class.", parameter);
        }

        return checked((int)probabilities.Lengths[0]);
    }

    // Returns the first column with the highest probability.
    internal static int Pick(ReadOnlySpan<double> probabilities, int row, string parameter) =>
        TryPick(probabilities, out var column) ? column : throw new ArgumentException(
            $"Row {row} must have probabilities from 0 to 1 that add up to 1.", parameter);

    internal static bool TryPick(ReadOnlySpan<double> probabilities, out int column)
    {
        column = 0;
        var sum = 0.0;
        for (var i = 0; i < probabilities.Length; i++)
        {
            // The comparison is false for NaN.
            if (!(probabilities[i] is >= 0 and <= 1))
            {
                return false;
            }

            sum += probabilities[i];
            if (probabilities[i] > probabilities[column])
            {
                column = i;
            }
        }

        return Math.Abs(sum - 1) <= SumTolerance;
    }
}
