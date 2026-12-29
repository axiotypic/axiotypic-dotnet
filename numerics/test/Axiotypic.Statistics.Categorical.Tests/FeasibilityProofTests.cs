// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Statistics.Categorical.Tests;

public sealed class FeasibilityProofTests
{
    // The three pair margins of a 2 by 2 by 2 table, four totals each. Cells 0 and 7 are zero and the others are one.
    private static readonly long[][] Pairs = FeasibilityReference.Columns([2, 2, 2], [0, 1], [0, 2], [1, 2]);
    private static readonly FeasibilityProblem Corners =
        FeasibilityReference.Problem(Pairs, FeasibilityReference.Totals(Pairs, [0, 1, 1, 1, 1, 1, 1, 0]));

    [Fact]
    public void C32AHandProofShowsThatOppositeCornersAreZero()
    {
        // AB(0,0) − BC(0,1) + AC(1,1) counts cells 0 and 7 once and every other cell zero times. Its total is 1 − 2 + 1.
        BigInteger[] weights = [1, 0, 0, 0, 0, 0, 0, 1, 0, -1, 0, 0];
        Assert.Equal([1, 0, 0, 0, 0, 0, 0, 1], FeasibilityProof.CellSums(Corners, weights));
        Assert.Equal(0, FeasibilityProof.Sign(Corners, weights));
        Assert.True(FeasibilityProof.IsWitness(Corners, [0, 1, 1, 1, 1, 1, 1, 0], 1));
        Assert.True(FeasibilityProof.IsWitness(Corners, [0, 3, 3, 3, 3, 3, 3, 0], 3));
    }

    [Fact]
    public void AWitnessMustBeNonnegativeAndMatchEveryTotal()
    {
        BigInteger[] witness = [0, 1, 1, 1, 1, 1, 1, 0];
        for (var cell = 0; cell < 8; cell++)
        {
            witness[cell]++;
            Assert.False(FeasibilityProof.IsWitness(Corners, witness, 1));
            witness[cell]--;
        }

        // Each total agrees, but two cells are negative.
        Assert.False(FeasibilityProof.IsWitness(Corners, [-1, 2, 2, 0, 2, 0, 0, 1], 1));
        Assert.False(FeasibilityProof.IsWitness(Corners, witness, 2));
        Assert.False(FeasibilityProof.IsWitness(Corners, new BigInteger[8], 0));
        Assert.False(FeasibilityProof.IsWitness(Corners, [0, -1, -1, -1, -1, -1, -1, 0], -1));
        Assert.False(FeasibilityProof.IsWitness(Corners, witness.AsSpan(1), 1));
    }

    [Fact]
    public void WeightsProveNothingIfACellHasANegativeSum()
    {
        Assert.Null(FeasibilityProof.Sign(Corners, [1, 0, 0, 0, 0, 0, 0, 1, 0, -2, 0, 0]));
        Assert.Null(FeasibilityProof.Sign(Corners, [0, 0, 0, 0, 0, 0, 0, 0, 0, -1, 0, 0]));
        Assert.Null(FeasibilityProof.Sign(Corners, new BigInteger[11]));
        Assert.Equal(1, FeasibilityProof.Sign(Corners, [1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0]));
    }

    [Fact]
    public void AHandProofShowsThatPairTotalsContradictEachOther()
    {
        // A and B differ in 2 of 8 observations, and so do A and C. Then B and C can differ in at most 4, but the totals
        // say 6. Every single-factor total is 4, so no smaller margin reveals the contradiction.
        var problem = FeasibilityReference.Problem(Pairs, [3, 1, 1, 3, 3, 1, 1, 3, 1, 3, 3, 1]);
        BigInteger[] weights = [0, 1, 1, 0, 0, 1, 1, 0, 0, -1, -1, 0];
        Assert.Equal([0, 0, 0, 2, 2, 0, 0, 0], FeasibilityProof.CellSums(problem, weights));
        Assert.Equal(-1, FeasibilityProof.Sign(problem, weights));
    }
}
