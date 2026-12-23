// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Typography.Internal.Fonts;

/// <summary>Makes the exceptions for a font that cannot be read.</summary>
internal static class FontError
{
    /// <summary>The font is intact, but the library does not read this kind.</summary>
    public static TypographyException Unsupported(string reason)
    {
        return new(new TextDiagnostic(TextDiagnosticCode.UnsupportedFont, reason));
    }

    /// <summary>The font breaks the rules of its format.</summary>
    public static TypographyException Damaged(string reason)
    {
        return new(new TextDiagnostic(TextDiagnosticCode.UnsupportedFont, "The font is damaged. " + reason));
    }

    /// <summary>The font asks for more than a limit allows.</summary>
    public static TypographyException TooLarge(string reason)
    {
        return new(new TextDiagnostic(TextDiagnosticCode.LimitExceeded, reason));
    }
}
