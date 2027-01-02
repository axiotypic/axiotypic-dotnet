// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Causal;
using Axiotypic.Causal.Plot;
using Axiotypic.Plot;
using static StudyDesigner.Core.Causal.GraphText;

namespace StudyDesigner.Core.Causal;

/// <summary>
/// What a person thinks affects what. A graph never changes. Each edit returns a new one, and refuses to make a graph with a
/// loop, two variables with one name or two arrows between the same variables.
/// </summary>
public sealed class CausalGraph
{
    /// <summary>The most variables that a graph can have. More would not fit on the page.</summary>
    public const int MostVariables = 15;

    /// <summary>The most characters in a name.</summary>
    public const int LongestName = 40;

    /// <summary>The largest effect of an arrow. A standardized effect above 1 is rare, and it needs effects that cancel.</summary>
    public const double LargestEffect = 2;

    // The narrowest drawing has space for three boxes side by side.
    private const int LongestLine = 3;

    private CausalGraph(ImmutableArray<GraphVariable> variables, ImmutableArray<GraphArrow> arrows, int lines)
    {
        (Variables, Arrows) = (variables, arrows);
        Lines = int.Max(lines, FewestLines);
    }

    /// <summary>The variables, in the order in which they were added.</summary>
    public ImmutableArray<GraphVariable> Variables { get; }

    /// <summary>The arrows, in the order in which they were added.</summary>
    public ImmutableArray<GraphArrow> Arrows { get; }

    /// <summary>
    /// How many lines of variables the drawing has space for. Only <see cref="Arrange"/> makes it smaller. If an edit did, the boxes
    /// would move together and leave no space for the arrows between them.
    /// </summary>
    internal int Lines { get; }

    /// <summary>Whether another variable fits.</summary>
    public bool HasSpace => Variables.Length < MostVariables;

    /// <summary>The variable with this identifier.</summary>
    /// <param name="id">The identifier.</param>
    /// <exception cref="KeyNotFoundException">The graph does not have the variable.</exception>
    public GraphVariable this[int id] => Find(id) ?? throw new KeyNotFoundException($"The graph has no variable {id}.");

    /// <summary>Creates a graph.</summary>
    /// <param name="variables">The variables.</param>
    /// <param name="arrows">The arrows between them.</param>
    /// <exception cref="ArgumentException">There are too many variables, or one of the parts cannot be in a graph.</exception>
    public static CausalGraph Create(IEnumerable<GraphVariable> variables, IEnumerable<GraphArrow> arrows)
    {
        ArgumentNullException.ThrowIfNull(variables);
        ArgumentNullException.ThrowIfNull(arrows);
        var graph = new CausalGraph([], [], 0);
        foreach (var variable in variables)
        {
            if (!graph.HasSpace)
            {
                throw new ArgumentException($"A graph can have up to {MostVariables} variables.", nameof(variables));
            }

            var isKnown = graph.Find(variable.Id) is not null;
            if ((isKnown ? "Two variables have one identifier." : graph.GetNameProblem(variable.Id, variable.Name)) is { } problem)
            {
                throw new ArgumentException($"{variable.Name}: {problem}", nameof(variables));
            }

            graph = new(graph.Variables.Add(At(variable with { Name = variable.Name.Trim() }, variable.X, variable.Y)), [], 0);
        }

        foreach (var arrow in arrows)
        {
            graph = graph.Find(arrow.From) is null || graph.Find(arrow.To) is null
                ? throw new ArgumentException("An arrow needs two variables of the graph.", nameof(arrows))
                : graph.Add(arrow.From, arrow.To, arrow.Effect);
        }

        return graph;
    }

    /// <summary>The variable with this identifier, or null.</summary>
    /// <param name="id">The identifier.</param>
    public GraphVariable? Find(int id) => Variables.FirstOrDefault(variable => variable.Id == id);

