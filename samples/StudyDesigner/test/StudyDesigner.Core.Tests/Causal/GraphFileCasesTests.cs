// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Nodes;
using Axiotypic.Causal;

namespace StudyDesigner.Core.Causal;

/// <summary>Checks the cases in <c>study-designer-files.json</c>, which apps in other languages also read.</summary>
/// <remarks>A case that changes here changes which files the app opens, so those apps must follow.</remarks>
public class GraphFileCasesTests
{
    private static readonly Cases s_cases = CaseFile.Read<Cases>("study-designer-files.json");

    // What the person who chose the file reads. The text of a DAGitty graph has its own reader, whose error is the inner one.
    private static readonly Dictionary<string, string> s_messages = new()
    {
        ["notAGraph"] = "The file is not a graph from this app.",
        ["unsupportedVersion"] = "The file is from a newer version of this app.",
        ["tooLarge"] = "The file is too large for a graph.",
        ["tooManyVariables"] = "A graph can have up to 15 variables.",
        ["noVariables"] = "The graph in this file is empty.",
        ["duplicateName"] = "Another variable has this name.",
        ["emptyName"] = "Enter a name.",
        ["longName"] = "Enter up to 40 characters.",
        ["controlCharacter"] = "Enter a name on one line.",
        ["unknownVariable"] = "which is not one of its variables.",
        ["effectOutOfRange"] = "Enter a number from -2 to 2.",
        ["repeatedArrow"] = "This arrow is there already.",
        ["selfArrow"] = "An arrow needs two variables.",
        ["loop"] = "This would make a loop.",
        ["causeIsOutcome"] = "The cause and the outcome are one variable.",
        ["cannotAdjust"] = "The analysis cannot adjust for this variable.",
    };

    private static readonly Dictionary<string, string> s_dagittyMessages = new()
    {
        ["dagittySyntax"] = "Expected",
        ["twoHeadedArrow"] = "Only directed arrows are supported.",
        ["repeatedArrow"] = "The graph repeats an arrow.",
        ["selfArrow"] = "A variable cannot point to itself.",
        ["loop"] = "The graph contains a directed cycle.",
    };

    public static TheoryData<string> ValidNames => [.. s_cases.Valid.Select(file => file.Name)];

    public static TheoryData<string> InvalidNames => [.. s_cases.Invalid.Select(file => file.Name)];

    [Theory]
    [MemberData(nameof(ValidNames))]
    public void ValidFile_KeepsItsContent(string name)
    {
        var file = s_cases.Valid.Single(file => file.Name == name);
        var expected = file.Saved ?? JsonNode.Parse(file.Text)!.AsObject();
        var (inputs, note) = GraphFile.Read(Pad(file.Text, file.PaddedTo));
        var saved = GraphFile.Write(inputs);

        Assert.Equal(file.IsDagitty, note is not null);
        Assert.Equal(file.Problems, inputs.GetProblems().Select(problem => JsonNamingPolicy.CamelCase.ConvertName(problem.Field)));
        AssertSame(expected, saved, inputs.Graph);

        var (again, secondNote) = GraphFile.Read(saved);
        Assert.Null(secondNote);
        AssertSame(expected, GraphFile.Write(again), again.Graph);
        Assert.Equal(inputs.Graph.Variables, again.Graph.Variables);
    }

    [Theory]
    [MemberData(nameof(InvalidNames))]
    public void InvalidFile_FailsForTheReason(string name)
    {
        var file = s_cases.Invalid.Single(file => file.Name == name);
        var text = Pad(file.Text, file.PaddedTo);
        var error = Assert.Throws<InvalidDataException>(() => GraphFile.Read(text));

        if (file.Line is { } line)
        {
            var inner = Assert.IsType<DagittyFormatException>(error.InnerException);
            Assert.Equal((line, file.Column), (inner.Line, inner.Column));
            Assert.Contains(s_dagittyMessages[file.Failure], inner.Message, StringComparison.Ordinal);
        }
        else
        {
            Assert.Contains(s_messages[file.Failure], error.Message, StringComparison.Ordinal);
        }

        // One message covers every mistake in the JSON. The file opens without the mistake, so nothing else is wrong with it.
        if (file.Repair is { } repair)
        {
            var parts = text.Split(repair.Replace);
            Assert.Equal(2, parts.Length);
            _ = GraphFile.Read(string.Join(repair.With, parts));
        }
    }

    [Fact]
    public void Names_AreUnique_AndEachFailureHasACase()
    {
        Assert.Distinct(s_cases.Valid.Select(file => file.Name));
        Assert.Distinct(s_cases.Invalid.Select(file => file.Name));
        Assert.Equal(s_messages.Keys.Union(s_dagittyMessages.Keys).Order(), s_cases.Invalid.Select(file => file.Failure).Distinct().Order());
    }

    private static string Pad(string text, int? length) => length is { } units ? text.PadRight(units) : text;

    private static void AssertSame(JsonObject expected, string saved, CausalGraph graph)
    {
        var wanted = expected.DeepClone().AsObject();
        var found = JsonNode.Parse(saved)!.AsObject();
        Assert.Equal(wanted["variables"]!.AsArray().Count, found["variables"]!.AsArray().Count);
        foreach (var (variable, actual) in wanted["variables"]!.AsArray().Zip(found["variables"]!.AsArray()))
        {
            AssertPlace(variable!.AsObject(), actual!.AsObject(), graph);
        }

        // The numbers that are left have no tolerance.
        Assert.Equal((0, 0, 0), (s_cases.Tolerances.Effect, s_cases.Tolerances.People, s_cases.Tolerances.TargetPercent));
        Assert.True(JsonNode.DeepEquals(wanted, found), $"Expected {wanted}{Environment.NewLine}Saved {found}");
    }

    // Compares the places and takes them out.
    private static void AssertPlace(JsonObject expected, JsonObject actual, CausalGraph graph)
    {
        var (x, y) = (Take(actual, "x")!.Value, Take(actual, "y")!.Value);
        if (Take(expected, "x") is { } left && Take(expected, "y") is { } top)
        {
            Assert.Equal(left, x, s_cases.Tolerances.X);
            Assert.Equal(top, y, s_cases.Tolerances.Y);
            return;
        }

        Assert.InRange(x, 0, 1);
        Assert.InRange(y, 0, 1);
        var variable = graph.Variables.Single(variable => variable.Name == (string?)actual["name"]);
        Assert.All(graph.Arrows.Where(arrow => arrow.To == variable.Id), arrow => Assert.True(graph[arrow.From].Y < y));
    }

    private static double? Take(JsonObject variable, string name)
    {
        var value = (double?)variable[name];
        variable.Remove(name);
        return value;
    }

    private sealed record Cases(string Description, Tolerances Tolerances, ValidFile[] Valid, InvalidFile[] Invalid);

    private sealed record Tolerances(double X, double Y, double Effect, double People, double TargetPercent);

    private sealed record ValidFile(
        string Name, string Text, string[] Problems, JsonObject? Saved = null, int? PaddedTo = null, bool IsDagitty = false);

    private sealed record InvalidFile(
        string Name, string Text, string Failure, Repair? Repair = null, int? PaddedTo = null, int? Line = null, int? Column = null);

    private sealed record Repair(string Replace, string With);
}
