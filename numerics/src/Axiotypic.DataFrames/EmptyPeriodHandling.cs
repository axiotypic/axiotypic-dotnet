// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>What <see cref="Resampler"/> does with a period that has no observations.</summary>
public enum EmptyPeriodHandling
{
    /// <summary>
    /// Leaves the period out, so the row before another can be from more than one period earlier.
    /// </summary>
    Omit,

    /// <summary>Gives the period a row with a missing value: NaN or NA.</summary>
    Missing,

    /// <summary>Gives the period a row with the value zero, whatever the <see cref="ResamplingMethod"/>.</summary>
    Zero,
}
