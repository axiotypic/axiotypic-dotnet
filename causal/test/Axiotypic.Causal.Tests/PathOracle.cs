// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

/// <summary>
/// Applies each definition to every simple path between two variables. In a complete graph the internal variables can
/// occur in any order, so use graphs of at most eight variables.
/// </summary>
internal sealed class PathOracle
{
    private readonly int _count;
    private readonly bool[][] _arrows;
    private readonly List<int[]>[][] _paths;
    private readonly int[] _descendants;

    public PathOracle(GraphRecord graph)
    {
        _count = graph.Variables.Count;
        Assert.InRange(_count, 0, 8);
        _arrows = [.. Enumerable.Range(0, _count).Select(_ => new bool[_count])];

        foreach (var arrow in graph.Arrows)
        {
            _arrows[graph.IndexOf(arrow.From)][graph.IndexOf(arrow.To)] = true;
        }

        _paths = [.. Enumerable.Range(0, _count).Select(_ => new List<int[]>[_count])];
        _descendants = new int[_count];

        for (var first = 0; first < _count; first++)
        {
            _descendants[first] = 1 << first;

            for (var last = 0; last < _count; last++)
            {
                if (first == last)
                {
                    continue;
                }

                List<int[]> paths = [];
                Extend([first], last, paths);
                _paths[first][last] = paths;

                if (paths.Any(IsDirected))
                {
                    _descendants[first] |= 1 << last;
                }
            }
        }
    }

    /// <summary>
    /// Gets each path between two different variables that visits no variable twice. A path can follow an arrow in either
    /// direction.
    /// </summary>
    public IReadOnlyList<int[]> Paths(int first, int last)
    {
        return _paths[first][last];
    }

    /// <summary>Gets the variables that a directed path from this one reaches, and the variable itself.</summary>
    public int DescendantsAndSelf(int variable)
    {
        return _descendants[variable];
    }

    /// <summary>Says whether the graph declares this directed arrow.</summary>
    public bool HasArrow(int from, int to) => _arrows[from][to];

    /// <summary>Says whether every arrow on a path points toward its end.</summary>
    public bool IsDirected(int[] path)
    {
        return Enumerable.Range(1, path.Length - 1).All(i => _arrows[path[i - 1]][path[i]]);
    }

    /// <summary>
    /// Says whether a path is open given a set. Each collider inside it must be in the set or have a descendant there, and
    /// no other variable inside it may be in the set.
    /// </summary>
    public bool IsOpen(int[] path, int given)
    {
        for (var i = 1; i < path.Length - 1; i++)
        {
            var isCollider = _arrows[path[i - 1]][path[i]] && _arrows[path[i + 1]][path[i]];
            var isOpen = isCollider ? (_descendants[path[i]] & given) != 0 : (given & (1 << path[i])) == 0;

            if (!isOpen)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Says whether no path between two variables is open given a set, which must hold neither of them.</summary>
    public bool AreSeparated(int first, int second, int given)
    {
        RequireDisjoint(first, second, given);
        return !_paths[first][second].Any(path => IsOpen(path, given));
    }

    /// <summary>
    /// Says whether a set meets the adjustment criterion for the total effect of one variable on another. The set must
    /// hold neither of them.
    /// </summary>
    /// <remarks>
    /// The definition is from Shpitser, VanderWeele and Robins (2010), https://arxiv.org/abs/1203.3515. A causal path is
    /// a directed path from the treatment to the outcome. The set may hold no variable that is on a causal path after the
    /// treatment, and no descendant of one. It must leave no path open that is not causal.
    /// </remarks>
    public bool IsValidAdjustment(int treatment, int outcome, int set)
    {
        RequireDisjoint(treatment, outcome, set);
        var forbidden = _paths[treatment][outcome]
            .Where(IsDirected)
            .SelectMany(path => path.Skip(1))
            .Aggregate(0, (members, variable) => members | _descendants[variable]);

        return (set & forbidden) == 0
            && !_paths[treatment][outcome].Any(path => !IsDirected(path) && IsOpen(path, set));
    }

    /// <summary>Lists every counterexample to each of the three front-door conditions, in definition order.</summary>
    public (int[][] Bypasses, int[][] FromTreatment, int[][] ToOutcome) FrontDoorFailures(int treatment, int outcome, int set)
    {
        RequireDisjoint(treatment, outcome, set);
        var members = GraphRecord.Members(set).ToArray();
        bool Outside(int v) => (set & (1 << v)) == 0;

        // A proper back-door path from the set cannot pass through another member.
        return (
            [.. Paths(treatment, outcome).Where(path => IsDirected(path) && path.All(Outside))],
            [.. members.SelectMany(m => Paths(treatment, m))
                .Where(path => HasArrow(path[1], treatment) && IsOpen(path, 0))],
            [.. members.SelectMany(m => Paths(m, outcome))
                .Where(path => HasArrow(path[1], path[0]) && path.Skip(1).All(Outside) && IsOpen(path, 1 << treatment))]);
    }

    private static void RequireDisjoint(int first, int second, int set)
    {
        ArgumentOutOfRangeException.ThrowIfEqual(first, second);
        ArgumentOutOfRangeException.ThrowIfNotEqual(set & ((1 << first) | (1 << second)), 0, nameof(set));
    }

    private void Extend(int[] path, int last, List<int[]> found)
    {
        for (var next = 0; next < _count; next++)
        {
            if ((!_arrows[path[^1]][next] && !_arrows[next][path[^1]]) || path.Contains(next))
            {
                continue;
            }

            int[] longer = [.. path, next];

            if (next == last)
            {
                found.Add(longer);
            }
            else
            {
                Extend(longer, last, found);
            }
        }
    }
}
