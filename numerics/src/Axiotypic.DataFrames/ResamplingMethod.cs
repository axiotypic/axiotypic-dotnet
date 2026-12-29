// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>How <see cref="Resampler"/> combines the values in one period.</summary>
public enum ResamplingMethod
{
    /// <summary>
    /// The arithmetic mean. The sum of integers is checked, and their mean drops its fraction.
    /// </summary>
    Mean,

    /// <summary>
    /// The sum. A sum of integers that overflows throws an <see cref="OverflowException"/>.
    /// </summary>
    Sum,

    /// <summary>
    /// The first value in the period.
    /// </summary>
    First,

    /// <summary>
    /// The last value in the period.
    /// </summary>
    Last,

    /// <summary>
    /// The smallest value in the period.
    /// </summary>
    Min,

    /// <summary>
    /// The largest value in the period.
    /// </summary>
    Max,
}
