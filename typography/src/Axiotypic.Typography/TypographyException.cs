// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Typography;

/// <summary>Thrown for a font or a text that the library does not support.</summary>
public sealed class TypographyException : Exception
{
    internal TypographyException(TextDiagnostic diagnostic) : this(diagnostic, [diagnostic])
    {
    }

    // A warning can precede the error that stopped layout.
    internal TypographyException(ImmutableArray<TextDiagnostic> diagnostics)
        : this(diagnostics.First(problem => problem.Severity == TextDiagnosticSeverity.Error), diagnostics)
    {
    }

    private TypographyException(TextDiagnostic primary, ImmutableArray<TextDiagnostic> diagnostics) : base(primary.Message)
    {
        PrimaryDiagnostic = primary;
        Diagnostics = diagnostics;
    }

    /// <summary>
    /// The first error in <see cref="Diagnostics"/>. Its message is the message of the exception. Warnings can come before it.
    /// </summary>
    public TextDiagnostic PrimaryDiagnostic { get; }

    /// <summary>
    /// The problems, of which at least one is an error. For a text, they are in source order and can include warnings.
    /// </summary>
    public ImmutableArray<TextDiagnostic> Diagnostics { get; }
}
