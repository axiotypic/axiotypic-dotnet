// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Visits every table of nonnegative whole counts that satisfies some equations, in lexicographic order.</summary>
/// <remarks>
/// Each cell has a smallest and a largest count. Fixing one cell changes what the equations leave for the others, so the
/// search tightens those limits after every step, and drops a step that leaves a cell no count. It keeps its own stack.
/// </remarks>
internal sealed class TableSearch
{
    private readonly EnumerationBudget _budget;
    private readonly CancellationToken _cancellationToken;
    private readonly FeasibilityProblem _problem = new([], []);
    private readonly (int Cell, long Coefficient)[][] _equations = [];
    private readonly long[] _targets = [];

    // The limits of each cell, and the least and the greatest sum of each equation within them.
    private readonly Limits _now = new(0, 0);
    private readonly List<Level> _levels = [];
    private readonly Queue<int> _changed = new();
    private readonly bool[] _isChanged = [];
    private long[] _lowest = [];
    private long[] _highest = [];
    private int _depth;
    private long _bytes;

    /// <summary>Stores the equations, unless they exceed the storage budget.</summary>
    internal TableSearch(ConditionalProblem problem, EnumerationBudget budget, CancellationToken cancellationToken)
    {
        _budget = budget;
        _cancellationToken = cancellationToken;
        cancellationToken.ThrowIfCancellationRequested();
        if (!Reserve(problem.EstimateBytes()))
            return;

        _problem = problem.CreateEquations(cancellationToken);
        _targets = _problem.Targets.ToArray();
        _now = new Limits(_problem.CellCount, _targets.Length);
        _isChanged = new bool[_targets.Length];
        var equations = new List<(int, long)>[_targets.Length];
        for (var i = 0; i < equations.Length; i++)
            equations[i] = [];
        for (var cell = 0; cell < _problem.CellCount; cell++)
        {
            foreach (var (equation, coefficient) in _problem.Cell(cell))
                equations[equation].Add((cell, coefficient));
        }

        _equations = Array.ConvertAll(equations, list => list.ToArray());
    }

    /// <summary>Gets the number of states visited: the start, and each count tried in a cell with a choice.</summary>
    internal long States { get; private set; }

    /// <summary>Gets the number of tables found.</summary>
    internal long TableCount { get; private set; }

    /// <summary>Gets why the search has no answer, or null if it is still going or has found every table.</summary>
    internal EnumerationError? Error { get; private set; }

    /// <summary>Gets the limit that stopped the search, if one did.</summary>
    internal long? Limit { get; private set; }

    /// <summary>Gets the first amount beyond the limit.</summary>
    internal long? Requested { get; private set; }

    /// <summary>Gets the smallest count of each cell that the start leaves.</summary>
    internal ReadOnlySpan<long> Lowest => _lowest;

    /// <summary>Gets the largest count of each cell that the start leaves.</summary>
    internal ReadOnlySpan<long> Highest => _highest;

    /// <summary>Gets the equations. Empty if the search stopped before it stored them.</summary>
    internal FeasibilityProblem Problem => _problem;

    /// <summary>Gets the counts of the current table. The next step overwrites them.</summary>
    internal ReadOnlySpan<long> Table => _now.Lower;

    /// <summary>Takes some of the storage budget, or stops the search if there is not enough.</summary>
    internal bool Reserve(long bytes)
    {
        if (Error is not null)
            return false;
        var requested = (long)Int128.Min((Int128)_bytes + bytes, long.MaxValue);
        if (requested > _budget.MaxWorkspaceBytes)
            return Stop(EnumerationError.WorkspaceLimit, _budget.MaxWorkspaceBytes, requested);
        _bytes = requested;
        return true;
    }

    /// <summary>Finds a largest count for every cell. Call this once, before anything that needs one.</summary>
    /// <returns>False if the search cannot go on. <see cref="Error"/> then gives the reason.</returns>
    /// <exception cref="OverflowException">A sum in some equation might not fit in Int64.</exception>
    internal bool Start()
    {
        if (Error is not null)
            return false;
        States = 1;
        if (!FindLargestCounts() || !SumEquations())
            return false;

        for (var i = 0; i < _targets.Length; i++)
            MarkChanged(i);
        if (!Tighten())
            return Stop(EnumerationError.NoTable);
        _lowest = [.. _now.Lower];
        _highest = [.. _now.Upper];
        return true;
    }

