// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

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

    /// <summary>Makes a diagnostic for a run of the text.</summary>
    internal TextDiagnostic(TextDiagnosticCode code, string message, ScriptRun run)
        : this(code, message)
    {
        Start = run.Source.Start;
        Length = run.Source.Length;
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

    /// <summary>The ISO 15924 code of the script, such as <c>Hebr</c>, where one applies.</summary>
    public string? Script { get; }
}
