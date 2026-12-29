// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.Causal.Modeling;

/// <summary>Checks of data support and the scope of a comparison, separate from the graph decision.</summary>
public sealed class BindingReport : IContentSource
{
    internal BindingReport(IReadOnlyList<ModelDiagnostic> diagnostics) => Diagnostics = diagnostics;

    /// <summary>Gets the reasons the comparison cannot proceed, including any missing input rows.</summary>
    public IReadOnlyList<ModelDiagnostic> Diagnostics { get; }

    /// <summary>Gets whether the data checks found no problems. A plan also requires a passing graph check.</summary>
    public bool Passed => Diagnostics.Count == 0;

    /// <summary>
    /// Says whether the data checks passed, then explains each finding with its variables, source and row. Each finding is a
    /// warning.
    /// </summary>
    /// <remarks>It leaves out the graph check, which <see cref="OutcomeBinding.Report"/> describes.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return ModelText.Describe(Diagnostics, options);
    }

    /// <summary>Writes the result and the findings as plain text, with the invariant culture.</summary>
    public override string ToString() => TextContentWriter.Render(this);
}
