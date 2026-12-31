// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Reflection;
using Axiotypic.Typography;
using Axiotypic.Typography.Fonts;

namespace Axiotypic.Testing;

/// <summary>Makes fonts that tell a test when layout has begun, so that it needs no clock to act partway.</summary>
/// <remarks>The tests of Plot compile this file too, so it uses no internal types.</remarks>
internal static class ObservedFont
{
    /// <summary>Loads a font that no other test shares.</summary>
    /// <param name="onFirstUse">
    /// Runs once, when layout first needs the font's layout tables. Layout has then checked for cancellation at least once,
    /// and checks again before it shapes the text.
    /// </param>
    public static FontFace Load(Action onFirstUse)
    {
        using var stream = typeof(DejaVuSans).Assembly.GetManifestResourceStream("DejaVuSans.ttf")!;
        var face = FontFace.Load(stream);

        var field = typeof(FontFace).GetField("_shapingFont", BindingFlags.Instance | BindingFlags.NonPublic)!;
        var wrap = typeof(ObservedFont)
            .GetMethod(nameof(Wrap), BindingFlags.Static | BindingFlags.NonPublic)!
            .MakeGenericMethod(Assert.Single(field.FieldType.GetGenericArguments()));
        field.SetValue(face, wrap.Invoke(null, [field.GetValue(face), onFirstUse]));
        return face;
    }

    private static Lazy<T> Wrap<T>(Lazy<T> inner, Action onFirstUse)
    {
        return new(() =>
        {
            onFirstUse();
            return inner.Value;
        });
    }
}
