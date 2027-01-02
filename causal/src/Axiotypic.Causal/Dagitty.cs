// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Frozen;
using System.Diagnostics.CodeAnalysis;
using System.Text;

namespace Axiotypic.Causal;

/// <summary>A causal graph and the roles and coordinates read with it from DAGitty text.</summary>
/// <remarks>
/// The role lists are read-only and follow the order in which variables first appear. Both .NET writers preserve
/// variable declaration order and group arrows by source. Reading the text back can change the order of a variable's
/// parents and which path <see cref="Dag.EnumerateSimplePaths(DagVariable, DagVariable, int)"/> returns first.
/// DAGitty itself sorts variable names when it writes a graph. This can change the layout and how a search breaks ties.
/// </remarks>
public sealed class Dagitty
{
    internal const int MaxLength = 1_000_000;
    internal const int MaxVariables = 10_000;
    internal const int MaxArrows = 100_000;

    private readonly IReadOnlyList<DagittyVariable> _variables;

    internal Dagitty(Dag graph, IReadOnlyList<DagittyVariable> variables, IReadOnlyList<DagittyNote> notes)
    {
        Graph = graph;
        _variables = variables;
        Treatments = [.. graph.Variables.Where(v => variables[v.Index].Exposure)];
        Outcomes = [.. graph.Variables.Where(v => variables[v.Index].Outcome)];
        Adjusted = [.. graph.Variables.Where(v => variables[v.Index].Adjusted)];
        Positions = graph.Variables.Where(v => variables[v.Index].Position.HasValue)
            .ToFrozenDictionary(v => v, v => variables[v.Index].Position!.Value);
        Notes = notes;
    }

    /// <summary>Gets the graph, including isolated and latent variables.</summary>
    public Dag Graph { get; }

    /// <summary>Gets the variables marked as exposures.</summary>
    public IReadOnlyList<DagVariable> Treatments { get; }

    /// <summary>Gets the variables marked as outcomes.</summary>
    public IReadOnlyList<DagVariable> Outcomes { get; }

    /// <summary>Gets the variables marked for adjustment. The reader does not check the adjustment set.</summary>
    public IReadOnlyList<DagVariable> Adjusted { get; }

    /// <summary>Gets the last pair of coordinates given for each variable with a position.</summary>
    public IReadOnlyDictionary<DagVariable, (double X, double Y)> Positions { get; }

    /// <summary>Gets a note for each bounding box and arrow position that the reader left out.</summary>
    public IReadOnlyList<DagittyNote> Notes { get; }

    /// <summary>Reads one DAGitty <c>dag { ... }</c> block.</summary>
    /// <remarks>
    /// Accepts directed arrows, chains, groups and the variable properties latent, exposure (e), outcome (o),
    /// adjusted and pos. The limits are 1,000,000 UTF-16 code units, 10,000 variables, 100,000 arrows after
    /// expansion and 64 nested groups. A position is a quoted pair of finite decimal numbers separated by a comma.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="DagittyFormatException">
    /// The text is malformed, exceeds a limit, uses unsupported syntax or has a repeated arrow or a directed cycle.
    /// </exception>
    public static Dagitty Read(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return TryParseWithFault(text, out var document, out var fault) ? document : throw new DagittyFormatException(fault);
    }

    /// <summary>Reads one DAGitty <c>dag { ... }</c> block, in the same way as <see cref="Read"/>.</summary>
    /// <remarks>To handle invalid text without an exception, use <see cref="TryParse"/>.</remarks>
    /// <exception cref="ArgumentNullException"><paramref name="text"/> is null.</exception>
    /// <exception cref="DagittyFormatException">
    /// The text is malformed, exceeds a limit, uses unsupported syntax or has a repeated arrow or a directed cycle.
    /// </exception>
    public static Dagitty Parse(string text) => Read(text);

    /// <summary>Reads one DAGitty <c>dag { ... }</c> block and returns whether the text is valid.</summary>
    /// <param name="text">The text. Null is not valid.</param>
    /// <param name="document">The graph, roles and positions if the text is valid, otherwise null.</param>
    /// <returns>
    /// False if <paramref name="text"/> is null or if <see cref="Parse"/> would throw
    /// <see cref="DagittyFormatException"/>, otherwise true.
    /// </returns>
    /// <remarks>To find out where the text is invalid and why, use <see cref="TryParseWithFault"/>.</remarks>
    public static bool TryParse(string? text, [NotNullWhen(true)] out Dagitty? document) =>
        TryParseWithFault(text, out document, out _);

    // This is not an overload of TryParse. F# callers leave out trailing out arguments, and the compiler could not
    // then tell the two apart.

    /// <summary>
    /// Reads one DAGitty <c>dag { ... }</c> block, returns whether the text is valid and reports the fault if it is not.
    /// </summary>
    /// <param name="text">The text. Null is not valid, and its fault is at line 1, column 1.</param>
    /// <param name="document">The graph, roles and positions if the text is valid, otherwise null.</param>
    /// <param name="fault">
    /// Null if the text is valid, otherwise the fault that stopped the reader. For text that is not null, it has the
    /// location that <see cref="DagittyFormatException"/> gives.
    /// </param>
    /// <returns>
    /// False if <paramref name="text"/> is null or if <see cref="Parse"/> would throw
    /// <see cref="DagittyFormatException"/>, otherwise true.
    /// </returns>
    public static bool TryParseWithFault(string? text, [NotNullWhen(true)] out Dagitty? document,
        [NotNullWhen(false)] out DagittyFault? fault)
    {
        if (text is null)
        {
            document = null;
            fault = new DagittyFault(1, 1, "The text is null.");
            return false;
        }

        return new DagittyReader(text).TryRead(out document, out fault);
    }

