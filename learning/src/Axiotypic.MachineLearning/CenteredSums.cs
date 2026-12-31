// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.MachineLearning;

internal static class CenteredSums
{
    // Returns Σ (xⱼ − cⱼ) wⱼ. The magnitude is the sum of the sizes of its terms, which tells how many digits cancel. One
    // pass gives both, without a buffer for the centered row.
    internal static double Compute(ReadOnlySpan<double> values, double[] centers, ReadOnlySpan<double> slopes,
        out double magnitude)
    {
        var sum = 0.0;
        magnitude = 0;
        var j = 0;
        if (Vector.IsHardwareAccelerated && values.Length >= Vector<double>.Count)
        {
            Vector<double> sums = default, magnitudes = default;
            for (; j <= values.Length - Vector<double>.Count; j += Vector<double>.Count)
            {
                var centered = new Vector<double>(values[j..]) - new Vector<double>(centers, j);
                var terms = centered * new Vector<double>(slopes[j..]);
                sums += terms;
                magnitudes += Vector.Abs(terms);
            }

            sum = Vector.Sum(sums);
            magnitude = Vector.Sum(magnitudes);
        }

        for (; j < values.Length; j++)
        {
            var term = (values[j] - centers[j]) * slopes[j];
            sum += term;
            magnitude += Math.Abs(term);
        }

        return sum;
    }
}
