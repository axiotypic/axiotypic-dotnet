// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

public sealed class JoinReferenceTests
{
    [Fact]
    public void MatchingCountsMorePairsThanAJoinCanStore()
    {
        var id = Col.Named<int>("id");
        ReadOnlyDataFrame repeated = [ReadOnlySeries.Create(new int[46_341], "id")];
        var keys = new BoundJoinKeys(repeated, repeated, [(id, id)], JoinRelationship.ManyToMany);
        var matches = keys.Match();

        Assert.Equal(2_147_488_281L, matches.PairCount);
        Assert.Equal(0, matches.UnmatchedCount);
    }

    [Fact]
    public void MatchingIgnoresOverlappingColumnsAndValuesThatCannotStoreAGap()
    {
        var id = Col.Named<int>("id");
        ReadOnlyDataFrame left = [ReadOnlySeries.Create([1, 2], "id"), ReadOnlySeries.Create([3, 4], "amount")];
        ReadOnlyDataFrame right = [ReadOnlySeries.Create([2, 2], "id"), ReadOnlySeries.Create([5, 6], "amount")];

        var keys = new BoundJoinKeys(left, right, [(id, id)], JoinRelationship.ManyToMany);
        var matches = keys.Match();

        Assert.Equal(2, matches.PairCount);
        Assert.Equal(1, matches.UnmatchedCount);
        Assert.Equal([-1, 0], matches.Heads);
    }

