// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Statistics.Categorical.Tests;

#pragma warning disable CA5394 // Test data needs a repeatable sequence, not a secure one.

public sealed class LogSumsTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void SmallCountsAgreeWithTheirPowers()
    {
        var random = new Random(1763);
        var ties = 0;
        for (var run = 0; run < 5000; run++)
        {
            var left = Enumerable.Range(0, 5).Select(_ => (long)random.Next(9)).ToArray();
            var right = Enumerable.Range(0, 5).Select(_ => (long)random.Next(9)).ToArray();
            var expected = Product(left).CompareTo(Product(right));
            Assert.Equal(expected, LogSums.Compare(left, right, Token));
            ties += expected == 0 && !left.Order().SequenceEqual(right.Order()) ? 1 : 0;
        }

        // Some of the ties are not only the same counts in another order.
        Assert.True(ties > 0);

        static BigInteger Product(long[] counts) =>
            counts.Aggregate(BigInteger.One, (product, n) => product * BigInteger.Pow(n, (int)n));
    }

    [Fact]
    public void HugeCountsCanTie()
    {
        // 4 ln 4 is four times 2 ln 2. Multiplying every count by k adds the same amount to both sides, as their totals are equal.
        foreach (var k in new[] { 1L, 3, 1_000_003, 100_000_000_000_000_000, (1L << 61) - 1 })
        {
            Assert.Equal(0, LogSums.Compare([4 * k, k, k, 0, k, k], [2 * k, 2 * k, 2 * k, 2 * k, 0, 0], Token));
            if (k > 1)
            {
                Assert.Equal(1, LogSums.Compare([4 * k, k, k, 0, k + 1, k - 1], [2 * k, 2 * k, 2 * k, 2 * k, 0, 0], Token));
                Assert.Equal(-1, LogSums.Compare([4 * k, k, k, 0, k, k], [(2 * k) + 1, (2 * k) - 1, 2 * k, 2 * k, 0, 0], Token));
            }
        }
    }

    [Fact]
    public void TheSmallestDifferencesHaveASign()
    {
        // Split 0, 1, …, 2ᵏ - 1 by whether the number of ones in binary is even or odd. Both halves have the same sums of every
        // power below k. If N is added to each, the sums of n ln n differ by about 2^(k(k-1)/2) (k - 2)!/Nᵏ⁻¹, from the
        // derivative of order k at N. The even half has the larger sum from k = 2 on. For k = 6 this is near 2⁻²⁸⁰.
        const long N = 1L << 60;
        for (var k = 1; k <= 6; k++)
        {
            var even = Enumerable.Range(0, 1 << k).Where(i => BitOperations.PopCount((uint)i) % 2 == 0).Select(i => N + i).ToArray();
            var odd = Enumerable.Range(0, 1 << k).Where(i => BitOperations.PopCount((uint)i) % 2 == 1).Select(i => N + i).ToArray();
            var sign = k == 1 ? -1 : 1;
            Assert.Equal(sign, LogSums.Compare(even, odd, Token));
            Assert.Equal(-sign, LogSums.Compare(odd, even, Token));
        }
    }
}
