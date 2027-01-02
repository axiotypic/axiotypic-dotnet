// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using static StudyDesigner.Core.Causal.CausalExamples;

namespace StudyDesigner.Core.Causal;

public class GraphFileTests
{
    [Fact]
    public void File_KeepsEverything()
    {
        var saved = Unmeasured with { People = double.NaN, TargetPercent = 90 };
        var (opened, note) = GraphFile.Read(GraphFile.Write(saved));

        Assert.Null(note);
        Assert.Equal(saved.Graph.Variables, opened.Graph.Variables);
        Assert.Equal(saved.Graph.Arrows, opened.Graph.Arrows);
        Assert.Equal((saved.Cause, saved.Outcome, saved.TargetPercent), (opened.Cause, opened.Outcome, opened.TargetPercent));
        Assert.True(double.IsNaN(opened.People));
        Assert.Equal(saved.Adjusted, opened.Adjusted);
    }

    // Without an arrow in the middle, the chain itself needs fewer lines. The places still need all of them.
    [Fact]
    public void File_KeepsTheSpaceBetweenTheLines()
    {
        var chain = GraphFile.Read($"dag {{ {string.Join(" -> ", Enumerable.Range(1, CausalGraph.MostVariables).Select(i => "v" + i))} }}").Inputs;
        var saved = chain.WithGraph(chain.Graph.Remove(7, 8));
        var text = GraphFile.Write(saved);

        Assert.Equal(CausalGraph.MostVariables, GraphFile.Read(text).Inputs.Graph.Lines);
        Assert.Contains("\"lines\": 15", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\"lines\"", GraphFile.Write(chain), StringComparison.Ordinal);

        // An app that does not know the property refuses the file. A small drawing has the same height without it.
        var pair = Ask("T>Y");
        Assert.DoesNotContain("\"lines\"", GraphFile.Write(pair.WithGraph(pair.Graph.Remove(0, 1))), StringComparison.Ordinal);

        // A changed file cannot ask for more than any graph needs, or for less than its own graph does.
        Assert.Equal(CausalGraph.MostVariables,
            GraphFile.Read(text.Replace("\"lines\": 15", "\"lines\": 2000000000", StringComparison.Ordinal)).Inputs.Graph.Lines);
        Assert.Equal(saved.Graph.FewestLines,
            GraphFile.Read(text.Replace("\"lines\": 15", "\"lines\": -5", StringComparison.Ordinal)).Inputs.Graph.Lines);
    }

