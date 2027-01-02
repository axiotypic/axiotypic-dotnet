// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

public static partial class FrameColumnExtensions
{
    /// <summary>Counts distinct present values per group as <c>NaInt&lt;int&gt;</c>, with the same equality
    /// as <c>Profile</c>. Returns NA for an all-missing group or a propagated missing value.</summary>
    public static GroupSummary CountDistinct<T>(this ColumnRef<T> column, MissingValueHandling missing = MissingValueHandling.Propagate)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(column);
        ValidateMissing(missing);
        return new(column.Name + "_distinct", (groups, name) =>
        {
            var series = groups.Source.Typed(column);
            var (codes, codeCount, missingCode) = FrameKeys.GroupCodes(series);
            // Mark each code with the last group that counted it. Group numbers start at one here
            // so that zero means unseen and we never have to clear the table between groups.
            var seen = new int[codeCount];
            var result = new NaInt<int>[groups.Count];
            for (int i = 0; i < result.Length; i++)
            {
                int count = 0;
                foreach (int row in groups.Positions(i))
                {
                    int code = codes[row];
                    if (code == missingCode)
                    {
                        if (missing == MissingValueHandling.Propagate)
                        {
                            count = 0;
                            break;
                        }
                    }
                    else if (seen[code] != i + 1)
                    {
                        seen[code] = i + 1;
                        count++;
                    }
                }

                result[i] = count == 0 ? NaInt<int>.Na : count;
            }

            return new ReadOnlySeries<NaInt<int>>(result, name);
        });
    }

    /// <summary>Returns the first minimum in each group, preserving the element type, categories and labels.</summary>
    /// <remarks>Uses the column's sort order. Unordered categories are rejected. A group with no present values
    /// or a propagated missing value has a missing minimum.</remarks>
    public static GroupSummary Min<T>(this ColumnRef<T> column, MissingValueHandling missing = MissingValueHandling.Propagate)
        where T : IEquatable<T> => Extreme(column, missing, maximum: false);

    /// <summary>Returns the first maximum in each group, preserving the element type, categories and labels.</summary>
    /// <remarks>Uses the column's sort order. Unordered categories are rejected. A group with no present values
    /// or a propagated missing value has a missing maximum.</remarks>
    public static GroupSummary Max<T>(this ColumnRef<T> column, MissingValueHandling missing = MissingValueHandling.Propagate)
        where T : IEquatable<T> => Extreme(column, missing, maximum: true);

    private static GroupSummary Extreme<T>(ColumnRef<T> column, MissingValueHandling missing, bool maximum)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(column);
        ValidateMissing(missing);
        return new(column.Name + (maximum ? "_max" : "_min"), (groups, name) =>
        {
            var series = groups.Source.Typed(column);
            var categories = FrameSeries<T>.Categories(series, "frame");
            if (categories is { IsEmpty: false, IsOrdered: false })
            {
                throw new InvalidOperationException(
                    $"Column '{MessageText.Describe(column.Name)}' needs ordered categories for a minimum or maximum.");
            }

            // For ordered categories the codes are the declared positions. Compare ordinary values directly
            // so that finding a single extremum never needs a sort.
            var ranks = categories is { IsEmpty: false } ? FrameKeys.Ranks(series) : null;
            var order = FrameKeys.Order(FrameKeys.Rules(categories, "frame"));
            var values = FrameSeries<T>.Values(series, "frame");
            var result = new T[groups.Count];
            for (int i = 0; i < result.Length; i++)
            {
                int best = -1;
                foreach (int row in groups.Positions(i))
                {
                    if (CategorySet.IsMissing(values[row]))
                    {
                        if (missing == MissingValueHandling.Propagate)
                        {
                            best = row;
                            break;
                        }

                        continue;
                    }

                    if (best < 0)
                    {
                        best = row;
                        continue;
                    }

                    int comparison = ranks is null
                        ? order.Compare(values[row], values[best])
                        : ranks[row].CompareTo(ranks[best]);
                    if (maximum ? comparison > 0 : comparison < 0)
                    {
                        best = row;
                    }
                }

                result[i] = best < 0 ? Series.Missing<T>() : values[best];
            }

            return FrameSeries<T>.WithCopiedMetadata(series, result, name, "frame");
        });
    }
}
