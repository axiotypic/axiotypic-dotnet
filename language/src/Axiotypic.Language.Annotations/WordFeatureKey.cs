// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Values;

namespace Axiotypic.Language.Annotations;

/// <summary>
/// Identifies a <see cref="WordFeature"/> among the features of one word: its name and, for a layered
/// feature (<see href="https://universaldependencies.org/u/overview/morphology.html#layered-features"/>),
/// its layer. <c>Number</c> and <c>Number[psor]</c> are different keys.
/// </summary>
/// <remarks>
/// A bare <see cref="AlphaNumericCode"/> or <see cref="UniversalFeatureName"/> converts implicitly to the
/// key of the word's own, unlayered feature, so a lookup by name alone never finds a layered feature.
/// </remarks>
/// <param name="Name">The name of the feature, without its layer.</param>
/// <param name="Layer">The layer of a layered feature, or <see langword="null"/> for a feature of the
/// word itself.</param>
public readonly record struct WordFeatureKey(AlphaNumericCode Name, AlphaNumericCode? Layer = null)
{
    /// <summary>
    /// Creates the key of the word's own feature with the specified name.
    /// </summary>
    public static WordFeatureKey FromAlphaNumericCode(AlphaNumericCode name)
    {
        return new(name);
    }

    /// <summary>
    /// Creates the key of the word's own feature with the specified universal feature name.
    /// </summary>
    public static WordFeatureKey FromUniversalFeatureName(UniversalFeatureName name)
    {
        return new(name.ToAlphaNumericCode());
    }

    /// <summary>
    /// Implicitly converts a feature name to the key of the word's own feature with that name.
    /// </summary>
    public static implicit operator WordFeatureKey(AlphaNumericCode name)
    {
        return FromAlphaNumericCode(name);
    }

    /// <summary>
    /// Implicitly converts a universal feature name to the key of the word's own feature with that name.
    /// </summary>
    public static implicit operator WordFeatureKey(UniversalFeatureName name)
    {
        return FromUniversalFeatureName(name);
    }

    /// <summary>
    /// Returns the key as it is written in the CoNLL-U FEATS field: <c>Number</c> or <c>Number[psor]</c>.
    /// </summary>
    public override string ToString()
    {
        return Layer is { } layer ? $"{Name}[{layer}]" : Name.ToString();
    }
}
