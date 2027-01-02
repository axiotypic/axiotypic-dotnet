// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

public sealed partial class FrameGroups
{
    /// <summary>Counts the present values in each row and the ones just before it in the same group.</summary>
    /// <param name="column">The values to count, of any type. Categorical columns are allowed.</param>
    /// <param name="window">How many rows each count covers, including its own. At least one. At the start of a group,
    /// a count covers the rows available.</param>
    /// <returns>A new series in input order with the suffix <c>_rolling_present</c>. A window with no present values
    /// has a count of zero.</returns>
    /// <remarks>
    /// Sort by date before grouping to count visits in time order. The window counts rows and does not look at dates. A
    /// missing value takes up a row, so a window of three can hold fewer than three present values. Null, NA and
    /// floating-point NaN are missing, as in <see cref="FrameColumnExtensions.CountPresent{T}"/>.
    /// <para>
    /// Missing keys match within a key column. Rows share a window only when all grouping columns match. The result has
    /// its own storage and no categories or value labels. The time does not grow with the window.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentException">The column does not match.</exception>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="window"/> is less than one.</exception>
    public ReadOnlySeries<int> RollingCountPresent<T>(ColumnRef<T> column, int window) where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(column);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(window);
        var values = Source.Values(column, nameof(column));
        var result = new int[values.Length];
        // Keep a flag for each member, so that a row that leaves the window is not read from the column again.
        var recorded = new bool[MaxSize];
        for (int group = 0; group < Count; group++)
        {
            var positions = Positions(group);
            int present = 0;
            for (int i = 0; i < positions.Length; i++)
            {
                int row = positions[i];
                bool here = !CategorySet.IsMissing(values[row]);
                recorded[i] = here;
                present += here ? 1 : 0;
                if (i >= window)
                {
                    present -= recorded[i - window] ? 1 : 0;
                }

                result[row] = present;
            }
        }

        return new(result, column.Name + "_rolling_present");
    }
}
