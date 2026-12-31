// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Regression;

/// <summary>The shape of a <see cref="ConfidenceSet"/>.</summary>
public enum ConfidenceSetKind
{
    /// <summary>No dose is in the set.</summary>
    Empty,

    /// <summary>One range with two limits.</summary>
    Interval,

    /// <summary>One range that goes on to one end of the possible doses, so the data give only one limit.</summary>
    HalfLine,

    /// <summary>Two ranges that go on to the two ends of the possible doses. Only the doses between them are outside
    /// the set.</summary>
    /// <remarks>
    /// The data do not show whether the response rises or falls with the dose. The target can then be at a low or at a
    /// high dose, but not between.
    /// </remarks>
    TwoHalfLines,

    /// <summary>Every dose is in the set, so the data do not exclude any.</summary>
    All,

    /// <summary>There is no estimate to put an interval around, because the slope is zero or no dose has the
    /// target.</summary>
    Unidentified,
}
