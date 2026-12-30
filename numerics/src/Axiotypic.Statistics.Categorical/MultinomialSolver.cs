// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Categorical;

/// <summary>Maximizes the joint likelihood of all classes over one set of design columns.</summary>
/// <remarks>
/// <para>
/// The logits of profile i are C T q, for the row q of a basis of the design columns, the unknown matrix T and a matrix C whose
/// columns are orthonormal contrasts of the classes. No class is a reference here, so the choice of one cannot change the fit.
/// </para>
/// <para>
/// The basis would be orthonormal if each column were divided by a typical entry and then each row by its largest one. Without
/// that, a profile far from the others would set the basis alone, and rounding would hide the differences between the others.
/// </para>
/// <para>
/// Each step solves the least-squares problem of <see href="https://doi.org/10.1111/j.2517-6161.1984.tb01288.x">Green
/// (1984)</see>, section 2.5. The cell of class k in a profile with n trials and probabilities p has the weight n p[k]. Its
/// columns are those of class k less their mean over p. The sum of their products is the information of the profile, n
/// (diag(p) - p pᵀ) by the logits.
/// </para>
/// </remarks>
internal sealed class MultinomialSolver
{
    // The gap between one and the next larger number.
    private const double Epsilon = 1.0 / (1L << 52);

    private readonly MultinomialResponse _response;
    private readonly DesignMatrix _design;
    private readonly int[] _rows;
    private readonly CancellationToken _token;
    private readonly int _classes;
    private readonly int _columns;
    private readonly int _contrasts;
    private readonly int _width;

    // A typical entry of each design column, the largest entry of each row after dividing by it, and the matrix that makes the
    // columns orthonormal after both divisions. Both sizes are powers of two.
    private readonly double[] _scale;
    private readonly double[] _rowScale;
    private readonly double[] _rotation;
    private readonly double[] _basis;
    private readonly double[] _classBasis;

    private readonly double[] _logits;
    private readonly double[] _change;
    private readonly double[] _probabilities;
    private readonly double[] _logs;
    private readonly double[] _scores;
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
        _rowScale = new double[rows.Length];
        _rotation = new double[checked(_columns * _columns)];
        _basis = new double[checked(rows.Length * _columns)];
        _classBasis = ClassContrasts(_classes);
        var cells = checked(rows.Length * _classes);
        _logits = new double[cells];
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

    internal Outcome Prepare()
    {
        for (var j = 0; j < _columns; j++)
        {
            // The rank check has already refused a column of zeros.
            double[] sizes = [.. _rows.Select(row => Math.Abs(_design[row, j])).Where(size => size > 0).Order()];
            // Dividing by a power of two is exact.
            _scale[j] = Math.ScaleB(1, Math.ILogB(sizes[sizes.Length / 2]));
            for (var i = 0; i < _rows.Length; i++)
                _basis[(i * _columns) + j] = _design[_rows[i], j] / _scale[j];
        }

        var balanced = new double[_basis.Length];
        for (var i = 0; i < _rows.Length; i++)
        {
            var largest = Math.Abs(TensorPrimitives.MaxMagnitude(Row(i)));
            _rowScale[i] = largest == 0 ? 1 : Math.ScaleB(1, Math.ILogB(largest));
            TensorPrimitives.Divide(Row(i), _rowScale[i], balanced.AsSpan(i * _columns, _columns));
        }

        if (Factor(balanced, _rows.Length, _columns) is not { } factors)
            return Outcome.NotConverged;
        if (factors.Rank < _columns)
            return Outcome.RankDeficient;

        // Multiply the design by V / S instead of taking U, which spans its columns only up to rounding times their condition.
        // An error in V / S does no harm, but one in the product could hide a separating direction or invent one.
        var vt = factors.GetVT();
        for (var j = 0; j < _columns; j++)
        {
            for (var m = 0; m < _columns; m++)
                _rotation[(j * _columns) + m] = vt[m, j] / factors.SingularValues[m];
        }

        var product = new double[_columns];
        for (var i = 0; i < _rows.Length; i++)
        {
            _token.ThrowIfCancellationRequested();
            var row = _basis.AsSpan(i * _columns, _columns);
            for (var m = 0; m < _columns; m++)
            {
                DoubleDouble sum = 0;
                for (var j = 0; j < _columns; j++)
                    sum += (DoubleDouble)row[j] * _rotation[(j * _columns) + m];
                product[m] = sum.High;
            }

            product.CopyTo(row);
        }

        return Outcome.Converged;
    }

    /// <summary>Whether some coefficients give every row the same nonzero logit. Call after <see cref="Prepare"/>.</summary>
    internal bool ContainsConstant()
    {
        var inside = new double[_columns];
        for (var i = 0; i < _rows.Length; i++)
            TensorPrimitives.MultiplyAdd(Row(i), 1 / _rowScale[i] / _rowScale[i], inside, inside);
        double outside = 0, size = 0;
        for (var i = 0; i < _rows.Length; i++)
        {
            var rest = (1 - TensorPrimitives.Dot(Row(i), inside)) / _rowScale[i];
            outside += rest * rest;
            size += 1 / _rowScale[i] / _rowScale[i];
        }

        return Math.Sqrt(outside) <= ColumnSpace.LargestPartOutside * Math.Sqrt(size);
    }

