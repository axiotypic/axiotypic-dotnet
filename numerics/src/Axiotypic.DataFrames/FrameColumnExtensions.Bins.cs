// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.DataFrames;

public static partial class FrameColumnExtensions
{
    /// <summary>Puts each number in a bin and gives the name of the bin as an ordered category.</summary>
    /// <remarks>
    /// The new column lists every bin as a category, including those with no rows, so columns made with the same bins
    /// can be appended and compared. A missing number has a missing category. The calculation reads the numbers and ignores
    /// their own categories and labels. It compares integers with the edges exactly. It compares decimals with the exact value
    /// of a whole edge, and with the shortest decimal that identifies any other edge. When evaluated, it throws <see cref="InvalidOperationException"/> at the first value outside
    /// the edges, unless the bins have open ends, or with a fraction, if the bins hold whole numbers.
    /// </remarks>
    /// <param name="column">The numbers.</param>
    /// <param name="destination">The name of the new column.</param>
    /// <param name="bins">The edges and names of the bins.</param>
    /// <exception cref="ArgumentException">The column is not numeric.</exception>
    /// <exception cref="ArgumentNullException">A column or the bins are null.</exception>
    public static ColumnExpression Bin<T>(this ColumnRef<T> column, ColumnRef<NaValue<string>> destination, NumericBins bins)
        where T : struct, INumberBase<T>
    {
        RequireNumeric(column, nameof(column));
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(bins);
        return new(destination.Name, index => bins.Apply(index.Values(column), column.Name, destination.Name));
    }

    /// <inheritdoc cref="Bin{T}(ColumnRef{T}, ColumnRef{NaValue{string}}, NumericBins)"/>
    public static ColumnExpression Bin(
        this ColumnRef<NaValue<decimal>> column, ColumnRef<NaValue<string>> destination, NumericBins bins)
    {
        ArgumentNullException.ThrowIfNull(column);
        ArgumentNullException.ThrowIfNull(destination);
        ArgumentNullException.ThrowIfNull(bins);
        return new(destination.Name, index => bins.Apply(index.Values(column), column.Name, destination.Name));
    }
}
