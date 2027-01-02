// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;
using Axiotypic.Causal;

namespace StudyDesigner.Core.Causal;

/// <summary>
/// Saves a graph with its question, and opens it again. It also opens the text format of DAGitty, which many published graphs
/// use. That format has no effects.
/// </summary>
public static partial class GraphFile
{
    /// <summary>The largest file that it opens, in bytes. The largest graph needs much less.</summary>
    public const int LargestFile = 1_000_000;

    private const string Format = "study-designer-causal-graph";
    private const int Version = 1;
    private const double UsualEffect = 0.2;

    /// <summary>Writes the inputs as JSON.</summary>
    /// <param name="inputs">The inputs, complete or not.</param>
    public static string Write(CausalInputs inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        var graph = inputs.Graph;
        return JsonSerializer.Serialize(
            new SavedStudy(
                Format, Version,
                [.. graph.Variables.Select(variable => new SavedVariable(variable.Name, variable.IsMeasured, variable.X, variable.Y))],
                [.. graph.Arrows.Select(arrow => new SavedArrow(graph[arrow.From].Name, graph[arrow.To].Name, arrow.Effect))],
                [.. inputs.Adjusted.Select(id => graph[id].Name)])
            {
                Cause = inputs.Cause is { } cause ? graph[cause].Name : null,
                Outcome = inputs.Outcome is { } outcome ? graph[outcome].Name : null,
                People = double.IsFinite(inputs.People) ? inputs.People : null,
                TargetPercent = double.IsFinite(inputs.TargetPercent) ? inputs.TargetPercent : null,
                Lines = graph.Lines > graph.FewestLines ? graph.Lines : null,
            },
            SavedContext.Default.SavedStudy);
    }

    /// <summary>Reads the text of a file.</summary>
    /// <param name="text">JSON from <see cref="Write"/>, or a graph from DAGitty.</param>
    /// <exception cref="InvalidDataException">The text is neither, or its graph does not fit on the page. The message is for the
    /// person who chose the file.</exception>
    public static OpenedGraph Read(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (text.Length > LargestFile)
        {
            throw new InvalidDataException("The file is too large for a graph.");
        }

        try
        {
            return text.AsSpan().TrimStart().StartsWith("{") ? ReadStudy(text) : ReadDagitty(text);
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("The file is not a graph from this app. " +
                (error.LineNumber is { } line ? $"The problem is on line {line + 1}." : ""), error);
        }
        catch (DagittyFormatException error)
        {
            // DAGitty can draw more than the library reads, such as an arrow with two heads. The message has the place and the reason.
            throw new InvalidDataException("The page cannot read this file as a graph. " + error.Message, error);
        }
        catch (ArgumentException error)
        {
            // The graph checks its own rules. Its message starts with what is wrong.
            throw new InvalidDataException("The page cannot show this graph. " + error.Message.Split(" (Parameter")[0], error);
        }
    }

    private static OpenedGraph ReadStudy(string text)
    {
        var saved = JsonSerializer.Deserialize(text, SavedContext.Default.SavedStudy) ?? throw new JsonException();
        if (saved.Format != Format || HasNull(saved.Variables) || HasNull(saved.Arrows) || HasNull(saved.Adjusted))
        {
            throw new InvalidDataException("The file is not a graph from this app.");
        }

        if (saved.Version != Version)
        {
            throw new InvalidDataException("The file is from a newer version of this app.");
        }

        var ids = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var variable in saved.Variables)
        {
            if (!ids.TryAdd(variable.Name, ids.Count))
            {
                throw new ArgumentException($"{variable.Name}: Another variable has this name.");
            }
        }

        var graph = CausalGraph.Create(
            saved.Variables.Select(variable => new GraphVariable(
                ids[variable.Name], variable.Name, variable.IsMeasured, variable.X, variable.Y)),
            saved.Arrows.Select(arrow => new GraphArrow(GetId(arrow.From), GetId(arrow.To), arrow.Effect)))
            .WithLines(saved.Lines ?? 0);
        var inputs = new CausalInputs
        {
            Graph = graph,
            People = saved.People ?? double.NaN,
            TargetPercent = saved.TargetPercent ?? double.NaN,
        };
        return new(Ask(inputs, saved.Cause is null ? null : GetId(saved.Cause), saved.Outcome is null ? null : GetId(saved.Outcome),
            saved.Adjusted.Select(GetId)), null);

        // The serializer refuses a null in place of a list, but not inside one.
        static bool HasNull<T>(ImmutableArray<T> values) => values.Any(value => value is null);

