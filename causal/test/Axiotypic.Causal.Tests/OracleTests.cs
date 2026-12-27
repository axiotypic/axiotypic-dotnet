// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

/// <summary>Checks the two oracles against results worked out by hand, and against each other on every small graph.</summary>
public sealed class OracleTests
{
    [Fact]
    public void AdjustingForACommonCauseGivesTheHandWorkedCoefficients()
    {
        // T = 2A + noise and Y = 3A + 5T + noise, where A and each noise have variance 1. The variance of T is 5, and its
        // covariance with Y is 5 * 5 + 3 * 2 = 31.
        var graph = Graph("A T Y", ("A", "T"), ("A", "Y"), ("T", "Y"));
        var model = new LinearOracle(graph, [2, 3, 5], [1, 1, 1]);

        Assert.Equal(5, model.TotalEffect(1, 2));
        Assert.Equal((31, 5), model.Coefficient(1, 2, set: 0));
        Assert.Equal((5, 1), model.Coefficient(1, 2, graph.SetOf(["A"])));
        Assert.False(model.GivesTotalEffect(1, 2, set: 0));
        Assert.True(model.GivesTotalEffect(1, 2, graph.SetOf(["A"])));
    }

    [Fact]
    public void AdjustingForACommonEffectGivesTheHandWorkedCoefficients()
    {
        // B = 2A + 3C + noise, where A, C and the noise have variance 1. In a regression of C on A and B, the coefficient
        // of A is (0 * 14 - 2 * 3) / (1 * 14 - 2 * 2) = -6 / 10.
        var graph = Graph("A B C", ("A", "B"), ("C", "B"));
        var model = new LinearOracle(graph, [2, 3], [1, 1, 1]);

        Assert.Equal(0, model.TotalEffect(0, 2));
        Assert.Equal((0, 1), model.Coefficient(0, 2, set: 0));
        Assert.Equal((-6, 10), model.Coefficient(0, 2, graph.SetOf(["B"])));
    }

    [Fact]
    public void TheTotalEffectAddsTheProductsAlongEachCausalPath()
    {
        // T -> Y has 7, T -> M -> Y has 2 * 3, and T -> M -> N -> Y has 2 * 5 * 11.
        var graph = Graph("T M N Y", ("T", "M"), ("M", "Y"), ("M", "N"), ("N", "Y"), ("T", "Y"));
        var model = new LinearOracle(graph, [2, 3, 5, 11, 7], [1, 1, 1, 1]);

        Assert.Equal(7 + (2 * 3) + (2 * 5 * 11), model.TotalEffect(0, 3));
        Assert.Equal(0, model.TotalEffect(3, 0));
    }

    [Fact]
    public void ThePathsFollowArrowsInEitherDirectionAndRepeatNoVariable()
    {
        var graph = Graph("A B C D", ("A", "B"), ("C", "B"), ("C", "D"), ("B", "D"));

        Assert.Equal([[0, 1, 2, 3], [0, 1, 3]], new PathOracle(graph).Paths(0, 3));
    }

    [Fact]
    [Trait("Tier", "Slow")]
    public void AcceptedSetsGiveTheTotalEffectAndRejectedSetsDoNotOnEveryGraphOfFiveOrderedNodes()
    {
        VariableRecord[] variables = [.. "ABCDE".Select(name => new VariableRecord($"{name}", Latent: false))];
        ArrowRecord[] arrows = [.. new GraphRecord(variables, []).Pairs
            .Select(pair => new ArrowRecord(variables[pair.First].Name, variables[pair.Second].Name))];
        var (accepted, rejected) = (0, 0);

        foreach (var kept in GraphRecord.Subsets((1 << arrows.Length) - 1))
        {
            var graph = new GraphRecord(variables, [.. GraphRecord.Members(kept).Select(i => arrows[i])]);
            var paths = new PathOracle(graph);
            var models = LinearOracle.Choices(graph);

            foreach (var (first, second) in graph.Pairs)
            {
                foreach (var set in GraphRecord.Subsets(graph.All & ~(1 << first) & ~(1 << second)))
                {
                    Check(first, second, set);
                    Check(second, first, set);
                }
            }

            void Check(int treatment, int outcome, int set)
            {
                if (paths.IsValidAdjustment(treatment, outcome, set))
                {
                    accepted++;
                    Assert.True(models.All(model => model.GivesTotalEffect(treatment, outcome, set)), Case());
                }
                else
                {
                    rejected++;
                    Assert.True(models.Any(model => !model.GivesTotalEffect(treatment, outcome, set)), Case());
                }

                string Case() => $"{variables[treatment].Name} on {variables[outcome].Name} given {graph.Describe(set)} in {graph}";
            }
        }

        // 1,024 graphs, 20 ordered pairs and 8 subsets of the other nodes.
        Assert.Equal(163_840, accepted + rejected);
    }

    private static GraphRecord Graph(string variables, params (string From, string To)[] arrows)
    {
        return new(
            [.. variables.Split(' ').Select(name => new VariableRecord(name, Latent: false))],
            [.. arrows.Select(arrow => new ArrowRecord(arrow.From, arrow.To))]);
    }
}
