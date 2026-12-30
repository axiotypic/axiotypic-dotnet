// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;
using Axiotypic.Statistics.Regression;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Maximizes the joint likelihood of all classes over one set of design columns.</summary>
/// <remarks>
/// <para>
/// The logits of profile i are C B x, for the row x of the design, the unknown matrix B and a matrix C whose columns are
/// orthonormal contrasts of the classes. No class is a reference here, so the choice of one cannot change the fit.
/// </para>
/// <para>
/// Each step solves the least-squares problem of <see href="https://doi.org/10.1111/j.2517-6161.1984.tb01288.x">Green
/// (1984)</see>, section 2.5. The cell of class k in a profile with n trials and probabilities p has the weight n p[k]. Its
/// columns are those of class k less their mean over p. The sum of their products is the information of the profile, n
/// (diag(p) - p pᵀ) by the logits.
/// </para>
/// <para>
/// A step does not use the design columns themselves, because they can nearly repeat each other. It uses combinations of them
/// that would be orthonormal if each row had the root of its information as a weight. They change with the weights. A profile
/// far from the others can decide a coefficient alone, or have no information left. No fixed combinations suit both cases.
/// </para>
/// </remarks>
internal sealed class MultinomialSolver
{
    // The gap between one and the next larger number.
    private const double Epsilon = 1.0 / (1L << 52);

    // The largest entry of a scaled column can be this power of two. That leaves room for the root of a count.
    private const int LargestExponent = 1000;

    // How far a step can still oppose an observation if the direction that it approaches does not.
    private const double LargestOpposition = 1e-6;

    private readonly MultinomialResponse _response;
    private readonly DesignMatrix _design;
    private readonly int[] _rows;
    private readonly CancellationToken _token;
    private readonly int _classes;
    private readonly int _columns;
    private readonly int _contrasts;
    private readonly int _width;

    // A typical entry of each design column, rounded to a power of two, and the columns divided by it.
    private readonly double[] _scale;
    private readonly double[] _scaled;

    // The combinations of the scaled columns that the current step uses, and the rows that they give.
    private readonly double[] _rotation;
    private readonly double[] _basis;
    private readonly double[] _classBasis;

    private readonly double[] _change;
    private readonly double[] _probabilities;
    private readonly double[] _logs;
    private readonly double[] _scores;
    private readonly double[] _roots;
    private readonly double[] _balanced;
    private readonly double[] _weighted;
    private readonly double[] _working;
    private readonly double[] _tailScore;

    internal MultinomialSolver(MultinomialResponse response, DesignMatrix design, int[] rows, CancellationToken token)
    {
        (_response, _design, _rows, _token) = (response, design, rows, token);
        (_classes, _columns) = (response.CategoryCount, design.ColumnCount);
        _contrasts = _classes - 1;
        _width = checked(_columns * _contrasts);
        _scale = new double[_columns];
        _scaled = new double[checked(rows.Length * _columns)];
        _rotation = new double[checked(_columns * _columns)];
        _basis = new double[_scaled.Length];
        _balanced = new double[_scaled.Length];
        _roots = new double[rows.Length];
        _classBasis = ClassContrasts(_classes);
        var cells = checked(rows.Length * _classes);
        _change = new double[cells];
        _probabilities = new double[cells];
        _logs = new double[cells];
        _scores = new double[cells];
        _weighted = new double[checked(cells * _width)];
        _working = new double[cells];
        _tailScore = new double[_width];
    }

    internal enum Outcome { Converged, RankDeficient, Separated, NotConverged }

    /// <summary>Gets the number of steps that the solver started.</summary>
    internal int Iterations { get; private set; }

    /// <summary>Gets the probability of each class in each row that the solver uses.</summary>
    internal ReadOnlySpan<double> Probabilities => _probabilities;

    /// <summary>Gets the observed less the expected counts in the same order.</summary>
    internal ReadOnlySpan<double> Scores => _scores;

    internal double Deviance { get; private set; }

    /// <summary>Gets the coefficients of each class, whose sum over the classes is zero.</summary>
    internal double[] Coefficients { get; private set; } = [];

