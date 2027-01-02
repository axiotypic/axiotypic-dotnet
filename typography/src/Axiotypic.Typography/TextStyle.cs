// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Concurrent;
using System.Collections.Immutable;
using System.Globalization;
using System.Text.RegularExpressions;
using Axiotypic.Typography.Internal.Planning;
using Axiotypic.Typography.Internal.Unicode;

namespace Axiotypic.Typography;

/// <summary>How to set a text: the font, its size, the language and the font features. It is immutable.</summary>
public sealed partial class TextStyle
{
    // Each pair chooses between two forms of the same characters.
    private static readonly ImmutableArray<(string First, string Second)> s_alternatives =
        [("pnum", "tnum"), ("lnum", "onum"), ("sups", "subs")];

    // A style never changes, so its plans stay right. There is at most one for each script that the library lays out.
    private readonly ConcurrentDictionary<string, ShapePlan> _plans = new(concurrencyLevel: 1, capacity: 3);
    private ConcurrentDictionary<FontFace, TextStyle>? _alternates;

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

    /// <summary>Additional fonts to try in order for a whole cluster. Layout tries at most eight.</summary>
    /// <exception cref="ArgumentException">A face is null.</exception>
    public ImmutableArray<FontFace> FallbackFaces
    {
        get;
        init
        {
            field = value.IsDefault ? [] : value;
            if (field.Any(face => face is null))
            {
                throw new ArgumentException("Supply a font for each fallback.", nameof(value));
            }
        }
    } = [];

    /// <summary>Makes the same style at another size. This style does not change.</summary>
    /// <remarks>
    /// The result has the same font, fallbacks, features, language and choice for unsupported text. If the size is the
    /// size of this style, the result is this style.
    /// </remarks>
    /// <param name="size">The em size, in the units of the page. It is positive and finite.</param>
    /// <returns>A style with the size.</returns>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="size"/> is not positive and finite.</exception>
    public TextStyle WithSize(double size)
    {
        // The styles in _alternates have the size of this one, so a copy must start without them. Do not use MemberwiseClone.
        return size == Size ? this : new(Face, size)
        {
            FallbackFaces = FallbackFaces,
            Features = Features,
            Language = Language,
            UnsupportedTextHandling = UnsupportedTextHandling,
        };
    }

    // Only the fallbacks reached by layout enter this cache. Each one keeps its own plans across lines.
    internal TextStyle ForFace(FontFace face)
    {
        if (face == Face)
        {
            return this;
        }

        var alternates = LazyInitializer.EnsureInitialized(ref _alternates, static () => new(concurrencyLevel: 1, capacity: 3));
        return alternates.GetOrAdd(face, static (other, style) => new TextStyle(other, style.Size)
        {
            Features = style.Features,
            Language = style.Language,
            UnsupportedTextHandling = style.UnsupportedTextHandling,
        }, this);
    }

    /// <summary>The em size, in the units of the page.</summary>
    public double Size { get; }

    /// <summary>
    /// What to do with text that the library cannot set or the font lacks.
    /// <see cref="UnsupportedTextHandling.Reject"/> unless set.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">The value is not a known choice.</exception>
    public UnsupportedTextHandling UnsupportedTextHandling
    {
        get;
        init => field = value is UnsupportedTextHandling.Reject or UnsupportedTextHandling.Replace
            ? value
            : throw new ArgumentOutOfRangeException(
                nameof(value), value, $"Use a known choice for {nameof(UnsupportedTextHandling)}: Reject or Replace.");
    }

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
                throw new ArgumentException("Supply a language tag such as 'en' or 'sr-Cyrl'.", nameof(value));
            }

            field = value;
        }
    }

    /// <summary>The requested font features. Empty unless set.</summary>
    /// <remarks>Layout reports an unsupported feature or value, or a feature turned on that the font lacks for the text.</remarks>
    /// <exception cref="ArgumentException">
    /// A feature is null, two features contradict each other, or one feature has two values.
    /// </exception>
    public ImmutableArray<FontFeature> Features
    {
        get;
        init
        {
            ImmutableArray<FontFeature> features = value.IsDefault ? [] : value;
            if (FindMistake(features) is { } mistake)
            {
                throw new ArgumentException($"{nameof(Features)} is not valid. {mistake}", nameof(value));
            }

            field = features;
        }
    } = [];

    /// <summary>Gets the plan for a run. The style keeps the plan, but not an error, which names the range of the run.</summary>
    /// <exception cref="TypographyException">The library or the font cannot do what the style asks.</exception>
    internal ShapePlan PlanFor(ScriptRun run)
    {
        return _plans.TryGetValue(run.Script, out var plan)
            ? plan
            : _plans.GetOrAdd(run.Script, ShapePlanner.Create(Face.ShapingFont, this, run));
    }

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

    // The setter throws, so that the exception names its own argument.
    private static string? FindMistake(ImmutableArray<FontFeature> features)
    {
        var values = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var feature in features)
        {
            if (feature is null)
            {
                return "A feature is null.";
            }

            if (!values.TryAdd(feature.Tag, feature.Value) && values[feature.Tag] != feature.Value)
            {
                return string.Create(
                    CultureInfo.InvariantCulture,
                    $"Feature '{feature.Tag}' has the values {values[feature.Tag]} and {feature.Value}.");
            }
        }

        foreach (var (first, second) in s_alternatives)
        {
            if (values.GetValueOrDefault(first) > 0 && values.GetValueOrDefault(second) > 0)
            {
                return $"Features '{first}' and '{second}' cannot both be on.";
            }
        }

        return null;
    }
}
