// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

// A smallest set that separates two variables is a smallest set of vertices that cuts one from the other in the moral
// graph of their ancestors. See van der Zander, Liśkiewicz and Textor, https://doi.org/10.1016/j.artint.2018.12.006.
// Its size is the largest flow from one to the other when each observed variable carries at most one unit.
internal sealed class SeparatorSearch
{
    // Each variable has a node where flow enters, a node where it leaves and a node for its family, which is the variable
    // and its parents. The moral graph joins every two members of a family. Passing flow through the family node has the
    // same effect, without an edge for each pair.
    private const int NodesPerVariable = 3;

    private readonly Dag _graph;
    private readonly Action<DagVariable>? _expanding;
    private readonly CancellationToken _cancellationToken;

    // Edge 2v goes from the entry of variable v to its exit. The reverse of an edge has the same number with the last bit
    // flipped, and its capacity is the flow that the search can still take back.
    private readonly List<int> _targets = [];
    private readonly List<int>[] _edges;
    private readonly int[] _latentOnly;
    private readonly int[] _throughObserved;
    private readonly int[] _capacity;

    private readonly bool[] _ancestors;
    private readonly bool[] _reached;
    private readonly bool[] _stops;
    private readonly int[] _arrivedBy;
    private readonly List<int> _visited = [];
    private int _start;
    private int _end;

    public SeparatorSearch(Dag graph, Action<DagVariable>? expanding, CancellationToken cancellationToken)
    {
        _graph = graph;
        _expanding = expanding;
        _cancellationToken = cancellationToken;
        var count = graph.Variables.Count;
        var nodes = checked(NodesPerVariable * count);
        _ancestors = new bool[count];
        _reached = new bool[nodes];
        _stops = new bool[nodes];
        _arrivedBy = new int[nodes];
        _edges = new List<int>[nodes];
        for (var i = 0; i < nodes; i++)
        {
            CheckScan(i);
            _edges[i] = [];
        }

        foreach (var variable in graph.Variables)
        {
            CheckScan(variable.Index);
            Connect(Entry(variable), Exit(variable));
        }

        foreach (var child in graph.Variables)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Join(child, child);
            var parents = graph.Parents(child);
            for (var i = 0; i < parents.Count; i++)
            {
                CheckScan(i);
                Join(parents[i], child);
            }
        }

        // Each unit of flow adds at most one to an edge, and there are fewer units than variables. An edge that starts with
        // this capacity therefore never fills.
        _capacity = new int[_targets.Count];
        _latentOnly = new int[_targets.Count];
        for (var edge = 0; edge < _latentOnly.Length; edge += 2)
        {
            CheckScan(edge);
            _latentOnly[edge] = count;
        }

