// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;

namespace Axiotypic.Causal;

/// <summary>The findings for a front-door check or search.</summary>
public sealed class FrontDoorReport : IContentSource
{
    internal FrontDoorReport(IReadOnlyList<FrontDoorDiagnostic> diagnostics)
    {
        Diagnostics = diagnostics;
    }

    /// <summary>Gets whether the rule gave a formula. A graph with no causal path needs no formula.</summary>
    public bool Passed => Diagnostics.Count == 0;

    /// <summary>Gets the read-only findings, including one path for each failed condition.</summary>
    public IReadOnlyList<FrontDoorDiagnostic> Diagnostics { get; }

    /// <summary>Shows the verdict, findings and paths.</summary>
    /// <remarks>
    /// A path with more variables than <see cref="ContentOptions.MaxRows"/> shows both ends and says how many variables it leaves
    /// out of the middle. Set the limit to <see langword="null"/> to show every path in full.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="options"/> is null.</exception>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return GraphText.Describe(this, options);
    }

    /// <summary>Writes the verdict and findings as plain text, with the invariant culture.</summary>
    public override string ToString() => TextContentWriter.Render(this);
}
