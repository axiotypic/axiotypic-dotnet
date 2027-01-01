// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Causal;
using Axiotypic.Causal.Plot;
using Axiotypic.Drawing;
using Axiotypic.Plot;
using Axiotypic.Typography;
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

    private CausalGraph(ImmutableArray<GraphVariable> variables, ImmutableArray<GraphArrow> arrows, SizeD room) =>
        (Variables, Arrows, Room) = (variables, arrows, room);

    /// <summary>The variables, in the order in which they were added.</summary>
    public ImmutableArray<GraphVariable> Variables { get; }

    /// <summary>The arrows, in the order in which they were added.</summary>
    public ImmutableArray<GraphArrow> Arrows { get; }

    /// <summary>
    /// The smallest drawing with room for the boxes and effects, from the last <see cref="Arrange"/>. A length is 0 if every drawing
    /// is long enough. An edit does not change it, so the drawing keeps its size while a person moves a variable.
    /// </summary>
    public SizeD Room { get; }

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
        var graph = new CausalGraph([], [], default);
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

            graph = new(graph.Variables.Add(At(variable with { Name = variable.Name.Trim() }, variable.X, variable.Y)), [], default);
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
            : name.Any(char.IsControl) ? "Enter a name on one line."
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
        return (new(Variables.Add(variable), Arrows, Room), variable);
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

    /// <summary>Puts each variable where another graph has it, in a drawing of the same size.</summary>
    /// <param name="other">The other graph.</param>
    internal CausalGraph WithPlacesOf(CausalGraph other) => new(
        [.. Variables.Select(variable => other.Find(variable.Id) is { } placed ? variable with { X = placed.X, Y = placed.Y } : variable)],
        Arrows, other.Room);

    /// <summary>Asks for a drawing that is at least this large. It never gets larger than a full graph can need.</summary>
    /// <param name="width">The width.</param>
    /// <param name="height">The height.</param>
    internal CausalGraph WithRoom(double width, double height) => new(Variables, Arrows,
        new(double.Clamp(width, 0, GraphSpacing.Largest.Width), double.Clamp(height, 0, GraphSpacing.Largest.Height)));

    /// <summary>Removes a variable and its arrows.</summary>
    /// <param name="id">The variable.</param>
    public CausalGraph Remove(int id) => new(
        Variables.Remove(this[id]), Arrows.RemoveAll(arrow => arrow.From == id || arrow.To == id), Room);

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
        : new(Variables, Arrows.Add(new(from, to, Check(effect))), Room);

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
    public CausalGraph Remove(int from, int to) => new(Variables, Arrows.Remove(GetArrow(from, to)), Room);

    /// <summary>Removes every arrow to a variable, as if chance alone decided it.</summary>
    /// <param name="id">The variable.</param>
    public CausalGraph RemoveCauses(int id) => new(Variables, Arrows.RemoveAll(arrow => arrow.To == id), Room);

    /// <summary>
    /// Puts each variable below its causes, and finds the <see cref="Room"/> that they need. Axiotypic.Causal.Plot chooses the places.
    /// </summary>
    public CausalGraph Arrange()
    {
        if (Variables.Length < 2)
        {
            return Room == default ? this : new(Variables, Arrows, default);
        }

        var places = GetPlaces(ToDag());

        // The diagram keeps the variables close together. Here they get the whole space, which leaves room for the effects.
        var (left, right) = (places.Values.Min(place => place.X), places.Values.Max(place => place.X));
        var (top, bottom) = (places.Values.Min(place => place.Y), places.Values.Max(place => place.Y));
        PointD[] shares = [.. Variables.Select(variable => places[variable.Name])
            .Select(place => new PointD(Share(place.X, left, right), Share(place.Y, top, bottom)))];
        var (fitted, room) = GraphSpacing.Fit(shares);
        return new([.. Variables.Select((variable, i) => At(variable, fitted[i].X, fitted[i].Y))], Arrows, room);

        static double Share(double value, double first, double last) => last - first < 1e-6 ? 0.5 : (value - first) / (last - first);
    }

    /// <summary>The same graph for Axiotypic.Causal. The name of a variable is its identifier there.</summary>
    public Dag ToDag() => TryBuild(Arrows, out var graph, out _)
        ? graph!
        : throw new InvalidOperationException("Every edit checks the graph, so this one should be valid.");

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

    private static IReadOnlyDictionary<string, PointD> GetPlaces(Dag graph)
    {
        // The app draws the names with its own fonts. Here they only need a size, so a box can stand in for a letter that is missing.
        var usual = Figure.DefaultTextStyle(14);
        var style = new TextStyle(usual.Face, usual.Size)
        {
            FallbackFaces = usual.FallbackFaces,
            UnsupportedText = UnsupportedText.Replace,
        };
        var diagram = CausalPlot.Diagram(graph).WithLayout(DagLayout.Layered(graph).WithDirection(DiagramDirection.TopToBottom));
        try
        {
            return diagram.Layout(new(800, 800), style).Positions;
        }
        catch (InvalidOperationException)
        {
            // Only the library knows how much space long names need. Without a size, it chooses the smallest page that it finds.
            // A graph that fits on the usual page looks better there, because its layers have space to spread out.
            return diagram.Layout(style).Positions;
        }
    }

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
            variable => variable.IsMeasured ? builder.Observed(variable.Name) : builder.Latent(variable.Name));
        foreach (var arrow in arrows)
        {
            builder.Arrow(variables[arrow.From], variables[arrow.To]);
        }

        return builder.TryBuild(out graph, out faults);
    }

    private GraphArrow GetArrow(int from, int to) =>
        Find(from, to) ?? throw new KeyNotFoundException($"The graph has no arrow from {from} to {to}.");

    private CausalGraph Replace(GraphVariable variable) =>
        new([.. Variables.Select(old => old.Id == variable.Id ? variable : old)], Arrows, Room);

    private CausalGraph Replace(GraphArrow old, GraphArrow arrow) => new(Variables, Arrows.Replace(old, arrow), Room);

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