    /// <summary>Scales the design and chooses combinations of its columns that do not depend on a far profile.</summary>
    internal Outcome Prepare()
    {
        for (var j = 0; j < _columns; j++)
        {
            // The rank check has already refused a column of zeros.
            double[] sizes = [.. _rows.Select(row => Math.Abs(_design[row, j])).Where(size => size > 0).Order()];
            // Dividing by a power of two is exact.
            _scale[j] = Math.ScaleB(1, Math.Max(Math.ILogB(sizes[sizes.Length / 2]), Math.ILogB(sizes[^1]) - LargestExponent));
            for (var i = 0; i < _rows.Length; i++)
                _scaled[(i * _columns) + j] = _design[_rows[i], j] / _scale[j];
        }

        // Divide each row with a large entry by it.
        for (var i = 0; i < _rows.Length; i++)
        {
            var largest = Math.Abs(TensorPrimitives.MaxMagnitude<double>(_scaled.AsSpan(i * _columns, _columns)));
            _roots[i] = largest > 1 ? Math.ScaleB(1, -Math.ILogB(largest)) : 1;
        }

        return SetBasis();
    }

    /// <summary>Whether some coefficients give every row the same nonzero logit. Call after <see cref="Prepare"/>.</summary>
    internal bool ContainsConstant()
    {
        // Compare the constant with the columns after multiplying both by the roots, which makes the columns orthonormal.
        var inside = new double[_columns];
        for (var i = 0; i < _rows.Length; i++)
            TensorPrimitives.MultiplyAdd(Row(i), _roots[i] * _roots[i], inside, inside);
        var outside = 0.0;
        for (var i = 0; i < _rows.Length; i++)
        {
            var rest = _roots[i] * (1 - TensorPrimitives.Dot(Row(i), inside));
            outside += rest * rest;
        }

        return Math.Sqrt(outside) <= ColumnSpace.LargestPartOutside * TensorPrimitives.Norm<double>(_roots);
    }

    /// <summary>Takes scoring steps until the logits settle. Call after <see cref="Prepare"/>.</summary>
    internal Outcome Run(int maxIterations, double tolerance)
    {
        var (estimate, logits) = Start();
        var next = new double[logits.Length];
        var direction = new double[_width];
        var deviance = Evaluate(logits);
        while (Iterations < maxIterations)
        {
            Iterations++;
            if (!double.IsFinite(deviance) || !Step(direction))
                return Outcome.NotConverged;

            Predict(direction, _change);
            var largest = LargestChange();
            var isSettled = IsSettled(tolerance);
            if (largest > 0 && Separates(direction))
                return Outcome.Separated;

            // Allow for rounding. An error of e in a logit changes the deviance by 2e times the score of its cell. A weight
            // changes by a factor of at most exp(2d) when no log odds change by more than d, so only a large step can raise
            // the exact deviance, and a large score must not hide that.
            var allowance = 1e-13 * Math.Max(1, deviance);
            if (largest <= 1)
                allowance += 1e-13 * TensorPrimitives.SumOfMagnitudes<double>(_scores);

            var step = 1.0;
            double candidate;
            while (true)
            {
                _token.ThrowIfCancellationRequested();
                TensorPrimitives.MultiplyAdd(_change, step, logits, next);
                candidate = Evaluate(next);
                if (double.IsFinite(candidate) && candidate <= deviance + allowance)
                    break;
                step /= 2;
                if (step < 1e-12)
                    return Outcome.NotConverged;
            }

            (logits, next) = (next, logits);
            TensorPrimitives.MultiplyAdd(ToColumns(direction), step, estimate, estimate);
            deviance = candidate;
            if (isSettled)
            {
                Deviance = deviance;
                Coefficients = ToDesign(estimate);
                return TensorPrimitives.IsFiniteAll<double>(Coefficients) ? Outcome.Converged : Outcome.NotConverged;
            }
        }

        return Outcome.NotConverged;
    }

    /// <summary>Gets orthonormal contrasts of the classes, by class and then by contrast.</summary>
    /// <remarks>Contrast m compares class m + 1 with the average of the classes before it.</remarks>
    private static double[] ClassContrasts(int classes)
    {
        var result = new double[classes * (classes - 1)];
        for (var m = 0; m < classes - 1; m++)
        {
            var size = Math.Sqrt((m + 1.0) * (m + 2));
            for (var k = 0; k <= m; k++)
                result[(k * (classes - 1)) + m] = -1 / size;
            result[((m + 1) * (classes - 1)) + m] = (m + 1) / size;
        }

        return result;
    }

    private ReadOnlySpan<double> Row(int i) => _basis.AsSpan(i * _columns, _columns);

    private ReadOnlySpan<int> Counts(int i) => _response.Counts.Slice(_rows[i] * _classes, _classes);

