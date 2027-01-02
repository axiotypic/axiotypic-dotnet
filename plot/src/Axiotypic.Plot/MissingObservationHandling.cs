// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Plot;

/// <summary>How a statistic handles missing observations. Infinities are always errors.</summary>
public enum MissingObservationHandling
{
    /// <summary>Report each missing row during preparation.</summary>
    Reject,

    /// <summary>Leave the row out and record its index in the table.</summary>
    Omit,
}
