// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Collections.Immutable;
using Axiotypic.Content;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>The checks of several people, in the order of the answers they came from.</summary>
public sealed class PersonChecks : IReadOnlyList<PersonCheck>, IContentSource
{
    private readonly ImmutableArray<PersonCheck> _checks;
    private readonly Lazy<Dictionary<string, PersonCheck>> _byName;

    internal PersonChecks(ImmutableArray<PersonCheck> checks)
    {
        _checks = checks;
        _byName = new(() => _checks.ToDictionary(check => check.Name, StringComparer.Ordinal));
        TestedCount = checks.Count(check => !double.IsNaN(check.PValue));
    }

    /// <summary>Gets the number of people.</summary>
    public int Count => _checks.Length;

    /// <summary>Gets the number of people who have a p-value.</summary>
    /// <remarks>
    /// If the model is right for all of them, up to about one in 20 still gets a p-value below 0.05. So a search of 1,000 people
    /// can give about 50 such values by chance.
    /// </remarks>
    public int TestedCount { get; }

    /// <summary>Gets the check of the person at a place in the answers.</summary>
    /// <exception cref="ArgumentOutOfRangeException">There is no person at that place.</exception>
    public PersonCheck this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _checks.Length);

            return _checks[index];
        }
    }

    /// <summary>Gets the check of a person.</summary>
    /// <param name="person">The name, which must match every character.</param>
    /// <exception cref="ArgumentException">There is no check of that person.</exception>
    public PersonCheck this[string person]
    {
        get
        {
            ArgumentNullException.ThrowIfNull(person);

            return _byName.Value.TryGetValue(person, out var check)
                ? check
                : throw new ArgumentException($"There is no check of {MessageText.Describe(person)}.", nameof(person));
        }
    }

    /// <summary>Returns the checks in order.</summary>
    public IEnumerator<PersonCheck> GetEnumerator() => ((IEnumerable<PersonCheck>)_checks).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Makes a table with a row for each person.</summary>
    /// <returns>A frame with the columns <c>person</c>, <c>answers</c>, <c>agreement</c> and <c>pValue</c>.</returns>
    public ReadOnlyDataFrame ToDataFrame() => ReadOnlyDataFrame.Create(
    [
        ReadOnlySeries.Create(_checks.Select(check => check.Name).ToArray(), name: "person"),
        ReadOnlySeries.Create(_checks.Select(check => check.AnswerCount).ToArray(), name: "answers"),
        ReadOnlySeries.Create(_checks.Select(check => check.Agreement).ToArray(), name: "agreement"),
        ReadOnlySeries.Create(_checks.Select(check => check.PValue).ToArray(), name: "pValue"),
    ]);

    /// <summary>Shows a table of the people, with the smallest p-values first.</summary>
    /// <remarks><see cref="ContentOptions.MaxRows"/> limits the people shown, and leaves out the largest p-values.</remarks>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        // NaN sorts before every number, so put the people without a p-value last by hand.
        var rows = _checks.OrderBy(check => double.IsNaN(check.PValue)).ThenBy(check => check.PValue).ToArray();
        var shown = Math.Min(rows.Length, options.MaxRows ?? rows.Length);
        List<RichText> notes = [ShownRows.DescribeChance(options, TestedCount, "people")];
        if (_checks.Any(check => double.IsNaN(check.PValue) || double.IsNaN(check.Agreement)))
        {
            notes.Add("A blank means that the answers cannot tell.");
        }

        return RichContent.Create(new TableBlock(TableBlock.Create(options, rows.Take(shown),
            new ContentColumn<PersonCheck>("Person", check => check.Name),
            new ContentColumn<PersonCheck>("Answers", check => check.AnswerCount),
            new ContentColumn<PersonCheck>("Agreement", check => double.IsNaN(check.Agreement) ? null : check.Agreement),
            new ContentColumn<PersonCheck>("P-value", check => double.IsNaN(check.PValue) ? null : check.PValue)))
        {
            Notes = [.. notes],
            OmittedRows = shown < rows.Length ? new OmittedRows(shown, rows.Length - shown) : null,
        });
    }

    /// <summary>Writes the table as plain text in the invariant culture with the default display limits.</summary>
    public override string ToString() => TextContentWriter.Render(this);
}
