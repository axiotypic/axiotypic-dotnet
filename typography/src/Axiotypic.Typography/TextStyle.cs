// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Typography;

/// <summary>How to set a text: the font, its size, the language and the font features. It is immutable.</summary>
public sealed class TextStyle
{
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
    }

    /// <summary>The font.</summary>
    public FontFace Face { get; }

    /// <summary>The em size, in the units of the page.</summary>
    public double Size { get; }

    /// <summary>What to do with text that the library cannot set or the font lacks.</summary>
    public UnsupportedText UnsupportedText { get; init; }

    /// <summary>
    /// The language of the text as a BCP 47 tag, such as <c>sr</c> or <c>sr-Cyrl-RS</c>, or <see langword="null"/>.
    /// Some fonts have other letter forms for a language.
    /// </summary>
    /// <remarks>
    /// Only the first part of the tag matters. A font with nothing special for the language uses its ordinary forms.
    /// Layout reports a language that the library does not know. <c>und</c> means the same as <see langword="null"/>.
    /// </remarks>
    /// <exception cref="ArgumentException">The value does not have the form of a language tag.</exception>
    public string? Language
    {
        get;
        init
        {
            if (value is not null && !IsLanguageTag(value))
            {
                throw new ArgumentException($"'{value}' is not a language tag. Use one such as 'en' or 'sr-Cyrl'.", nameof(value));
            }

            field = value;
        }
    }

    /// <summary>The font features that differ from the usual ones. Empty unless set.</summary>
    /// <remarks>Layout reports a feature that the library does not support, or that the font lacks for the text.</remarks>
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

    private static bool IsLanguageTag(string value)
    {
        var parts = value.Split('-');
        return parts[0].All(char.IsAsciiLetter)
            && parts.All(part => part.Length is >= 1 and <= 8 && part.All(char.IsAsciiLetterOrDigit));
    }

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
