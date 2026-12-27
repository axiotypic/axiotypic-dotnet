// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>
/// The compensated-summation strategy used when summing floating-point values.
/// Stronger strategies trade throughput for reduced rounding error.
/// </summary>
public enum SummationCompensation
{
    /// <summary>
    /// Adds from left to right. A span, array or series summed in its own type can use a different order
    /// and retry after overflow.
    /// </summary>
    None,

    /// <summary>Combines adjacent blocks of equal size. Keeps a second sum in case a block overflows.</summary>
    Pairwise,

    /// <summary>Kahan–Babuška summation tracks a running correction term.</summary>
    KahanBabushka,

    /// <summary>Kahan–Babuška–Neumaier summation also handles addends larger than the running sum.</summary>
    KahanBabushkaNeumaier
}
