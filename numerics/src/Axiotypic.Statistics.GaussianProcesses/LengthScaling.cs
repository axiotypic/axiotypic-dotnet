// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.GaussianProcesses;

internal static class LengthScaling
{
    internal static void Validate(double lengthScale)
    {
        if (!double.IsFinite(lengthScale) || lengthScale <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(lengthScale), lengthScale,
                "Length scale must be finite and positive.");
        }
    }

    // Both the stationary covariance and its spectral density require strictly positive variance.
    internal static void Validate(double lengthScale, double variance)
    {
        Validate(lengthScale);
        if (!double.IsFinite(variance) || variance <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(variance), variance, "Variance must be finite and positive.");
        }
    }

    // (x - y) / lengthScale. It can be finite even when the difference of opposite extremes overflows.
    internal static double Difference(double x, double y, double lengthScale)
    {
        var difference = x - y;
        return double.IsFinite(difference) ? difference / lengthScale : x / lengthScale - y / lengthScale;
    }
}
