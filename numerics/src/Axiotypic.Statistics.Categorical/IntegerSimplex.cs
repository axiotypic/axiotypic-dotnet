// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;

namespace Axiotypic.Statistics.Categorical;

/// <summary>A simplex method in whole numbers, so no sign depends on rounding.</summary>
internal sealed class IntegerSimplex : IFeasibilitySolver
{
    // A fit from margins needs only the elimination step. Each independent equation costs one pivot.
    internal static bool HasConsistentTotals(FeasibilityProblem problem, int rank, CancellationToken cancellationToken)
    {
        var options = new SupportOptions { MaxConstraints = rank, MaxPivots = rank };
        try
        {
            return Check<long>();
        }
        catch (OverflowException)
        {
            return Check<BigInteger>();
        }

        bool Check<T>() where T : struct, IBinaryInteger<T>
        {
            var tableau = new Tableau<T, long>(problem, options, 0, cancellationToken);
            return tableau.SelectEquations() is null && tableau.Pivots == rank;
        }
    }

    public FeasibilityAnswer Solve(FeasibilityProblem problem, SupportOptions options, CancellationToken cancellationToken)
    {
        var pivots = 0;
        try
        {
            return Solve<long>(problem, options, ref pivots, cancellationToken);
        }
        catch (OverflowException)
        {
            // Start again with numbers of any length. The pivots so far still count.
            return Solve<BigInteger>(problem, options, ref pivots, cancellationToken);
        }
    }

    internal static FeasibilityAnswer Solve<T>(FeasibilityProblem problem, SupportOptions options, ref int pivots,
        CancellationToken cancellationToken) where T : struct, IBinaryInteger<T>
    {
        var tableau = new Tableau<T, long>(problem, options, pivots, cancellationToken);
        try
        {
            return tableau.Solve();
        }
        finally
        {
            pivots = tableau.Pivots;
        }
    }

    /// <summary>Looks for a proof that the equations have no solution.</summary>
    /// <param name="problem">The equations, with coefficients of any length.</param>
    /// <param name="budget">The work that the search can still do. Each pivot takes away its size, allowing for the length of
    /// the numbers.</param>
    /// <param name="cancellationToken">A token that can stop the search.</param>
    /// <returns>The proof, the limit that ended the search, or null if there is a solution.</returns>
    internal static FeasibilityAnswer? FindContradiction(FeasibilityProblem<BigInteger> problem, ref long budget,
        CancellationToken cancellationToken)
    {
        var options = new SupportOptions { MaxConstraints = problem.Targets.Length, MaxPivots = int.MaxValue };
        var tableau = new Tableau<BigInteger, BigInteger>(problem, options, 0, cancellationToken) { Budget = budget };
        var answer = tableau.SelectEquations() ?? tableau.FindPoint();
        budget = tableau.Budget;
        return answer;
    }

