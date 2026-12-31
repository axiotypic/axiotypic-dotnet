// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>What makes one table more extreme than another in <see cref="ExactConditional.Test"/>.</summary>
/// <remarks>
/// The three orders can give different p-values for the same table, so choose one before you see the data. Each includes
/// every table that ties with the observed one.
/// </remarks>
public enum TableOrdering
{
    /// <summary>A less likely table is more extreme. This needs no fitted counts, so it works for every problem.</summary>
    /// <remarks>For a two-way table and independence, this is the test of
    /// <see href="https://doi.org/10.1093/biomet/38.1-2.141">Freeman and Halton (1951)</see>.</remarks>
    Probability,

    /// <summary>A table with a larger Pearson statistic is more extreme.</summary>
    /// <remarks>The fitted counts depend only on the fixed totals, so every table has the same ones.</remarks>
    Pearson,

    /// <summary>A table with a larger deviance is more extreme.</summary>
    /// <remarks>The fitted counts depend only on the fixed totals, so every table has the same ones.</remarks>
    Deviance,
}
