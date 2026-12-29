// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace Axiotypic.MachineLearning.Trees;

// The categories that a model learned, by column. Before a row goes through the trees, the encoder replaces each category by its
// bin, and a new or pooled one by NaN. Every tree can then look up a bin in the set of a split.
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

    internal void Check(in ReadOnlyTensorSpan<double> features) => CategoryColumns.CheckValues(features, _positions);

    // The categories of the row are checked. The row becomes one for the trees.
    internal void Encode(Span<double> row)
    {
        foreach (var column in _columns)
        {
            ref var value = ref row[column.Column];
            if (!double.IsNaN(value))
            {
                var bin = column.GetBin((int)value);
                value = bin < BinnedColumn.Missing ? bin : double.NaN;
            }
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

// The bins that a split on categories sends to the left. It has a bit for each bin of the column, including those that had no
// rows in the node or too few. They go the same way as the missing values.
[InlineArray(4)]
internal struct CategoryBins
{
    private ulong _bits;

    internal readonly bool Contains(int bin) => ((this[bin >> 6] >> bin) & 1) != 0;

    internal void Set(int bin, bool contains)
    {
        var bit = 1UL << bin;
        this[bin >> 6] = contains ? this[bin >> 6] | bit : this[bin >> 6] & ~bit;
    }
}
