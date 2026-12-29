// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Tables;

/// <summary>Specifies which totals are fixed by the sampling design.</summary>
public enum SamplingKind
{
    /// <summary>Independent cell counts with no fixed total.</summary>
    Poisson,

    /// <summary>One fixed grand total.</summary>
    Multinomial,

    /// <summary>One fixed total for each combination of conditioning levels.</summary>
    ProductMultinomial
}
