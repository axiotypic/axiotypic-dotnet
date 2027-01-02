// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;

namespace Axiotypic.Statistics.Bayesian.PyMCComparison;

/// <summary>Reads numerical fields from CmdStan output.</summary>
internal static class StanCsv
{
    // CmdStan can write infinity as inf, +inf or -inf. Report these and failed parses in the same way.
    internal static bool TryReadFinite(ReadOnlySpan<char> field, out double value) =>
        double.TryParse(field, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && double.IsFinite(value);

    /// <summary>Reads a log density followed by one gradient component per coordinate.</summary>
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
            if (!TryReadFinite(fields[i], out numbers[i]))
            {
                throw new InvalidDataException($"Invalid or nonfinite result for {model} at point {point}, column {i + 1}: '{fields[i]}'.");
            }
        }

        return numbers;
    }
}
