// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Text.RegularExpressions;

namespace Axiotypic.Typography;

/// <summary>How to set a text: the fonts, the size, the language and the font features. It is immutable.</summary>
public sealed partial class TextStyle
{
    // Layout tries every font for a character that none of them has.
    private const int MaxFallbackFaces = 32;

    // Each pair chooses between two forms of the same characters.
    private static readonly ImmutableArray<(string First, string Second)> s_alternatives =
        [("pnum", "tnum"), ("lnum", "onum"), ("sups", "subs")];

    /// <summary>Makes a style with no language and the usual features of the font, such as kerning and ligatures.</summary>
    /// <param name="face">The font.</param>
    /// <param name="size">The em size, in the units of the page. It is positive and finite.</param>
    /// <exception cref="ArgumentNullException"><paramref name="face"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not positive and finite.</exception>
    public TextStyle(FontFace face, double size)
    {
        ArgumentNullException.ThrowIfNull(face);
        if (!double.IsFinite(size) || size <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(size), size, "The size must be positive and finite.");
        }

        Face = face;
        Size = size;
        Faces = [face];
    }

    /// <summary>The first font to try, and the only one unless <see cref="FallbackFaces"/> has others.</summary>
    public FontFace Face { get; }

    /// <summary>
    /// The fonts to try, in order, for text that <see cref="Face"/> lacks. Empty unless set. A line uses no other font.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A letter, its marks and the variation selector after it all come from one font, so that they fit together. If no
    /// font has them all, <see cref="Face"/> supplies the box for <see cref="UnsupportedText.Replace"/>.
    /// </para>
    /// <para>
    /// <see cref="Face"/> must have each feature in <see cref="Features"/> that is on. A feature that only another font
    /// lacks has no effect on the text in that font. A font that comes again later in the list changes nothing.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">A font is <see langword="null"/>, or there are more than 32.</exception>
    public ImmutableArray<FontFace> FallbackFaces
    {
        get;
        init
        {
            field = value.IsDefault ? [] : value;
            if (field.Contains(null!))
            {
                throw new ArgumentException("A font is null.", nameof(value));
            }

            if (field.Length > MaxFallbackFaces)
            {
                throw new ArgumentException($"A style can have {MaxFallbackFaces} fallback fonts, not {field.Length}.", nameof(value));
            }

            Faces = [.. field.Prepend(Face).Distinct()];
        }
    } = [];

    /// <summary>Every font once, in the order to try them.</summary>
    internal ImmutableArray<FontFace> Faces { get; private init; }

    /// <summary>The em size, in the units of the page.</summary>
    public double Size { get; }

    /// <summary>What to do with text that the library cannot set or the fonts lack.</summary>
    public UnsupportedText UnsupportedText { get; init; }

    /// <summary>
    /// The language of the text as a BCP 47 tag, such as <c>sr</c> or <c>sr-Cyrl-RS</c>, or <see langword="null"/>.
    /// Some fonts have other letter forms for a language.
    /// </summary>
    /// <remarks>
    /// Only the first part of the tag matters. A font with nothing special for the language uses its ordinary forms.
    /// Layout reports a language that the library does not know. <c>und</c> means the same as <see langword="null"/>.
    /// The irregular tags that BCP 47 keeps from older rules, such as <c>en-GB-oed</c>, are not accepted.
    /// </remarks>
    /// <exception cref="ArgumentException">The value does not have the form of a language tag.</exception>
    public string? Language
    {
        get;
        init
        {
            if (value is not null && !LanguageTag().IsMatch(value))
            {
                throw new ArgumentException($"'{value}' is not a language tag. Use one such as 'en' or 'sr-Cyrl'.", nameof(value));
            }

            field = value;
        }
    }

    /// <summary>The font features that differ from the usual ones. Empty unless set.</summary>
    /// <remarks>Layout reports a feature that the library does not support, or that <see cref="Face"/> lacks for the text.</remarks>
    /// <exception cref="ArgumentException">
    /// Two features contradict each other, such as <c>tnum</c> with <c>pnum</c>, or one feature with two values.
    /// </exception>
    public ImmutableArray<FontFeature> Features
    {
        get;
        init
        {
            field = value.IsDefault ? [] : value;
            CheckFeatures(field);
        }
    } = [];

    // RFC 5646, section 2.1: a language, script, region, variants, extensions and a private part, or the last alone.
    [GeneratedRegex(
        """
        \A(?:
            (?:[A-Za-z]{2,3}(?:-[A-Za-z]{3}){0,3}|[A-Za-z]{4,8})
            (?:-[A-Za-z]{4})?
            (?:-(?:[A-Za-z]{2}|[0-9]{3}))?
            (?:-(?:[A-Za-z0-9]{5,8}|[0-9][A-Za-z0-9]{3}))*
            (?:-[A-WYZa-wyz0-9](?:-[A-Za-z0-9]{2,8})+)*
            (?:-[Xx](?:-[A-Za-z0-9]{1,8})+)?
            |[Xx](?:-[A-Za-z0-9]{1,8})+
        )\z
        """,
        RegexOptions.IgnorePatternWhitespace | RegexOptions.CultureInvariant)]
    private static partial Regex LanguageTag();

    private static void CheckFeatures(ImmutableArray<FontFeature> features)
    {
        var values = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var feature in features)
        {
            if (feature is null)
            {
                throw new ArgumentException("A feature is null.", nameof(features));
            }

            if (!values.TryAdd(feature.Tag, feature.Value) && values[feature.Tag] != feature.Value)
            {
                throw new ArgumentException(
                    $"Feature '{feature.Tag}' has the values {values[feature.Tag]} and {feature.Value}.", nameof(features));
            }
        }

        foreach (var (first, second) in s_alternatives)
        {
            if (values.GetValueOrDefault(first) > 0 && values.GetValueOrDefault(second) > 0)
            {
                throw new ArgumentException($"Features '{first}' and '{second}' cannot both be on.", nameof(features));
            }
        }
    }
}