    /// <summary>The arrow between two variables, or null.</summary>
    /// <param name="from">The cause.</param>
    /// <param name="to">What it affects.</param>
    public GraphArrow? Find(int from, int to) => Arrows.FirstOrDefault(arrow => arrow.From == from && arrow.To == to);

    /// <summary>Why a variable cannot have a name, or null if it can.</summary>
    /// <param name="id">The variable. It does not have to be in the graph.</param>
    /// <param name="name">The name.</param>
    public string? GetNameProblem(int id, string name)
    {
        name = (name ?? "").Trim();
        return name.Length == 0 ? "Enter a name."
            : name.Length > LongestName ? $"Enter up to {LongestName} characters."
            : name.Any(letter => char.IsControl(letter) || letter is '\u2028' or '\u2029') ? "Enter a name on one line."
            : Variables.Any(other => other.Id != id && string.Equals(other.Name, name, StringComparison.OrdinalIgnoreCase))
                ? "Another variable has this name."
            : null;
    }

    /// <summary>Adds a variable with a name of its own where there is space.</summary>
    /// <exception cref="InvalidOperationException">The graph is full.</exception>
    /// <returns>The graph and the new variable.</returns>
    public (CausalGraph Graph, GraphVariable Variable) AddVariable()
    {
        if (!HasSpace)
        {
            throw new InvalidOperationException("The graph is full.");
        }

        var id = Variables.IsEmpty ? 0 : Variables.Max(variable => variable.Id) + 1;
        var name = Enumerable.Range(1, MostVariables).Select(i => i == 1 ? "New variable" : $"New variable {i}")
            .First(name => GetNameProblem(id, name) is null);
        var (x, y) = FindSpace();
        var variable = new GraphVariable(id, name, IsMeasured: true, x, y);
        return (new(Variables.Add(variable), Arrows, Lines), variable);
    }

    /// <summary>Changes a name.</summary>
    /// <param name="id">The variable.</param>
    /// <param name="name">The new name.</param>
    /// <exception cref="ArgumentException">The variable cannot have the name.</exception>
    public CausalGraph Rename(int id, string name) => GetNameProblem(id, name) is { } problem
        ? throw new ArgumentException(problem, nameof(name))
        : Replace(this[id] with { Name = name.Trim() });

    /// <summary>Says whether the study can measure a variable.</summary>
    /// <param name="id">The variable.</param>
    /// <param name="isMeasured">Whether it can.</param>
    public CausalGraph SetMeasured(int id, bool isMeasured) => Replace(this[id] with { IsMeasured = isMeasured });

    /// <summary>Moves a variable. It stays inside the graph.</summary>
    /// <param name="id">The variable.</param>
    /// <param name="x">The new place, from 0 at the left to 1 at the right.</param>
    /// <param name="y">The new place, from 0 at the top to 1 at the bottom.</param>
    public CausalGraph Move(int id, double x, double y) => Replace(At(this[id], x, y));

    /// <summary>Puts each variable where another graph has it, in a drawing of the same height.</summary>
    /// <param name="other">The other graph.</param>
    internal CausalGraph WithPlacesOf(CausalGraph other) => new(
        [.. Variables.Select(variable => other.Find(variable.Id) is { } placed ? variable with { X = placed.X, Y = placed.Y } : variable)],
        Arrows, other.Lines);

    /// <summary>Asks for space for at least this many lines. A graph never needs more than one for each variable it can have.</summary>
    /// <param name="lines">The number of lines.</param>
    internal CausalGraph WithLines(int lines) => new(Variables, Arrows, int.Min(lines, MostVariables));

    /// <summary>Removes a variable and its arrows.</summary>
    /// <param name="id">The variable.</param>
    public CausalGraph Remove(int id) => new(
        Variables.Remove(this[id]), Arrows.RemoveAll(arrow => arrow.From == id || arrow.To == id), Lines);

