// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Causal;

/// <summary>Checks the distribution itself, including joint values of several dependent mediators.</summary>
public sealed class FrontDoorDistributionTests
{
    [Theory]
    [InlineData(17)]
    [InlineData(182)]
    [InlineData(703)]
    public void AveragingTheObservedProbabilitiesGivesTheInterventionDistribution(int seed)
    {
        // U confounds T and Y. V makes A and B dependent even given T.
        var builder = new DagBuilder();
        var t = builder.AddObservedVariable("T");
        var a = builder.AddObservedVariable("A");
        var b = builder.AddObservedVariable("B");
        var y = builder.AddObservedVariable("Y");
        var u = builder.AddLatentVariable("U");
        var v = builder.AddLatentVariable("V");
        builder.AddArrow(u, t);
        builder.AddArrow(u, y);
        builder.AddArrow(t, a);
        builder.AddArrow(t, b);
        builder.AddArrow(v, a);
        builder.AddArrow(v, b);
        builder.AddArrow(a, y);
        builder.AddArrow(b, y);
        var dag = builder.Build();
        var formula = dag.TotalEffect(t, y).FindFrontDoorSet().Formula!;
        Assert.Equal([a, b], formula.Variables);

        // Each conditional probability has denominator 16 and a positive numerator for each binary value.
        var random = new Random(seed);
        int[] Table(int size) =>
#pragma warning disable CA5394 // Seeded conditional probability tables for a reproducible test.
            [.. Enumerable.Range(0, size).Select(_ => random.Next(1, 16))];
#pragma warning restore CA5394
        var pu = Table(1);
        var pv = Table(1);
        var pt = Table(2);
        var pa = Table(4);
        var pb = Table(4);
        var py = Table(8);
        static int[][] JointTable() => [.. Enumerable.Range(0, 4).Select(_ => new int[2])];
        int[][][] observed = [JointTable(), JointTable()];
        int[][] intervention = [new int[2], new int[2]];
        for (var row = 0; row < 64; row++)
        {
            var cause = row & 1;
            var shared = (row >> 1) & 1;
            var treatment = (row >> 2) & 1;
            var joint = (row >> 3) & 3;
            var outcome = row >> 5;
            var parents = treatment + 2 * shared;
            var weight = Mass(pu[0], cause) * Mass(pv[0], shared)
                * Mass(pa[parents], joint & 1) * Mass(pb[parents], joint >> 1)
                * Mass(py[joint + 4 * cause], outcome);

            // Setting T removes the factor P(T | U). Observing T retains it.
            intervention[treatment][outcome] += weight;
            observed[treatment][joint][outcome] += weight * Mass(pt[cause], treatment);
        }

        var levels = new[] { 0, 1 };
        var values = Enumerable.Range(0, 4);
        int Joint(int level, int m) => observed[level][m].Sum();
        int Treatment(int level) => values.Sum(m => Joint(level, m));
        var total = levels.Sum(Treatment);
        Assert.Equal(1 << 24, total);
        foreach (var level in levels)
        {
            foreach (var outcome in levels)
            {
                var result = new Fraction(0, 1);
                foreach (var m in values)
                {
                    var inner = new Fraction(0, 1);
                    foreach (var other in levels)
                    {
                        inner += new Fraction(observed[other][m][outcome], Joint(other, m))
                            * new Fraction(Treatment(other), total);
                    }

                    result += new Fraction(Joint(level, m), Treatment(level)) * inner;
                }

                Assert.Equal(intervention[level][outcome] * result.Denominator, (1 << 20) * result.Numerator);
            }
        }

        static int Mass(int probability, int value) => value == 1 ? probability : 16 - probability;
    }

    private readonly record struct Fraction(BigInteger Numerator, BigInteger Denominator)
    {
        public static Fraction operator +(Fraction a, Fraction b) =>
            new(a.Numerator * b.Denominator + b.Numerator * a.Denominator, a.Denominator * b.Denominator);

        public static Fraction operator *(Fraction a, Fraction b) =>
            new(a.Numerator * b.Numerator, a.Denominator * b.Denominator);
    }
}