    /// <summary>Goes to the next table.</summary>
    /// <returns>False if there is none. <see cref="Error"/> then says whether the search was complete.</returns>
    /// <exception cref="OperationCanceledException">The token was canceled, even if this is the last table or the end.</exception>
    internal bool MoveNext()
    {
        _cancellationToken.ThrowIfCancellationRequested();
        // The start itself is a table if it leaves no choice.
        if (States == 1 && _depth == 0 && TableCount == 0 && Settle(0))
            return true;

        while (Error is null && _depth > 0)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            var level = _levels[_depth - 1];
            if (level.Next > level.Last)
            {
                _depth--;
                continue;
            }

            if (States == _budget.MaxStates)
                return Stop(EnumerationError.StateLimit, _budget.MaxStates, _budget.MaxStates + 1);
            States++;
            _now.CopyFrom(level.Limits);
            var count = level.Next++;
            Raise(level.Cell, count);
            Lower(level.Cell, count);
            if (Tighten() && Settle(level.Cell + 1))
                return true;
        }

        return Error is null && TableCount == 0 && Stop(EnumerationError.NoTable);
    }

    private bool Stop(EnumerationError error, long? limit = null, long? requested = null)
    {
        (Error, Limit, Requested) = (error, limit, requested);
        return false;
    }

    // An equation with positive coefficients alone limits each of its cells. Any other cell needs a combination of the
    // equations that has a positive coefficient for it.
    private bool FindLargestCounts()
    {
        var upper = _now.Upper;
        Array.Fill(upper, long.MaxValue);
        var isLimited = new bool[upper.Length];
        for (var i = 0; i < _equations.Length; i++)
        {
            if (Array.Exists(_equations[i], term => term.Coefficient < 0))
                continue;
            if (_targets[i] < 0)
                return Stop(EnumerationError.NoTable);
            foreach (var (cell, coefficient) in _equations[i])
            {
                upper[cell] = Math.Min(upper[cell], _targets[i] / coefficient);
                isLimited[cell] = true;
            }
        }

        int[] open = [.. Enumerable.Range(0, upper.Length).Where(cell => !isLimited[cell])];
        return open.Length == 0 || LimitTogether(open);
    }

    // If a change x ≥ 0 of these cells alone leaves every sum the same, it can be repeated without end. If only x = 0 does,
    // there are weights y for the equations with yᵀA > 0 in each of these cells. The solver gives one or the other.
    private bool LimitTogether(int[] open)
    {
        var options = new SupportOptions();
        if (open.Length > options.MaxCells)
            return Stop(EnumerationError.UnprovenSupport);
        if (!Reserve(SupportWorkspace.Estimate(open.Length, open.Length, [_targets.Length], options.MaxConstraints)))
            return false;

        var unchanged = _problem.Restrict(open, new long[_targets.Length]);
        var answer = new IntegerSimplex().Solve(unchanged, options, _cancellationToken);
        if (answer.Weights is { } weights && weights.Length == _targets.Length)
        {
            var sums = FeasibilityProof.CellSums(_problem, weights);
            if (Array.TrueForAll(open, cell => sums[cell].Sign > 0))
            {
                // yᵀA n = yᵀt. Move the cells that have a limit to the right, at their worst.
                var total = BigInteger.Zero;
                for (var i = 0; i < weights.Length; i++)
                    total += weights[i] * _targets[i];
                foreach (var cell in Enumerable.Range(0, sums.Length).Except(open))
                    total -= BigInteger.Min(sums[cell], 0) * _now.Upper[cell];
                if (total.Sign < 0)
                    return Stop(EnumerationError.NoTable);
                foreach (var cell in open)
                    _now.Upper[cell] = (long)BigInteger.Min(total / sums[cell], long.MaxValue);
                return true;
            }
        }

        return Stop(answer.Witness is { } witness && Array.Exists(witness, value => value.Sign > 0)
            && FeasibilityProof.IsWitness(unchanged, witness, answer.Scale)
            ? EnumerationError.InfiniteSupport : EnumerationError.UnprovenSupport);
    }

    private bool SumEquations()
    {
        for (var i = 0; i < _equations.Length; i++)
        {
            BigInteger least = 0, most = 0;
            foreach (var (cell, coefficient) in _equations[i])
            {
                var sum = (BigInteger)coefficient * _now.Upper[cell];
                if (coefficient > 0)
                    most += sum;
                else
                    least += sum;
            }

            // Every later sum and limit then fits, and so does any difference between two of them.
            if (most - least > long.MaxValue / 4)
                throw new OverflowException("A fixed sum is too large to follow with 64-bit integers.");
            if (_targets[i] < least || _targets[i] > most)
                return Stop(EnumerationError.NoTable);
            (_now.Least[i], _now.Most[i]) = ((long)least, (long)most);
        }

        return true;
    }

    // Whether every cell now has one count. If not, the first cell with a choice becomes the next level.
    private bool Settle(int first)
    {
        for (var cell = first; cell < _now.Lower.Length; cell++)
        {
            if (_now.Lower[cell] == _now.Upper[cell])
                continue;
            if (_depth == _levels.Count)
            {
                if (!Reserve(_now.Bytes))
                    return false;
                _levels.Add(new Level(new Limits(_now.Lower.Length, _targets.Length)));
            }

            var level = _levels[_depth++];
            level.Limits.CopyFrom(_now);
            (level.Cell, level.Next, level.Last) = (cell, _now.Lower[cell], _now.Upper[cell]);
            return false;
        }

        // Tightening can stop early, so check every sum. With one count in each cell, the least sum is the only one.
        if (!_now.Least.AsSpan().SequenceEqual(_targets))
            return false;
        TableCount++;
        return true;
    }

    // Apply the equations to the limits until nothing changes. False if some sum is out of reach.
    private bool Tighten()
    {
        // With coefficients other than one, the limits can converge slowly. Stopping early only makes the search longer.
        for (var visits = (8L * _targets.Length) + 64; _changed.Count > 0; visits--)
        {
            var equation = _changed.Dequeue();
            _isChanged[equation] = false;
            if (visits > 0 && !Tighten(equation))
            {
                foreach (var other in _changed)
                    _isChanged[other] = false;
                _changed.Clear();
                return false;
            }
        }

        return true;
    }

    private bool Tighten(int equation)
    {
        foreach (var (cell, coefficient) in _equations[equation])
        {
            // The room between the target and the least sum limits how far each term can rise, and the room to the greatest sum
            // how far it can fall.
            var rise = _targets[equation] - _now.Least[equation];
            var fall = _now.Most[equation] - _targets[equation];
            if (rise < 0 || fall < 0)
                return false;
            if (coefficient < 0)
                (rise, fall) = (fall, rise);
            var size = Math.Abs(coefficient);
            var upper = _now.Lower[cell] + (rise / size);
            var lower = _now.Upper[cell] - (fall / size);
            if (Math.Max(lower, _now.Lower[cell]) > Math.Min(upper, _now.Upper[cell]))
                return false;
            if (lower > _now.Lower[cell])
                Raise(cell, lower);
            if (upper < _now.Upper[cell])
                Lower(cell, upper);
        }

        return _now.Least[equation] <= _targets[equation] && _now.Most[equation] >= _targets[equation];
    }

    private void Raise(int cell, long count)
    {
        foreach (var (equation, coefficient) in _problem.Cell(cell))
        {
            var change = coefficient * (count - _now.Lower[cell]);
            if (coefficient > 0)
                _now.Least[equation] += change;
            else
                _now.Most[equation] += change;
            MarkChanged(equation);
        }

        _now.Lower[cell] = count;
    }

    private void Lower(int cell, long count)
    {
        foreach (var (equation, coefficient) in _problem.Cell(cell))
        {
            var change = coefficient * (count - _now.Upper[cell]);
            if (coefficient > 0)
                _now.Most[equation] += change;
            else
                _now.Least[equation] += change;
            MarkChanged(equation);
        }

        _now.Upper[cell] = count;
    }

    private void MarkChanged(int equation)
    {
        if (_isChanged[equation])
            return;
        _isChanged[equation] = true;
        _changed.Enqueue(equation);
    }

    private sealed class Limits(int cells, int equations)
    {
        internal long[] Lower { get; } = new long[cells];

        internal long[] Upper { get; } = new long[cells];

        internal long[] Least { get; } = new long[equations];

        internal long[] Most { get; } = new long[equations];

        internal long Bytes => (sizeof(long) * 2L * (Lower.Length + Least.Length)) + 256;

        internal void CopyFrom(Limits other)
        {
            other.Lower.CopyTo(Lower);
            other.Upper.CopyTo(Upper);
            other.Least.CopyTo(Least);
            other.Most.CopyTo(Most);
        }
    }

    /// <summary>One cell with a choice, the counts still to try and the limits before the choice.</summary>
    private sealed class Level(Limits limits)
    {
        internal Limits Limits { get; } = limits;

        internal int Cell { get; set; }

        internal long Next { get; set; }

        internal long Last { get; set; }
    }
}
