// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

public closed partial class ParameterDraws
{
    /// <summary>Gets the history of the draws before their import, or null if this library made them.</summary>
    /// <remarks>Updates and selections keep it, and so does a saved file.</remarks>
    public ImportedRun? Import { get; private protected init; }

    // An unweighted import can already have several rows for each draw of the original fit.
    internal int OriginalDraws => Importance?.OriginalDraws ?? Import?.SourceDraws(Draws) ?? Draws;
}