    /// <summary>The equations solved for one basic cell each, all multiplied by the same positive number.</summary>
    /// <remarks>
    /// <para>
    /// A row holds one coefficient for each cell, then its combination of the original equations, then its right-hand side.
    /// The combination turns the last row of a search into weights for a proof.
    /// </para>
    /// <para>
    /// The common multiplier is a determinant of the original coefficients. Bareiss (1968) shows that dividing by the
    /// previous one leaves no remainder. https://doi.org/10.1090/S0025-5718-1968-0226829-0
    /// </para>
    /// <para>
    /// Each search takes the first cell that improves it, and breaks ties by the first basic cell. Bland (1977) shows that
    /// this cannot cycle. https://doi.org/10.1287/moor.2.2.103
    /// </para>
    /// </remarks>
    private sealed class Tableau<T, TValue>
        where T : struct, IBinaryInteger<T>
        where TValue : struct, IBinaryInteger<TValue>
    {
        // The basic variable of a row that has no cell yet. It comes before every cell when ties are broken.
        private const int Artificial = -1;

        private readonly FeasibilityProblem<TValue> _problem;
        private readonly SupportOptions _options;
        private readonly CancellationToken _cancellationToken;
        private readonly int _cells;
        private readonly int _last;
        private readonly List<T[]> _rows = [];
        private readonly List<int> _basis = [];
        private readonly List<int> _equations = [];
        private readonly bool[] _open;
        private readonly BigInteger[] _sum;
        private T _scale = T.One;
        private BigInteger _sumScale = 1;
        private int _points;

        internal Tableau(FeasibilityProblem<TValue> problem, SupportOptions options, int pivots,
            CancellationToken cancellationToken)
        {
            _problem = problem;
            _options = options;
            _cancellationToken = cancellationToken;
            Pivots = pivots;
            _cells = problem.CellCount;
            _last = checked(_cells + Math.Min(Math.Min(_cells, problem.Targets.Length), options.MaxConstraints));
            _open = new bool[_cells];
            Array.Fill(_open, true);
            _sum = new BigInteger[_cells];
        }

        internal int Pivots { get; private set; }

        // A limit on the work in all. The number of pivots alone says little when the numbers grow long.
        internal long Budget { get; set; } = long.MaxValue;

        private bool IsSpent => Pivots == _options.MaxPivots || Budget <= 0;

        internal FeasibilityAnswer Solve() => SelectEquations() ?? FindPoint() ?? Extend();

        // Keep the equations that do not follow from earlier ones, each solved for its first cell.
        internal FeasibilityAnswer? SelectEquations()
        {
            var coefficients = new List<(int Cell, TValue Value)>[_problem.Targets.Length];
            for (var i = 0; i < coefficients.Length; i++)
                coefficients[i] = [];
            for (var cell = 0; cell < _cells; cell++)
            {
                foreach (var (equation, value) in _problem.Cell(cell))
                    coefficients[equation].Add((cell, value));
            }

            for (var equation = 0; equation < coefficients.Length; equation++)
            {
                _cancellationToken.ThrowIfCancellationRequested();
                var row = new T[_last + 1];
                foreach (var (cell, value) in coefficients[equation])
                    row[cell] = checked(row[cell] + _scale * T.CreateChecked(value));
                row[_last] = checked(_scale * T.CreateChecked(_problem.Targets[equation]));
                foreach (var (cell, value) in coefficients[equation])
                {
                    var basic = _basis.IndexOf(cell);
                    if (basic >= 0)
                        Subtract(row, T.CreateChecked(value), _rows[basic]);
                }

                var first = Array.FindIndex(row, 0, _cells, value => !T.IsZero(value));
                if (first < 0)
                {
                    if (T.IsZero(row[_last]))
                        continue;

                    // The equation follows from the others on the left, but its right-hand side differs.
                    var weights = Combination(row);
                    weights[equation] = BigInteger.CreateChecked(_scale);
                    return Contradiction(weights, T.IsPositive(row[_last]));
                }

                if (_rows.Count == _options.MaxConstraints)
                    return Stop(SupportError.ConstraintLimit);
                if (IsSpent)
                    return Stop(SupportError.PivotLimit);

                row[_cells + _rows.Count] = _scale;
                if (T.IsNegative(row[first]))
                    Negate(row);
                _rows.Add(row);
                _basis.Add(Artificial);
                _equations.Add(equation);
                Pivot(_rows.Count - 1, first);
            }

            return null;
        }

        // Add one artificial unknown to every equation with a negative basic cell, then reduce it to zero.
        internal FeasibilityAnswer? FindPoint()
        {
            var lowest = -1;
            for (var i = 0; i < _rows.Count; i++)
            {
                if (T.IsNegative(_rows[i][_last]) && (lowest < 0 || _rows[i][_last] < _rows[lowest][_last]))
                    lowest = i;
            }

            if (lowest < 0)
                return null;
            if (IsSpent)
                return Stop(SupportError.PivotLimit);

            // This pivot has the multiplier itself as its pivot element, so the multiplier stays the same.
            Pivots++;
            var pivot = _rows[lowest];
            Negate(pivot);
            for (var i = 0; i < _rows.Count; i++)
            {
                if (i != lowest && T.IsNegative(_rows[i][_last]))
                    Subtract(_rows[i], -T.One, pivot);
            }

            _basis[lowest] = Artificial;
            while (_basis[lowest] == Artificial)
            {
                var entering = Array.FindIndex(_rows[lowest], 0, _cells, value => value > T.Zero);
                // No cell can reduce it. The row then says that numbers of zero or less add up to a positive one.
                if (entering < 0)
                    return Contradiction(Combination(_rows[lowest]), positive: true);
                if (IsSpent)
                    return Stop(SupportError.PivotLimit);
                Pivot(Leaving(entering), entering);
            }

            return null;
        }

        // Increase the sum of the cells without a positive number so far, until none of them can increase.
        private FeasibilityAnswer Extend()
        {
            Record(ReadPoint());
            var objective = Objective();
            while (true)
            {
                var entering = Array.FindIndex(objective, 0, _cells, value => value > T.Zero);
                if (entering < 0)
                {
                    var weights = Combination(objective);
                    for (var i = 0; i < weights.Length; i++)
                        weights[i] = -weights[i];
                    var (witness, scale) = Witness();
                    return new FeasibilityAnswer(witness, scale, weights, null, Pivots);
                }

                if (IsSpent)
                    return Stop(SupportError.PivotLimit);

                var leaving = Leaving(entering);
                bool changed;
                if (leaving < 0)
                {
                    // Nothing limits this cell. Move by one along the direction that it opens.
                    Pivots++;
                    changed = Record(ReadPoint(entering));
                }
                else
                {
                    Pivot(leaving, entering, objective);
                    changed = Record(ReadPoint());
                }

                if (changed)
                    objective = Objective();
            }
        }

        // The basic cell that reaches zero first as another cell increases, or −1 if none does.
        private int Leaving(int entering)
        {
            var best = -1;
            for (var i = 0; i < _rows.Count; i++)
            {
                if (_rows[i][entering] <= T.Zero)
                    continue;
                if (best < 0)
                {
                    best = i;
                    continue;
                }

                var left = checked(_rows[i][_last] * _rows[best][entering]);
                var right = checked(_rows[best][_last] * _rows[i][entering]);
                if (left < right || (left == right && _basis[i] < _basis[best]))
                    best = i;
            }

            return best;
        }

        private void Pivot(int pivotRow, int entering, T[]? objective = null)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            Pivots++;
            var pivot = _rows[pivotRow];
            var element = pivot[entering];
            long digits = 1 + (Math.Max(_scale.GetShortestBitLength(), element.GetShortestBitLength()) / 64);
            Budget -= (long)_rows.Count * pivot.Length * (8 + (digits * digits));
            for (var i = 0; i < _rows.Count; i++)
            {
                if (i != pivotRow)
                    Eliminate(_rows[i], pivot, element, entering);
            }

            if (objective is not null)
                Eliminate(objective, pivot, element, entering);
            _basis[pivotRow] = entering;
            _scale = element;
        }

