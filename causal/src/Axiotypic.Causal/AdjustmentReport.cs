// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

/// <summary>The findings for a total effect question, an adjustment check or a search for sets.</summary>
public sealed class AdjustmentReport
{
    internal AdjustmentReport(IReadOnlyList<AdjustmentDiagnostic> diagnostics)
    {
        Diagnostics = diagnostics;
        Passed = diagnostics.All(item => item.IsAdvisory);
    }

    /// <summary>Gets whether there are no failures. Advisories alone leave the report passing.</summary>
    public bool Passed { get; }

    /// <summary>Gets the read-only findings, including any findings from the question.</summary>
    public IReadOnlyList<AdjustmentDiagnostic> Diagnostics { get; }
}
