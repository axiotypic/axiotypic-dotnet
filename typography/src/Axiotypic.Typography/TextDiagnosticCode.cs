// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Typography;

/// <summary>The kind of problem that a <see cref="TextDiagnostic"/> reports.</summary>
public enum TextDiagnosticCode
{
    /// <summary>The text is not valid UTF-16.</summary>
    InvalidText,

    /// <summary>The font has no glyph for a character.</summary>
    MissingGlyph,

    /// <summary>The library does not lay out this script.</summary>
    UnsupportedScript,

    /// <summary>The font is damaged, or of a kind that the library does not read.</summary>
    UnsupportedFont,

    /// <summary>The font or the text needs more than the library allows.</summary>
    LimitExceeded,
}
