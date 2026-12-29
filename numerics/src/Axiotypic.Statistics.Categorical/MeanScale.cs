// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>The scale on which to report the fitted means of table cells.</summary>
public enum MeanScale
{
    /// <summary>The fitted counts.</summary>
    Count,

    /// <summary>The natural logarithms of the fitted counts, including any offset.</summary>
    Log
}
