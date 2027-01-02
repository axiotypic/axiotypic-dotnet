// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Collections.Immutable;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>The checks of all the pairs of items of a fit.</summary>
/// <remarks>
/// The pairs of the first item in <see cref="ItemFit.Items"/> come first, then the other pairs of the second one, and so on.
/// </remarks>
public sealed class ItemPairChecks : IReadOnlyList<ItemPairCheck>, IContentSource
{
    private readonly ImmutableArray<ItemPairCheck> _checks;
    private readonly ImmutableArray<string> _items;
    private readonly Lazy<Dictionary<string, int>> _places;

    internal ItemPairChecks(ImmutableArray<ItemPairCheck> checks, ImmutableArray<string> items)
    {
        _checks = checks;
        _items = items;
        _places = new(() => _items.Index().ToDictionary(item => item.Item, item => item.Index, StringComparer.Ordinal));
        TestedCount = checks.Count(check => !double.IsNaN(check.PValue));
    }

    /// <summary>Gets the number of pairs, with those that nobody answered both items of.</summary>
    public int Count => _checks.Length;

    /// <summary>Gets the number of pairs that have a p-value.</summary>
    /// <remarks>
    /// If the model is right for all of them, a share of about 0.05 still gets a p-value below 0.05. So the 190 pairs of 20 items
    /// give about ten such values by chance.
    /// </remarks>
    public int TestedCount { get; }

    /// <summary>Gets the check at a place in the list.</summary>
    /// <exception cref="ArgumentOutOfRangeException">There is no pair at that place.</exception>
    public ItemPairCheck this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _checks.Length);

            return _checks[index];
        }
    }

    /// <summary>Gets the check of two items, in either order.</summary>
    /// <param name="first">The name of one item, which must match every character.</param>
    /// <param name="second">The name of the other item.</param>
    /// <exception cref="ArgumentException">The fit has no such item, or the two names are the same.</exception>
    public ItemPairCheck this[string first, string second]
    {
        get
        {
            var (one, other) = (Find(first, nameof(first)), Find(second, nameof(second)));
            return one != other
                ? _checks[GetPlace(Math.Min(one, other), Math.Max(one, other), _items.Length)]
                : throw new ArgumentException("Name two different items.", nameof(second));
        }
    }

    /// <summary>Returns the checks in order.</summary>
    public IEnumerator<ItemPairCheck> GetEnumerator() => ((IEnumerable<ItemPairCheck>)_checks).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Makes a table with a row for each pair.</summary>
    /// <returns>
    /// A frame with the columns <c>first</c>, <c>second</c>, <c>people</c>, <c>extraCorrelation</c> and <c>pValue</c>.
    /// </returns>
    public ReadOnlyDataFrame ToDataFrame() => ReadOnlyDataFrame.Create(
    [
        ReadOnlySeries.Create(_checks.Select(check => check.First).ToArray(), name: "first"),
        ReadOnlySeries.Create(_checks.Select(check => check.Second).ToArray(), name: "second"),
        ReadOnlySeries.Create(_checks.Select(check => check.PersonCount).ToArray(), name: "people"),
        ReadOnlySeries.Create(_checks.Select(check => check.ExtraCorrelation).ToArray(), name: "extraCorrelation"),
        ReadOnlySeries.Create(_checks.Select(check => check.PValue).ToArray(), name: "pValue"),
    ]);

    /// <summary>Shows a table of the pairs, with the smallest p-values first.</summary>
    /// <remarks><see cref="ContentOptions.MaxRows"/> limits the pairs shown, and leaves out the largest p-values.</remarks>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        // NaN sorts before every number, so put the pairs without a p-value last by hand.
        var rows = _checks.OrderBy(check => double.IsNaN(check.PValue)).ThenBy(check => check.PValue).ToArray();
        var shown = Math.Min(rows.Length, options.MaxRows ?? rows.Length);
        List<RichText> notes = [ShownRows.DescribeChance(options, TestedCount, "pairs")];
        if (_checks.Any(check => double.IsNaN(check.PValue) || double.IsNaN(check.ExtraCorrelation)))
        {
            notes.Add("A blank means that the answers cannot tell.");
        }

        return RichContent.Create(new TableBlock(TableBlock.Create(options, rows.Take(shown),
            new ContentColumn<ItemPairCheck>("First", check => check.First),
            new ContentColumn<ItemPairCheck>("Second", check => check.Second),
            new ContentColumn<ItemPairCheck>("People", check => check.PersonCount),
            new ContentColumn<ItemPairCheck>("Extra correlation",
                check => double.IsNaN(check.ExtraCorrelation) ? null : check.ExtraCorrelation),
            new ContentColumn<ItemPairCheck>("P-value", check => double.IsNaN(check.PValue) ? null : check.PValue)))
        {
            Notes = [.. notes],
            OmittedRows = shown < rows.Length ? new OmittedRows(shown, rows.Length - shown) : null,
        });
    }

    /// <summary>Writes the table as plain text in the invariant culture with the default display limits.</summary>
    public override string ToString() => TextContentWriter.Render(this);

    /// <summary>Gets the number of pairs of a number of items.</summary>
    internal static int CountPairs(int items) => checked((int)((long)items * (items - 1) / 2));

    /// <summary>Gets the place in the list of a pair of items, of which the first comes before the second.</summary>
    internal static int GetPlace(int first, int second, int items) =>
        (int)((long)first * (2L * items - first - 1) / 2) + second - first - 1;

    private int Find(string item, string parameter)
    {
        ArgumentNullException.ThrowIfNull(item, parameter);

        return _places.Value.TryGetValue(item, out var place)
            ? place
            : throw new ArgumentException($"There is no check of the item {MessageText.Describe(item)}.", parameter);
    }
}
