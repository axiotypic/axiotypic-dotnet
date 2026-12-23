// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Typography.Fonts;

/// <summary>The DejaVu Sans font, for text when the caller has no font to supply.</summary>
public static class DejaVuSans
{
    private static readonly Lazy<FontFace> s_regular = new(LoadRegular);

    /// <summary>
    /// The regular weight, version 2.35. The first use loads it, and each later use gives the same instance. Any number
    /// of threads can ask for it at once.
    /// </summary>
    public static FontFace Regular => s_regular.Value;

    private static FontFace LoadRegular()
    {
        using var stream = typeof(DejaVuSans).Assembly.GetManifestResourceStream("DejaVuSans.ttf")!;
        return FontFace.Load(stream);
    }
}
