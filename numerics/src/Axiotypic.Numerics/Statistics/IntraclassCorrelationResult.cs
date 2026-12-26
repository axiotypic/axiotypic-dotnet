// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Statistics;

/// <summary>An intraclass correlation and the form of it. The forms can differ widely for the same ratings.</summary>
public readonly record struct IntraclassCorrelationResult
{
    /// <summary>
    /// Gets the correlation, which is 1 if the raters agree fully, and near or below zero if they agree no more than by
    /// chance.
    /// </summary>
    public required double Value { get; init; }

    /// <summary>Gets the form of the correlation.</summary>
    public required IntraclassCorrelationForm Form { get; init; }
}