        private void Eliminate(T[] row, T[] pivot, T element, int entering)
        {
            var factor = row[entering];
            if (T.IsZero(factor) && element == _scale)
                return;
            for (var j = 0; j < row.Length; j++)
            {
                var value = checked(row[j] * element - factor * pivot[j]);
                row[j] = _scale == T.One ? value : value / _scale;
            }
        }

        private static void Subtract(T[] row, T factor, T[] other)
        {
            for (var j = 0; j < row.Length; j++)
                row[j] = checked(row[j] - factor * other[j]);
        }

        private static void Negate(T[] row)
        {
            for (var j = 0; j < row.Length; j++)
                row[j] = checked(-row[j]);
        }

        // The improvement in the sum of the open cells from increasing each cell.
        private T[] Objective()
        {
            var row = new T[_last + 1];
            for (var j = 0; j < _cells; j++)
            {
                if (_open[j])
                    row[j] = _scale;
            }

            for (var i = 0; i < _rows.Count; i++)
            {
                if (_open[_basis[i]])
                    Subtract(row, T.One, _rows[i]);
            }

            return row;
        }

        // The current point times the multiplier. If given, also move the entering cell by one.
        private T[] ReadPoint(int entering = -1)
        {
            var point = new T[_cells];
            for (var i = 0; i < _rows.Count; i++)
                point[_basis[i]] = entering < 0 ? _rows[i][_last] : checked(_rows[i][_last] - _rows[i][entering]);
            if (entering >= 0)
                point[entering] = _scale;
            return point;
        }

        // Add the point to the witness if it has a positive number in an open cell, and close those cells.
        private bool Record(T[] point)
        {
            var isNew = false;
            for (var j = 0; j < _cells; j++)
            {
                if (!_open[j] || T.IsZero(point[j]))
                    continue;
                _open[j] = false;
                isNew = true;
            }

            if (!isNew)
                return false;

            var scale = BigInteger.CreateChecked(_scale);
            var common = _sumScale / BigInteger.GreatestCommonDivisor(_sumScale, scale) * scale;
            var sumFactor = common / _sumScale;
            var pointFactor = common / scale;
            for (var j = 0; j < _cells; j++)
                _sum[j] = (_sum[j] * sumFactor) + (BigInteger.CreateChecked(point[j]) * pointFactor);
            _sumScale = common;
            _points++;
            return true;
        }

        // The average of the recorded points is also a solution, and it is positive wherever one of them is.
        private (BigInteger[] Witness, BigInteger Scale) Witness() => (_sum, _sumScale * Math.Max(1, _points));

        private BigInteger[] Combination(T[] row)
        {
            var weights = new BigInteger[_problem.Targets.Length];
            for (var i = 0; i < _equations.Count; i++)
                weights[_equations[i]] = BigInteger.CreateChecked(row[_cells + i]);
            return weights;
        }

        private FeasibilityAnswer Contradiction(BigInteger[] weights, bool positive)
        {
            for (var i = 0; i < weights.Length && positive; i++)
                weights[i] = -weights[i];
            return new FeasibilityAnswer(null, 1, weights, null, Pivots);
        }

        private FeasibilityAnswer Stop(SupportError error)
        {
            if (_points == 0)
                return new FeasibilityAnswer(null, 1, null, error, Pivots);
            var (witness, scale) = Witness();
            return new FeasibilityAnswer(witness, scale, null, error, Pivots);
        }
    }
}