    /// <summary>Why the graph cannot have an arrow, or null if it can.</summary>
    /// <param name="from">The cause.</param>
    /// <param name="to">What it would affect.</param>
    public ArrowProblem? GetArrowProblem(int from, int to)
    {
        var (cause, effect) = (this[from], this[to]);
        if (from == to)
        {
            return new("An arrow needs two variables", "Nothing can affect itself.", "", []);
        }

        if (Find(from, to) is not null)
        {
            return new("This arrow is there already", $"{cause.Name} affects {InSentence(effect.Name)}.", "", []);
        }

        if (TryBuild(Arrows.Add(new(from, to, 0)), out _, out var faults))
        {
            return null;
        }

        // The library finds the loop. Start it after the new arrow, so that the new arrow is its last step.
        var loop = faults.Single(fault => fault.Code == DagFaultCode.Cycle).Variables.Select(variable => Find(variable.Id).Id).ToList();
        loop.RemoveAt(loop.Count - 1);
        var start = loop.IndexOf(to);
        int[] route = [.. loop[start..], .. loop[..start], to];
        var steps = route.Zip(route.Skip(1)).ToImmutableArray();
        var words = steps.Select((step, i) => (i == 0 ? this[step.First].Name : InSentence(this[step.First].Name))
            + (i == steps.Length - 1 ? " would affect " : " affects ") + InSentence(this[step.Second].Name));
        return new("This would make a loop", List([.. words]) + ".",
            $"A cause comes before its effect. If {InSentence(cause.Name)} changes {InSentence(effect.Name)} later on, add the later " +
            "one as its own variable.", steps);
    }

    /// <summary>Adds an arrow.</summary>
    /// <param name="from">The cause.</param>
    /// <param name="to">What it affects.</param>
    /// <param name="effect">The effect in standard deviations.</param>
    /// <exception cref="ArgumentException">The graph cannot have the arrow.</exception>
    public CausalGraph Add(int from, int to, double effect) => GetArrowProblem(from, to) is { } problem
        ? throw new ArgumentException($"{problem.Title}. {problem.Message}", nameof(to))
        : new(Variables, Arrows.Add(new(from, to, Check(effect))), Lines);

    /// <summary>Changes the effect of an arrow.</summary>
    /// <param name="from">The cause.</param>
    /// <param name="to">What it affects.</param>
    /// <param name="effect">The new effect in standard deviations.</param>
    public CausalGraph SetEffect(int from, int to, double effect) => Replace(GetArrow(from, to), new(from, to, Check(effect)));

    /// <summary>Why an arrow cannot join two other variables, or null if it can.</summary>
    /// <param name="arrow">An arrow of the graph.</param>
    /// <param name="from">The new cause.</param>
    /// <param name="to">What it would affect.</param>
    public ArrowProblem? GetReconnectProblem(GraphArrow arrow, int from, int to)
    {
        ArgumentNullException.ThrowIfNull(arrow);
        return Remove(arrow.From, arrow.To).GetArrowProblem(from, to);
    }

    /// <summary>Lets an arrow join two other variables, or turns it round. It keeps its effect.</summary>
    /// <param name="arrow">An arrow of the graph.</param>
    /// <param name="from">The new cause.</param>
    /// <param name="to">What it affects now.</param>
    /// <exception cref="ArgumentException">The arrow cannot join them.</exception>
    public CausalGraph Reconnect(GraphArrow arrow, int from, int to) => GetReconnectProblem(arrow, from, to) is { } problem
        ? throw new ArgumentException($"{problem.Title}. {problem.Message}", nameof(to))
        : Replace(arrow, new(from, to, arrow.Effect));

    /// <summary>Removes an arrow.</summary>
    /// <param name="from">The cause.</param>
    /// <param name="to">What it affects.</param>
    public CausalGraph Remove(int from, int to) => new(Variables, Arrows.Remove(GetArrow(from, to)), Lines);

    /// <summary>Removes every arrow to a variable, as if chance alone decided it.</summary>
    /// <param name="id">The variable.</param>
    public CausalGraph RemoveCauses(int id) => new(Variables, Arrows.RemoveAll(arrow => arrow.To == id), Lines);

