// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Collections.Immutable;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>The checks of the items of a fit between its two groups, in the order of <see cref="ItemFit.Items"/>.</summary>
/// <remarks>It leaves out the items that the caller named as links.</remarks>
public sealed class ItemGroupChecks : IReadOnlyList<ItemGroupCheck>, IContentSource
{
    private readonly ItemModel _model;
    private readonly ImmutableArray<ItemGroupCheck> _checks;
    private readonly ImmutableArray<UnresolvedItem> _unresolvedLinks;
    private readonly Lazy<Dictionary<string, ItemGroupCheck>> _byName;

    internal ItemGroupChecks(ItemModel model, string firstGroup, string secondGroup, ImmutableArray<ItemGroupCheck> checks,
        ImmutableArray<UnresolvedItem> unresolvedLinks)
    {
        _model = model;
        FirstGroup = firstGroup;
        SecondGroup = secondGroup;
        _checks = checks;
        _unresolvedLinks = unresolvedLinks;
        _byName = new(() => _checks.ToDictionary(check => check.Name, StringComparer.Ordinal));
        TestedCount = checks.Count(check => !double.IsNaN(check.PValue));
    }

    /// <summary>Gets the name of the group that comes first in <see cref="ItemFit.Groups"/>.</summary>
    public string FirstGroup { get; }

    /// <summary>Gets the name of the other group. Each difference is its value minus the value of <see cref="FirstGroup"/>.</summary>
    public string SecondGroup { get; }

    /// <summary>Gets the number of items, without the links that the caller named.</summary>
    public int Count => _checks.Length;

    /// <summary>Gets the number of items that have a p-value.</summary>
    /// <remarks>
    /// If all the items work in the same way in both groups, a share of about 0.05 still gets a p-value below 0.05. So 100 items
    /// give about five such values by chance.
    /// </remarks>
    public int TestedCount { get; }

    /// <summary>Gets the links that the caller named and that the check could not use.</summary>
    /// <remarks>
    /// A link that only one group answered cannot say how far apart the groups are. If every other item has values of its own in
    /// each group, the answers can also be too few to place a link, and the check then leaves them out. In both cases only the
    /// other links say how far apart the groups are.
    /// </remarks>
    public IReadOnlyList<UnresolvedItem> UnresolvedLinks => _unresolvedLinks;

    /// <summary>Gets the check at a place in the list.</summary>
    /// <exception cref="ArgumentOutOfRangeException">There is no item at that place.</exception>
    public ItemGroupCheck this[int index]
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
    /// <exception cref="ArgumentException">The fit has no such item, or the item is one of the links.</exception>
    public ItemGroupCheck this[string item]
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
    public IEnumerator<ItemGroupCheck> GetEnumerator() => ((IEnumerable<ItemGroupCheck>)_checks).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Makes a table with a row for each item.</summary>
    /// <returns>
    /// A frame with the columns <c>item</c>, <c>firstAnswers</c>, <c>secondAnswers</c>, <c>difficultyDifference</c>,
    /// <c>difficultyDifferenceError</c>, <c>discriminationDifference</c>, <c>discriminationDifferenceError</c>,
    /// <c>chanceDifference</c>, <c>pValue</c> and <c>blankReason</c>. The last one holds the name of the
    /// <see cref="ItemGroupBlankReason"/>, and is empty if the item has none.
    /// </returns>
    public ReadOnlyDataFrame ToDataFrame() => ReadOnlyDataFrame.Create(
    [
        ReadOnlySeries.Create(_checks.Select(check => check.Name).ToArray(), name: "item"),
        ReadOnlySeries.Create(_checks.Select(check => check.FirstAnswerCount).ToArray(), name: "firstAnswers"),
        ReadOnlySeries.Create(_checks.Select(check => check.SecondAnswerCount).ToArray(), name: "secondAnswers"),
        ReadOnlySeries.Create(_checks.Select(check => check.DifficultyDifference).ToArray(), name: "difficultyDifference"),
        ReadOnlySeries.Create(_checks.Select(check => check.DifficultyDifferenceError).ToArray(), name: "difficultyDifferenceError"),
        ReadOnlySeries.Create(_checks.Select(check => check.DiscriminationDifference).ToArray(), name: "discriminationDifference"),
        ReadOnlySeries.Create(_checks.Select(check => check.DiscriminationDifferenceError).ToArray(),
            name: "discriminationDifferenceError"),
        ReadOnlySeries.Create(_checks.Select(check => check.ChanceDifference).ToArray(), name: "chanceDifference"),
        ReadOnlySeries.Create(_checks.Select(check => check.PValue).ToArray(), name: "pValue"),
        ReadOnlySeries.Create(_checks.Select(check => check.BlankReason?.ToString() ?? "").ToArray(), name: "blankReason"),
    ]);

