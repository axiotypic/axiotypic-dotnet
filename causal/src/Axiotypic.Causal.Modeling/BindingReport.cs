// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal.Modeling;

/// <summary>Checks of data support and the scope of a comparison, separate from the graph decision.</summary>
public sealed class BindingReport
{
    internal BindingReport(IReadOnlyList<ModelDiagnostic> diagnostics) => Diagnostics = diagnostics;

    /// <summary>Gets the reasons the comparison cannot proceed, including any missing input rows.</summary>
    public IReadOnlyList<ModelDiagnostic> Diagnostics { get; }

    /// <summary>Gets whether the data checks found no problems. A plan also requires a passing graph check.</summary>
    public bool Passed => Diagnostics.Count == 0;
}
