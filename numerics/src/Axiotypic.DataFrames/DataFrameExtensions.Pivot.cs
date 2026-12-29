// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Collections.Generic;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public static partial class DataFrameExtensions
{
    /// <summary>Copies the selected columns into a text name and a typed value, in row order then selection order.</summary>
    /// <remarks>All other columns repeat as identifiers in input order. Missing observations are kept.
    /// Selected columns must agree on type, categories, order and labels.</remarks>
    /// <exception cref="ArgumentException">The selection is empty, columns are incompatible or names conflict.</exception>
    /// <exception cref="OverflowException">The result would exceed the maximum array length.</exception>
    public static ReadOnlyDataFrame PivotLonger<T>(this IReadOnlyDataFrame frame, string namesTo, string valuesTo,
        params ColumnRef<T>[] columns) where T : IEquatable<T>
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(namesTo);
        ArgumentException.ThrowIfNullOrWhiteSpace(valuesTo);
        var index = NamedColumns(frame, nameof(frame));
        var selected = RequireKeys(index, columns, nameof(columns));
        var identifiers = Identifiers(index, selected);
        if (identifiers.Any(i => index[i].Name == namesTo))
        {
            throw new ArgumentException($"Column '{MessageText.Describe(namesTo)}' is an identifier.", nameof(namesTo));
        }

        if (namesTo == valuesTo || identifiers.Any(i => index[i].Name == valuesTo))
        {
            throw new ArgumentException($"Column '{MessageText.Describe(valuesTo)}' already exists in the result.", nameof(valuesTo));
        }

        var first = (IReadOnlySeries<T>)index[selected[0]].Series;
        for (int i = 1; i < selected.Length; i++)
        {
            FrameSeries<T>.CheckMetadata(first, (IReadOnlySeries<T>)index[selected[i]].Series, nameof(columns));
        }

        int length = checked(index.RowCount * selected.Length);
        if (length > Array.MaxLength)
        {
            throw new OverflowException("The longer frame would exceed the maximum array length.");
        }

        var rows = new int[length];
        var names = new string[length];
        var values = new T[length];
        for (int i = 0; i < selected.Length; i++)
        {
            var (name, series) = index[selected[i]];
            var input = FrameSeries<T>.Values((IReadOnlySeries<T>)series, nameof(frame));
            for (int j = 0; j < input.Length; j++)
            {
                int row = j * selected.Length + i;
                rows[row] = j;
                names[row] = name!;
                values[row] = input[j];
            }
        }

        var result = CopyIdentifiers(index, identifiers, rows);
        result.Add(ReadOnlySeries.Create(names, namesTo));
        result.Add(FrameSeries<T>.WithCopiedMetadata(first, values, valuesTo, nameof(frame)));
        return new(ReadOnlyListCollection.CreateUnsafe(result), frame.Name);
    }

    /// <summary>Copies one row per distinct combination of the other columns and one value column per observed name.</summary>
    /// <remarks>Rows and names follow first appearance. Names use their column's category rules.
    /// With no identifiers, a nonempty frame gives one row. Gaps need a value type with NA or NaN.
    /// Repeated cells fail unless combine is supplied. It folds observations, including missing values, in input
    /// order within each cell. Its exceptions propagate. Both limits include identifier columns.</remarks>
    /// <exception cref="ArgumentException">A column, name, repeated cell or missing representation is invalid.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A limit is negative.</exception>
    /// <exception cref="InvalidOperationException">The result would exceed a limit.</exception>
    public static ReadOnlyDataFrame PivotWider<T>(this IReadOnlyDataFrame frame, ColumnRef<string> namesFrom,
        ColumnRef<T> valuesFrom, int maxColumns, Func<T, T, T>? combine = null, int maxCells = int.MaxValue)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(namesFrom);
        ArgumentNullException.ThrowIfNull(valuesFrom);
        ArgumentOutOfRangeException.ThrowIfNegative(maxColumns);
        ArgumentOutOfRangeException.ThrowIfNegative(maxCells);
        var index = NamedColumns(frame, nameof(frame));
        var selected = RequireKeys(index, [namesFrom, valuesFrom], nameof(frame));
        var identifiers = Identifiers(index, selected);
        var names = (IReadOnlySeries<string>)index[selected[0]].Series;
        var series = (IReadOnlySeries<T>)index[selected[1]].Series;
        var headings = new List<string>();
        var targets = PivotTargets(index, names, identifiers, maxColumns, headings, nameof(frame));
        var groups = new FrameGroups(index, identifiers, frame.Name);
        if ((long)groups.Count * (identifiers.Length + headings.Count) > maxCells)
        {
            throw new InvalidOperationException($"Pivot would exceed {maxCells} cells.");
        }

        var input = FrameSeries<T>.Values(series, nameof(frame));
        // A combining function can discard an invalid code before the output series checks its categories.
        if (combine is not null && FrameSeries<T>.Categories(series, nameof(frame)) is { IsEmpty: false } categories)
        {
            for (int i = 0; i < input.Length; i++)
            {
                if (!CategorySet.IsMissing(input[i]))
                {
                    CheckCategory(categories, input[i], i, nameof(frame));
                }
            }
        }

        var operations = (FrameSeries<T>)Series.OperationsFor(series);
        // A stamp per column distinguishes an absent cell from an observed NA without a full grid of flags.
        var stamps = new int[headings.Count];
        bool gaps = false;
        for (int row = 0; row < groups.Count; row++)
        {
            int count = 0;
            foreach (int source in groups.Positions(row))
            {
                int column = targets[source];
                if (stamps[column] != row + 1)
                {
                    stamps[column] = row + 1;
                    count++;
                }
                else if (combine is null)
                {
                    throw new ArgumentException($"Repeated cell for '{MessageText.Describe(headings[column])}' at input row {source}. Supply a combining function.", nameof(frame));
                }
            }

            gaps |= count < headings.Count;
        }

        if (gaps)
        {
            operations.RequireMissing(valuesFrom.Name, nameof(valuesFrom));
        }

        var output = new T[headings.Count][];
        for (int i = 0; i < output.Length; i++)
        {
            output[i] = new T[groups.Count];
            if (gaps)
            {
                Array.Fill(output[i], operations.Missing);
            }
        }

        Array.Clear(stamps);
        for (int row = 0; row < groups.Count; row++)
        {
            foreach (int source in groups.Positions(row))
            {
                int column = targets[source];
                ref var cell = ref output[column][row];
                cell = combine is not null && stamps[column] == row + 1 ? combine(cell, input[source]) : input[source];
                stamps[column] = row + 1;
            }
        }

        var result = CopyIdentifiers(index, identifiers, groups.Representatives(DuplicateRetention.First));
        if (headings.Count > 0)
        {
            // Copy categories and labels once. Each output series checks its values against that same copy.
            var first = FrameSeries<T>.WithCopiedMetadata(series, output[0], headings[0], nameof(frame));
            result.Add(first);
            for (int i = 1; i < headings.Count; i++)
            {
                result.Add(first.WithValuesAndName(output[i], headings[i]));
            }
        }

        return new(ReadOnlyListCollection.CreateUnsafe(result), frame.Name);
    }

    private static int[] PivotTargets(FrameColumnIndex index, IReadOnlySeries<string> names, int[] identifiers,
        int maxColumns, List<string> headings, string parameterName)
    {
        if (identifiers.Length > maxColumns)
        {
            throw new InvalidOperationException($"Pivot identifiers exceed {maxColumns} columns.");
        }

        var used = new HashSet<string>(identifiers.Select(i => index[i].Name!), StringComparer.Ordinal);
        var categories = FrameSeries<string>.Categories(names, parameterName);
        var positions = FrameKeys.Positions(FrameKeys.Rules(categories, parameterName));
        var values = FrameSeries<string>.Values(names, parameterName);
        var targets = new int[values.Length];
        for (int i = 0; i < values.Length; i++)
        {
            var name = values[i];
            if (string.IsNullOrWhiteSpace(name))
            {
                throw new ArgumentException($"Blank pivot name at row {i}.", parameterName);
            }

            CheckCategory(categories, name, i, parameterName);
            if (!positions.TryGetValue(name, out int column))
            {
                if (used.Count >= maxColumns)
                {
                    throw new InvalidOperationException($"Pivot would exceed {maxColumns} columns at row {i}.");
                }

                if (!used.Add(name))
                {
                    throw new ArgumentException($"Pivot column '{MessageText.Describe(name)}' conflicts with an existing name.", parameterName);
                }

                column = headings.Count;
                positions.Add(name, column);
                headings.Add(name);
            }

            targets[i] = column;
        }

        return targets;
    }

    private static int[] Identifiers(FrameColumnIndex index, int[] selected)
    {
        var excluded = new bool[index.Count];
        foreach (int position in selected)
        {
            excluded[position] = true;
        }

        return [.. Enumerable.Range(0, index.Count).Where(i => !excluded[i])];
    }

    private static List<ReadOnlySeries> CopyIdentifiers(FrameColumnIndex index, int[] identifiers, int[] rows)
    {
        var result = new List<ReadOnlySeries>(identifiers.Length);
        foreach (int position in identifiers)
        {
            var series = index[position].Series;
            result.Add(Series.OperationsFor(series).Copy(series, rows, snapshot: false));
        }

        return result;
    }
}
