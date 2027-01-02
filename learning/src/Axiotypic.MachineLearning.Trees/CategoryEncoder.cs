// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Axiotypic.MachineLearning.Trees;

// Keep every marked column for validation and counts, even if no tree split on it.
internal sealed class CategoryEncoder
{
    private readonly TrainingCategories[] _columns;
    private readonly int[] _positions;

    // The columns are in increasing order. The encoder takes over the array.
    internal CategoryEncoder(int width, TrainingCategories[] columns)
    {
        Width = width;
        _columns = columns;
        _positions = Array.ConvertAll(columns, column => column.Column);
        Categories = ImmutableCollectionsMarshal.AsImmutableArray(columns);
    }

    // The number of features.
    internal int Width { get; }

    internal bool IsEmpty => _columns.Length == 0;

    internal IReadOnlyList<TrainingCategories> Categories { get; }

    internal TrainingCategories ColumnAt(int column) => _columns[Array.BinarySearch(_positions, column)];

    internal TrainingCategories[] UsedBy(int[] splitCounts) =>
        Array.FindAll(_columns, column => splitCounts[column.Column] != 0);

    internal void Check(in ReadOnlyTensorSpan<double> features) => CategoryColumns.CheckValues(features, _positions);

    // Early stopping needs every column because the next tree may split on any of them.
    internal void Encode(Span<double> row) => Encode(row, row, _columns);

    // A fitted ensemble needs only the columns that at least one tree uses.
    internal static void Encode(ReadOnlySpan<double> source, Span<double> row, ReadOnlySpan<TrainingCategories> columns)
    {
        foreach (var column in columns)
        {
            row[column.Column] = column.Encode(source[column.Column]);
        }
    }

    // The categories are checked.
    internal NewCategoryCounts CountNew(in ReadOnlyTensorSpan<double> features)
    {
        var byColumn = new int[Width];
        var rows = 0;
        for (nint row = 0; row < features.Lengths[0] && !IsEmpty; row++)
        {
            var isNew = false;
            foreach (var column in _columns)
            {
                var value = features[row, column.Column];
                if (!double.IsNaN(value) && column.GetBin((int)value) == TrainingCategories.New)
                {
                    byColumn[column.Column]++;
                    isNew = true;
                }
            }

            rows += isNew ? 1 : 0;
        }

        return new NewCategoryCounts(rows, byColumn);
    }

    // Counts for a matrix from a caller.
    internal NewCategoryCounts CountNew(Tensor<double> features)
    {
        ArgumentNullException.ThrowIfNull(features);
        var view = features.AsReadOnlyTensorSpan();
        DenseData.CheckWidth(view, Width);
        DenseData.CheckFeatures(view, acceptsMissingFeatures: true);
        Check(view);
        return CountNew(view);
    }
}

// The bins that a categorical split sends left. The last two bits are for missing (including pooled)
// and unseen categories. Both follow the learned missing direction.
[InlineArray(4)]
internal struct CategoryBins
{
    private ulong _bits;

    internal void IncludeAll() => this[..].Fill(ulong.MaxValue);

    internal readonly bool Contains(int bin) => ((this[bin >> 6] >> bin) & 1) != 0;

    internal void Set(int bin, bool contains)
    {
        var bit = 1UL << bin;
        this[bin >> 6] = contains ? this[bin >> 6] | bit : this[bin >> 6] & ~bit;
    }

    // Moves the bins that were found to the first places and leaves the others out. Every other bin follows missing values.
    internal readonly CategoryBins Renumber(ReadOnlySpan<bool> found)
    {
        var renumbered = default(CategoryBins);
        if (Contains(BinnedColumn.Missing))
        {
            renumbered.IncludeAll();
        }

        var next = 0;
        for (var bin = 0; bin < BinnedColumn.Missing; bin++)
        {
            if (found[bin])
            {
                renumbered.Set(next++, Contains(bin));
            }
        }

        return renumbered;
    }
}
