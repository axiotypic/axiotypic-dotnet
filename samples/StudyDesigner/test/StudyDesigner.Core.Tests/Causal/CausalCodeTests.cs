// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using static StudyDesigner.Core.Causal.CausalExamples;

namespace StudyDesigner.Core.Causal;

/// <summary>Runs the programs that the page shows, and compares what they print with the page.</summary>
[Trait("Tier", "Functional")]
public sealed class CausalCodeTests : IDisposable
{
    private readonly ShownProgram _program = new();

    public void Dispose() => _program.Dispose();

    [Fact]
    public async Task ValidAnalysis_PrintsTheNumbersOfThePage()
    {
        var lines = await RunAsync(Tutored);

        Assert.Equal("Valid: True", lines[0]);
        Assert.Contains("It is enough to adjust for: Prior grade", lines);
        Assert.Contains("No link: Prior grade and Practice, given Tutoring", lines);
        Assert.Equal(["Power: 85.1%", "People for the target power: 132"], lines.TakeLast(2));
    }

    [Fact]
    public async Task FrontDoor_IsInTheProgram()
    {
        var lines = await RunAsync(Smoking);

        Assert.Equal("Valid: False", lines[0]);
        Assert.Equal(["Front door through Tar: True", "The front-door analysis finds: 0.09"], lines.TakeLast(2));
    }

    // W affects both M and Y. The second regression needs it, but it carries nothing. The effect is 0.6 x 0.3 through M, and 0.3 x 0.3
    // through N.
    [Fact]
    public async Task FrontDoor_NamesTheCarriersAndFindsTheEffect()
    {
        var inputs = Ask("U*>T, U*>Y, T>M, M>Y, T>N, N>Y, W>M, W>Y");
        var (cause, carrier) = (inputs.Cause!.Value, inputs.Graph.Variables.Single(variable => variable.Name == "M").Id);
        var lines = await RunAsync(inputs with { Graph = inputs.Graph.SetEffect(cause, carrier, 0.6) });

        Assert.Equal(["Front door through M, N: True", "The front-door analysis finds: 0.27"], lines.TakeLast(2));
    }

    // The results of a small study depend on how much the cause varies in it. SciPy gives 0.99585 and 24.
    [Fact]
    public async Task SmallStudy_PrintsTheNumbersOfThePage()
    {
        var inputs = Ask("T>Y");
        inputs = inputs with { Graph = inputs.Graph.SetEffect(0, 1, -0.8), People = 20, TargetPercent = 99.9 };

        Assert.Equal(["Power: 99.6%", "People for the target power: 24"], (await RunAsync(inputs)).TakeLast(2));
    }

    // The page stops its search at 100,000 people. This effect of a millionth would need far more than an int can count.
    [Fact]
    public async Task EffectThatIsTooSmall_SaysWhereTheSearchStopped()
    {
        var inputs = Ask("T>A, A>B, B>Y");
        inputs = inputs with { Graph = inputs.Graph.Arrows.Aggregate(inputs.Graph, (graph, arrow) => graph.SetEffect(arrow.From, arrow.To, 0.01)) };

        Assert.Equal("Over 100,000", GetPage(inputs).Tiles[3].Value);
        Assert.Equal(["Power: 2.5%", "People for the target power: over 100,000"], (await RunAsync(inputs)).TakeLast(2));
    }

    // The names are ones that C# or the program already uses, or that are no name in C# at all.
    [Fact]
    public async Task UnusualNames_StillCompile()
    {
        var graph = Tutored.Graph.Rename(Grade, "Graph").Rename(ExamVersion, "class").Rename(Distance, "10 \"km\" \\ 6 {mi}")
            .Rename(Practice, "\u00dcben").Rename(Tutoring, "Await").Rename(Reply, "\u7b54").Rename(Score, "IQ").SetEffect(Tutoring, Score, -0.5);
        var lines = await RunAsync(Tutored.WithGraph(graph) with { Adjusted = [ExamVersion] });

        Assert.Equal("Valid: False", lines[0]);
        Assert.StartsWith("OpenBackDoor: Await, Graph, IQ.", lines[1], StringComparison.Ordinal);
        Assert.Contains("No link: Graph and 10 \"km\" \\ 6 {mi}, given", lines);
    }

    private Task<string[]> RunAsync(CausalInputs inputs) =>
        _program.RunAsync(CausalCode.Create(new CausalAnalyst().Analyze(inputs, TestContext.Current.CancellationToken)));
}
