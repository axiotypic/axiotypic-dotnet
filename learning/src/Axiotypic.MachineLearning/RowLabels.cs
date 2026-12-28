// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics;

namespace Axiotypic.MachineLearning;

// Numbers that stand for the label of each row. They follow the order in which the labels first appear, so the type and the
// sort order of a label cannot change a split. The labels themselves can identify people, so they are not kept.
internal sealed class RowLabels
{
    private RowLabels(int[] codes, int[] sizes) => (Codes, Sizes) = (codes, sizes);

    internal int[] Codes { get; }

    // The number of rows with each label, which is at least one.
    internal int[] Sizes { get; }

    internal static RowLabels Create<T>(IReadOnlyList<T> labels, string parameter) where T : notnull, IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(labels, parameter);
        var count = labels.Count;
        if (count == 0)
        {
            throw new ArgumentException("Supply one label for each row.", parameter);
        }

        var numbers = CreateTable(labels, parameter);
        var codes = new int[count];
        var sizes = new List<int>();

        // Indexing an F# list starts at the head for every row.
        var row = 0;
        foreach (var label in labels)
        {
            if (CategorySet.IsMissing(label))
            {
                throw new ArgumentException($"The label of row {row} is missing.", parameter);
            }

            if (!numbers.TryGetValue(label, out var code))
            {
                code = sizes.Count;
                numbers.Add(label, code);
                sizes.Add(0);
            }

            codes[row++] = code;
            sizes[code]++;
        }

        return new(codes, [.. sizes]);
    }

    // Finds the first row whose label has fewer rows than this, and the number that it has.
    internal (int Row, int Size)? FindSmallerThan(int rows)
    {
        var code = Array.FindIndex(Sizes, size => size < rows);
        return code < 0 ? null : (Array.IndexOf(Codes, code), Sizes[code]);
    }

    private static IDictionary<T, int> CreateTable<T>(IReadOnlyList<T> labels, string parameter)
        where T : notnull, IEquatable<T>
    {
        if (labels is not IReadOnlySeries<T> { IsCategorical: true, Categories: IReadOnlyCategorySet<T> categories })
        {
            // The labels may come from a file, so nobody should be able to choose ones that share a hash code.
            return new Dictionary<T, int>(SeededEqualityComparer<T>.Instance);
        }

        // Two labels that the set treats as one category must not end up in different groups.
        var comparers = CategorySet.GetComparers(categories);
        return comparers switch
        {
            { Sort: { } sort } => new SortedDictionary<T, int>(sort),
            { Equality: { } equality } => new Dictionary<T, int>(equality),
            _ => throw new ArgumentException("The equality rules of the categories are not known. Wrap the set with "
                + "ReadOnlyCategorySet.Create and a comparer that matches it.", parameter),
        };
    }
}
