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
    /// <summary>The full table has no possible cell.</summary>
    EmptySupport,
    /// <summary>A total is zero, but it has possible cells. The largest likelihood would need fitted counts of zero there, so
    /// there is no finite fit.</summary>
    EmptySlice,
    /// <summary>The last sweep left the question open. More sweeps can be necessary, a cell can have a fitted count of zero, or
    /// the margins can be incompatible in a way that comparing them in pairs does not show.</summary>
    NotConverged,
}