    /// <summary>Writes the graph with its roles and variable positions, omitting the items in <see cref="Notes"/>.</summary>
    /// <exception cref="InvalidOperationException">The expanded text exceeds 1,000,000 UTF-16 code units.</exception>
    public string Write() => WriteGraph(Graph, _variables);

    /// <summary>Writes variables in declaration order and groups arrows by source, one arrow per line.</summary>
    /// <param name="graph">The graph to write, including latent marks but without roles or positions.</param>
    /// <param name="omitTimes">Whether to discard declared measurement times, which DAGitty cannot represent.</param>
    /// <exception cref="ArgumentNullException"><paramref name="graph"/> is null.</exception>
    /// <exception cref="ArgumentException">
    /// An ID cannot be represented, a variable has a time and <paramref name="omitTimes"/> is false, or the
    /// graph exceeds the variable or arrow limit of <see cref="Read"/>.
    /// </exception>
    /// <exception cref="InvalidOperationException">The text exceeds 1,000,000 UTF-16 code units.</exception>
    public static string Write(Dag graph, bool omitTimes = false)
    {
        ArgumentNullException.ThrowIfNull(graph);
        if (graph.Variables.Count > MaxVariables || graph.Arrows.Count > MaxArrows)
        {
            throw new ArgumentException("The graph exceeds the limit of 10,000 variables or 100,000 arrows.", nameof(graph));
        }

        if (!omitTimes && graph.Variables.Any(v => v.Time.HasValue))
        {
            throw new ArgumentException("DAGitty cannot store measurement times. Set omitTimes to true to discard them.", nameof(graph));
        }

        return WriteGraph(graph, null);
    }

    internal static bool IsBareCharacter(char ch) => char.IsAsciiLetterOrDigit(ch) || ch is '_' or '.';

    // DAGitty reserves two names. Its JavaScript lookup also treats inherited Object properties as vertices.
    internal static bool IsValidId(string id)
    {
        if (string.IsNullOrWhiteSpace(id) || id[^1] == '\\' || id is "graph" or "node" or "__proto__" or "constructor"
            or "hasOwnProperty" or "isPrototypeOf" or "propertyIsEnumerable" or "toLocaleString" or "toString" or "valueOf"
            or "__defineGetter__" or "__defineSetter__" or "__lookupGetter__" or "__lookupSetter__")
        {
            return false;
        }

        for (var i = 0; i < id.Length; i++)
        {
            if (id[i] is < ' ' or '\u007f' or '\u0085' or '\u2028' or '\u2029')
            {
                return false;
            }

            if (char.IsSurrogate(id[i]))
            {
                if (!char.IsSurrogatePair(id, i))
                {
                    return false;
                }

                i++;
            }
        }

        return true;
    }

    private static string WriteGraph(Dag graph, IReadOnlyList<DagittyVariable>? variables)
    {
        var text = new StringBuilder("dag {\n");
        var names = new string[graph.Variables.Count];
        foreach (var variable in graph.Variables)
        {
            var id = variable.Id;
            CheckLength(text.Length + (long)id.Length);
            if (!IsValidId(id))
            {
                throw new ArgumentException("A variable ID cannot be represented in DAGitty.", nameof(graph));
            }

            if (!id.All(IsBareCharacter))
            {
                CheckLength(text.Length + id.Length + id.AsSpan().Count('"') + 2);
                id = "\"" + id.Replace("\"", "\\\"", StringComparison.Ordinal) + "\"";
            }

            names[variable.Index] = id;
            text.Append(id);
            WriteProperties(text, variable.IsLatent, variables?[variable.Index]);
            text.Append('\n');
        }

        foreach (var from in graph.Variables)
        {
            foreach (var to in graph.Children(from))
            {
                // A short group can repeat a long name in thousands of arrows.
                CheckLength(text.Length + names[from.Index].Length + names[to.Index].Length + 5);
                text.Append(names[from.Index]).Append(" -> ").Append(names[to.Index]).Append('\n');
            }
        }

        CheckLength(text.Length + 2);
        return text.Append("}\n").ToString();

        static void CheckLength(long length)
        {
            if (length > MaxLength)
            {
                throw new InvalidOperationException("The DAGitty text exceeds 1,000,000 UTF-16 code units.");
            }
        }
    }

    private static void WriteProperties(StringBuilder text, bool latent, DagittyVariable? variable)
    {
        var hasProperties = false;
        if (latent)
        {
            Append("latent");
        }

        if (variable?.Exposure == true)
        {
            Append("exposure");
        }

        if (variable?.Outcome == true)
        {
            Append("outcome");
        }

        if (variable?.Adjusted == true)
        {
            Append("adjusted");
        }

        if (variable?.PositionText is { } position)
        {
            Append("pos=\"");
            text.Append(position).Append('"');
        }

        if (hasProperties)
        {
            text.Append(']');
        }

        void Append(string property)
        {
            text.Append(hasProperties ? "," : " [").Append(property);
            hasProperties = true;
        }
    }
}

// The reader can encounter a role after the first use of a variable, even after an arrow refers to it.
internal sealed class DagittyVariable(string id)
{
    public string Id { get; } = id;
    public bool Latent { get; set; }
    public bool Exposure { get; set; }
    public bool Outcome { get; set; }
    public bool Adjusted { get; set; }
    public (double X, double Y)? Position { get; set; }

    // Keep the decimal spelling. The normal round-trip format can introduce an exponent that DAGitty misreads.
    public string? PositionText { get; set; }
}
