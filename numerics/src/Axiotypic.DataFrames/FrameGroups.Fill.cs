// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

public sealed partial class FrameGroups
{
    /// <summary>Fills gaps in each group from the last present value before them.</summary>
    /// <param name="column">The column to fill.</param>
    /// <param name="limit">How many rows to fill after each present value. Zero fills none, and
    /// <see cref="int.MaxValue"/> sets no limit.</param>
    /// <returns>A new series in input order with the suffix <c>_filled_forward</c>.</returns>
    /// <remarks>
    /// Sort by date before grouping if time decides which value comes before. The limit counts rows, not time, and
    /// starts again only at a value of the original column. A longer run of gaps is filled up to the limit, and its
    /// remaining rows stay missing. So do gaps before the first present value of a group.
    /// <para>
    /// The result keeps the type, categories, unused levels, comparison rules and value labels, and has its own storage.
    /// Missing values match within a key column. Rows can fill each other only when all grouping columns match.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">The column does not match, its categories are invalid, or its category set
    /// hides its comparer. Supply the comparer when creating the set.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="limit"/> is negative.</exception>
    public ReadOnlySeries<T> FillForward<T>(ColumnRef<T> column, int limit) where T : IEquatable<T> =>
        FillRows(column, limit, backward: false);

    /// <summary>Fills gaps in each group from the first present value after them. This uses later observations.</summary>
    /// <param name="column">The column to fill.</param>
    /// <param name="limit">How many rows to fill before each present value. Zero fills none, and
    /// <see cref="int.MaxValue"/> sets no limit.</param>
    /// <returns>A new series in input order with the suffix <c>_filled_backward</c>.</returns>
    /// <remarks>
    /// A filled row holds a value that nobody had observed at that visit. Do not use it to predict anything from what was
    /// known at the time.
    /// <para>
    /// Sort by date before grouping if time decides which value comes after. The limit counts rows, not time, and
    /// starts again only at a value of the original column. A longer run of gaps is filled up to the limit, starting
    /// next to the present value, and its earlier rows stay missing. So do gaps after the last present value of a group.
    /// </para>
    /// <para>
    /// The result keeps the type, categories, unused levels, comparison rules and value labels, and has its own storage.
    /// Missing values match within a key column. Rows can fill each other only when all grouping columns match.
    /// </para>
    /// </remarks>
    /// <inheritdoc cref="FillForward{T}"/>
    public ReadOnlySeries<T> FillBackward<T>(ColumnRef<T> column, int limit) where T : IEquatable<T> =>
        FillRows(column, limit, backward: true);

    private ReadOnlySeries<T> FillRows<T>(ColumnRef<T> column, int limit, bool backward) where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(column);
        ArgumentOutOfRangeException.ThrowIfNegative(limit);
        var source = Source.Typed(column, nameof(column));
        // A copy of a set that hides its comparer would use default equality instead of the promised rules.
        _ = FrameKeys.Rules(FrameSeries<T>.Categories(source, nameof(column)), nameof(column));
        var values = FrameSeries<T>.Values(source, nameof(column));
        var result = values.ToArray();
        for (int group = 0; group < Count; group++)
        {
            var positions = Positions(group);
            // The present value to copy, and how many more rows it can fill.
            int from = 0;
            int left = 0;
            for (int i = 0; i < positions.Length; i++)
            {
                int row = positions[backward ? positions.Length - 1 - i : i];
                if (!CategorySet.IsMissing(values[row]))
                {
                    from = row;
                    left = limit;
                }
                else if (left > 0)
                {
                    result[row] = values[from];
                    left--;
                }
            }
        }

        return FrameSeries<T>.WithCopiedMetadata(source, result,
            column.Name + (backward ? "_filled_backward" : "_filled_forward"), nameof(column));
    }
}