    [Theory]
    [InlineData(JoinKind.Inner, 1)]
    [InlineData(JoinKind.Left, 0)]
    [InlineData(JoinKind.Full, 0)]
    public void TheLimitStopsTheJoinBeforeALaterDuplicate(JoinKind kind, int firstExcessRow)
    {
        var id = Col.Named<int>("id");
        ReadOnlyDataFrame left = [ReadOnlySeries.Create([1, 2, 2], "id")];
        ReadOnlyDataFrame right = [ReadOnlySeries.Create([2], "id")];

        var error = Assert.Throws<InvalidOperationException>(() =>
            left.Join(right, id, id, kind, JoinRelationship.OneToOne, maxRows: 0));
        Assert.Contains($"left row {firstExcessRow}", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(JoinKind.Inner)]
    [InlineData(JoinKind.Left)]
    [InlineData(JoinKind.Full)]
    [InlineData(JoinKind.Right)]
    public void JoinsAgreeWithComparingEveryPairOfRows(JoinKind kind)
    {
        var key = Col.Named<double>("key");
        var inputs = Sequences().Select(keys => (Keys: keys, Repeated: HasDuplicate(keys))).ToArray();
        var relationships = Enum.GetValues<JoinRelationship>();
        int accepted = 0;
        int rejected = 0;
        foreach (var a in inputs)
        {
            ReadOnlyDataFrame left =
            [
                ReadOnlySeries.Create(a.Keys, "key"),
                ReadOnlySeries.Create(Enumerable.Range(0, a.Keys.Length).Select(i => (double)i).ToArray(), "leftRow"),
            ];
            foreach (var b in inputs)
            {
                // The row number distinguishes copies of the same key. A gap must produce NaN.
                ReadOnlyDataFrame right =
                [
                    ReadOnlySeries.Create(b.Keys, "key"),
                    ReadOnlySeries.Create(Enumerable.Range(0, b.Keys.Length).Select(i => (double)i).ToArray(), "row"),
                ];
                var expected = CompareRows(a.Keys, b.Keys, kind);
                foreach (var relationship in relationships)
                {
                    if (DuplicateSide(a.Repeated, b.Repeated, relationship, kind) is { } side)
                    {
                        Assert.Throws<ArgumentException>(side,
                            () => left.JoinWithPositions(right, key, key, kind, relationship, maxRows: 9));
                        rejected++;
                        continue;
                    }

                    var joined = left.JoinWithPositions(right, key, key, kind, relationship, maxRows: expected.Count);
                    Assert.Equal(expected.Select(p => p.Left), joined.LeftRows);
                    Assert.Equal(expected.Select(p => p.Right), joined.RightRows);
                    Assert.Equal(expected.Select(p => p.Left < 0 ? b.Keys[p.Right] : a.Keys[p.Left]), joined.Frame.Column(key).ToArray());
                    Assert.Equal(expected.Select(p => p.Left < 0 ? double.NaN : p.Left), joined.Frame.Column<double>("leftRow").ToArray());
                    Assert.Equal(expected.Select(p => p.Right < 0 ? double.NaN : p.Right), joined.Frame.Column<double>("row").ToArray());
                    accepted++;
                }
            }
        }

        // Of the 40 sequences, 24 have no repeated present key. Each side allows either 24 or 40.
        Assert.Equal(4_096, accepted);
        Assert.Equal(2_304, rejected);
    }

    [Fact]
    public void ReconciliationAgreesWithComparingEveryPairOfRows()
    {
        var key = Col.Named<double>("key");
        var inputs = Sequences().Select(keys => (Keys: keys, Repeated: HasDuplicate(keys),
            Frame: ReadOnlyDataFrame.Create(ReadOnlySeries.Create(keys, "key")))).ToArray();
        var relationships = Enum.GetValues<JoinRelationship>();
        int accepted = 0;
        int rejected = 0;
        foreach (var a in inputs)
        {
            foreach (var b in inputs)
            {
                var pairs = CompareRows(a.Keys, b.Keys, JoinKind.Inner);
                foreach (var relationship in relationships)
                {
                    if (DuplicateSide(a.Repeated, b.Repeated, relationship) is { } side)
                    {
                        Assert.Throws<ArgumentException>(side, () => a.Frame.ReconcileKeys(b.Frame, key, key, relationship));
                        rejected++;
                        continue;
                    }

                    var check = a.Frame.ReconcileKeys(b.Frame, key, key, relationship);
                    Assert.Equal(pairs.Count, check.PairCount);
                    CheckRows(a.Keys.Length, pairs.Select(p => p.Left), check.MatchedLeft, check.LeftOnly);
                    CheckRows(b.Keys.Length, pairs.Select(p => p.Right), check.MatchedRight, check.RightOnly);
                    accepted++;
                }
            }
        }

        Assert.Equal(4_096, accepted);
        Assert.Equal(2_304, rejected);
    }

    private static void CheckRows(int length, IEnumerable<int> positions, RowSelection matched, RowSelection unmatched)
    {
        var rows = Enumerable.Range(0, length);
        var present = positions.ToHashSet();
        Assert.Equal(length, matched.InputLength);
        Assert.Equal(length, unmatched.InputLength);
        Assert.Equal(rows.Where(present.Contains), matched.Indices);
        Assert.Equal(rows.Where(i => !present.Contains(i)), unmatched.Indices);
    }

    private static string? DuplicateSide(bool left, bool right, JoinRelationship relationship, JoinKind kind = JoinKind.Inner)
    {
        // If both sides violate OneToOne, the join checks the lookup side first.
        if (kind == JoinKind.Right && left && relationship == JoinRelationship.OneToOne)
        {
            return "left";
        }

        if (right && relationship is JoinRelationship.OneToOne or JoinRelationship.ManyToOne)
        {
            return "right";
        }

        return left && relationship is JoinRelationship.OneToOne or JoinRelationship.OneToMany ? "left" : null;
    }

    // For these inputs, == gives the required missing-key rule. NaN never equals another NaN.
    private static List<(int Left, int Right)> CompareRows(double[] left, double[] right, JoinKind kind)
    {
        var pairs = new List<(int, int)>();
        if (kind == JoinKind.Right)
        {
            for (int j = 0; j < right.Length; j++)
            {
                int before = pairs.Count;
                for (int i = 0; i < left.Length; i++)
                {
                    if (left[i] == right[j])
                    {
                        pairs.Add((i, j));
                    }
                }

                if (pairs.Count == before)
                {
                    pairs.Add((-1, j));
                }
            }

            return pairs;
        }

        for (int i = 0; i < left.Length; i++)
        {
            int before = pairs.Count;
            for (int j = 0; j < right.Length; j++)
            {
                if (left[i] == right[j])
                {
                    pairs.Add((i, j));
                }
            }

            if (pairs.Count == before && kind is JoinKind.Left or JoinKind.Full)
            {
                pairs.Add((i, -1));
            }
        }

        if (kind == JoinKind.Full)
        {
            for (int j = 0; j < right.Length; j++)
            {
                if (!left.Any(key => key == right[j]))
                {
                    pairs.Add((-1, j));
                }
            }
        }

        return pairs;
    }

    private static bool HasDuplicate(double[] keys)
    {
        for (int i = 0; i < keys.Length; i++)
        {
            for (int j = 0; j < i; j++)
            {
                if (keys[i] == keys[j])
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static IEnumerable<double[]> Sequences()
    {
        double[] values = [1, 2, double.NaN];
        yield return [];
        foreach (double a in values)
        {
            yield return [a];
            foreach (double b in values)
            {
                yield return [a, b];
                foreach (double c in values)
                {
                    yield return [a, b, c];
                }
            }
        }
    }
}
