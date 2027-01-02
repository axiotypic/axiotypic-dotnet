// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Typography.Internal.Unicode;

namespace Axiotypic.Typography;

/// <summary>One problem with a font or a text. Test the code, because the message can change.</summary>
public sealed class TextDiagnostic
{
    internal TextDiagnostic(TextDiagnosticCode code, string message)
    {
        Code = code;
        Message = message;
    }

    /// <summary>Makes a diagnostic for a part of the text.</summary>
    internal TextDiagnostic(TextDiagnosticCode code, string message, SourceRange source)
        : this(code, message)
    {
        Range = new TextRange(source.Start, source.Length);
    }

    /// <summary>Makes a diagnostic for a run of the text.</summary>
    internal TextDiagnostic(TextDiagnosticCode code, string message, ScriptRun run)
        : this(code, message, run.Source)
    {
        Script = run.Script;
    }

    /// <summary>The kind of problem.</summary>
    public TextDiagnosticCode Code { get; }

    /// <summary>A description of the problem, in English.</summary>
    public string Message { get; }

    /// <summary>
    /// The part of the original text that the problem applies to, counted in zero-based UTF-16 units, or
    /// <see langword="null"/> when the problem has no source location, such as a problem with the font itself.
    /// </summary>
    /// <remarks>
    /// A problem that applies to an empty text has a value with zero start and length, rather than
    /// <see langword="null"/>.
    /// </remarks>
    public TextRange? Range { get; }

    /// <summary>
    /// The start of the problem in the original text, counted in UTF-16 units. Zero when <see cref="Range"/> is
    /// <see langword="null"/>.
    /// </summary>
    public int Start => Range.GetValueOrDefault().Start;

    /// <summary>
    /// The length of the problem, counted in UTF-16 units. Zero when <see cref="Range"/> is <see langword="null"/>.
    /// </summary>
    public int Length => Range.GetValueOrDefault().Length;

    /// <summary>
    /// The ISO 15924 code of the script, such as <c>Hebr</c>, where one applies. It is <see langword="null"/> for a
    /// character that asks for text from right to left and belongs to no script, such as the right-to-left mark, and for
    /// a mark that several other scripts share. If Arabic is one of them, it is <c>Arab</c>.
    /// </summary>
    public string? Script { get; internal init; }

    /// <summary>
    /// The faces tried, in order, for a missing glyph or variation. Only the primary face is listed for a control
    /// character or unsupported script. Empty for other problems.
    /// </summary>
    public ImmutableArray<FontFace> Faces { get; internal init; } = [];
}
