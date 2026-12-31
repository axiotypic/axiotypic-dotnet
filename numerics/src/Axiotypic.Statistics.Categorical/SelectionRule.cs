// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>The quantity used to rank neighbors of a model.</summary>
public enum SelectionRule
{
    /// <summary>Use the entry and removal cutoffs for nested tests.</summary>
    Significance,
    /// <summary>Prefer smaller Akaike information criteria.</summary>
    Aic,
    /// <summary>Prefer smaller Cₚ using the largest candidate's dispersion.</summary>
    Cp
}