    // Chooses the combinations that are orthonormal after multiplying each row by its root. Returns a failure if the columns
    // are dependent after that.
    private Outcome SetBasis()
    {
        var sizes = new double[_columns];
        for (var i = 0; i < _rows.Length; i++)
        {
            var row = _balanced.AsSpan(i * _columns, _columns);
            TensorPrimitives.Multiply(_scaled.AsSpan(i * _columns, _columns), _roots[i], row);
            for (var j = 0; j < _columns; j++)
                sizes[j] = Math.Max(sizes[j], Math.Abs(row[j]));
        }

        for (var j = 0; j < _columns; j++)
        {
            if (!(sizes[j] > 0) || !double.IsFinite(sizes[j]))
                return Outcome.RankDeficient;
            sizes[j] = Math.ScaleB(1, Math.ILogB(sizes[j]));
        }

        for (var i = 0; i < _rows.Length; i++)
            TensorPrimitives.Divide(_balanced.AsSpan(i * _columns, _columns), sizes, _balanced.AsSpan(i * _columns, _columns));
        if (Factor(_balanced, _rows.Length, _columns) is not { } factors)
            return Outcome.NotConverged;
        if (factors.Rank < _columns)
            return Outcome.RankDeficient;

        // Multiply the columns by V / S instead of taking U, which spans them only up to rounding times their condition. An error
        // in V / S does no harm, but one in the product could hide a separating direction or invent one.
        var vt = factors.GetVT();
        for (var j = 0; j < _columns; j++)
        {
            for (var m = 0; m < _columns; m++)
                _rotation[(j * _columns) + m] = vt[m, j] / factors.SingularValues[m] / sizes[j];
        }

        for (var i = 0; i < _rows.Length; i++)
        {
            _token.ThrowIfCancellationRequested();
            var row = _scaled.AsSpan(i * _columns, _columns);
            for (var m = 0; m < _columns; m++)
            {
                DoubleDouble sum = 0;
                for (var j = 0; j < _columns; j++)
                    sum += (DoubleDouble)row[j] * _rotation[(j * _columns) + m];
                _basis[(i * _columns) + m] = sum.High;
            }
        }

        return Outcome.Converged;
    }

    // Takes the more likely of two starts. One projects the logs of the counts, each with a half added, on the columns, with
    // the roots as weights. It suits a far profile that follows the trend of the others. If it contradicts them, that start can
    // be very unlikely, and equal probabilities are better.
    private (double[] Estimate, double[] Logits) Start()
    {
        var projected = new double[_width];
        for (var i = 0; i < _rows.Length; i++)
        {
            var counts = Counts(i);
            for (var m = 0; m < _contrasts; m++)
            {
                var value = 0.0;
                for (var k = 0; k < _classes; k++)
                    value += _classBasis[(k * _contrasts) + m] * Math.Log(counts[k] + 0.5);
                var target = projected.AsSpan(m * _columns, _columns);
                TensorPrimitives.MultiplyAdd(Row(i), value * _roots[i] * _roots[i], target, target);
            }
        }

        var logits = new double[_change.Length];
        Predict(projected, logits);
        var equal = new double[logits.Length];
        return Evaluate(logits) <= Evaluate(equal) ? (ToColumns(projected), logits) : (new double[_width], equal);
    }

    private void Predict(ReadOnlySpan<double> estimate, Span<double> logits)
    {
        logits.Clear();
        for (var i = 0; i < _rows.Length; i++)
        {
            for (var m = 0; m < _contrasts; m++)
            {
                var value = TensorPrimitives.Dot(Row(i), estimate.Slice(m * _columns, _columns));
                for (var k = 0; k < _classes; k++)
                    logits[(i * _classes) + k] += _classBasis[(k * _contrasts) + m] * value;
            }
        }
    }

    // Leaves the probabilities and scores at these logits.
    private double Evaluate(ReadOnlySpan<double> logits)
    {
        _token.ThrowIfCancellationRequested();
        if (!TensorPrimitives.IsFiniteAll(logits))
            return double.PositiveInfinity;

        // Many rows can share their logits. In a plain sum their rounding errors would add up.
        DoubleDouble deviance = 0;
        for (var i = 0; i < _rows.Length; i++)
        {
            var probabilities = _probabilities.AsSpan(i * _classes, _classes);
            var logs = _logs.AsSpan(i * _classes, _classes);
            MultinomialRow.Normalize(logits.Slice(i * _classes, _classes), probabilities, logs);
            MultinomialRow.Score(Counts(i), probabilities, _scores.AsSpan(i * _classes, _classes));
            deviance += MultinomialRow.Deviance(Counts(i), _response.Trials[_rows[i]], probabilities, logs);
        }

        return deviance.High;
    }