    /// <summary>Puts each variable below its causes. Axiotypic.Causal.Plot chooses the places.</summary>
    public CausalGraph Arrange()
    {
        if (Variables.Length < 2)
        {
            return Lines == FewestLines ? this : new(Variables, Arrows, 0);
        }

        // Only the places matter here, so each variable gets the same short label. A real name can be too wide for a page, or have
        // letters that the font lacks.
        var graph = ToDag();
        var diagram = CausalPlot.Diagram(graph).WithLayout(DagLayout.Layered(graph).WithDirection(DiagramDirection.TopToBottom));
        var places = graph.Variables.Aggregate(diagram, (labeled, variable) => labeled.WithLabel(variable, "X"))
            .Layout(Figure.DefaultTextStyle(14)).Positions;

        // The diagram keeps the variables close together. Here they get the whole space, which leaves room for the effects. A row that
        // is too long for the space becomes several lines. No arrow joins two variables of one row, so causes stay above effects.
        var (left, right) = (places.Values.Min(place => place.X), places.Values.Max(place => place.X));
        var lines = Variables.GroupBy(variable => double.Round(places[variable.Name].Y, 3)).OrderBy(row => row.Key)
            .SelectMany(row => Split([.. row.OrderBy(variable => places[variable.Name].X)])).ToList();
        var arranged = lines.SelectMany((line, i) =>
                line.Zip(MoveApart([.. line.Select(variable => Share(places[variable.Name].X, left, right))]),
                    (variable, x) => At(variable, x, Share(i, 0, lines.Count - 1))))
            .ToDictionary(variable => variable.Id);
        return new([.. Variables.Select(variable => arranged[variable.Id])], Arrows, 0);

        static double Share(double value, double first, double last) => last - first < 1e-6 ? 0.5 : (value - first) / (last - first);

        // Neighbors go to different lines, so that each line has the whole width.
        static IEnumerable<List<GraphVariable>> Split(List<GraphVariable> row)
        {
            var count = (row.Count + LongestLine - 1) / LongestLine;
            return Enumerable.Range(0, count).Select(line => row.Where((_, i) => i % count == line).ToList());
        }

        // Moves the variables of a line to the right until their boxes have space, and back to the left if that is too far.
        static double[] MoveApart(double[] line)
        {
            for (var i = 1; i < line.Length; i++)
            {
                line[i] = double.Max(line[i], line[i - 1] + GraphDrawing.SmallestStep);
            }

            for (var i = line.Length - 1; i >= 0; i--)
            {
                line[i] = double.Min(line[i], 1 - ((line.Length - 1 - i) * GraphDrawing.SmallestStep));
            }

            return line;
        }
    }

    /// <summary>The same graph for Axiotypic.Causal. The name of a variable is its identifier there.</summary>
    public Dag ToDag() => TryBuild(Arrows, out var graph, out _)
        ? graph!
        : throw new InvalidOperationException("Every edit checks the graph, so this one should be valid.");

    /// <summary>The lines that this graph has space for without an earlier edit. A person gets some space to move the variables.</summary>
    internal int FewestLines => int.Max(MostLines, 5 + int.Clamp(Variables.Length - 7, 0, 3));

    /// <summary>
    /// The most lines that <see cref="Arrange"/> can need. It has a row for each variable of the longest path, and a row of more than
    /// three variables becomes several lines.
    /// </summary>
    internal int MostLines
    {
        get
        {
            // A row of n variables becomes at most (n + 2) / 3 lines. This adds that up over the rows.
            var rows = new Dictionary<int, int>();
            return (Variables.Length + ((LongestLine - 1) * Variables.Select(variable => GetRow(variable.Id)).DefaultIfEmpty().Max())) / LongestLine;

            int GetRow(int id)
            {
                if (!rows.TryGetValue(id, out var row))
                {
                    row = 1 + Arrows.Where(arrow => arrow.To == id).Select(arrow => GetRow(arrow.From)).DefaultIfEmpty().Max();
                    rows.Add(id, row);
                }

                return row;
            }
        }
    }

