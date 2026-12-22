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
    /// No error compensation. Values are added from left to right, except that a span, array or series summed in its
    /// own type may be added in any order.
    /// </summary>
    None,

    /// <summary>Pairwise (cascade) summation; lower error than <see cref="None"/>.</summary>
    Pairwise,

    /// <summary>Kahan–Babuška compensated summation; tracks a running correction term.</summary>
    KahanBabushka,

    /// <summary>Kahan–Babuška–Neumaier compensated summation; handles addends larger than the running sum.</summary>
    KahanBabushkaNeumaier
}