        _throughObserved = [.. _latentOnly];
        foreach (var variable in graph.Variables.Where(variable => !variable.IsLatent))
        {
            _latentOnly[2 * variable.Index] = 0;
            _throughObserved[2 * variable.Index] = 1;
        }
    }

    /// <summary>
    /// Returns whether some set of observed variables separates two others. This takes one search, and
    /// <see cref="FindSmallest"/> can then find a set for the pair.
    /// </summary>
    public bool CanSeparate(DagVariable first, DagVariable second)
    {
        _start = Exit(first);
        _end = Entry(second);
        MarkAncestors(first, second);
        Array.Clear(_stops);
        _stops[_end] = true;

        // If latent variables alone can carry flow, no observed set can stop it.
        _latentOnly.CopyTo(_capacity);
        return !FindsPath();
    }

    /// <summary>
    /// Finds the first in declaration order of the smallest sets of observed variables that separate a pair. The last call
    /// to <see cref="CanSeparate"/> gives the pair and must have returned true. Call this once for each such call.
    /// </summary>
    public IReadOnlyList<DagVariable> FindSmallest()
    {
        _throughObserved.CopyTo(_capacity);
        var size = 0;
        while (FindsPath())
        {
            // Send one unit along the path that the search found.
            for (var node = _end; node != _start; node = _targets[_arrivedBy[node] ^ 1])
            {
                _capacity[_arrivedBy[node]]--;
                _capacity[_arrivedBy[node] ^ 1]++;
            }

            size++;
        }

        return FirstCut(size);
    }

    private bool FindsPath()
    {
        Array.Clear(_reached);
        return ReachesStop(_start);
    }

    // The nodes on the near side of a smallest cut are a set that no remaining capacity leaves, and each such set gives a
    // smallest cut. See Picard and Queyranne, https://doi.org/10.1007/BFb0120902. The last search for flow marked the
    // smallest near side. Take each variable in turn if its entry can join the near side while its exit and the exits of
    // the variables already taken stay out.
    private IReadOnlyList<DagVariable> FirstCut(int size)
    {
        List<DagVariable> members = [];
        foreach (var variable in _graph.Variables)
        {
            if (members.Count == size)
            {
                break;
            }

            // Only a variable that is full can be in a smallest cut. This leaves out the endpoints, the latent variables and
            // every variable that is not an ancestor.
            CheckScan(variable.Index);
            var exit = Exit(variable);
            if (_capacity[2 * variable.Index] != 0 || _reached[exit])
            {
                continue;
            }

            _stops[exit] = true;
            if (ReachesStop(Entry(variable)))
            {
                _stops[exit] = false;
                foreach (var node in _visited)
                {
                    _reached[node] = false;
                }
            }
            else
            {
                members.Add(variable);
            }
        }

        return [.. members];
    }

    // Marks what the start can reach through the remaining capacity, and says whether that includes a stop. Keeps the marks
    // of earlier searches and does not look past them.
    private bool ReachesStop(int start)
    {
        _visited.Clear();
        if (_reached[start])
        {
            return false;
        }

        _reached[start] = true;
        _visited.Add(start);
        for (var next = 0; next < _visited.Count; next++)
        {
            var node = _visited[next];
            _expanding?.Invoke(_graph.Variables[node / NodesPerVariable]);
            var edges = _edges[node];
            for (var i = 0; i < edges.Count; i++)
            {
                // Every node has an edge, so this also checks once for each node.
                CheckScan(i);
                var edge = edges[i];
                var target = _targets[edge];
                if (_capacity[edge] == 0 || _reached[target] || !_ancestors[target / NodesPerVariable])
                {
                    continue;
                }

                _reached[target] = true;
                _arrivedBy[target] = edge;
                _visited.Add(target);
                if (_stops[target])
                {
                    return true;
                }
            }
        }

        return false;
    }

    private void MarkAncestors(DagVariable first, DagVariable second)
    {
        Array.Clear(_ancestors);
        _ancestors[first.Index] = _ancestors[second.Index] = true;
        for (var i = _graph.TopologicalOrder.Count - 1; i >= 0; i--)
        {
            CheckScan(i);
            var variable = _graph.TopologicalOrder[i];
            if (_ancestors[variable.Index])
            {
                var parents = _graph.Parents(variable);
                for (var j = 0; j < parents.Count; j++)
                {
                    CheckScan(j);
                    _ancestors[parents[j].Index] = true;
                }
            }
        }
    }

    private void Join(DagVariable member, DagVariable child)
    {
        Connect(Exit(member), Family(child));
        Connect(Family(child), Entry(member));
    }

    private void Connect(int from, int to)
    {
        _edges[from].Add(_targets.Count);
        _targets.Add(to);
        _edges[to].Add(_targets.Count);
        _targets.Add(from);
    }

    private static int Entry(DagVariable variable) => NodesPerVariable * variable.Index;

    private static int Exit(DagVariable variable) => NodesPerVariable * variable.Index + 1;

    private static int Family(DagVariable variable) => NodesPerVariable * variable.Index + 2;

    // A variable can have many neighbors. Also check within long scans of variables and edges.
    private void CheckScan(int index)
    {
        if ((index & 255) == 0)
        {
            _cancellationToken.ThrowIfCancellationRequested();
        }
    }
}
