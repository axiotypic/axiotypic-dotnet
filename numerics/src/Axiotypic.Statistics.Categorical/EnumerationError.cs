// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>Why a search through tables has no answer.</summary>
public enum EnumerationError
{
    /// <summary>The search needs more states than the request allows.</summary>
    StateLimit,
    /// <summary>The estimated storage exceeds the budget of the request.</summary>
    WorkspaceLimit,
    /// <summary>Infinitely many tables have the fixed statistics, so no search can visit them all.</summary>
    InfiniteSupport,
    /// <summary>The number of tables may be infinite. The check for that reached a limit of its own.</summary>
    UnprovenSupport,
    /// <summary>The search finished, and no table of whole counts has the given totals.</summary>
    NoTable,
}