    /// <summary>Takes scoring steps until the logits settle. Call after <see cref="Prepare"/>.</summary>
    internal Outcome Run(int maxIterations, double tolerance)
    {
        var estimate = Initial();
        var next = new double[_width];
        var direction = new double[_width];
        var deviance = Evaluate(estimate);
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
                TensorPrimitives.MultiplyAdd(direction, step, estimate, next);
                candidate = Evaluate(next);
                if (double.IsFinite(candidate) && candidate <= deviance + allowance)
                    break;
                step /= 2;
                if (step < 1e-12)
                    return Outcome.NotConverged;
            }

            (estimate, next) = (next, estimate);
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

    // The logs of the counts, each with a half added, projected on the design. The contrasts remove their mean. Dividing both
    // sides by the scale of the row makes the columns orthonormal.
    private double[] Initial()
    {
        var result = new double[_width];
        for (var i = 0; i < _rows.Length; i++)
        {
            var counts = Counts(i);
            for (var m = 0; m < _contrasts; m++)
            {
                var value = 0.0;
                for (var k = 0; k < _classes; k++)
                    value += _classBasis[(k * _contrasts) + m] * Math.Log(counts[k] + 0.5);
                var target = result.AsSpan(m * _columns, _columns);
                TensorPrimitives.MultiplyAdd(Row(i), value / _rowScale[i] / _rowScale[i], target, target);
            }
        }

        return result;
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

    // Leaves the probabilities and scores at these coefficients.
    private double Evaluate(ReadOnlySpan<double> estimate)
    {
        _token.ThrowIfCancellationRequested();
        Predict(estimate, _logits);
        if (!TensorPrimitives.IsFiniteAll<double>(_logits))
            return double.PositiveInfinity;

        // Many rows can share their logits. In a plain sum their rounding errors would add up.
        DoubleDouble deviance = 0;
        for (var i = 0; i < _rows.Length; i++)
        {
            var probabilities = _probabilities.AsSpan(i * _classes, _classes);
            var logs = _logs.AsSpan(i * _classes, _classes);
            MultinomialRow.Normalize(_logits.AsSpan(i * _classes, _classes), probabilities, logs);
            MultinomialRow.Score(Counts(i), probabilities, _scores.AsSpan(i * _classes, _classes));
            deviance += MultinomialRow.Deviance(Counts(i), _response.Trials[_rows[i]], probabilities, logs);
        }

        return deviance.High;
    }

    private bool Step(Span<double> direction)
    {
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

        if (Factor(_weighted, _working.Length, _width) is not { } factors || factors.Rank < _width)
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
        var tolerance = 32 * _width * Epsilon * Math.Abs(TensorPrimitives.MaxMagnitude(direction));
        double[]? steps = null;
        for (var i = 0; i < _rows.Length; i++)
        {
            var change = _change.AsSpan(i * _classes, _classes);
            var counts = Counts(i);
            var highest = TensorPrimitives.IndexOfMax<double>(change);
            // Do not discard opposing evidence just because a row is small.
            var slack = tolerance * Math.Abs(TensorPrimitives.MaxMagnitude(Row(i)));
            for (var k = 0; k < _classes; k++)
            {
                var opposed = change[highest] - change[k];
                if (counts[k] > 0 && opposed > slack
                    && opposed > slack + StorageError(i, k, highest, steps ??= ToDesign(direction)))
                    return false;
            }
        }

        return true;
    }

    // A value such as 2000.1 is stored rounded. That can move a profile on the boundary of a separating direction to the wrong
    // side. Returns the most that rounding each value by one unit in its last place changes the log odds of two classes.
    private double StorageError(int row, int first, int second, double[] steps)
    {
        var values = _design.RowSpan(_rows[row]);
        var error = 0.0;
        for (var j = 0; j < values.Length; j++)
        {
            // Whole numbers up to 2^53 are stored exactly.
            if (Math.Abs(values[j]) > 1L << 53 || values[j] != Math.Floor(values[j]))
                error += Math.Abs(values[j] * (steps[(first * _columns) + j] - steps[(second * _columns) + j]));
        }

        return Epsilon * error;
    }

    // The coefficients of the original columns for each class.
    private double[] ToDesign(ReadOnlySpan<double> estimate)
    {
        var result = new double[_classes * _columns];
        for (var m = 0; m < _contrasts; m++)
        {
            for (var j = 0; j < _columns; j++)
            {
                var value = TensorPrimitives.Dot(_rotation.AsSpan(j * _columns, _columns), estimate.Slice(m * _columns, _columns))
                    / _scale[j];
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
