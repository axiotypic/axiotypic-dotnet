// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.Causal;

/// <summary>The findings for a total effect question, an adjustment check or a search for sets.</summary>
public sealed class AdjustmentReport : IContentSource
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

    /// <summary>
    /// Says whether the report passed, then explains each finding with its variables and path. An advisory is a note, and a failure
    /// is a warning.
    /// </summary>
    /// <remarks>
    /// A question alone passes if both endpoints are observed. This does not establish that adjustment is possible. A path with
    /// more variables than <see cref="ContentOptions.MaxRows"/> shows both ends and says how many variables it leaves out of the
    /// middle. Set the limit to <see langword="null"/> to show every path in full.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return GraphText.Describe(this, options);
    }

    /// <summary>Writes the verdict and the findings as plain text, with the invariant culture.</summary>
    public override string ToString() => TextContentWriter.Render(this);
}
