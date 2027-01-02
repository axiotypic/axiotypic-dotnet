// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>Properties of the <see cref="double"/> format.</summary>
internal static class DoubleConstants
{
    /// <summary>The gap between 1 and the next double.</summary>
    public const double MachineEpsilon = 2.2204460492503131e-16;

    /// <summary>The smallest positive double that keeps full precision.</summary>
    public const double SmallestNormal = 2.2250738585072014E-308;

    /// <summary>
    /// Two to the power of -969. If the largest of several numbers is at least this, one that is 2⁵³ times smaller still
    /// keeps full precision.
    /// </summary>
    public const double SmallestPreciseScale = 2.004168360008973E-292;
}