    /// <summary>The variable with this name.</summary>
    internal GraphVariable Find(string name) => Variables.First(variable => variable.Name == name);

    /// <summary>Whether a variable follows from another one along the arrows.</summary>
    /// <param name="id">The later variable.</param>
    /// <param name="source">The earlier variable.</param>
    /// <param name="without">Ignores the paths through this variable.</param>
    internal bool Follows(int id, int source, int? without = null)
    {
        var reached = new HashSet<int> { source };
        var next = new Queue<int>([source]);
        while (next.TryDequeue(out var from))
        {
            foreach (var arrow in Arrows.Where(arrow => arrow.From == from && arrow.To != without && reached.Add(arrow.To)))
            {
                next.Enqueue(arrow.To);
            }
        }

        return id != source && reached.Contains(id);
    }

    /// <summary>How much one variable changes if another is set one standard deviation higher.</summary>
    /// <param name="from">The variable that is set.</param>
    /// <param name="to">The variable that may change.</param>
    internal double GetEffect(int from, int to)
    {
        var effects = new Dictionary<int, double> { [from] = 1 };
        return Get(to);

        // A graph has no loops and few variables, so this ends soon.
        double Get(int id)
        {
            if (!effects.TryGetValue(id, out var effect))
            {
                effect = Arrows.Where(arrow => arrow.To == id).Sum(arrow => arrow.Effect * Get(arrow.From));
                effects.Add(id, effect);
            }

            return effect;
        }
    }

    /// <summary>The variables between two others: those that carry an effect of the first to the second.</summary>
    /// <param name="from">The first variable.</param>
    /// <param name="to">The second variable.</param>
    internal IEnumerable<GraphVariable> GetBetween(int from, int to) =>
        Variables.Where(variable => Follows(variable.Id, from) && Follows(to, variable.Id));

    private static GraphVariable At(GraphVariable variable, double x, double y) =>
        variable with { X = Inside(x), Y = Inside(y) };

    private static double Inside(double share) => double.IsNaN(share) ? 0.5 : double.Clamp(share, 0, 1);

    private static double Check(double effect) => double.Abs(effect) <= LargestEffect
        ? effect
        : throw new ArgumentOutOfRangeException(nameof(effect), effect, $"Enter a number from {-LargestEffect} to {LargestEffect}.");

    private bool TryBuild(ImmutableArray<GraphArrow> arrows, out Dag? graph, out IReadOnlyList<DagFault> faults)
    {
        var builder = new DagBuilder();
        var variables = Variables.ToDictionary(variable => variable.Id,
            variable => variable.IsMeasured ? builder.AddObservedVariable(variable.Name) : builder.AddLatentVariable(variable.Name));
        foreach (var arrow in arrows)
        {
            builder.AddArrow(variables[arrow.From], variables[arrow.To]);
        }

        return builder.TryBuild(out graph, out faults);
    }

    private GraphArrow GetArrow(int from, int to) =>
        Find(from, to) ?? throw new KeyNotFoundException($"The graph has no arrow from {from} to {to}.");

    private CausalGraph Replace(GraphVariable variable) =>
        new([.. Variables.Select(old => old.Id == variable.Id ? variable : old)], Arrows, Lines);

    private CausalGraph Replace(GraphArrow old, GraphArrow arrow) => new(Variables, Arrows.Replace(old, arrow), Lines);

    // The place that is farthest from every variable. The page is wider than it is high, so a step across counts for more.
    private (double X, double Y) FindSpace() => (
        from x in Grid.Between(0, 1, 9)
        from y in Grid.Between(0, 1, 9)
        let distance = Variables.IsEmpty
            ? -double.Hypot(x - 0.5, y - 0.5)
            : Variables.Min(variable => double.Hypot(1.6 * (x - variable.X), y - variable.Y))
        orderby distance descending
        select (x, y)).First();
}
