// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal.Modeling;

/// <summary>The combined result of checking a regression. A failure takes precedence over an unverified finding.</summary>
public sealed class ModelReport
{
    internal ModelReport(IReadOnlyList<ModelDiagnostic> diagnostics)
    {
        Diagnostics = diagnostics;
        Status = diagnostics.Any(d => d.Severity == ModelSeverity.Failure) ? ModelStatus.Fail
            : diagnostics.Any(d => d.Severity == ModelSeverity.Unverified) ? ModelStatus.Unverified
            : ModelStatus.Pass;
    }

    /// <summary>Gets the decision for the whole check.</summary>
    public ModelStatus Status { get; }

    /// <summary>Gets whether every requirement passed.</summary>
    public bool Passed => Status == ModelStatus.Pass;

    /// <summary>Gets the read-only findings, including advisories even on a pass.</summary>
    public IReadOnlyList<ModelDiagnostic> Diagnostics { get; }
}
