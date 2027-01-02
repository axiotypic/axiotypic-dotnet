// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Collections.Immutable;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>The checks of all the items of a fit, in the order of <see cref="ItemFit.Items"/>.</summary>
public sealed class ItemChecks : IReadOnlyList<ItemCheck>, IContentSource
{
    private readonly ImmutableArray<ItemCheck> _checks;
    private readonly Lazy<Dictionary<string, ItemCheck>> _byName;

    internal ItemChecks(ImmutableArray<ItemCheck> checks)
    {
        _checks = checks;
        _byName = new(() => _checks.ToDictionary(check => check.Name, StringComparer.Ordinal));
        TestedCount = checks.Count(check => !double.IsNaN(check.PValue));
    }

    /// <summary>Gets the number of items.</summary>
    public int Count => _checks.Length;

    /// <summary>Gets the number of items that have a p-value.</summary>
    /// <remarks>
    /// If the model is right for all of them, a share of about 0.05 still gets a p-value below 0.05. So 100 items give about
    /// five such values by chance.
    /// </remarks>
    public int TestedCount { get; }

    /// <summary>Gets the check of the item at a place in <see cref="ItemFit.Items"/>.</summary>
    /// <exception cref="ArgumentOutOfRangeException">There is no item at that place.</exception>
    public ItemCheck this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _checks.Length);

            return _checks[index];
        }
    }

    /// <summary>Gets the check of an item.</summary>
    /// <param name="item">The name, which must match every character.</param>
    /// <exception cref="ArgumentException">The fit has no such item.</exception>
    public ItemCheck this[string item]
    {
        get
        {
            ArgumentNullException.ThrowIfNull(item);

            return _byName.Value.TryGetValue(item, out var check)
                ? check
                : throw new ArgumentException($"There is no check of the item {MessageText.Describe(item)}.", nameof(item));
        }
    }

    /// <summary>Returns the checks in order.</summary>
    public IEnumerator<ItemCheck> GetEnumerator() => ((IEnumerable<ItemCheck>)_checks).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Makes a table with a row for each item.</summary>
    /// <returns>A frame with the columns <c>item</c>, <c>answers</c>, <c>gap</c> and <c>pValue</c>.</returns>
    public ReadOnlyDataFrame ToDataFrame() => ReadOnlyDataFrame.Create(
    [
        ReadOnlySeries.Create(_checks.Select(check => check.Name).ToArray(), name: "item"),
        ReadOnlySeries.Create(_checks.Select(check => check.AnswerCount).ToArray(), name: "answers"),
        ReadOnlySeries.Create(_checks.Select(check => check.Gap).ToArray(), name: "gap"),
        ReadOnlySeries.Create(_checks.Select(check => check.PValue).ToArray(), name: "pValue"),
    ]);

    /// <summary>Shows a table of the items, with the smallest p-values first.</summary>
    /// <remarks><see cref="ContentOptions.MaxRows"/> limits the items shown, and leaves out the largest p-values.</remarks>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        // NaN sorts before every number, so put the items without a p-value last by hand.
        var rows = _checks.OrderBy(check => double.IsNaN(check.PValue)).ThenBy(check => check.PValue).ToArray();
        var shown = Math.Min(rows.Length, options.MaxRows ?? rows.Length);
        List<RichText> notes = [ShownRows.DescribeChance(options, TestedCount, "items")];
        if (_checks.Any(check => double.IsNaN(check.PValue) || double.IsNaN(check.Gap)))
        {
            notes.Add("A blank means that the answers cannot tell.");
        }

        return RichContent.Create(new TableBlock(TableBlock.Create(options, rows.Take(shown),
            new ContentColumn<ItemCheck>("Item", check => check.Name),
            new ContentColumn<ItemCheck>("Answers", check => check.AnswerCount),
            new ContentColumn<ItemCheck>("Gap", check => double.IsNaN(check.Gap) ? null : check.Gap),
            new ContentColumn<ItemCheck>("P-value", check => double.IsNaN(check.PValue) ? null : check.PValue)))
        {
            Notes = [.. notes],
            OmittedRows = shown < rows.Length ? new OmittedRows(shown, rows.Length - shown) : null,
        });
    }

    /// <summary>Writes the table as plain text in the invariant culture with the default display limits.</summary>
    public override string ToString() => TextContentWriter.Render(this);
}
