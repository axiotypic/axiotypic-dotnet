// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>
/// The aggregation applied to the source values that fall into each bin
/// when resampling a series.
/// </summary>
public enum ResamplingMethod
{
    /// <summary>
    /// Take the arithmetic mean. Integer accumulation is checked and division truncates.
    /// </summary>
    Mean,

    /// <summary>
    /// Sum the values in each bin using unchecked addition.
    /// </summary>
    Sum,

    /// <summary>
    /// Resample by taking the first value in each new bin.
    /// </summary>
    First,

    /// <summary>
    /// Resample by taking the last value in each new bin.
    /// </summary>
    Last,

    /// <summary>
    /// Resample by taking the minimum value in each new bin.
    /// </summary>
    Min,

    /// <summary>
    /// Resample by taking the maximum value in each new bin.
    /// </summary>
    Max,
}
