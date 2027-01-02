// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace StudyDesigner.Core.Causal;

/// <summary>The graphs that the tests start from.</summary>
internal static class CausalExamples
{
    public const int Grade = 0, ExamVersion = 1, Distance = 2, Tutoring = 3, Practice = 4, Score = 5, Reply = 6, Motivation = 7;

    /// <summary>The example of the page.</summary>
    public static CausalInputs Tutored => CausalInputs.Example;

    /// <summary>The example with a cause of tutoring and score that nobody measures.</summary>
    public static CausalInputs Unmeasured { get; } = Tutored.WithGraph(Tutored.Graph.AddVariable().Graph
        .Rename(Motivation, "Motivation").SetMeasured(Motivation, false)
        .Add(Motivation, Tutoring, 0.3).Add(Motivation, Score, 0.3));

    /// <summary>A hidden cause of smoking and cancer, and tar that carries the whole effect.</summary>
    public static CausalInputs Smoking { get; } = Rename(Ask("U*>T, U*>Y, T>M, M>Y"),
        ("U", "Genotype"), ("T", "Smoking"), ("M", "Tar"), ("Y", "Cancer"));

    public static CausalPage GetPage(CausalInputs inputs) =>
        CausalPage.Create(new CausalAnalyst().Analyze(inputs, TestContext.Current.CancellationToken));

    /// <summary>Asks about the effect of T on Y in a graph such as "T>M, M>Y". A name with a star is not measured. The variables
    /// to adjust for have a space between them.</summary>
    public static CausalInputs Ask(string arrows, string adjusted = "")
    {
        ArgumentNullException.ThrowIfNull(arrows);
        ArgumentNullException.ThrowIfNull(adjusted);
        var pairs = arrows.Split(", ").Select(arrow => arrow.Split('>')).ToList();
        var names = pairs.SelectMany(pair => pair).Concat(["T", "Y"]).Distinct().ToList();
        return new()
        {
            Graph = CausalGraph.Create(
                names.Select((name, id) => new GraphVariable(id, name.TrimEnd('*'), name[^1] != '*', 0.5, 0.5)),
                pairs.Select(pair => new GraphArrow(names.IndexOf(pair[0]), names.IndexOf(pair[1]), 0.3))),
            Cause = names.IndexOf("T"),
            Outcome = names.IndexOf("Y"),
            Adjusted = [.. adjusted.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(name => names.IndexOf(name))],
        };
    }

    private static CausalInputs Rename(CausalInputs inputs, params (string Old, string New)[] names) => inputs.WithGraph(
        names.Aggregate(inputs.Graph, (graph, name) => graph.Rename(graph.Variables.Single(variable => variable.Name == name.Old).Id, name.New)));
}
