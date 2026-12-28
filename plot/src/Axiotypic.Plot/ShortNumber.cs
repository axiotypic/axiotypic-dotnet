// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>A number in the forms that <see cref="DoublePair"/> can subtract exactly. Most numbers have at least one.</summary>
/// <param name="Double">The same number as a double, or null when no double is equal to it.</param>
/// <param name="Trillionths">
/// The same number as a count of 10^-12, or null when it is not a whole count of at most <see cref="MaxBits"/> bits. The
/// difference of two counts then has at most 106 bits, which is what a pair of doubles can hold.
/// </param>
internal readonly record struct ShortNumber(double? Double, Int128? Trillionths)
{
    /// <summary>How many decimals a count can hold.</summary>
    public const int Decimals = 12;

    /// <summary>The count of the number one, which is ten to the power of <see cref="Decimals"/>.</summary>
    public const long One = 1_000_000_000_000;

    /// <summary>The most bits of a count. A 64-bit integer needs 104 and a decimal 96.</summary>
    public const int MaxBits = 105;

    /// <summary>Gets whether one of the forms shows that the number is above zero. With no form this is not known.</summary>
    public bool IsPositive => Double > 0 || Trillionths > 0;
}
