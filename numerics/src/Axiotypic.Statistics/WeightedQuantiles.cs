// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>The quantiles of weighted draws, which a posterior and a saved predictor share.</summary>
internal static class WeightedQuantiles
{
    /// <summary>Gets the first values whose cumulative weights reach two probabilities.</summary>
    /// <remarks>
    /// The weighted empirical distribution is discrete. Values with a weight of zero do not define its endpoints.
    /// </remarks>
    /// <param name="values">The values in ascending order.</param>
    /// <param name="weights">The weight of each value. They sum to 1, apart from rounding.</param>
    /// <param name="lower">The smaller probability.</param>
    /// <param name="upper">The larger probability.</param>
    public static (double Lower, double Upper) Find(ReadOnlySpan<double> values, ReadOnlySpan<double> weights, double lower,
        double upper)
    {
        var mass = 0.0;
        var correction = 0.0;
        var left = double.NaN;
        var last = double.NaN;
        for (var i = 0; i < values.Length; i++)
        {
            if (weights[i] > 0)
            {
                last = values[i];
                // Compensate the running sum and allow one ulp for rounded input weights.
                var increment = weights[i] - correction;
                var next = mass + increment;
                correction = (next - mass) - increment;
                mass = next;
                var boundary = Math.BitIncrement(mass);
                if (double.IsNaN(left) && lower < 1 && boundary >= lower)
                {
                    left = last;
                }

                if (upper < 1 && boundary >= upper)
                {
                    break;
                }
            }
        }

        return (double.IsNaN(left) ? last : left, last);
    }
}
