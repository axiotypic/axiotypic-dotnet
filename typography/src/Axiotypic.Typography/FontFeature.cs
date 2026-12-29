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

    /// <summary>The OpenType tag.</summary>
    public string Tag { get; }

    /// <summary>The requested value. Layout accepts 1 for on and 0 for off, and reports other values as unsupported.</summary>
    public int Value { get; }
}
