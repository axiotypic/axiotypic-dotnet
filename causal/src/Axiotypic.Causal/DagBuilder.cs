// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Diagnostics.CodeAnalysis;

namespace Axiotypic.Causal;

/// <summary>Collects variable and arrow declarations for a directed acyclic graph.</summary>
/// <remarks>
/// The methods that add a variable or an arrow refuse only null. <see cref="Build"/> and <see cref="TryBuild"/> check the
/// declarations, so a single call can report independent faults. A successful build saves the current declarations. After a
/// failed build, <see cref="DagFault.Variables"/> names the declarations at fault. Call <see cref="DiscardChanges"/> to
/// resume editing from the last successful build. Previously built graphs never change.
/// </remarks>
public sealed class DagBuilder
{
    private readonly List<DagVariable> _variables = [];
    private readonly List<DagArrow> _arrows = [];
    private int _savedVariables;
    private int _savedArrows;

    /// <summary>Adds an observed variable and returns its handle.</summary>
    /// <param name="id">A nonblank ID unique to this builder under ordinal, case-sensitive comparison.</param>
    /// <param name="time">Optional measurement order. An arrow may join equal times or omit either time.</param>
    /// <remarks>
    /// This method accepts a blank ID and one that another variable has. The next build reports them as
    /// <see cref="DagFaultCode.EmptyId"/> and <see cref="DagFaultCode.DuplicateId"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is null. The call adds nothing.</exception>
    public DagVariable AddObservedVariable(string id, int? time = null) => Declare(id, false, time);

    /// <summary>Adds a latent variable and returns its handle.</summary>
    /// <param name="id">A nonblank ID unique to this builder under ordinal, case-sensitive comparison.</param>
    /// <param name="time">Optional measurement order. An arrow may join equal times or omit either time.</param>
    /// <remarks>
    /// This method accepts a blank ID and one that another variable has. The next build reports them as
    /// <see cref="DagFaultCode.EmptyId"/> and <see cref="DagFaultCode.DuplicateId"/>.
    /// </remarks>
    /// <exception cref="ArgumentNullException"><paramref name="id"/> is null. The call adds nothing.</exception>
    public DagVariable AddLatentVariable(string id, int? time = null) => Declare(id, true, time);

    /// <summary>Adds an arrow from a cause to a direct effect.</summary>
    /// <param name="from">The cause, a variable of this builder.</param>
    /// <param name="to">The direct effect, a variable of this builder.</param>
    /// <remarks>
    /// This method accepts an arrow that is not valid. The next build checks the arrows. The fault is
    /// <see cref="DagFaultCode.ForeignHandle"/> for a variable of another builder or a discarded one,
    /// <see cref="DagFaultCode.SelfLoop"/> for an arrow from a variable to itself,
    /// <see cref="DagFaultCode.DuplicateArrow"/> for a repeated arrow, <see cref="DagFaultCode.TimeOrder"/> for an arrow to an
    /// earlier measurement, and <see cref="DagFaultCode.Cycle"/> for arrows that lead from a variable back to itself. A build
    /// reports at most one cycle, even if there are several.
    /// </remarks>
    /// <exception cref="ArgumentNullException">An endpoint is null. The call adds nothing.</exception>
    public void AddArrow(DagVariable from, DagVariable to)
    {
        ArgumentNullException.ThrowIfNull(from);
        ArgumentNullException.ThrowIfNull(to);
        _arrows.Add(new(from, to));
    }

    /// <summary>
    /// Discards declarations since the last successful build, or all declarations if none succeeded.
    /// Handles to discarded variables are no longer valid.
    /// </summary>
    public void DiscardChanges()
    {
        _variables.RemoveRange(_savedVariables, _variables.Count - _savedVariables);
        _arrows.RemoveRange(_savedArrows, _arrows.Count - _savedArrows);
    }

    /// <summary>Returns an immutable snapshot of the graph and saves the declarations.</summary>
    /// <exception cref="DagBuildException">Validation found one or more faults.</exception>
    public Dag Build() => TryBuild(out var dag, out var faults) ? dag : throw new DagBuildException(faults);

