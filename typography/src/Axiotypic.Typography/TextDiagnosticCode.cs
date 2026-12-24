// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Typography;

/// <summary>The kind of problem that a <see cref="TextDiagnostic"/> reports.</summary>
public enum TextDiagnosticCode
{
    /// <summary>The text is not valid UTF-16.</summary>
    InvalidText,

    /// <summary>The text has a line break, which a single line cannot hold.</summary>
    LineBreak,

    /// <summary>
    /// No font of the style has a glyph that can stand for a character. A control character, such as a tab, never has one.
    /// </summary>
    MissingGlyph,

    /// <summary>The library does not lay out this script, or text from right to left.</summary>
    UnsupportedScript,

    /// <summary>The font is damaged, or of a kind that the library does not read.</summary>
    UnsupportedFont,

    /// <summary>The library does not know the language of the style.</summary>
    UnsupportedLanguage,

    /// <summary>The library does not support a font feature or its value, or <see cref="TextStyle.Face"/> lacks one that the style turns on.</summary>
    UnsupportedFeature,

    /// <summary>The font is intact, but the text needs a layout rule of a kind that the library does not apply.</summary>
    UnsupportedLookup,

    /// <summary>The font or the text needs more than the library allows.</summary>
    LimitExceeded,

    /// <summary>
    /// A variation selector asks for a form of the character before it, such as a colored emoji, that no font of the style
    /// has.
    /// </summary>
    UnsupportedPresentation,
}