    [Fact]
    public void File_IsReadable()
    {
        var text = GraphFile.Write(Ask("T>Y"));

        Assert.StartsWith("""
            {
              "format": "study-designer-causal-graph",
              "version": 1,
              "variables": [
                {
                  "name": "T",
                  "isMeasured": true,
            """.ReplaceLineEndings("\n"), text.ReplaceLineEndings("\n"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("\"version\": 1", "\"version\": 2", "newer version")]
    [InlineData("study-designer-causal-graph", "other", "not a graph from this app")]
    [InlineData("\"version\": 1", "\"version\": 1, \"version\": 1", "not a graph from this app")]
    [InlineData("\"version\": 1", "\"version\": 1, \"extra\": 1", "not a graph from this app")]
    [InlineData("\"name\": \"Score\"", "\"name\": \"Prior grade\"", "Another variable has this name")]
    [InlineData("\"name\": \"Score\"", "\"name\": \"\"", "Enter a name")]
    [InlineData("\"name\": \"Score\"", "\"name\": null", "not a graph from this app")]
    [InlineData("\"variables\": [", "\"variables\": [null,", "not a graph from this app")]
    [InlineData("\"arrows\": [", "\"arrows\": [null,", "not a graph from this app")]
    [InlineData("\"adjusted\": [", "\"adjusted\": [null,", "not a graph from this app")]
    [InlineData("\"name\": \"Score\"", "\"name\": \"Points\"", "uses \"Score\", which is not one of its variables")]
    [InlineData("\"effect\": 0.45", "\"effect\": 45", "Enter a number from -2 to 2")]
    [InlineData("\"cause\": \"Tutoring\"", "\"cause\": \"Score\"", "one variable")]
    [InlineData("\"from\": \"Distance\"", "\"from\": \"Practice\"", "This would make a loop")]
    public void ChangedFile_IsRefused(string old, string changed, string message)
    {
        var text = GraphFile.Write(Tutored);
        Assert.Contains(old, text, StringComparison.Ordinal);
        var place = text.IndexOf(old, StringComparison.Ordinal);

        var error = Assert.Throws<InvalidDataException>(() => GraphFile.Read(text[..place] + changed + text[(place + old.Length)..]));
        Assert.Contains(message, error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("Parameter", error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("")]
    [InlineData("{")]
    [InlineData("{}")]
    [InlineData("dag { a -> }")]
    [InlineData("dag { a -> b b -> a }")]
    [InlineData("dag { }")]
    [InlineData("Hello")]
    public void OtherText_IsRefused(string text) => Assert.Throws<InvalidDataException>(() => GraphFile.Read(text));

    // DAGitty draws these, but the library does not read them.
    [Theory]
    [InlineData("dag { T [exposure] Y [outcome] T -> Y T <-> Y }", "Line 1, column 41. Only directed arrows are supported.")]
    [InlineData("pdag { T -- Y }", "Line 1, column 1. Expected a dag block.")]
    public void Dagitty_ThatCannotBeRead_SaysWhy(string text, string reason)
    {
        var error = Assert.Throws<InvalidDataException>(() => GraphFile.Read(text));

        Assert.Equal("The page cannot read this file as a graph. " + reason, error.Message);
    }

    [Fact]
    public void LargeText_IsRefused()
    {
        Assert.Throws<InvalidDataException>(() => GraphFile.Read(new string(' ', GraphFile.LargestFile + 1)));

        // Sixteen variables do not fit on the page.
        var error = Assert.Throws<InvalidDataException>(() =>
            GraphFile.Read($"dag {{ {string.Join(' ', Enumerable.Range(1, 16).Select(i => "v" + i))} }}"));
        Assert.Contains("up to 15 variables", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Dagitty_KeepsTheQuestionAndThePicture()
    {
        var (inputs, note) = GraphFile.Read("""
            dag {
              Grade [adjusted,pos="0,-2"]
              Motivation [latent,pos="1,-1"]
              Tutoring [exposure,pos="-1,0"]
              Score [outcome,pos="3,2"]
              Grade -> Tutoring -> Score
              Grade -> Score
              Motivation -> Score
            }
            """);

        Assert.Contains("0.20", note, StringComparison.Ordinal);
        var graph = inputs.Graph;
        Assert.Equal("Tutoring", graph[inputs.Cause!.Value].Name);
        Assert.Equal("Score", graph[inputs.Outcome!.Value].Name);
        Assert.Equal(["Grade"], inputs.Adjusted.Select(id => graph[id].Name));
        Assert.Equal(["Motivation"], graph.Variables.Where(variable => !variable.IsMeasured).Select(variable => variable.Name));
        Assert.Equal((0.25, 0), graph.Variables.Where(variable => variable.Name == "Grade").Select(variable => (variable.X, variable.Y)).Single());
        Assert.Equal((1, 1), graph.Variables.Where(variable => variable.Name == "Score").Select(variable => (variable.X, variable.Y)).Single());
        Assert.Equal(4, graph.Arrows.Length);
        Assert.Empty(inputs.GetProblems());
    }

    // The page asks about one cause and one outcome. It must not choose for the person.
    [Theory]
    [InlineData("dag { X [exposure] W [exposure] Y [outcome] X -> Y W -> Y }",
        null, "Y", "until you change it. The file has the causes X and W. Choose one of them, because the page asks about one cause at " +
        "a time. It does not give their joint effect.")]
    [InlineData("dag { X [exposure] Y [outcome] Z [outcome] V [outcome] X -> Y X -> Z X -> V }",
        "X", null, "until you change it. The file has the outcomes Y, Z and V. Choose one of them, because the page asks about one " +
        "outcome at a time.")]
    [InlineData("dag { X [exposure] W [exposure] Y [outcome] Z [outcome] X -> Y W -> Z }",
        null, null, "It does not give their joint effect. The file has the outcomes Y and Z. Choose one of them, because the page asks " +
        "about one outcome at a time.")]
    [InlineData("dag { X [exposure,outcome] W [exposure] W -> X }",
        "W", "X", "until you change it. The file has X as a cause and as an outcome. The page takes it as the outcome.")]
    [InlineData("dag { X [exposure,outcome] Y [outcome] X -> Y }",
        "X", "Y", "until you change it. The file has X as a cause and as an outcome. The page takes it as the cause.")]
    [InlineData("dag { X [exposure,outcome] W [exposure] V [exposure] W -> X V -> X }",
        null, "X", "The page takes it as the outcome. The file has the causes W and V. Choose one of them, because the page asks about " +
        "one cause at a time. It does not give their joint effect.")]
    [InlineData("dag { X [exposure,outcome] W [exposure,outcome] X -> W }",
        null, null, "The file has the outcomes X and W. Choose one of them, because the page asks about one outcome at a time.")]
    [InlineData("dag { X [exposure] Y [outcome] X -> Y }", "X", "Y", "until you change it.")]
    public void Dagitty_WithSeveralCausesOrOutcomes_LeavesTheChoice(string text, string? cause, string? outcome, string end)
    {
        var (inputs, note) = GraphFile.Read(text);

        Assert.Equal((cause, outcome), (GetName(inputs.Cause), GetName(inputs.Outcome)));
        Assert.EndsWith(end, note, StringComparison.Ordinal);

        string? GetName(int? id) => id is { } known ? inputs.Graph[known].Name : null;
    }

    // The file can also say what to adjust for. A cause that a person then chooses is no longer one of those.
    [Fact]
    public void Dagitty_WithSeveralCauses_GoesOnAfterTheChoice()
    {
        var inputs = GraphFile.Read("dag { X [exposure] W [exposure,adjusted] Y [outcome] W -> X -> Y W -> Y }").Inputs;
        var (x, w) = (inputs.Graph.Find("X").Id, inputs.Graph.Find("W").Id);

        Assert.Equal("Cause", Assert.Single(inputs.GetProblems()).Field);
        Assert.Equal([w], inputs.WithCause(x).Adjusted);
        Assert.Empty(inputs.WithCause(x).GetProblems());
        Assert.Empty(inputs.WithCause(w).Adjusted);
        Assert.Empty(inputs.WithCause(w).GetProblems());
    }

    [Fact]
    public void Dagitty_WithoutPlaces_IsArranged()
    {
        var graph = GraphFile.Read("dag { a -> b -> c }").Inputs.Graph;

        Assert.Equal(["a", "b", "c"], graph.Variables.OrderBy(variable => variable.Y).Select(variable => variable.Name));
        Assert.Equal(0.5, graph.Variables.Single(variable => variable.Name == "b").Y, 1e-12);
    }

    [Fact]
    public void Dagitty_WithALongRow_IsArranged()
    {
        var causes = Enumerable.Range(1, 4).Select(i => $"\"Socioeconomic status {i}\" -> Y");
        var graph = GraphFile.Read($"dag {{ {string.Join(' ', causes)} }}").Inputs.Graph;

        Assert.Equal(4, graph.Variables.Where(variable => variable.Name != "Y").Select(variable => variable.X).Distinct().Count());
    }
}
