// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.Modeling;

/// <summary>Owned counts that are divided among named categories, with one observation per row.</summary>
/// <remarks>
/// Each row divides one total, such as the words in a list that a child signs, says, both signs and says, or does not know.
/// For two categories, <see cref="BinomialResponse"/> holds the same counts as successes and trials. A table is not a
/// <see cref="Response"/>, because a regression describes one mean for each row.
/// </remarks>
public sealed class CountTable
{
    private readonly int[][] _columns;
    private readonly int[] _totals;

    private CountTable(Counts[] columns, string parameter)
    {
        if (columns.Length < 2)
        {
            throw new ArgumentException("Supply counts for two or more categories.", parameter);
        }

        _columns = Array.ConvertAll(columns, column => column.Values);
        _totals = new int[_columns[0].Length];
        for (var j = 0; j < columns.Length; j++)
        {
            var (name, values, missing) = columns[j];
            if (values.Length != _totals.Length)
            {
                throw new ArgumentException(
                    $"Expected {_totals.Length} counts for '{name}', as for '{columns[0].Name}', but found {values.Length}.",
                    parameter);
            }

            if (missing.AsSpan().IndexOf(true) is >= 0 and var row)
            {
                throw new ArgumentException($"Missing count for '{name}' at row {row}.", parameter);
            }
        }

        for (var i = 0; i < _totals.Length; i++)
        {
            var total = 0L;
            foreach (var column in _columns)
            {
                total += column[i];
            }

            _totals[i] = total <= int.MaxValue ? (int)total
                : throw new ArgumentException($"The counts at row {i} add up to more than {int.MaxValue}.", parameter);
        }

        Categories = Array.AsReadOnly(Array.ConvertAll(columns, column => column.Name));
    }

    /// <summary>Copies one numeric series for each category. The name of a series is the name of its category.</summary>
    /// <param name="columns">Two or more series of equal length, with the same rows in the same order.</param>
    /// <exception cref="ArgumentNullException">The array or a series is null.</exception>
    /// <exception cref="ArgumentException">
    /// There are fewer than two series, a series has no name or the name of another, or the lengths differ. A count is
    /// missing, negative, not a whole number or too large, or a row adds up to more than <see cref="int.MaxValue"/>.
    /// </exception>
    public static CountTable FromColumns<T>(params IReadOnlySeries<T>[] columns) where T : struct, INumberBase<T>
    {
        ArgumentNullException.ThrowIfNull(columns);
        CheckNames(Array.ConvertAll(columns, column =>
        {
            ArgumentNullException.ThrowIfNull(column, nameof(columns));
            return column.Name;
        }), nameof(columns));
        return new CountTable(Array.ConvertAll(columns, column => Counts.Read("count", column, nameof(columns))),
            nameof(columns));
    }

    /// <summary>Copies one array of counts for each category.</summary>
    /// <param name="categories">The name of each category, in the order of the arrays.</param>
    /// <param name="columns">Two or more arrays of equal length, with the same rows in the same order.</param>
    /// <exception cref="ArgumentNullException">An argument or one of the arrays is null.</exception>
    /// <exception cref="ArgumentException">
    /// There are fewer than two categories, or the number of names and arrays differs. A name is blank or repeated, the
    /// lengths differ, a count is negative, or a row adds up to more than <see cref="int.MaxValue"/>.
    /// </exception>
    public static CountTable FromColumns(IReadOnlyList<string> categories, params int[][] columns)
    {
        ArgumentNullException.ThrowIfNull(categories);
        ArgumentNullException.ThrowIfNull(columns);
        string[] names = [.. categories];
        CheckNames(names, nameof(categories));
        if (names.Length != columns.Length)
        {
            throw new ArgumentException($"Expected {names.Length} columns, one for each category, but found {columns.Length}.",
                nameof(columns));
        }

        var counts = new Counts[names.Length];
        for (var j = 0; j < counts.Length; j++)
        {
            ArgumentNullException.ThrowIfNull(columns[j], nameof(columns));
            counts[j] = Counts.Read<int>(names[j], columns[j], nameof(columns));
        }

        return new CountTable(counts, nameof(columns));
    }

    /// <summary>Gets the number of observations.</summary>
    public int RowCount => _totals.Length;

    /// <summary>Gets the names of the categories, in column order.</summary>
    public IReadOnlyList<string> Categories { get; }

    /// <summary>Gets the sum of the counts in each row, which can be zero.</summary>
    public ReadOnlySpan<int> Totals => _totals;

    /// <summary>Borrows the counts of one category in row order.</summary>
    /// <param name="category">The zero-based position of the category in <see cref="Categories"/>.</param>
    public ReadOnlySpan<int> Column(int category)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(category);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(category, _columns.Length);
        return _columns[category];
    }

    private static void CheckNames(string?[] names, string parameter)
    {
        var seen = new HashSet<string>(names.Length, StringComparer.Ordinal);
        for (var j = 0; j < names.Length; j++)
        {
            if (string.IsNullOrWhiteSpace(names[j]))
            {
                throw new ArgumentException($"The category at position {j} has no name.", parameter);
            }

            if (!seen.Add(names[j]!))
            {
                throw new ArgumentException($"The category name '{names[j]}' is repeated.", parameter);
            }
        }
    }
}
