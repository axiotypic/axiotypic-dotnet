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

    [Fact]
    public void File_KeepsTheRoomOfACrowdedGraph()
    {
        var chain = string.Join(" -> ", Enumerable.Range(1, CausalGraph.MostVariables).Select(i => "v" + i));
        var saved = GraphFile.Read($"dag {{ {chain} }}").Inputs;
        var text = GraphFile.Write(saved);

        Assert.Equal((0, 1260), (saved.Graph.Room.Width, saved.Graph.Room.Height));
        Assert.Equal(saved.Graph.Room, GraphFile.Read(text).Inputs.Graph.Room);
        Assert.Contains("\"height\": 1260", text, StringComparison.Ordinal);
        Assert.DoesNotContain("\"height\"", GraphFile.Write(Tutored), StringComparison.Ordinal);

        // A changed file cannot ask for a drawing that is larger than any graph needs, or smaller than nothing.
        Assert.Equal(1260, GraphFile.Read(text.Replace("1260", "1e300", StringComparison.Ordinal)).Inputs.Graph.Room.Height);
        Assert.Equal(0, GraphFile.Read(text.Replace("1260", "-5", StringComparison.Ordinal)).Inputs.Graph.Room.Height);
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

    // The page has one cause and one outcome. Which one of several the person means is their choice.
    [Theory]
    [InlineData("A [exposure] B [exposure] Y [outcome] A -> B -> Y", null, "Y", "It has 2 causes: A and B. Choose one cause.")]
    [InlineData("A [exposure] Y [outcome] Z [outcome] A -> Y -> Z", "A", null, "It has 2 outcomes: Y and Z. Choose one outcome.")]
    [InlineData("A [exposure] Y [outcome] A -> Y", "A", "Y", "until you change it.")]
    [InlineData("A -> Y", null, null, "until you change it.")]
    public void Dagitty_WithSeveralCausesOrOutcomes_LeavesTheChoice(string graph, string? cause, string? outcome, string note)
    {
        var opened = GraphFile.Read($"dag {{ {graph} }}");

        Assert.Equal((cause, outcome), (GetName(opened.Inputs.Cause), GetName(opened.Inputs.Outcome)));
        Assert.EndsWith(note, opened.Note, StringComparison.Ordinal);

        string? GetName(int? id) => id is { } known ? opened.Inputs.Graph[known].Name : null;
    }

    [Fact]
    public void Dagitty_WithoutPlaces_IsArranged()
    {
        var graph = GraphFile.Read("dag { a -> b -> c }").Inputs.Graph;

        Assert.Equal(["a", "b", "c"], graph.Variables.OrderBy(variable => variable.Y).Select(variable => variable.Name));
        Assert.Equal(0.5, graph.Variables.Single(variable => variable.Name == "b").Y, 1e-12);
    }

    [Theory]
    [InlineData("""
        "Socioeconomic status 1" -> Y "Socioeconomic status 2" -> Y "Socioeconomic status 3" -> Y "Socioeconomic status 4" -> Y
        """, 5)]
    [InlineData("v1 v2 v3 v4 v5 v6 v7 v8 v9 v10 v11 v12 v13 v14", 14)]
    [InlineData("WWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWW1 WWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWWW2", 2)]
    [InlineData("\"\u5E74\u9F61\" -> Y", 2)]
    public void Dagitty_WithWideOrForeignNames_IsArranged(string variables, int count)
    {
        var graph = GraphFile.Read($"dag {{ {variables} }}").Inputs.Graph;

        Assert.Equal(count, graph.Variables.Length);
        Assert.Equal(count, graph.Variables.Select(variable => (variable.X, variable.Y)).Distinct().Count());
        Assert.All(graph.Arrows, arrow => Assert.True(graph[arrow.From].Y < graph[arrow.To].Y));
    }
}
