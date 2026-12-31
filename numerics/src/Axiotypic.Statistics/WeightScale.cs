// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

internal static class WeightScale
{
    /// <summary>Gets a common multiplier for weights whose largest value is positive and finite.</summary>
    public static double ForSum(double largest)
    {
        // A weight too small to represent as a share can still matter after summing up to 2^31 of
        // them and multiplying by up to 2^62 for a count variance. Keep 128 extra bits of range.
        // The sum stays below 2^160, so its square fits. The largest finite power of two is 2^1023.
        return Math.ScaleB(1.0, Math.Min(1023, 128 - Math.ILogB(largest)));
    }
}
