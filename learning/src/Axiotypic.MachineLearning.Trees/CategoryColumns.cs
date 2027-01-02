// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics;
using System.Numerics.Tensors;
using System.Runtime.InteropServices;

namespace Axiotypic.MachineLearning.Trees;

/// <summary>Marks feature columns for splits by category membership and controls the treatment of rare categories.</summary>
/// <remarks>
/// Pass these settings to <see cref="TreeRegressors.RegressionTree"/>. Boosting uses the same settings
/// through its tree plan. Codes must be whole numbers from zero to <see cref="int.MaxValue"/> or NaN for
/// missing data. Use <see cref="CategoryCodes.Encode"/> for text.
/// <para>For example, a split can group codes 0 and 2 together and send 1 the other way. The codes
/// identify categories. Leave an ordered measurement numeric to split it at a threshold instead.
/// A code absent from the training rows follows the missing direction.</para>
/// </remarks>
public sealed class CategoryColumns
{
    private readonly int[] _positions;

    /// <summary>Copies and sorts the column positions and sets the limits for categorical splits.</summary>
    /// <param name="columns">Distinct zero-based feature indices in any order. An empty sequence marks no columns.</param>
    /// <param name="minRows">Positive minimum size of a category to consider separately at a node.
    /// Both children of a categorical split must also meet this minimum.</param>
    /// <param name="shrinkage">Nonnegative strength of the pull toward the parent node's value.
    /// Zero removes this pull.</param>
    /// <exception cref="ArgumentNullException"><paramref name="columns"/> is null.</exception>
    /// <exception cref="ArgumentException">A column occurs twice.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A column is negative, the minimum size is not positive
    /// or shrinkage is negative or nonfinite.</exception>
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

        _positions = sorted;
        Columns = ImmutableCollectionsMarshal.AsImmutableArray(sorted);
        MinRows = minRows;
        Shrinkage = shrinkage;
    }

    /// <summary>Gets the marked feature indices in increasing order, starting the column count at zero.</summary>
    public IReadOnlyList<int> Columns { get; }

    /// <summary>Gets the minimum size for treating a category separately at a node. The default is 10.</summary>
    /// <remarks>Rarer categories follow the missing direction at this node. Both children must meet this
    /// minimum and <see cref="RegressionTreeRegressor.MinRowsPerLeaf"/>. Weighted fits use total row weight.
    /// A code can be rare at one node and common at another.</remarks>
    public int MinRows { get; }

    /// <summary>Gets how strongly a categorical split pulls each child's prediction toward the parent value.</summary>
    /// <remarks>
    /// In regression, the default of 10 acts like adding ten observations at the parent's unshrunk value to
    /// each child. This reduces the gain and has the strongest effect on small groups. A subsequent numeric
    /// split computes its own leaf values without this pull. With absolute loss, shrinkage affects split
    /// selection and the leaf corrections still use median errors.
    /// <para>In classification the units are sums of <c>weight × p × (1 − p)</c>, where <c>p</c> is the
    /// current probability. At probability 0.5 it takes 40 rows of weight one to reach 10.
    /// At 0.001 it takes about 10,000. Compare smaller settings for a rare outcome.</para>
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

        CheckValues(features, _positions);
    }

    internal static void CheckValues(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<int> columns)
    {
        var width = (int)features.Lengths[1];
        var dense = DenseData.TryGetValues(features, out var values);
        if (dense && columns.Length == width)
        {
            // The positions are distinct and sorted, so every slot is a category.
            var i = 0;
            if (Vector.IsHardwareAccelerated)
            {
                var maximum = new Vector<double>(int.MaxValue);
                for (; i <= values.Length - Vector<double>.Count; i += Vector<double>.Count)
                {
                    // All three comparisons are false for NaN, the missing value. Recheck a failing
                    // block one value at a time to report the first offending column.
                    var block = new Vector<double>(values[i..]);
                    var invalid = Vector.LessThan(block, Vector<double>.Zero) | Vector.GreaterThan(block, maximum)
                        | Vector.GreaterThan(block, Vector.Floor(block));
                    if (invalid != Vector<long>.Zero)
                    {
                        break;
                    }
                }
            }

            for (; i < values.Length; i++)
            {
                if (!IsCategory(values[i]))
                {
                    ThrowInvalidCategory(i % width, values[i]);
                }
            }

            return;
        }

        for (nint row = 0; row < features.Lengths[0]; row++)
        {
            foreach (var column in columns)
            {
                var value = dense ? values[((int)row * width) + column] : features[row, column];
                if (!IsCategory(value))
                {
                    ThrowInvalidCategory(column, value);
                }
            }
        }

        static void ThrowInvalidCategory(int column, double value) => throw InvalidCategory(column, value, nameof(features));
    }

    internal static bool IsCategory(double value) => double.IsNaN(value) || (value >= 0 && value == (int)value);

    // A weighted or validated fit can see only some rows, so a row number would mislead.
    internal static ArgumentException InvalidCategory(int column, double value, string parameter) =>
        new(string.Create(CultureInfo.InvariantCulture,
            $"Column {column} holds categories, but has the value {value}. A category is a whole number from 0 to "
            + $"{int.MaxValue}, or NaN if it is missing."), parameter);
}
