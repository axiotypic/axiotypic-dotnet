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
        Start = source.Start;
        Length = source.Length;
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
    /// The start of the problem in the original text, counted in UTF-16 units. Zero for a problem with the font itself.
    /// </summary>
    public int Start { get; }

    /// <summary>The length of the problem, counted in UTF-16 units. Zero for a problem with the font itself.</summary>
    public int Length { get; }

    /// <summary>
    /// The ISO 15924 code of the script, such as <c>Hebr</c>, where one applies. It is <see langword="null"/> for a
    /// character that asks for text from right to left and belongs to no script, such as the right-to-left mark, and for
    /// a mark that several other scripts share. If Arabic is one of them, it is <c>Arab</c>.
    /// </summary>
    public string? Script { get; internal init; }

    /// <summary>
    /// The requested feature when <see cref="Code"/> is <see cref="TextDiagnosticCode.UnsupportedFeature"/>, or
    /// <see langword="null"/> for other problems.
    /// </summary>
    public FontFeature? Feature { get; internal init; }

    /// <summary>
    /// Why <see cref="Feature"/> was rejected when <see cref="Code"/> is
    /// <see cref="TextDiagnosticCode.UnsupportedFeature"/>, or <see langword="null"/> for other problems.
    /// </summary>
    public UnsupportedFeatureReason? FeatureReason { get; internal init; }

    /// <summary>
    /// The selected face that lacks a requested feature for a run, or <see langword="null"/> when rejection precedes
    /// font selection or no single selected face applies.
    /// </summary>
    /// <remarks>
    /// Populated when <see cref="Code"/> is <see cref="TextDiagnosticCode.UnsupportedFeature"/> and
    /// <see cref="FeatureReason"/> is <see cref="UnsupportedFeatureReason.MissingFromFont"/>. For coverage selection,
    /// see <see cref="Faces"/>.
    /// </remarks>
    public FontFace? Face { get; internal init; }

    /// <summary>
    /// The faces tried, in order, for a missing glyph or variation. Only the primary face is listed for a control
    /// character or unsupported script. Empty for other problems, including a missing feature, which names the selected
    /// face in <see cref="Face"/>.
    /// </summary>
    public ImmutableArray<FontFace> Faces { get; internal init; } = [];
}
