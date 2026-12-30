// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>Why the matrix fit returned no fitted counts.</summary>
public enum MatrixFitError
{
    /// <summary>The estimated numerical buffers exceed the workspace limit.</summary>
    WorkspaceLimit,
    /// <summary>A target has the wrong sign or the targets disagree on a linear combination of columns.</summary>
    IncompatibleTargets,
    /// <summary>A nonzero column of one sign has a zero target. Matching it requires zero counts.</summary>
    BoundaryTarget,
    /// <summary>The log starting counts less the offset are outside the column space of the design.</summary>
    InvalidStart,
    /// <summary>The calculation could not resolve a finite step or represent the fitted counts.</summary>
    NumericalFailure,
    /// <summary>The sweep limit was reached without establishing a positive fit. This alone cannot distinguish a slow fit
    /// from a boundary or incompatible targets.</summary>
    NotConverged,
}