    /// <summary>Shows a table of the items, with the smallest p-values first.</summary>
    /// <remarks>
    /// <see cref="ContentOptions.MaxRows"/> limits the items shown, and leaves out the largest p-values. The table of a Rasch fit
    /// has no column for the discrimination. A note under the table says why a number is blank, and names up to five items for each
    /// reason. <see cref="ItemGroupCheck.BlankReason"/> has the reason for every item.
    /// </remarks>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        // NaN sorts before every number, so put the items without a p-value last by hand.
        var rows = _checks.OrderBy(check => double.IsNaN(check.PValue)).ThenBy(check => check.PValue).ToArray();
        var shown = Math.Min(rows.Length, options.MaxRows ?? rows.Length);
        List<RichText> notes =
        [
            $"Each difference is {SecondGroup} minus {FirstGroup}, for people of equal ability.",
            ShownRows.DescribeChance(options, TestedCount, "items"),
        ];
        var blanks = _checks.Where(check => check.BlankReason is not null).GroupBy(check => check.BlankReason).OrderBy(blank => blank.Key)
            .ToArray();
        notes.AddRange(blanks.Select(Explain));
        if (blanks.Length > 0)
        {
            notes.Add("A blank does not show that an item is faulty.");
        }

        notes.AddRange(_unresolvedLinks.Select(link => options.Text($"The check could not use the link {link.ToString()}.")));

        List<ContentColumn<ItemGroupCheck>> columns =
        [
            new("Item", check => check.Name),
            new("Difficulty", check => Show(check.DifficultyDifference)),
            new("Error", check => Show(check.DifficultyDifferenceError)),
            new("Discrimination", check => Show(check.DiscriminationDifference)),
            new("Error", check => Show(check.DiscriminationDifferenceError)),
            new("Chance of a yes", check => Show(check.ChanceDifference)),
            new("P-value", check => Show(check.PValue)),
        ];
        if (_model == ItemModel.Rasch)
        {
            columns.RemoveRange(3, 2);
        }

        return RichContent.Create(new TableBlock(TableBlock.Create(options, rows.Take(shown), [.. columns]))
        {
            Notes = [.. notes],
            Omitted = shown < rows.Length ? new OmittedRows(shown, rows.Length - shown) : null,
        });

        RichText Explain(IGrouping<ItemGroupBlankReason?, ItemGroupCheck> blank)
        {
            const int MostNames = 5;
            ItemGroupCheck[] checks = [.. blank];
            var number = blank.Key == ItemGroupBlankReason.NoDifficulty ? "difference in difficulty" : "p-value";
            var names = string.Join(", ", checks.Take(MostNames).Select(check => check.Name));
            var more = checks.Length - MostNames;
            return more > 0
                ? options.Text($"The {number} is blank for {names} and {more} more, because {checks[0].ReasonText}.")
                : options.Text($"The {number} is blank for {names}, because {checks[0].ReasonText}.");
        }

        static double? Show(double value) => double.IsNaN(value) ? null : value;
    }

    /// <summary>Writes the table as plain text in the invariant culture with the default display limits.</summary>
    public override string ToString() => TextContentWriter.Render(this);
}
