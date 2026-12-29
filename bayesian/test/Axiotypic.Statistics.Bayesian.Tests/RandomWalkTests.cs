// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Distributions;
using MetropolisTrial;

namespace Axiotypic.Statistics.Bayesian;

public sealed class RandomWalkTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void TheLogTestHandlesTiesAndDensitiesThatWouldUnderflow()
    {
        Assert.True(Walk.Accept(-2000, -2000, 0.99));
        Assert.True(Walk.Accept(-2000, -1999, 0.99));
        Assert.True(Walk.Accept(-2000, -2001, 0.36));
        Assert.False(Walk.Accept(-2000, -2001, 0.37));
        Assert.False(Walk.Accept(0, Math.Log(0.5), 0.5));
        Assert.False(Walk.Accept(-2000, double.NegativeInfinity, 0.01));
        Assert.True(Walk.Accept(-double.MaxValue, double.MaxValue, 0.9));
        Assert.False(Walk.Accept(double.MaxValue, -double.MaxValue, 0.1));
    }

    [Fact]
    public void ARejectionRepeatsTheLastAcceptedVectorAndKeepsItsCachedDensity()
    {
        // Accept the warm-up proposal, reject twice, accept, reject. Include the initial evaluation.
        double[] logs = [-2, -1, double.NegativeInfinity, -1000, 0, -1000];
        var evaluations = new List<double[]>();
        double Evaluate(ReadOnlySpan<double> point)
        {
            evaluations.Add(point.ToArray());
            return logs[evaluations.Count - 1];
        }

        double[] start = [1.5, -1.5];
        var sample = Walk.Run(Evaluate, start, 0.5, 1, 4, 82401, 2, Token);
        Assert.Equal(logs.Length, evaluations.Count);
        Assert.Equal(start, evaluations[0]);
        Assert.Equal(1, sample.Accepted);
        Assert.Equal(1, sample.Outside);
        for (var j = 0; j < 2; j++)
        {
            var a = evaluations[1][j];
            var b = evaluations[4][j];
            Assert.NotEqual(a, b);
            Assert.Equal(new[] { a, a, b, b }, sample.Coordinates[j]);
        }
    }

    [Fact]
    public void IndependentTransitionCalculationReplaysTheSeedAndStream()
    {
        const ulong seed = 82402;
        var sample = Walk.Run(Targets.Normal, [0.0], 1.2, 0, 128, seed, 3, Token);
        var replay = Walk.Run(Targets.Normal, [0.0], 1.2, 0, 128, seed, 3, Token);
        var other = Walk.Run(Targets.Normal, [0.0], 1.2, 0, 128, seed, 2, Token);
        Assert.Equal(sample.Coordinates[0], replay.Coordinates[0]);
        Assert.NotEqual(sample.Coordinates[0], other.Coordinates[0]);

        // Use the closed-form posterior and a probability ratio instead of the sampler's log test.
        var random = new Philox(seed, 3);
        var current = 0.0;
        var accepted = 0;
        foreach (var actual in sample.Coordinates[0])
        {
            var proposed = current + 1.2 * NormalDistribution.Standard.Sample(random);
            var ratio = Math.Exp(2 * (Math.Pow(current - 0.75, 2) - Math.Pow(proposed - 0.75, 2)));
            if (random.NextDouble() < ratio)
            {
                current = proposed;
                accepted++;
            }

            Assert.Equal(current, actual);
        }

        Assert.Equal(accepted, sample.Accepted);
        Assert.InRange(accepted, 1, 127);
    }

    [Fact]
    public void InvalidInputsAndArithmeticFailuresCannotMasqueradeAsRejections()
    {
        Assert.Throws<ArgumentException>(() => Walk.Run(Targets.Normal, [], 1, 0, 1, 1, 0, Token));
        Assert.Throws<ArgumentException>(() => Walk.Run(Targets.Normal, [double.NaN], 1, 0, 1, 1, 0, Token));
        Assert.Throws<ArgumentException>(() => Walk.Run(Targets.Depletion, [1.2], 1, 0, 1, 1, 0, Token));
        foreach (var scale in new[] { 0.0, -1, double.NaN, double.PositiveInfinity })
        {
            Assert.Throws<ArgumentOutOfRangeException>(() => Walk.Run(Targets.Normal, [0.0], scale, 0, 1, 1, 0, Token));
        }

        foreach (var failure in new[] { double.NaN, double.PositiveInfinity })
        {
            var calls = 0;
            Assert.Throws<ArithmeticException>(() => Walk.Run(_ => calls++ == 0 ? 0 : failure, [0.0], 1, 0, 1, 1, 0, Token));
        }
    }

    [Fact]
    public void CancellationDuringTheLastEvaluationCannotPublishAPartialChain()
    {
        using var source = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var calls = 0;
        double Evaluate(ReadOnlySpan<double> point)
        {
            if (++calls == 3)
            {
                source.Cancel();
            }

            return Targets.Normal(point);
        }

        Assert.Throws<OperationCanceledException>(() => Walk.Run(Evaluate, [0.0], 1, 1, 1, 1, 0, source.Token));
        Assert.Throws<OperationCanceledException>(() => Walk.Run(Evaluate, [0.0], 1, 0, 1, 1, 0, source.Token));
        Assert.Equal(3, calls);
    }

    [Fact]
    public void TheTargetOwnsTheChangeOfVariablesAndRemainsFiniteInBothTails()
    {
        foreach (var z in new[] { -3.0, 0, 3 })
        {
            var p = Targets.Probability(z);
            var density = p * Math.Pow(1 - p, 4);
            Assert.Equal(Math.Log(density * p * (1 - p)), Targets.LogitBeta([z]), 1e-12);
        }

        Assert.Equal(-2000, Targets.LogitBeta([-1000.0]));
        Assert.Equal(-5000, Targets.LogitBeta([1000.0]));
    }
}
