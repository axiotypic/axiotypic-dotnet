// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Measurements;

/// <summary>The strongest interpretation justified by a variable's measurement protocol.</summary>
public enum MeasurementScale
{
    /// <summary>Uninitialised. Invalid for a variable.</summary>
    Unspecified = 0,

    /// <summary>Category membership.</summary>
    Nominal = 1,

    /// <summary>Ordered values without a distance interpretation.</summary>
    Ordinal = 2,

    /// <summary>Differences are meaningful, with a conventional origin.</summary>
    Interval = 3,

    /// <summary>Ratios are meaningful, with a fixed zero.</summary>
    Ratio = 4,

    /// <summary>The origin and unit are both fixed.</summary>
    Absolute = 5,
}
