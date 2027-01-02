// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>Why margins did not produce fitted counts.</summary>
public enum MarginFitError
{
    /// <summary>The estimated buffers exceed the request or an array length limit.</summary>
    WorkspaceLimit,
    /// <summary>Two margins disagree about a total that both determine. No table has these margins.</summary>
    IncompatibleMargins,
    /// <summary>A total is positive, but each of its cells is impossible or belongs to a total of zero. No table has these
    /// margins.</summary>
    ImpossibleTotal,
    /// <summary>The full table has no possible cell, or every possible cell is a forced zero.</summary>
    EmptySupport,
    /// <summary>A total is zero, but it has possible cells. The largest likelihood would need fitted counts of zero there, so
    /// there is no finite fit. <see cref="BoundaryHandling.Extend"/> accepts this.</summary>
    EmptySlice,
    /// <summary>The fit needs more sweeps or precision, the totals force a zero count, or the totals conflict in a way that
    /// a pairwise comparison cannot detect.</summary>
    NotConverged,
    /// <summary>The search for forced zeros proved that no table of nonnegative numbers has these margins, although every pair
    /// of them agrees.</summary>
    ContradictoryMargins,
    /// <summary>The search for forced zeros stopped before it settled every cell, so there is no proof of which cells to fit.
    /// </summary>
    SupportIndeterminate,
}
