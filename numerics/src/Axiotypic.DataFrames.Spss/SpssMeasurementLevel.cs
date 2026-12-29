// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames.Spss;

/// <summary>The measurement level that a file gives a variable.</summary>
public enum SpssMeasurementLevel
{
    /// <summary>The file gives none.</summary>
    Unknown = 0,

    /// <summary>Categories without an order.</summary>
    Nominal = 1,

    /// <summary>Categories in order.</summary>
    Ordinal = 2,

    /// <summary>Numbers whose differences have a meaning.</summary>
    Scale = 3,
}
