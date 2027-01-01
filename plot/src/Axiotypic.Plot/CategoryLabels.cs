// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Plot;

/// <summary>The text of the categories of a layer, in their order.</summary>
/// <param name="Texts">The text to show for each category.</param>
/// <param name="Defaults">The text that each category would have if no source declared it, or null for one with a value label.</param>
/// <param name="Inferred">Whether the categories come from the values, because the source declares none.</param>
internal sealed record CategoryLabels(ImmutableArray<string> Texts, ImmutableArray<string?> Defaults, bool Inferred)
{
    /// <summary>Says whether two layers with equal keys can share an axis.</summary>
    /// <remarks>
    /// Two declared texts must be the same, because a category set can tell equal numbers apart. An inferred text only repeats
    /// the number, so it also matches declared text that differs in trailing zeros or in the sign of zero.
    /// </remarks>
    public bool Matches(CategoryLabels other)
    {
        for (var i = 0; i < Texts.Length; i++)
        {
            var sameNumber = (Inferred || other.Inferred) && Defaults[i] is { } text && text == other.Defaults[i];
            if (Texts[i] != other.Texts[i] && !sameNumber)
            {
                return false;
            }
        }

        return true;
    }
}
