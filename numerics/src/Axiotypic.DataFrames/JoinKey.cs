// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

// Each pair retains its own element type and comparison rules.
internal abstract class JoinKey
{
    internal abstract JoinMatches Match(JoinRelationship relationship, JoinRowLimit? limit);

    internal abstract void CheckMetadata(int pair);

    internal abstract ReadOnlySeries Copy(ReadOnlySpan<int> leftRows, ReadOnlySpan<int> rightRows);

    internal abstract void Encode(NaInt<int>[] left, NaInt<int>[] right, bool first);
}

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

    internal override JoinMatches Match(JoinRelationship relationship, JoinRowLimit? limit) =>
        JoinMatches.Find(FrameSeries<T>.Values(_left, "left"), FrameSeries<T>.Values(_right, "right"),
            relationship, limit, _leftCategories, _rightCategories, _left.Name, _right.Name);

    internal override void CheckMetadata(int pair) =>
        FrameSeries<T>.CheckMetadata(_left, _right, "right", pair);

    internal override ReadOnlySeries Copy(ReadOnlySpan<int> leftRows, ReadOnlySpan<int> rightRows)
    {
        var left = FrameSeries<T>.Values(_left, "left");
        var right = FrameSeries<T>.Values(_right, "right");
        var values = new T[leftRows.Length];
        for (int i = 0; i < values.Length; i++)
        {
            values[i] = leftRows[i] < 0 ? right[rightRows[i]] : left[leftRows[i]];
        }

        return FrameSeries<T>.WithCopiedMetadata(_left, values, _left.Name, "left");
    }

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