    private bool Step(Span<double> direction)
    {
        for (var i = 0; i < _rows.Length; i++)
        {
            // The information about the logits is n times the sum of p[k] (1 - p[k]). Add the products, which do not cancel.
            var probabilities = _probabilities.AsSpan(i * _classes, _classes);
            double before = 0, products = 0;
            foreach (var probability in probabilities)
            {
                products += before * probability;
                before += probability;
            }

            _roots[i] = Math.Sqrt(2.0 * _response.Trials[_rows[i]] * products);
        }

        if (SetBasis() != Outcome.Converged)
            return false;

        Array.Clear(_tailScore);
        var centered = new double[_contrasts];
        for (var i = 0; i < _rows.Length; i++)
        {
            _token.ThrowIfCancellationRequested();
            var probabilities = _probabilities.AsSpan(i * _classes, _classes);
            var trials = _response.Trials[_rows[i]];
            for (var k = 0; k < _classes; k++)
            {
                var cell = (i * _classes) + k;
                var root = Math.Sqrt(trials * probabilities[k]);
                // A vanishing weight can coexist with a score that does not vanish. Keep that cell out of the division.
                var isTail = root < 1e-10 && Math.Abs(_scores[cell]) > root;
                _working[cell] = isTail || root == 0 ? 0 : _scores[cell] / root;
                Center(probabilities, k, centered);
                for (var m = 0; m < _contrasts; m++)
                {
                    TensorPrimitives.Multiply(Row(i), root * centered[m],
                        _weighted.AsSpan((cell * _width) + (m * _columns), _columns));
                    if (isTail)
                    {
                        var tail = _tailScore.AsSpan(m * _columns, _columns);
                        TensorPrimitives.MultiplyAdd(Row(i), _scores[cell] * centered[m], tail, tail);
                    }
                }
            }
        }

        if (!TensorPrimitives.IsFiniteAll<double>(_weighted) || Factor(_weighted, _working.Length, _width) is not { } factors
            || factors.Rank < _width)
            return false;
        factors.Solve(_working, direction);
        if (_tailScore.AsSpan().IndexOfAnyExcept(0.0) < 0)
            return true;

        // The weighted design is U S Vᵀ. Add V S⁻² Vᵀ times the remaining score.
        var vt = factors.GetVT();
        for (var j = 0; j < _width; j++)
        {
            var vector = vt.RowSpan(j);
            var size = factors.SingularValues[j];
            TensorPrimitives.MultiplyAdd(vector, TensorPrimitives.Dot(vector, _tailScore) / size / size, direction, direction);
        }

        return true;
    }

    // The contrasts of class k less their mean. Sum differences of classes, which do not cancel if p[k] is near one.
    private void Center(ReadOnlySpan<double> probabilities, int k, Span<double> centered)
    {
        centered.Clear();
        for (var l = 0; l < _classes; l++)
        {
            if (l == k)
                continue;
            for (var m = 0; m < _contrasts; m++)
                centered[m] += probabilities[l] * (_classBasis[(k * _contrasts) + m] - _classBasis[(l * _contrasts) + m]);
        }
    }

    // The largest change in the log odds of two classes in one profile.
    private double LargestChange()
    {
        var largest = 0.0;
        for (var i = 0; i < _rows.Length; i++)
        {
            largest = Math.Max(largest, Range(_change.AsSpan(i * _classes, _classes)));
        }

        return largest;
    }

    // Whether the last step changes no log odds by more than the tolerance, or by more than that share of large log odds. A
    // profile far from the others has large ones, and an absolute limit would then be less than their rounding.
    private bool IsSettled(double tolerance)
    {
        for (var i = 0; i < _rows.Length; i++)
        {
            var limit = tolerance * Math.Max(1, Range(_logs.AsSpan(i * _classes, _classes)));
            if (!(Range(_change.AsSpan(i * _classes, _classes)) <= limit))
                return false;
        }

        return true;
    }

    private static double Range(ReadOnlySpan<double> values) =>
        TensorPrimitives.Max(values) - TensorPrimitives.Min(values);

