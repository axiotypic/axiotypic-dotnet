// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Typography;

/// <summary>Thrown for a font or a text that the library does not support.</summary>
public sealed class TypographyException : Exception
{
    internal TypographyException(TextDiagnostic diagnostic) : base(diagnostic.Message)
    {
        Diagnostics = [diagnostic];
    }

    // A selector warning can precede the error that stopped layout.
    internal TypographyException(ImmutableArray<TextDiagnostic> diagnostics)
        : base(diagnostics.First(problem => problem.Code != TextDiagnosticCode.UnsupportedPresentation).Message)
    {
        Diagnostics = diagnostics;
    }

    /// <summary>The problems, of which there is at least one.</summary>
    public ImmutableArray<TextDiagnostic> Diagnostics { get; }
}
