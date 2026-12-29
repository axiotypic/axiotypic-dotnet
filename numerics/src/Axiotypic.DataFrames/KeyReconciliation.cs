// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>The rows with and without a match in each input, and the number of matching pairs.</summary>
/// <remarks>Each input row appears once, in its original order on that side. The selections own their
/// positions. Do not pair the matched selections by position. They can differ in order and length.</remarks>
public sealed class KeyReconciliation
{
    internal KeyReconciliation(JoinMatches matches, int rightCount)
    {
        var left = new bool[matches.Heads.Length];
        var right = new bool[rightCount];
        for (int i = 0; i < left.Length; i++)
        {
            int head = matches.Heads[i];
            if (head < 0)
            {
                continue;
            }

            left[i] = true;
            // Repeated left keys share a chain. Visit its right rows only on the first match.
            if (!right[head])
            {
                for (int row = head; row >= 0; row = matches.Next is null ? -1 : matches.Next[row])
                {
                    right[row] = true;
                }
            }
        }

        (MatchedLeft, LeftOnly) = RowSelection.Partition(left);
        (MatchedRight, RightOnly) = RowSelection.Partition(right);
        PairCount = matches.PairCount;
    }

    /// <summary>Gets left rows with no matching right row.</summary>
    public RowSelection LeftOnly { get; }

    /// <summary>Gets left rows with at least one matching right row.</summary>
    public RowSelection MatchedLeft { get; }

    /// <summary>Gets right rows with no matching left row.</summary>
    public RowSelection RightOnly { get; }

    /// <summary>Gets right rows with at least one matching left row.</summary>
    public RowSelection MatchedRight { get; }

    /// <summary>Gets the number of rows an inner join would produce, counting all combinations of repeated keys.</summary>
    public long PairCount { get; }
}
