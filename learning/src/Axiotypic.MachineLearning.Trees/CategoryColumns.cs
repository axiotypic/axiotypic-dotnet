// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;
using System.Runtime.InteropServices;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Says which columns hold categories, and how to limit the effect of a rare one.</summary>
/// <remarks>
/// <para>Pass it to <see cref="TreeRegressors.RegressionTree"/>. Boosted trees take it with the tree. A category is a
/// whole number from 0 to <see cref="int.MaxValue"/>, and NaN stands for a missing one. <see cref="CategoryCodes.Encode"/>
/// makes such numbers from ordered categories. The numbers are only names: their order and their size mean nothing. To split
/// on an order, leave the column out of this list.</para>
/// <para>One split sends any set of categories to the left and the others to the right. A model knows only the categories of
/// its own training rows. It treats a new one as a missing value.</para>
/// </remarks>
public sealed class CategoryColumns
{
    /// <summary>Marks columns as categories.</summary>
    /// <param name="columns">The positions of the columns, from 0, in any order. The list is copied. An empty list marks no
    /// column.</param>
    /// <param name="minRows">See <see cref="MinRows"/>.</param>
    /// <param name="shrinkage">See <see cref="Shrinkage"/>.</param>
    /// <exception cref="ArgumentException">A column occurs twice.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A column is negative, the number of rows is not positive, or the shrinkage
    /// is negative or not finite.</exception>
    public CategoryColumns(IEnumerable<int> columns, int minRows = 10, double shrinkage = 10)
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(minRows);
        TreeRegressors.CheckPenalty(shrinkage, nameof(shrinkage));
        int[] sorted = [.. columns.Order()];
        for (var i = 0; i < sorted.Length; i++)
        {
            ArgumentOutOfRangeException.ThrowIfNegative(sorted[i], nameof(columns));
            if (i > 0 && sorted[i] == sorted[i - 1])
            {
                throw new ArgumentException($"Column {sorted[i]} occurs twice.", nameof(columns));
            }
        }

        Columns = ImmutableCollectionsMarshal.AsImmutableArray(sorted);
        MinRows = minRows;
        Shrinkage = shrinkage;
    }

    /// <summary>Gets the positions of the columns that hold categories, in increasing order.</summary>
    public IReadOnlyList<int> Columns { get; }

    /// <summary>Gets the least number of rows that a category needs in a node to have a say in its split. The default is 10.</summary>
    /// <remarks>A category with fewer rows goes the same way as the missing values. Each side of a split on categories also needs
    /// this many rows. In a weighted fit this is a total weight. LightGBM has the same default for the rows of a category, in
    /// <c>cat_smooth</c>.</remarks>
    public int MinRows { get; }

    /// <summary>Gets how hard to pull the two sides of a split on categories toward the value of the node that they come from.
    /// The default is 10.</summary>
    /// <remarks>
    /// <para>The effect is the same as adding this many rows with that value to each side. It lowers the gain of the split and
    /// moves the value of each side, which matters most for a side with few rows. A side that splits again on a numeric column
    /// loses the effect. For the absolute loss it changes only the choice of splits.</para>
    /// <para>For a classifier the unit is not a row but the sum of weight × p(1 − p), as for
    /// <see cref="RegressionTreeRegressor.L2Penalty"/>. If p is 0.5, 40 rows add up to 10. If p is 0.001, it takes about 10,000
    /// rows, so try a lower value for a rare outcome. LightGBM has the same default for <c>cat_l2</c>, but pulls toward
    /// 0.</para>
    /// </remarks>
    public double Shrinkage { get; }

    // Checks the marked columns of a whole matrix. The caller has checked that no value is infinite.
    internal void Check(in ReadOnlyTensorSpan<double> features)
    {
        var width = features.Lengths[1];
        if (Columns.Count > 0 && Columns[^1] >= width)
        {
            throw new ArgumentException($"Column {Columns[^1]} is marked as a category, but the data have {width} columns.",
                nameof(features));
        }

        CheckValues(features, Columns);
    }

    internal static void CheckValues(in ReadOnlyTensorSpan<double> features, IReadOnlyList<int> columns)
    {
        for (nint row = 0; row < features.Lengths[0]; row++)
        {
            for (var i = 0; i < columns.Count; i++)
            {
                var column = columns[i];
                var value = features[row, column];
                if (!double.IsNaN(value) && !(value >= 0 && value == (int)value))
                {
                    // A weighted or validated fit can see only some of the rows, so a row number would mislead.
                    throw new ArgumentException(string.Create(CultureInfo.InvariantCulture,
                        $"Column {column} holds categories, but has the value {value}. A category is a whole number from 0 to "
                        + $"{int.MaxValue}, or NaN if it is missing."), nameof(features));
                }
            }
        }
    }
}
