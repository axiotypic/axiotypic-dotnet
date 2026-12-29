// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Causal.Samples;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Causal;

/// <summary>
/// Compares the Gaussian network sample with answers worked out by hand. Every error has mean zero and, unless a test
/// says otherwise, variance one. Call the errors of X, M and Y u, v and w.
/// </summary>
public sealed class GaussianNetworkTests
{
    private const double Tolerance = 1e-12;

    /// <summary>A network with its moments and the regression of each variable on all that precede it.</summary>
    private sealed record Reference(
        Network Network, int Seed, string[] Order, double[] Mean, double[][] Covariance, double[] Intercepts, double[][] Slopes);

    private static readonly Dictionary<string, Reference> s_references = new()
    {
        // X = 1 + u, M = 1 + 2u + v, Y = 5 + 6u + 3v + w
        ["Chain"] = new(Network.Chain, 82501, ["X", "M", "Y"], [1, 1, 5],
            [[1, 2, 6], [2, 5, 15], [6, 15, 46]], [1, -1, 2], [[], [2], [0, 3]]),

        // M = 1 + v, X = 1 + 2v + u, Y = 5 + 3v + w
        ["Fork"] = new(Network.Fork, 82502, ["M", "X", "Y"], [1, 1, 5],
            [[1, 2, 3], [2, 5, 6], [3, 6, 10]], [1, -1, 2], [[], [2], [3, 0]]),

        // X = 1 + u, Y = 2 + w, M = 7 + 2u + 3w + v
        ["Collider"] = new(Network.Collider, 82503, ["X", "Y", "M"], [1, 2, 7],
            [[1, 0, 2], [0, 1, 3], [2, 3, 14]], [1, 2, -1], [[], [0], [2, 3]]),

        // X = 1 + u, M = 1 + 2u + v, Y = -1 + 3v + w. The two effects of u on Y sum to 2 * 3 - 6 = 0.
        ["Cancellation"] = new(Network.Cancellation, 82504, ["X", "M", "Y"], [1, 1, -1],
            [[1, 2, 0], [2, 5, 3], [0, 3, 10]], [1, -1, 2], [[], [2], [-6, 3]]),
    };

    public static TheoryData<string> Names => [.. s_references.Keys];

