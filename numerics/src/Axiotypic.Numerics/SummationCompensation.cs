// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>
/// The compensated-summation strategy used when summing floating-point values.
/// Stronger strategies trade throughput for reduced rounding error.
/// </summary>
public enum SummationCompensation
{
    /// <summary>Naive left-to-right summation with no error compensation.</summary>
    None,

    /// <summary>Pairwise (cascade) summation; lower error than naive, very low overhead.</summary>
    Pairwise,

    /// <summary>Kahan–Babuška compensated summation; tracks a running correction term.</summary>
    KahanBabushka,

    /// <summary>Kahan–Babuška–Neumaier compensated summation; handles addends larger than the running sum.</summary>
    KahanBabushkaNeumaier
}
