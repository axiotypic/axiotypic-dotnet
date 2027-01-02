// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Typography;

/// <summary>A choice that a font offers, such as digits of equal width.</summary>
/// <remarks>
/// The library supports these: <c>kern</c> for kerning, <c>liga</c>, <c>clig</c> and <c>dlig</c> for ligatures,
/// <c>calt</c> for forms that depend on the letters around them, <c>locl</c> for the forms of a language,
/// <c>tnum</c> and <c>pnum</c> for digits of equal and of natural width, <c>lnum</c> and <c>onum</c> for lining and
/// old-style digits, <c>zero</c> for a slashed zero, <c>smcp</c> for small capitals, and <c>sups</c> and <c>subs</c>
/// for superscripts and subscripts.
/// <para>
/// The common ones have a name here, such as <see cref="TabularFigures"/>. A named feature equals the one that the
/// constructor makes from its tag and value. Use the constructor for the others.
/// </para>
/// <para>
/// A feature that is on is a requirement. Layout reports <see cref="TextDiagnosticCode.UnsupportedFeature"/> if the
/// library does not support the tag or value, or if a face that it uses, including a fallback, lacks the feature for
/// the script of the text and the language of the style. Inspect <see cref="TextDiagnostic.Feature"/>,
/// <see cref="TextDiagnostic.FeatureReason"/> and <see cref="TextDiagnostic.Face"/> to distinguish these cases. A font
/// can have a feature for some languages and not for others. A feature that is off needs nothing from the font.
/// </para>
/// </remarks>
public sealed record FontFeature
{
    /// <summary>Makes a choice for one feature.</summary>
    /// <param name="tag">The four-character OpenType tag, such as <c>tnum</c>.</param>
    /// <param name="value">1 to turn the feature on, or 0 to turn it off. The library supports no other value yet.</param>
    /// <exception cref="ArgumentNullException"><paramref name="tag"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException"><paramref name="tag"/> does not have four printable ASCII characters.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="value"/> is negative.</exception>
    public FontFeature(string tag, int value = 1)
    {
        ArgumentNullException.ThrowIfNull(tag);
        ArgumentOutOfRangeException.ThrowIfNegative(value);
        if (tag.Length != 4 || tag.AsSpan().ContainsAnyExceptInRange(' ', '~'))
        {
            throw new ArgumentException("An OpenType tag must have four printable ASCII characters.", nameof(tag));
        }

        Tag = tag;
        Value = value;
    }

    /// <summary>Digits of equal width, so that numbers line up in a column. The tag is <c>tnum</c>.</summary>
    /// <remarks>A style cannot also have <see cref="ProportionalFigures"/>.</remarks>
    public static FontFeature TabularFigures { get; } = new("tnum");

    /// <summary>Digits of their natural width, as in a sentence. The tag is <c>pnum</c>.</summary>
    /// <remarks>A style cannot also have <see cref="TabularFigures"/>.</remarks>
    public static FontFeature ProportionalFigures { get; } = new("pnum");

    /// <summary>Digits that all have about the height of a capital letter. The tag is <c>lnum</c>.</summary>
    /// <remarks>A style cannot also have <see cref="OldStyleFigures"/>.</remarks>
    public static FontFeature LiningFigures { get; } = new("lnum");

    /// <summary>Digits that rise and fall like small letters. The tag is <c>onum</c>.</summary>
    /// <remarks>A style cannot also have <see cref="LiningFigures"/>.</remarks>
    public static FontFeature OldStyleFigures { get; } = new("onum");

    /// <summary>A zero with a slash, to tell it from the letter O. The tag is <c>zero</c>.</summary>
    public static FontFeature SlashedZero { get; } = new("zero");

    /// <summary>Small capitals in place of small letters. The tag is <c>smcp</c>.</summary>
    public static FontFeature SmallCapitals { get; } = new("smcp");

    /// <summary>The OpenType tag.</summary>
    public string Tag { get; }

    /// <summary>The requested value. Layout accepts 1 for on and 0 for off, and reports other values as unsupported.</summary>
    public int Value { get; }

    /// <summary>Turns kerning on or off. Kerning adjusts the space between pairs of letters. The tag is <c>kern</c>.</summary>
    /// <param name="enabled">
    /// <see langword="false"/> to turn optional kerning off, or <see langword="true"/> to require kerning. Without this
    /// feature, layout uses kerning where the font has it.
    /// </param>
    /// <returns>The feature <c>kern</c> with the value 1 or 0.</returns>
    /// <remarks>When it is off, rules that the font requires or that another active feature uses still apply.</remarks>
    public static FontFeature Kerning(bool enabled)
    {
        return new("kern", enabled ? 1 : 0);
    }

    /// <summary>
    /// Turns standard ligatures on or off. A ligature is one glyph for several letters, such as <c>ffi</c>. The tag is
    /// <c>liga</c>.
    /// </summary>
    /// <param name="enabled">
    /// <see langword="false"/> to turn optional standard ligatures off, or <see langword="true"/> to require standard
    /// ligatures. Without this feature, layout uses them where the font has them.
    /// </param>
    /// <returns>The feature <c>liga</c> with the value 1 or 0.</returns>
    /// <remarks>
    /// It does not change contextual (<c>clig</c>) or discretionary (<c>dlig</c>) ligatures. When it is off, rules that the
    /// font requires or that another active feature uses still apply.
    /// </remarks>
    public static FontFeature StandardLigatures(bool enabled)
    {
        return new("liga", enabled ? 1 : 0);
    }
}
