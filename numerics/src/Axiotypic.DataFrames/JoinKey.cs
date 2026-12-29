// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

// Bind every pair before reading any cells. Each pair retains its own element type and comparison rules.
internal abstract class JoinKey
{
    internal abstract JoinMatches Count(JoinKind kind, JoinRelationship relationship, int maxRows);

    internal abstract void Encode(NaInt<int>[] left, NaInt<int>[] right, bool first);

    internal static JoinMatches Count(JoinKey[] parts, int leftCount, int rightCount,
        JoinKind kind, JoinRelationship relationship, int maxRows)
    {
        if (parts.Length == 1)
        {
            return parts[0].Count(kind, relationship, maxRows);
        }

        var left = new NaInt<int>[leftCount];
        var right = new NaInt<int>[rightCount];
        for (int i = 0; i < parts.Length; i++)
        {
            parts[i].Encode(left, right, first: i == 0);
        }

        return DataFrameExtensions.CountMatches<NaInt<int>>(left, right, kind, relationship, maxRows);
    }
}

internal readonly record struct JoinMatches(int[] Heads, int[]? Next, int Total, bool Gaps);

internal sealed class JoinKey<T> : JoinKey where T : IEquatable<T>
{
    private readonly IReadOnlySeries<T> _left;
    private readonly IReadOnlySeries<T> _right;
    private readonly IReadOnlyCategorySet<T>? _leftCategories;
    private readonly IReadOnlyCategorySet<T>? _rightCategories;

    internal JoinKey(IReadOnlySeries<T> left, IReadOnlySeries<T> right)
    {
        _left = left;
        _right = right;
        _leftCategories = FrameSeries<T>.Categories(left, nameof(left));
        _rightCategories = FrameSeries<T>.Categories(right, nameof(right));
        FrameSeries<T>.CheckMembership(_leftCategories, _rightCategories, right.Name!, nameof(left), nameof(right));
    }

    internal override JoinMatches Count(JoinKind kind, JoinRelationship relationship, int maxRows) =>
        DataFrameExtensions.CountMatches(FrameSeries<T>.Values(_left, "left"), FrameSeries<T>.Values(_right, "right"), kind, relationship,
            maxRows, _leftCategories, _rightCategories, _left.Name, _right.Name);

    internal override void Encode(NaInt<int>[] left, NaInt<int>[] right, bool first)
    {
        // Share the value codes and the combined codes across the two frames. At each step a code
        // identifies all parts so far. Once a part is missing, the whole key stays missing.
        var values = FrameKeys.Positions(FrameKeys.Rules(_leftCategories, nameof(left)));
        var pairs = first ? null : new Dictionary<ulong, int>(SeededEqualityComparer<ulong>.Instance);
        Add(_left, _leftCategories, left, nameof(left));
        Add(_right, _rightCategories, right, nameof(right));

        void Add(IReadOnlySeries<T> series, IReadOnlyCategorySet<T>? categories, NaInt<int>[] codes, string parameterName)
        {
            var input = FrameSeries<T>.Values(series, parameterName);
            for (int row = 0; row < input.Length; row++)
            {
                var value = input[row];
                if (CategorySet.IsMissing(value))
                {
                    codes[row] = NaInt<int>.Na;
                    continue;
                }

                DataFrameExtensions.CheckCategory(categories, value, row, parameterName);
                if (codes[row].IsNa)
                {
                    continue;
                }

                if (!values.TryGetValue(value, out int code))
                {
                    code = values.Count;
                    values.Add(value, code);
                }

                if (pairs is not null)
                {
                    var pair = ((ulong)(uint)(int)codes[row] << 32) | (uint)code;
                    if (!pairs.TryGetValue(pair, out code))
                    {
                        code = pairs.Count;
                        pairs.Add(pair, code);
                    }
                }

                codes[row] = code;
            }
        }
    }
}