    // Along a separating direction no log probability of an observed class falls, whatever the distance, and one of them rises.
    // So every observed class must change by as much as the class that rises most. See
    // Albert and Anderson (1984), https://doi.org/10.1093/biomet/71.1.1.
    private bool Separates(ReadOnlySpan<double> direction)
    {
        var tolerance = LargestOpposition * Math.Abs(TensorPrimitives.MaxMagnitude(direction));
        // Each entry is the first class of the group of tied classes that a class belongs to.
        var ties = new int[_change.Length];
        for (var cell = 0; cell < ties.Length; cell++)
            ties[cell] = cell % _classes;
        for (var i = 0; i < _rows.Length; i++)
        {
            var change = _change.AsSpan(i * _classes, _classes);
            var counts = Counts(i);
            var highest = TensorPrimitives.IndexOfMax<double>(change);
            var slack = tolerance * Math.Abs(TensorPrimitives.MaxMagnitude(Row(i)));
            for (var k = 0; k < _classes; k++)
            {
                if (counts[k] == 0 || k == highest)
                    continue;
                if (change[highest] - change[k] > slack)
                    return false;
                Tie(ties, i, k, highest);
            }
        }

        return IsProof(ToColumns(direction), ties);
    }

    // A step only comes close to a separating direction, and rounding can make another one look like it. Require each tie to
    // be exact, by removing the part of the direction that breaks it. Then every other observed class must clearly rise. If
    // rounding hides whether one does, require a tie there too.
    private bool IsProof(double[] direction, int[] ties)
    {
        while (true)
        {
            _token.ThrowIfCancellationRequested();
            var sizes = new double[_width];
            if (RemoveBrokenTies(direction, ties, sizes) is not { } exact)
                return false;

            var largest = 0.0;
            for (var j = 0; j < _width; j++)
                largest = Math.Max(largest, Math.Abs(exact[j] * sizes[j]));
            var (rises, isComplete) = (false, true);
            for (var i = 0; i < _rows.Length; i++)
            {
                for (var cell = 0; cell < _classes * _classes; cell++)
                {
                    var (k, l) = (cell / _classes, cell % _classes);
                    if (Counts(i)[k] == 0 || ties[(i * _classes) + k] == ties[(i * _classes) + l])
                        continue;
                    double rise = 0, size = 0;
                    for (var j = 0; j < _width; j++)
                    {
                        var weight = Weight(i, k, l, j);
                        rise += weight * exact[j];
                        size += Math.Abs(weight) / sizes[j];
                    }

                    var error = 32 * _width * Epsilon * largest * size;
                    if (rise < -error)
                        return false;
                    if (rise > error)
                    {
                        rises = true;
                        continue;
                    }

                    Tie(ties, i, k, l);
                    isComplete = false;
                }
            }

            if (isComplete)
                return rises;
        }
    }

    private void Tie(int[] ties, int row, int first, int second)
    {
        var groups = ties.AsSpan(row * _classes, _classes);
        var (kept, merged) = (Math.Min(groups[first], groups[second]), Math.Max(groups[first], groups[second]));
        groups.Replace(merged, kept);
    }

    // Projects the direction on those that keep every tie. Null if there are none. The sizes make the columns of the equations
    // comparable, and the projection uses the direction times them.
    private double[]? RemoveBrokenTies(double[] direction, int[] ties, double[] sizes)
    {
        // Every class after the first of its group has one equation.
        int[] tied = [.. Enumerable.Range(0, ties.Length).Where(cell => ties[cell] != cell % _classes)];
        var equations = new double[checked(Math.Max(1, tied.Length) * _width)];
        for (var e = 0; e < tied.Length; e++)
        {
            var equation = equations.AsSpan(e * _width, _width);
            for (var j = 0; j < _width; j++)
                equation[j] = Weight(tied[e] / _classes, tied[e] % _classes, ties[tied[e]], j);
            var largest = Math.Abs(TensorPrimitives.MaxMagnitude<double>(equation));
            if (largest > 0)
                TensorPrimitives.Divide(equation, largest, equation);
            for (var j = 0; j < _width; j++)
                sizes[j] = Math.Max(sizes[j], Math.Abs(equation[j]));
        }

        for (var j = 0; j < _width; j++)
            sizes[j] = sizes[j] == 0 ? 1 : sizes[j];
        for (var i = 0; i < equations.Length; i += _width)
            TensorPrimitives.Divide(equations.AsSpan(i, _width), sizes, equations.AsSpan(i, _width));
        if (Factor(equations, equations.Length / _width, _width) is not { } factors)
            return null;

        // The factorization has its own copy of the equations.
        var rank = factors.GetRank(DesignRank.DefaultTolerance);
        if (rank == _width || CountEquations(equations, _width) > rank)
            return null;
        var exact = new double[_width];
        TensorPrimitives.Multiply(direction, sizes, exact);
        var vt = factors.GetVT();
        for (var m = 0; m < rank; m++)
        {
            var vector = vt.RowSpan(m);
            TensorPrimitives.MultiplyAdd(vector, -TensorPrimitives.Dot(vector, exact), exact, exact);
        }

        TensorPrimitives.Divide(exact, sizes, exact);
        return exact;
    }

