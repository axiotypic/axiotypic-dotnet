// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Axiotypic.Causal;

/// <summary>The variables on each side of one variable, which none of the lists holds.</summary>
internal sealed record RelativesRecord(
    string Variable,
    IReadOnlyList<string> Parents,
    IReadOnlyList<string> Children,
    IReadOnlyList<string> Ancestors,
    IReadOnlyList<string> Descendants);

/// <summary>Every set of the other variables that separates a pair. No other set does.</summary>
internal sealed record SeparationRecord(
    string First, string Second, IReadOnlyList<IReadOnlyList<string>> SeparatedBy);

/// <summary>The minimal sets of observed variables that separate an observed pair.</summary>
internal sealed record SeparatorsRecord(string First, string Second, IReadOnlyList<IReadOnlyList<string>> Sets);

/// <summary>
/// Every set of observed variables that is valid for the total effect of one variable on another, and the minimal ones.
/// No other set of observed variables is valid.
/// </summary>
internal sealed record AdjustmentRecord(
    string Treatment,
    string Outcome,
    IReadOnlyList<IReadOnlyList<string>> Valid,
    IReadOnlyList<IReadOnlyList<string>> Minimal);

/// <summary>What the source of a graph says about bias when a regression adds one variable.</summary>
internal sealed record ControlRecord(string Treatment, string Outcome, string Variable, string Verdict);

/// <summary>
/// One graph in <c>ReferenceValues/graphs.json</c>, with the answers of DAGitty. <see cref="Separation"/> is null for a
/// graph of more than seven variables.
/// </summary>
internal sealed record ReferenceGraph(
    string Name,
    string Source,
    IReadOnlyList<VariableRecord> Variables,
    IReadOnlyList<ArrowRecord> Arrows,
    IReadOnlyList<RelativesRecord> Relatives,
    IReadOnlyList<SeparationRecord>? Separation,
    IReadOnlyList<SeparatorsRecord> MinimalSeparators,
    IReadOnlyList<AdjustmentRecord> Adjustment,
    ControlRecord? Control = null)
{
    [JsonIgnore]
    public GraphRecord Graph { get; } = new(Variables, Arrows);

    public AdjustmentRecord AdjustmentFor(string treatment, string outcome)
    {
        return Adjustment.Single(entry => entry.Treatment == treatment && entry.Outcome == outcome);
    }
}

/// <summary>The contents of <c>ReferenceValues/graphs.json</c>, which <c>graphs.R</c> writes.</summary>
internal sealed record ReferenceGraphs(
    string Command, IReadOnlyDictionary<string, string> Versions, IReadOnlyList<ReferenceGraph> Graphs)
{
    private static readonly JsonSerializerOptions s_options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
    };

    public static ReferenceGraphs File { get; } = Load();

    public static ReferenceGraph Find(string name)
    {
        return File.Graphs.Single(graph => graph.Name == name);
    }

    private static ReferenceGraphs Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "ReferenceValues", "graphs.json");
        return JsonSerializer.Deserialize<ReferenceGraphs>(System.IO.File.ReadAllText(path), s_options)!;
    }
}