        int GetId(string name) => ids.TryGetValue(name, out var id)
            ? id
            : throw new ArgumentException($"It uses \"{name}\", which is not one of its variables.");
    }

    private static OpenedGraph ReadDagitty(string text)
    {
        var file = Dagitty.Read(text);
        var variables = file.Graph.Variables;
        if (variables.Count == 0)
        {
            throw new InvalidDataException("The graph in this file is empty.");
        }

        // DAGitty can place a variable anywhere. If it places all of them, keep the picture and fit it to the page.
        var isPlaced = variables.All(file.Positions.ContainsKey);
        var ids = variables.Select((variable, id) => (variable, id)).ToDictionary(pair => pair.variable, pair => pair.id);
        var (xs, ys) = (file.Positions.Values.Select(place => place.X).ToList(), file.Positions.Values.Select(place => place.Y).ToList());
        var graph = CausalGraph.Create(
            variables.Select(variable => new GraphVariable(ids[variable], variable.Id, !variable.IsLatent,
                isPlaced ? Fit(file.Positions[variable].X, xs) : 0.5, isPlaced ? Fit(file.Positions[variable].Y, ys) : 0.5)),
            variables.SelectMany(variable => file.Graph.Children(variable)
                .Select(child => new GraphArrow(ids[variable], ids[child], UsualEffect))));
        var inputs = new CausalInputs { Graph = isPlaced ? graph : graph.Arrange() };

        // One variable cannot be both ends of the question. If it is the only choice for one end, it is not a choice for the other.
        var causes = Without(file.Treatments, file.Outcomes);
        var outcomes = Without(file.Outcomes, file.Treatments);
        return new(
            Ask(inputs, GetOnly(causes), GetOnly(outcomes), file.Adjusted.Select(variable => ids[variable])),
            $"A file from DAGitty has no effects. Each arrow has an effect of {GraphText.Effect(UsualEffect)} until you change it." +
            DescribeShared(causes, file.Treatments, "outcome") + DescribeShared(outcomes, file.Outcomes, "cause") +
            AskFor("cause", causes) + (causes.Count > 1 ? " It does not give their joint effect." : "") + AskFor("outcome", outcomes));

        // The page asks about one cause and one outcome. The file does not say which of several a person means.
        int? GetOnly(IReadOnlyList<DagVariable> roles) => roles.Count == 1 ? ids[roles[0]] : null;

        static IReadOnlyList<DagVariable> Without(IReadOnlyList<DagVariable> roles, IReadOnlyList<DagVariable> others) =>
            roles.Count > 1 && others is [var other] ? [.. roles.Where(role => role != other)] : roles;

        static string DescribeShared(IReadOnlyList<DagVariable> left, IReadOnlyList<DagVariable> all, string role) =>
            left.Count == all.Count ? ""
                : $" The file has {all.Except(left).Single().Id} as a cause and as an outcome. The page takes it as the {role}.";

        static string AskFor(string role, IReadOnlyList<DagVariable> roles) => roles.Count < 2 ? ""
            : $" The file has the {role}s {GraphText.List([.. roles.Select(variable => variable.Id)])}. Choose one of them, because " +
                $"the page asks about one {role} at a time.";

        static double Fit(double place, List<double> all) =>
            all.Max() - all.Min() is > 0 and var length && double.IsFinite(length) ? (place - all.Min()) / length : 0.5;
    }

    private static CausalInputs Ask(CausalInputs inputs, int? cause, int? outcome, IEnumerable<int> adjusted)
    {
        if (cause is not null && cause == outcome)
        {
            throw new ArgumentException("The cause and the outcome are one variable.");
        }

        inputs = inputs with { Cause = cause, Outcome = outcome };
        return adjusted.Distinct().Aggregate(inputs, (result, id) => result.WithAdjusted(id, true));
    }

    internal sealed record SavedStudy(string Format, int Version, ImmutableArray<SavedVariable> Variables,
        ImmutableArray<SavedArrow> Arrows, ImmutableArray<string> Adjusted)
    {
        public string? Cause { get; init; }

        public string? Outcome { get; init; }

        public double? People { get; init; }

        public double? TargetPercent { get; init; }

        // The space that the places need, if the variables and arrows do not say it.
        public int? Lines { get; init; }
    }

    internal sealed record SavedVariable(string Name, bool IsMeasured, double X, double Y);

    internal sealed record SavedArrow(string From, string To, double Effect);

    [JsonSourceGenerationOptions(
        AllowDuplicateProperties = false,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        WriteIndented = true)]
    [JsonSerializable(typeof(SavedStudy))]
    internal sealed partial class SavedContext : JsonSerializerContext;
}
