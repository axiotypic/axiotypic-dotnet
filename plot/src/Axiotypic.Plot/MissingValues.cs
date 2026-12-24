// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>Says what a statistic does with a missing value, such as a NaN or an NA.</summary>
/// <remarks>An infinite value is not missing. It is a problem under both settings.</remarks>
public enum MissingValues
{
    /// <summary><see cref="Figure.Prepare"/> reports that values are missing, and calculates nothing.</summary>
    Reject,

    /// <summary>The statistic is calculated from the other values, as if the missing rows did not exist.</summary>
    Omit,
}
