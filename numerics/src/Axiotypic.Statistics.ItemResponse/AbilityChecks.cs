// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Collections.Immutable;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>
/// The checks of the curves of ability of a fit. There is one for each of <see cref="ItemFit.Groups"/>, in the same order, or a
/// single one for a fit without groups.
/// </summary>
public sealed class AbilityChecks : IReadOnlyList<AbilityCheck>, IContentSource
{
    private readonly ImmutableArray<AbilityCheck> _checks;

    internal AbilityChecks(ImmutableArray<AbilityCheck> checks)
    {
        _checks = checks;
        TestedCount = checks.Count(check => !double.IsNaN(check.PValue));
    }

    /// <summary>Gets the number of curves.</summary>
    public int Count => _checks.Length;

    /// <summary>Gets the number of curves that have a p-value.</summary>
    /// <remarks>
    /// If all of them are right, a share of about 0.05 still gets a p-value below 0.05. So 20 groups give about one such value by
    /// chance.
    /// </remarks>
    public int TestedCount { get; }

    /// <summary>Gets the check of the curve at a place in <see cref="ItemFit.Groups"/>, or at 0 in a fit without groups.</summary>
    /// <exception cref="ArgumentOutOfRangeException">There is no curve at that place.</exception>
    public AbilityCheck this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _checks.Length);

            return _checks[index];
        }
    }

    /// <summary>Gets the check of a group.</summary>
    /// <param name="group">The name, which must match every character.</param>
    /// <exception cref="ArgumentException">The fit has no such group.</exception>
    public AbilityCheck this[string group]
    {
        get
        {
            ArgumentNullException.ThrowIfNull(group);

            return _checks.FirstOrDefault(check => check.Group == group) ??
                throw new ArgumentException($"There is no check of the group {MessageText.Describe(group)}.", nameof(group));
        }
    }

    /// <summary>Returns the checks in order.</summary>
    public IEnumerator<AbilityCheck> GetEnumerator() => ((IEnumerable<AbilityCheck>)_checks).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Makes a table with a row for each curve.</summary>
    /// <returns>
    /// A frame with the columns <c>group</c>, <c>people</c>, <c>gap</c> and <c>pValue</c>. The group is empty for a fit without
    /// groups.
    /// </returns>
    public ReadOnlyDataFrame ToDataFrame() => ReadOnlyDataFrame.Create(
    [
        ReadOnlySeries.Create(_checks.Select(check => check.Group ?? "").ToArray(), name: "group"),
        ReadOnlySeries.Create(_checks.Select(check => check.PersonCount).ToArray(), name: "people"),
        ReadOnlySeries.Create(_checks.Select(check => check.Gap).ToArray(), name: "gap"),
        ReadOnlySeries.Create(_checks.Select(check => check.PValue).ToArray(), name: "pValue"),
    ]);

    /// <summary>
    /// Shows a table of the groups, with the smallest p-values first. For a fit without groups, it shows the ranges of ability.
    /// </summary>
    /// <remarks><see cref="ContentOptions.MaxRows"/> limits the groups shown, and leaves out the largest p-values.</remarks>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        if (_checks is [{ Group: null } single])
        {
            return RichContent.Create(new TableBlock(TableBlock.Create(options, single.Levels,
                new ContentColumn<AbilityCheckLevel>("Ability", level => level.DescribeRange()),
                new ContentColumn<AbilityCheckLevel>("Assumed share", level => Math.Round(level.AssumedShare, 3)),
                new ContentColumn<AbilityCheckLevel>("Estimated share", level => GetNumber(Math.Round(level.EstimatedShare, 3)))))
            {
                Notes =
                [
                    options.Text($"{single.PersonCount} people. {DescribeGap(single.Gap)} {DescribePValue(single.PValue)}"),
                ],
            });
        }

        // NaN sorts before every number, so put the groups without a p-value last by hand.
        var rows = _checks.OrderBy(check => double.IsNaN(check.PValue)).ThenBy(check => check.PValue).ToArray();
        var shown = Math.Min(rows.Length, options.MaxRows ?? rows.Length);
        List<RichText> notes = [ShownRows.DescribeChance(options, TestedCount, "groups")];
        if (_checks.Any(check => double.IsNaN(check.PValue) || double.IsNaN(check.Gap)))
        {
            notes.Add("A blank means that the answers cannot tell.");
        }

        return RichContent.Create(new TableBlock(TableBlock.Create(options, rows.Take(shown),
            new ContentColumn<AbilityCheck>("Group", check => check.Group),
            new ContentColumn<AbilityCheck>("People", check => check.PersonCount),
            new ContentColumn<AbilityCheck>("Gap", check => GetNumber(check.Gap)),
            new ContentColumn<AbilityCheck>("P-value", check => GetNumber(check.PValue))))
        {
            Notes = [.. notes],
            OmittedRows = shown < rows.Length ? new OmittedRows(shown, rows.Length - shown) : null,
        });

        static double? GetNumber(double value) => double.IsNaN(value) ? null : value;

        static string DescribeGap(double gap) => double.IsNaN(gap) ? "The answers do not settle another shape, so there is no gap."
            : FormattableString.Invariant($"The gap is {gap:F3}.");

        static string DescribePValue(double value) => double.IsNaN(value) ? "There is no p-value."
            : FormattableString.Invariant($"The p-value is {value:G2}.");
    }

    /// <summary>Writes the table as plain text in the invariant culture with the default display limits.</summary>
    public override string ToString() => TextContentWriter.Render(this);
}
