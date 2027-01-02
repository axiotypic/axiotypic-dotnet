// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Typography;

/// <summary>Whether a <see cref="TextDiagnostic"/> describes a problem that prevents the result.</summary>
public enum TextDiagnosticSeverity
{
    /// <summary>
    /// Layout can go on, with a replacement glyph or without a requested variation. A line can have warnings. So can a
    /// text that an error stops.
    /// </summary>
    Warning,

    /// <summary>The problem prevents the line, the font or the outline that the caller asked for.</summary>
    Error,
}
