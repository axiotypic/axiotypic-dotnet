// Licensed to Axiotypic under one or more agreements.
// Axiotypic licenses this file to you under the MIT license.

namespace Axiotypic.Numerics;

/// <summary>
/// The bin width to use when resampling a time series.
/// </summary>
public enum ResamplingFrequency
{
    /// <summary>One bin per calendar day.</summary>
    Daily,

    /// <summary>One bin per calendar week.</summary>
    Weekly,

    /// <summary>One bin per calendar month.</summary>
    Monthly,

    /// <summary>One bin per calendar year.</summary>
    Yearly,
}
