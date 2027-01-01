// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using static StudyDesigner.Core.Causal.CausalExamples;

namespace StudyDesigner.Core.Causal;

public class GraphDetailsTests
{
    [Fact]
    public void Arrow_SaysWhatItsEffectMeans() => Assert.Equal(
        [
            "One SD more tutoring raises score by 0.12 SD if practice stays the same.",
            "Through practice it adds another 0.08. The whole effect is 0.20.",
        ],
        Describe(Tutored.Graph, Tutoring, Score));

    [Fact]
    public void Arrow_WithoutAnotherWay_HasOneSentence()
    {
        Assert.Equal(["One SD more distance lowers tutoring by 0.40 SD."], Describe(Tutored.Graph, Distance, Tutoring));
        Assert.Equal(["One SD more distance does not change tutoring."],
            Describe(Tutored.Graph.SetEffect(Distance, Tutoring, 0), Distance, Tutoring));
    }

    [Fact]
    public void Arrow_CanHaveSeveralOtherWays()
    {
        // 0.4 directly. Through tutoring, 0.4 times 0.12 and 0.4 times 0.4 times -0.5, which is -0.032.
        Assert.Equal(
            [
                "One SD more prior grade raises score by 0.40 SD if tutoring and practice stay the same.",
                "Through tutoring and practice it takes away 0.03. The whole effect is 0.37.",
            ],
            Describe(Tutored.Graph.SetEffect(Practice, Score, -0.5), Grade, Score));

        var inputs = Ask("T>A, T>B, T>C, A>Y, B>Y, C>Y, T>Y");
        Assert.Equal(
            [
                "One SD more T raises Y by 0.30 SD if everything between them stays the same.",
                "Through other variables it adds another 0.27. The whole effect is 0.57.",
            ],
            Describe(inputs.Graph, inputs.Cause!.Value, inputs.Outcome!.Value));
    }

    [Fact]
    public void Variable_ListsItsArrows()
    {
        Assert.Equal([new("Prior grade", "0.40"), new("Distance", "\u22120.40")], GraphDetails.GetCauses(Tutored.Graph, Tutoring));
        Assert.Equal([new("Practice", "0.40"), new("Score", "0.12"), new("Survey reply", "0.30")],
            GraphDetails.GetEffects(Tutored.Graph, Tutoring));
        Assert.Empty(GraphDetails.GetCauses(Tutored.Graph, Grade));
        Assert.Equal("From tutoring to score", GraphDetails.GetTitle(Tutored.Graph, Tutoring, Score));
    }

    [Theory]
    [InlineData("Prior grade", "prior grade")]
    [InlineData("IQ", "IQ")]
    [InlineData("T", "T")]
    [InlineData("X1", "X1")]
    [InlineData("A level", "A level")]
    [InlineData("score", "score")]
    public void Name_KeepsAnAbbreviationInASentence(string name, string expected) => Assert.Equal(expected, GraphText.InSentence(name));

    private static ImmutableArray<string> Describe(CausalGraph graph, int from, int to) =>
        GraphDetails.Describe(graph, graph.Find(from, to)!);
}