    /// <summary>Checks every declaration and returns whether a snapshot was built and saved.</summary>
    /// <param name="dag">The immutable snapshot on success, otherwise null.</param>
    /// <param name="faults">All independent faults, including at most one directed cycle. Empty on success.</param>
    public bool TryBuild([NotNullWhen(true)] out Dag? dag, out IReadOnlyList<DagFault> faults)
    {
        List<DagFault> errors = [];
        HashSet<string> ids = new(_variables.Count, StringComparer.Ordinal);
        foreach (var variable in _variables)
        {
            if (string.IsNullOrWhiteSpace(variable.Id))
            {
                errors.Add(new(DagFaultCode.EmptyId, [variable]));
            }
            else if (!ids.Add(variable.Id))
            {
                errors.Add(new(DagFaultCode.DuplicateId, [variable]));
            }
        }

        var parents = new List<DagVariable>?[_variables.Count];
        var children = new List<DagVariable>?[_variables.Count];
        HashSet<DagArrow> edges = new(_arrows.Count);
        foreach (var arrow in _arrows)
        {
            var (from, to) = arrow;
            if (!from.BelongsTo(_variables) || !to.BelongsTo(_variables))
            {
                errors.Add(new(DagFaultCode.ForeignHandle, [from, to]));
                continue;
            }

            if (from == to)
            {
                errors.Add(new(DagFaultCode.SelfLoop, [from, to]));
                continue;
            }

            if (!edges.Add(arrow))
            {
                errors.Add(new(DagFaultCode.DuplicateArrow, [from, to]));
                continue;
            }

            // A backward arrow can also participate in a cycle. Keep it for the independent structural check.
            if (from.Time > to.Time)
            {
                errors.Add(new(DagFaultCode.TimeOrder, [from, to]));
            }

            (parents[to.Index] ??= []).Add(from);
            (children[from.Index] ??= []).Add(to);
        }

        var incoming = Freeze(parents);
        var outgoing = Freeze(children);
        var order = Sort(incoming, outgoing, errors);
        faults = [.. errors];
        if (errors.Count != 0)
        {
            dag = null;
            return false;
        }

        dag = new([.. _variables], incoming, outgoing, order, [.. _arrows]);
        _savedVariables = _variables.Count;
        _savedArrows = _arrows.Count;
        return true;
    }

    private DagVariable Declare(string id, bool isLatent, int? time)
    {
        ArgumentNullException.ThrowIfNull(id);
        var variable = new DagVariable(_variables.Count, id, isLatent, time);
        _variables.Add(variable);
        return variable;
    }

    private static IReadOnlyList<DagVariable>[] Freeze(List<DagVariable>?[] lists)
    {
        return Array.ConvertAll<List<DagVariable>?, IReadOnlyList<DagVariable>>(lists,
            list => list is null ? [] : [.. list]);
    }

    // Kahn's algorithm (https://doi.org/10.1145/368996.369025). Use the output as the queue of ready variables.
    private IReadOnlyList<DagVariable> Sort(IReadOnlyList<DagVariable>[] parents, IReadOnlyList<DagVariable>[] children,
        List<DagFault> errors)
    {
        var remaining = Array.ConvertAll(parents, list => list.Count);
        List<DagVariable> order = new(_variables.Count);
        foreach (var variable in _variables)
        {
            if (remaining[variable.Index] == 0)
            {
                order.Add(variable);
            }
        }

        for (var i = 0; i < order.Count; i++)
        {
            var adjacent = children[order[i].Index];
            for (var j = 0; j < adjacent.Count; j++)
            {
                var child = adjacent[j];
                if (--remaining[child.Index] == 0)
                {
                    order.Add(child);
                }
            }
        }

        if (order.Count != _variables.Count)
        {
            errors.Add(new(DagFaultCode.Cycle, FindCycle(children, remaining)));
        }

        return [.. order];
    }

    private IReadOnlyList<DagVariable> FindCycle(IReadOnlyList<DagVariable>[] children, int[] remaining)
    {
        // A positive depth records a variable on the current DFS path. Zero remaining parents also marks a
        // completed search, so a branch leading out of a cycle is visited only once.
        var depth = new int[_variables.Count];
        List<DagVariable> path = [];
        var next = new int[_variables.Count];
        foreach (var root in _variables)
        {
            if (remaining[root.Index] == 0)
            {
                continue;
            }

            path.Add(root);
            while (path.Count > 0)
            {
                var index = path[^1].Index;
                depth[index] = path.Count;
                if (next[index] == children[index].Count)
                {
                    remaining[index] = 0;
                    path.RemoveAt(path.Count - 1);
                    continue;
                }

                var child = children[index][next[index]++];
                if (remaining[child.Index] == 0)
                {
                    continue;
                }

                if (depth[child.Index] > 0)
                {
                    return [.. path.Skip(depth[child.Index] - 1), child];
                }

                path.Add(child);
            }
        }

        throw new InvalidOperationException("The unsorted graph must contain a cycle.");
    }
}