    // Counts the independent equations by elimination, with a bound on the error of each entry. Beside a much farther profile,
    // the equation of a far one looks like a copy to the factorization, but its small entries still have all their digits.
    // Changes the equations.
    private static int CountEquations(double[] equations, int width)
    {
        var rows = equations.Length / width;
        // Each number is stored with an error of up to half a unit in its last place.
        var errors = Array.ConvertAll(equations, value => Epsilon * Math.Abs(value));
        var usedRows = new bool[rows];
        var usedColumns = new bool[width];
        for (var count = 0; ; count++)
        {
            var (pivot, share) = (-1, 0.0);
            for (var entry = 0; entry < equations.Length; entry++)
            {
                if (usedRows[entry / width] || usedColumns[entry % width] || !(Math.Abs(equations[entry]) > 32 * width * errors[entry]))
                    continue;
                // Take the largest entry whose digits are not only rounding.
                if (Math.Abs(equations[entry]) > share)
                    (pivot, share) = (entry, Math.Abs(equations[entry]));
            }

            if (pivot < 0)
                return count;
            var (pivotRow, pivotColumn) = (pivot / width, pivot % width);
            (usedRows[pivotRow], usedColumns[pivotColumn]) = (true, true);
            for (var row = 0; row < rows; row++)
            {
                var factor = equations[(row * width) + pivotColumn] / equations[pivot];
                if (usedRows[row] || factor == 0)
                    continue;
                var factorError = (errors[(row * width) + pivotColumn] + (Math.Abs(factor) * errors[pivot])) / share;
                for (var column = 0; column < width; column++)
                {
                    if (usedColumns[column])
                        continue;
                    var (entry, source) = ((row * width) + column, (pivotRow * width) + column);
                    var product = factor * equations[source];
                    errors[entry] += (Math.Abs(factor) * errors[source]) + (factorError * Math.Abs(equations[source]))
                        + (Epsilon * (Math.Abs(equations[entry]) + Math.Abs(product)));
                    equations[entry] -= product;
                }
            }
        }
    }

    // What one coordinate of a direction adds to the change in the log odds of two classes in a row.
    private double Weight(int row, int first, int second, int coordinate)
    {
        var (m, j) = (coordinate / _columns, coordinate % _columns);
        return _scaled[(row * _columns) + j]
            * (_classBasis[(first * _contrasts) + m] - _classBasis[(second * _contrasts) + m]);
    }

    // The same change in the coordinates of the scaled columns, by contrast.
    private double[] ToColumns(ReadOnlySpan<double> estimate)
    {
        var result = new double[_width];
        for (var m = 0; m < _contrasts; m++)
        {
            for (var j = 0; j < _columns; j++)
            {
                result[(m * _columns) + j] = TensorPrimitives.Dot(_rotation.AsSpan(j * _columns, _columns),
                    estimate.Slice(m * _columns, _columns));
            }
        }

        return result;
    }

    // The coefficients of the original columns for each class.
    private double[] ToDesign(ReadOnlySpan<double> estimate)
    {
        var result = new double[_classes * _columns];
        for (var m = 0; m < _contrasts; m++)
        {
            for (var j = 0; j < _columns; j++)
            {
                var value = estimate[(m * _columns) + j] / _scale[j];
                for (var k = 0; k < _classes; k++)
                    result[(k * _columns) + j] += _classBasis[(k * _contrasts) + m] * value;
            }
        }

        return result;
    }

    private SvdFactorization? Factor(double[] matrix, int rows, int columns)
    {
        _token.ThrowIfCancellationRequested();
        try
        {
            return SvdFactorization.Create(new ReadOnlyTensorSpan<double>(matrix, [rows, columns]));
        }
        catch (InvalidOperationException)
        {
            // The decomposition ran out of sweeps. Report a failed fit.
            return null;
        }
    }
}
