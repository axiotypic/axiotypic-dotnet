// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>Why a table fit did not produce estimates.</summary>
public enum TableFitError
{
    /// <summary>The estimated buffers exceed the request or an array length limit.</summary>
    WorkspaceLimit,
    /// <summary>No active cell remains after applying the support and conditioning, or every active cell is a forced zero.
    /// </summary>
    EmptySupport,
    /// <summary>An active count exceeds the range of the Poisson response.</summary>
    CountOverflow,
    /// <summary>The recorded fit reports missing data.</summary>
    MissingData,
    /// <summary>A centered score product underflowed, the solver rejected the selected basis, or the basis lost a fixed total or
    /// contradicts the proof of the forced zeros. The rank tolerance can be too large.</summary>
    RankDeficient,
    /// <summary>A separating direction prevents a finite maximum.</summary>
    Separated,
    /// <summary>The solver stopped without convergence.</summary>
    NotConverged,
    /// <summary>The fitted values or the generating margins failed the numerical checks.</summary>
    InvalidSolution,
    /// <summary>The search for forced zeros stopped before it settled every cell, so there is no proof of which cells to fit.
    /// </summary>
    SupportIndeterminate,
}
