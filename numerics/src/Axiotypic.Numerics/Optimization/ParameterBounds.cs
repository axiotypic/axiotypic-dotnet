// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

internal static class ParameterBounds
{
    // Return whether at least one side of the box is finite.
    public static bool Validate(int n, ReadOnlySpan<double> lowerBounds, ReadOnlySpan<double> upperBounds)
    {
        if (lowerBounds.Length != n || upperBounds.Length != n)
        {
            throw new ArgumentException("Supply one lower and one upper bound for each parameter.",
                lowerBounds.Length != n ? nameof(lowerBounds) : nameof(upperBounds));
        }

        var bounded = false;
        for (var i = 0; i < n; i++)
        {
            var lower = lowerBounds[i];
            var upper = upperBounds[i];
            if (double.IsNaN(lower) || double.IsPositiveInfinity(lower))
            {
                throw new ArgumentException("Use a finite lower bound or negative infinity.", nameof(lowerBounds));
            }

            if (!(lower <= upper) || double.IsNegativeInfinity(upper))
            {
                throw new ArgumentException("Supply an upper bound that admits a finite value.", nameof(upperBounds));
            }

            bounded |= double.IsFinite(lower) || double.IsFinite(upper);
        }

        return bounded;
    }
}
