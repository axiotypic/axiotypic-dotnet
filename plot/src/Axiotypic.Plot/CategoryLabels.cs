// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;

namespace Axiotypic.Plot;

/// <summary>The text of the categories of one or more layers with equal keys, in their order.</summary>
internal sealed record CategoryLabels(ImmutableArray<CategoryLabel> Items)
{
    /// <summary>Gets the text to show for each category.</summary>
    public ImmutableArray<string> Texts => ImmutableArray.CreateRange(Items, item => item.Text);

    /// <summary>Gets whether every category has text that tells it from the others.</summary>
    public bool AreDistinct =>
        !Texts.Any(string.IsNullOrWhiteSpace) && Texts.Distinct(StringComparer.Ordinal).Count() == Items.Length;

    /// <summary>Adds the labels of another layer with equal keys, or returns null when the two cannot share an axis.</summary>
    /// <remarks>The result keeps what every layer requires, so the order of the layers makes no difference.</remarks>
    /// <param name="other">The other labels.</param>
    /// <param name="cancellation">Stops the work.</param>
    public CategoryLabels? Merge(CategoryLabels other, PreparationCancellation cancellation)
    {
        var merged = ImmutableArray.CreateBuilder<CategoryLabel>(Items.Length);
        for (var i = 0; i < Items.Length; i++)
        {
            cancellation.Check();
            if (Items[i].Merge(other.Items[i]) is not { } item)
            {
                return null;
            }

            merged.Add(item);
        }

        return new(merged.MoveToImmutable());
    }
}

/// <summary>What the layers on an axis require of the text of one category. A layer gives one of the three texts.</summary>
/// <param name="ValueLabel">The value label, or null when no layer has one.</param>
/// <param name="Declared">The category as a source that declares it spells it, or null.</param>
/// <param name="Inferred">The text that comes from the value, because the source declares no categories, or null.</param>
/// <param name="DeclaredNumber">The text that the declared category would have if it were inferred, or null.</param>
internal readonly record struct CategoryLabel(
    string? ValueLabel = null, string? Declared = null, string? Inferred = null, string? DeclaredNumber = null)
{
    public string Text => ValueLabel ?? Declared ?? Inferred ?? "";

    /// <summary>Adds the text of another layer, or returns null when the two conflict.</summary>
    /// <remarks>
    /// Two declared texts must be the same, because a category set can tell equal numbers apart. An inferred text only repeats
    /// the number, so it also matches declared text that differs in trailing zeros or in the sign of zero. A value label matches
    /// only the same text.
    /// </remarks>
    public CategoryLabel? Merge(CategoryLabel other)
    {
        var merged = new CategoryLabel(
            ValueLabel ?? other.ValueLabel,
            Declared ?? other.Declared,
            Inferred ?? other.Inferred,
            DeclaredNumber ?? other.DeclaredNumber);
        var conflict = Differ(ValueLabel, other.ValueLabel)
            || Differ(Declared, other.Declared)
            || Differ(Inferred, other.Inferred)
            || Differ(merged.ValueLabel, merged.Declared)
            || Differ(merged.ValueLabel, merged.Inferred)
            || Differ(merged.DeclaredNumber, merged.Inferred);
        return conflict ? null : merged;

        static bool Differ(string? first, string? second) => first is not null && second is not null && first != second;
    }
}
