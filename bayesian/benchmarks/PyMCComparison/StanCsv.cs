// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Statistics.Bayesian.PyMCComparison;

/// <summary>Reads a log density followed by one gradient component per coordinate.</summary>
internal static class StanCsv
{
    internal static double[] ReadPoint(string row, string model, int point, int coordinates)
    {
        var fields = row.Split(',');
        if (fields.Length != coordinates + 1)
        {
            throw new InvalidDataException($"Incomplete result for {model} at point {point}.");
        }

        var numbers = new double[fields.Length];
        for (var i = 0; i < fields.Length; i++)
        {
            // CmdStan can write infinity as inf, +inf or -inf. The CSV is deleted after the check.
            if (!double.TryParse(fields[i], NumberStyles.Float, CultureInfo.InvariantCulture, out numbers[i])
                || !double.IsFinite(numbers[i]))
            {
                throw new InvalidDataException($"Invalid or nonfinite result for {model} at point {point}, column {i + 1}: '{fields[i]}'.");
            }
        }

        return numbers;
    }
}