    [Theory]
    [MemberData(nameof(Names))]
    public void EachNetworkHasTheHandWorkedMeansAndCovariances(string name)
    {
        var expected = s_references[name];
        var joint = expected.Network.Joint();

        Assert.Equal(expected.Order, joint.Names);
        AssertClose(expected.Mean, joint.Mean);
        AssertClose(expected.Covariance, joint.Covariance);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void OrderedRegressionsRecoverEveryCoefficientAndTheRequiredZeros(string name)
    {
        // Start from the hand-worked moments, so an error in the joint calculation cannot cancel here.
        var expected = s_references[name];
        var joint = new Joint(expected.Order, expected.Mean, new NumericMatrix<double>(expected.Covariance));
        var equations = joint.Regressions(expected.Order);

        Assert.Equal(expected.Order, equations.Select(equation => equation.Name));
        AssertClose(expected.Intercepts, [.. equations.Select(equation => equation.Intercept)]);
        AssertClose([1, 1, 1], [.. equations.Select(equation => equation.Variance)]);
        for (var j = 0; j < equations.Length; j++)
        {
            Assert.Equal(expected.Order[..j], equations[j].Terms.Select(term => term.Parent));
            AssertClose(expected.Slopes[j], [.. equations[j].Terms.Select(term => term.Slope)]);
        }
    }

    [Theory]
    [InlineData("Chain", 6, false, 0, true)]
    [InlineData("Fork", 6, false, 0, true)]
    [InlineData("Collider", 0, true, -3.0 / 7, false)]
    [InlineData("Cancellation", 0, false, -6.0 / 5, false)]
    public void ObservingMChangesTheDependenceBetweenXAndY(
        string name, double before, bool blocked, double after, bool blockedByM)
    {
        var network = s_references[name].Network;
        var joint = network.Joint();

        Assert.Equal(before, joint.CovarianceOf("X", "Y"), Tolerance);
        Assert.Equal(after, joint.Given("M", 4).CovarianceOf("X", "Y"), Tolerance);

        // A blocked graph forces a zero. Only the cancellation has a zero with an open path.
        Assert.Equal(blocked, network.Separates("X", "Y"));
        Assert.Equal(blockedByM, network.Separates("X", "Y", "M"));
    }

    [Fact]
    public void TwoOpenPathsCancelExactly()
    {
        var network = Network.Cancellation;
        var paths = network.Graph.SimplePaths(network["X"], network["Y"], 10).ToArray();

        Assert.Equal(2, paths.Length);
        Assert.All(paths, path => Assert.Equal(network["X"], path[0]));
        Assert.False(network.Separates("X", "Y"));
        Assert.Equal(0, network.Joint().CovarianceOf("X", "Y"), Tolerance);
        Assert.Equal(6, Network.Chain.Joint().CovarianceOf("X", "Y"), Tolerance);
    }

    [Fact]
    public void ObservingTheEndOfTheChainUpdatesBothEarlierVariables()
    {
        // Y = 28 is 23 above its mean, half its variance of 46.
        var joint = Network.Chain.Joint().Given("Y", 28);

        Assert.Equal(["X", "M"], joint.Names);
        AssertClose([1 + 6 / 2.0, 1 + 15 / 2.0], joint.Mean);
        AssertClose([[10 / 46.0, 2 / 46.0], [2 / 46.0, 5 / 46.0]], joint.Covariance);
    }

    [Fact]
    public void KnowingOneCauseChangesTheEstimateOfTheOther()
    {
        // M = 21 is 14 above its mean, equal to its variance. That raises X by 2 and Y by 3.
        var joint = Network.Collider.Joint().Given("M", 21);
        AssertClose([3, 5], joint.Mean);
        AssertClose([[5 / 7.0, -3 / 7.0], [-3 / 7.0, 5 / 14.0]], joint.Covariance);

        // With X = 1, the rest is 3Y + v = 20. The surprise is 14 and its variance 10.
        var known = joint.Given("X", 1);
        AssertClose([2 + 3 * 14 / 10.0], known.Mean);
        Assert.Equal(1 - 9 / 10.0, known.VarianceOf("Y"), Tolerance);
    }

    [Fact]
    public void ObservingXInTheForkInformsAboutYButSettingItDoesNot()
    {
        // A high X suggests a high M, which raises Y. Setting X leaves M alone.
        var observed = Network.Fork.Joint().Given("X", 3);
        Assert.Equal(7.4, observed.MeanOf("Y"), Tolerance);
        Assert.Equal(2.8, observed.VarianceOf("Y"), Tolerance);

        var changed = Network.Fork.Set("X", 3);
        var joint = changed.Joint();
        Assert.Empty(changed.Graph.Parents(changed["X"]));
        Assert.Equal(3, joint.MeanOf("X"), Tolerance);
        Assert.Equal(0, joint.VarianceOf("X"), Tolerance);
        Assert.Equal(5, joint.MeanOf("Y"), Tolerance);
        Assert.Equal(10, joint.VarianceOf("Y"), Tolerance);
    }

    [Fact]
    public void ObservingAndSettingTheStartOfTheChainAgree()
    {
        // X has no arrow to remove. Y = 3(2 * 3 - 1) + 2 + 3v + w.
        foreach (var joint in new[] { Network.Chain.Joint().Given("X", 3), Network.Chain.Set("X", 3).Joint() })
        {
            Assert.Equal(17, joint.MeanOf("Y"), Tolerance);
            Assert.Equal(10, joint.VarianceOf("Y"), Tolerance);
        }
    }

    [Fact]
    public void TheSameJointDistributionCanHideADifferentEffect()
    {
        // Regressing in the order X, M, Y turns the fork into a chain. Every slope still fits, and X now moves Y.
        var fork = Network.Fork.Joint();
        var equations = fork.Regressions("X", "M", "Y");
        AssertClose([1, 0.6, 2], [.. equations.Select(equation => equation.Intercept)]);
        AssertClose([5, 0.2, 1], [.. equations.Select(equation => equation.Variance)]);
        AssertClose([0.4, 0, 3], [.. equations.SelectMany(equation => equation.Terms).Select(term => term.Slope)]);

        var chain = new Network(
            new("X", 1) { Variance = 5 },
            new("M", 0.6, ("X", 0.4)) { Variance = 0.2 },
            new("Y", 2, ("M", 3)));
        var joint = chain.Joint();
        foreach (var first in fork.Names)
        {
            Assert.Equal(fork.MeanOf(first), joint.MeanOf(first), Tolerance);
            Assert.All(fork.Names, second =>
                Assert.Equal(fork.CovarianceOf(first, second), joint.CovarianceOf(first, second), Tolerance));
        }

        Assert.Equal(7.4, chain.Set("X", 3).Joint().MeanOf("Y"), Tolerance);
        Assert.Equal(5, Network.Fork.Set("X", 3).Joint().MeanOf("Y"), Tolerance);
    }

    [Fact]
    public void UnequalErrorVariancesEnterTheCovariancesAndComeBack()
    {
        // The errors of the chain now have variances 4, 9 and 16. Var(M) = 4 * 4 + 9 and Var(Y) = 9 * 25 + 16.
        var network = new Network(
            new("X", 1) { Variance = 4 },
            new("M", -1, ("X", 2)) { Variance = 9 },
            new("Y", 2, ("M", 3)) { Variance = 16 });
        var joint = network.Joint();

        AssertClose([[4, 8, 24], [8, 25, 75], [24, 75, 241]], joint.Covariance);
        AssertClose([4, 9, 16], [.. joint.Regressions("X", "M", "Y").Select(equation => equation.Variance)]);
        Assert.Equal(0, joint.Given("M", 4).CovarianceOf("X", "Y"), Tolerance);
    }

    [Fact]
    public void AnEquationCannotUseALaterVariable()
    {
        Assert.Throws<KeyNotFoundException>(() => new Network(new("Y", 0, ("X", 1)), new("X", 0)));
    }

    [Theory]
    [Trait("Tier", "Slow")]
    [MemberData(nameof(Names))]
    public void AncestralDrawsMatchTheHandWorkedMomentsAndReplay(string name)
    {
        // The standard error of a scaled mean is 1/512. That of a scaled covariance is at most the square root of 2 times
        // that. The limit of 0.02 is more than seven of the larger one.
        const int Count = 262_144;
        var expected = s_references[name];
        var draws = expected.Network.Draw(Count, expected.Seed);
        var joint = new Joint(expected.Order, expected.Mean, new NumericMatrix<double>(expected.Covariance));
        var (mean, covariance) = joint.LargestErrors(draws);

        Assert.All(draws, values => Assert.Equal(Count, values.Length));
        Assert.True(mean < 0.02, $"Seed {expected.Seed} gave a mean error of {mean}.");
        Assert.True(covariance < 0.02, $"Seed {expected.Seed} gave a covariance error of {covariance}.");

        // Compare spans. An assertion on the arrays would box every value.
        var replay = expected.Network.Draw(Count, expected.Seed);
        Assert.All(draws, (values, i) => Assert.True(values.AsSpan().SequenceEqual(replay[i])));
        Assert.NotEqual(draws[0][0], expected.Network.Draw(1, expected.Seed + 100)[0][0]);
    }

    private static void AssertClose(double[] expected, double[] actual)
    {
        Assert.Equal(expected.Length, actual.Length);
        Assert.All(expected, (value, i) => Assert.Equal(value, actual[i], Tolerance));
    }

    private static void AssertClose(double[][] expected, NumericMatrix<double> actual)
    {
        Assert.Equal((expected.Length, expected[0].Length), (actual.RowCount, actual.ColumnCount));
        for (var i = 0; i < actual.RowCount; i++)
        {
            for (var j = 0; j < actual.ColumnCount; j++)
            {
                Assert.Equal(expected[i][j], actual[i, j], Tolerance);
            }
        }
    }
}
