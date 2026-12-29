// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>Why a support search could not settle every cell.</summary>
public enum SupportError
{
    /// <summary>The table has more possible cells than the request, or an array, allows.</summary>
    CellLimit,
    /// <summary>The margins give more independent equations than the request allows.</summary>
    ConstraintLimit,
    /// <summary>The search needs more pivots than the request allows.</summary>
    PivotLimit,
    /// <summary>The estimated storage exceeds the budget of the request.</summary>
    WorkspaceLimit,
    /// <summary>The solver finished, but its proof failed the separate check.</summary>
    UnverifiedCertificate,
}
