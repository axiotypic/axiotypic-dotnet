// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Typography.Fonts;

/// <summary>
/// The Noto Sans Math font, for mathematical symbols that a text font lacks. Put it in
/// <see cref="TextStyle.FallbackFaces"/>.
/// </summary>
public static class NotoSansMath
{
    private static readonly Lazy<FontFace> s_regular = new(LoadRegular);

    /// <summary>
    /// The regular weight, version 3.000. The first use loads it, and each later use gives the same instance. Any number
    /// of threads can ask for it at once.
    /// </summary>
    public static FontFace Regular => s_regular.Value;

    private static FontFace LoadRegular()
    {
        using var stream = typeof(NotoSansMath).Assembly.GetManifestResourceStream("NotoSansMath-Regular.ttf")!;
        return FontFace.Load(stream);
    }
}
