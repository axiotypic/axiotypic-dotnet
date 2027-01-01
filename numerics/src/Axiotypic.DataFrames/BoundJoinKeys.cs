// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

// Bind every pair before reading any cells. Only a join that copies columns needs to check
// for overlapping output names and a missing value representation for gaps.
internal readonly struct BoundJoinKeys
{
    private readonly JoinKey[] _parts;
    private readonly JoinRelationship _relationship;

    internal BoundJoinKeys(IReadOnlyDataFrame left, IReadOnlyDataFrame right,
        (ColumnRef Left, ColumnRef Right)[] keys, JoinRelationship relationship)
    {
        if (!Enum.IsDefined(relationship))
        {
            throw new ArgumentOutOfRangeException(nameof(relationship));
        }

        Left = DataFrameExtensions.NamedColumns(left, nameof(left));
        Right = DataFrameExtensions.NamedColumns(right, nameof(right));
        LeftKeys = new JoinKey?[Left.Count];
        RightKeys = new bool[Right.Count];
        _relationship = relationship;
        _parts = new JoinKey[keys.Length];
        for (int i = 0; i < keys.Length; i++)
        {
            var (leftKey, rightKey) = keys[i];
            ArgumentNullException.ThrowIfNull(leftKey, nameof(keys));
            ArgumentNullException.ThrowIfNull(rightKey, nameof(keys));
            if (leftKey.ItemType != rightKey.ItemType)
            {
                throw new ArgumentException($"Key pair {i} must have the same element type on both sides.", nameof(keys));
            }

            int x = Left.Require(leftKey, nameof(left));
            int y = Right.Require(rightKey, nameof(right));
            if (LeftKeys[x] is not null || RightKeys[y])
            {
                throw new ArgumentException($"Key pair {i} repeats a column on the same side.", nameof(keys));
            }

            RightKeys[y] = true;
            _parts[i] = Series.OperationsFor(Left[x].Series).BindJoinKey(Left[x].Series, Right[y].Series, i);
            LeftKeys[x] = _parts[i];
        }
    }

    internal FrameColumnIndex Left { get; }
    internal FrameColumnIndex Right { get; }
    internal JoinKey?[] LeftKeys { get; }
    internal bool[] RightKeys { get; }

    internal void CheckKeyMetadata()
    {
        for (int i = 0; i < _parts.Length; i++)
        {
            _parts[i].CheckMetadata(i);
        }
    }

    internal JoinMatches Match(JoinRowLimit? limit = null)
    {
        if (_parts.Length == 1)
        {
            return _parts[0].Match(_relationship, limit);
        }

        var (left, right) = Encode();
        return JoinMatches.Find<NaInt<int>>(left, right, _relationship, limit);
    }

    /// <summary>Numbers the complete keys of both sides together. With no key pairs, every row has the same number.</summary>
    internal (NaInt<int>[] Left, NaInt<int>[] Right) Encode()
    {
        var left = new NaInt<int>[Left.RowCount];
        var right = new NaInt<int>[Right.RowCount];
        for (int i = 0; i < _parts.Length; i++)
        {
            _parts[i].Encode(left, right, first: i == 0);
        }

        return (left, right);
    }
}
