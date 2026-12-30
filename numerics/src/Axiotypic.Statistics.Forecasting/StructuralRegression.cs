// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics.LinearAlgebra;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>What one setting says about a history, before the scale is known.</summary>
/// <remarks>
/// The log likelihood at scale s is <c>−(n log(2π) + LogDeterminant + m log s + Squares/s)/2</c> for n readings and
/// m = n less the number of starting values. The two forecast variances are at a scale of one.
/// </remarks>
internal readonly record struct StructuralEvidence(double LogDeterminant, double Squares, double Month, double MonthVariance,
    double Year, double YearVariance)
{
    /// <summary>Gets the log likelihood after the scale is fitted or integrated out, apart from a constant.</summary>
    internal double GetLogWeight(int degreesOfFreedom) =>
        -0.5 * (LogDeterminant + degreesOfFreedom * Math.Log(Squares));
}

/// <summary>The joint normal distribution of the future months of one setting, at a scale of one.</summary>
/// <param name="Means">The mean of each month.</param>
/// <param name="Factor">The lower triangle of a factor of their covariance, one row for each month.</param>
internal sealed record StructuralFuture(double[] Means, double[][] Factor);

/// <summary>
/// Evaluates many settings of one history. Each is a regression on the unknown starting values, with a covariance that
/// holds every later change and error.
/// </summary>
/// <remarks>
/// <para>
/// This gives the likelihood and the forecasts of <see cref="StructuralForecaster"/> at a small part of the cost, and that
/// filter is the check of this class. The regression uses contrasts between readings, which removes the starting level.
/// </para>
/// <para>
/// Neighboring readings give good contrasts if the level or the slope changes, because a contrast then holds only recent
/// changes. If both hardly change, the errors dominate, and contrasts with the first reading are the better ones. Each kind
/// loses many digits where the other is good, so the setting decides. At the fitted scale the log likelihood stays within
/// 1e-8 of the filter for up to 480 months. At a fixed scale that does not suit the series, the log likelihood can be near
/// −1e6, and the error can then reach about 2.8e-8. Nothing here uses such a scale.
/// </para>
/// <para>
/// A long gap after the first readings can leave almost nothing of the starting slope. If its effect can then hardly be told
/// from that of the season, <see cref="Evaluate"/> throws an <see cref="ArithmeticException"/>, as the filter does.
/// </para>
/// </remarks>
internal sealed class StructuralRegression
{
    internal const int YearLength = 12;

    // If this little of the effect of a starting value is its own, the log likelihood can lose more than 1e-8.
    private const double SmallestShare = 1e-7;

    private readonly bool _hasSlope;
    private readonly int _season;
    private readonly int _length;
    private readonly int[] _rows;
    private readonly double[] _values;
    private readonly Contrasts _neighbors;
    private readonly Contrasts _first;

    /// <summary>Prepares the parts that do not depend on the setting.</summary>
    /// <param name="history">Readings of ordinary size. The first must be known.</param>
    /// <param name="hasSlope">Whether the level has a slope.</param>
    /// <param name="season">The number of rows in a season, or one.</param>
    internal StructuralRegression(double[] history, bool hasSlope, int season)
    {
        _hasSlope = hasSlope;
        _season = season;
        _length = history.Length;
        _rows = [.. Enumerable.Range(0, history.Length).Where(row => !double.IsNaN(history[row]))];
        _values = Array.ConvertAll(_rows, row => history[row]);
        DegreesOfFreedom = _values.Length - 1 - StartCount;
        _neighbors = new Contrasts(this, neighbors: true);
        _first = new Contrasts(this, neighbors: false);
    }

    internal int DegreesOfFreedom { get; }

    /// <summary>Gets the number of starting values other than the level.</summary>
    private int StartCount => (_hasSlope ? 1 : 0) + _season - 1;

    internal StructuralEvidence Evaluate(StructuralShares setting)
    {
        return (UsesNeighbors(setting) ? _neighbors : _first).Evaluate(setting);
    }

    /// <summary>Gets the joint distribution of future months at a scale of one, given the starting values that fit.</summary>
    internal StructuralFuture GetFuture(StructuralShares setting, int horizon)
    {
        return (UsesNeighbors(setting) ? _neighbors : _first).GetFuture(setting, horizon);
    }

    private static bool UsesNeighbors(StructuralShares setting) => setting.Gain * setting.Gain + 2 * setting.Slope >= 0.05;

    // The number of changes of the season that two rows share, less those that move them in opposite directions. A change
    // raises its own part of the season from then on, and lowers the next part by as much.
    private int SharedSeason(int left, int right)
    {
        var early = Math.Min(left, right);
        if (_season == 1 || early <= 0)
        {
            return 0;
        }

        var lag = (Math.Max(left, right) - early) % _season;
        var same = (early + _season - 1) / _season;
        var next = early < 2 ? 0 : (early - 2 + _season) / _season;
        return (lag == 0 ? same + next : 0) - (lag == 1 ? same : 0) - (lag == _season - 1 ? next : 0);
    }

    // The effects at the first row are unknown, for its own part of the season and for each earlier part but the oldest.
    // That one is minus the sum of the others.
    private int StartingEffect(int row, int effect) =>
        ((row + effect) % _season == 0 ? 1 : 0) - ((row + _season - 1) % _season == 0 ? 1 : 0);

    // Solve Rx = b, or its transpose, in place. R holds its rows one after the other.
    private static void SolveTriangle(double[] triangle, double[] vector, bool transpose)
    {
        var size = vector.Length;
        for (var step = 0; step < size; step++)
        {
            var i = transpose ? step : size - 1 - step;
            for (var j = transpose ? 0 : i + 1; j < (transpose ? i : size); j++)
            {
                vector[i] -= (transpose ? triangle[j * size + i] : triangle[i * size + j]) * vector[j];
            }

            vector[i] /= triangle[i * size + i];
        }
    }

    /// <summary>The slope's share after each number of rows, and what it adds to the level by then.</summary>
    private readonly struct Fading
    {
        internal readonly double[] Share;
        internal readonly double[] Sum;

        internal Fading(double damping, int length)
        {
            Share = new double[length + 1];
            Sum = new double[length + 1];
            Share[0] = 1;
            for (var i = 1; i <= length; i++)
            {
                Sum[i] = Sum[i - 1] + Share[i - 1];
                Share[i] = Share[i - 1] * damping;
            }
        }

        // The effect of a change in the slope at one row on the difference between the levels of two later rows. Taking the
        // difference of the sums instead would cancel.
        internal double Response(int change, int from, int to) => change <= from
            ? Share[from - change] * Sum[to - from]
            : change < to ? Sum[to - change] : 0;
    }

    /// <summary>The fitted starting values of one setting, and what the readings leave after them.</summary>
    private sealed class Solution(CholeskyFactorization factor, QrFactorization orthogonal, double[] triangle,
        double[] coefficients, double[] rest, double logDeterminant)
    {
        internal double LogDeterminant => logDeterminant;
        internal double Squares { get; } = TensorPrimitives.SumOfSquares<double>(rest);

        /// <summary>
        /// Predicts a quantity from its covariance with each contrast and its loading on each starting value. The squares of the
        /// two vectors are the variance that the readings explain, and the variance that the starting values add.
        /// </summary>
        internal (double Mean, double[] Explained, double[] Uncertain) Project(double[] covariance, double[] loading)
        {
            var size = coefficients.Length;
            var explained = new double[covariance.Length];
            factor.SolveLower(covariance, explained);
            orthogonal.ApplyQ(explained, explained, transpose: true);
            var mean = TensorPrimitives.Dot<double>(loading, coefficients)
                + TensorPrimitives.Dot<double>(explained.AsSpan(size), rest);
            var uncertain = (double[])loading.Clone();
            SolveTriangle(triangle, uncertain, transpose: true);
            for (var start = 0; start < size; start++)
            {
                uncertain[start] -= explained[start];
            }

            return (mean, explained, uncertain);
        }
    }

    /// <summary>One way to pair the readings, with the sums that every setting shares.</summary>
    private sealed class Contrasts
    {
        private readonly StructuralRegression _owner;
        private readonly bool _neighbors;
        private readonly int _count;
        private readonly int[] _from;
        private readonly int[] _to;
        private readonly double[] _differences;
        private readonly double[] _season;
        private readonly double[][] _starts;

        // The first future month and the total of twelve, less the last or the first reading for each month.
        private readonly int _reference;
        private readonly double _referenceValue;
        private readonly double[][] _targetSeason;
        private readonly double[] _targetSeasonVariance;
        private readonly double[][] _targetStarts;

        internal Contrasts(StructuralRegression owner, bool neighbors)
        {
            _owner = owner;
            _neighbors = neighbors;
            var rows = owner._rows;
            _count = rows.Length - 1;
            _to = rows[1..];
            _from = neighbors ? rows[..^1] : new int[_count];
            _differences = new double[_count];
            _season = new double[_count * _count];
            var hasSlope = owner._hasSlope ? 1 : 0;
            _starts = new double[owner.StartCount][];
            for (var start = 0; start < _starts.Length; start++)
            {
                _starts[start] = new double[_count];
            }

            for (var i = 0; i < _count; i++)
            {
                _differences[i] = owner._values[i + 1] - owner._values[neighbors ? i : 0];
                for (var j = 0; j <= i; j++)
                {
                    _season[i * _count + j] = Shared(_from[i], _to[i], _from[j], _to[j]);
                }

                for (var effect = 0; effect < owner._season - 1; effect++)
                {
                    _starts[hasSlope + effect][i] = Starting(_from[i], _to[i], effect);
                }
            }

            _reference = neighbors ? rows[^1] : 0;
            _referenceValue = owner._values[neighbors ? ^1 : 0];
            _targetSeason = [new double[_count], new double[_count]];
            _targetSeasonVariance = new double[2];
            _targetStarts = [new double[_starts.Length], new double[_starts.Length]];
            for (var target = 0; target < 2; target++)
            {
                var months = target == 0 ? 1 : YearLength;
                for (var month = 0; month < months; month++)
                {
                    var row = owner._length + month;
                    for (var i = 0; i < _count; i++)
                    {
                        _targetSeason[target][i] += Shared(_reference, row, _from[i], _to[i]);
                    }

                    for (var other = 0; other < months; other++)
                    {
                        _targetSeasonVariance[target] += Shared(_reference, row, _reference, owner._length + other);
                    }

                    for (var effect = 0; effect < owner._season - 1; effect++)
                    {
                        _targetStarts[target][hasSlope + effect] += Starting(_reference, row, effect);
                    }
                }
            }
        }

        private int Shared(int from, int to, int otherFrom, int otherTo) =>
            _owner.SharedSeason(to, otherTo) - _owner.SharedSeason(to, otherFrom) - _owner.SharedSeason(from, otherTo)
                + _owner.SharedSeason(from, otherFrom);

        private int Starting(int from, int to, int effect) =>
            _owner.StartingEffect(to, effect) - _owner.StartingEffect(from, effect);

        internal StructuralEvidence Evaluate(StructuralShares setting)
        {
            var variances = setting.GetVariances(1);
            var fading = new Fading(setting.Damping, _owner._length + YearLength);
            var solution = Solve(variances, fading);
            var (month, monthVariance) = Predict(0);
            var (year, yearVariance) = Predict(1);
            return new StructuralEvidence(solution.LogDeterminant, solution.Squares, month, monthVariance, year, yearVariance);

            (double Mean, double Variance) Predict(int target)
            {
                var (covariance, variance, slopeStart) = CreateTarget(target, variances, fading);
                var loading = (double[])_targetStarts[target].Clone();
                if (_owner._hasSlope)
                {
                    loading[0] = slopeStart;
                }

                var (shift, explained, uncertain) = solution.Project(covariance, loading);
                variance += TensorPrimitives.SumOfSquares<double>(uncertain) - TensorPrimitives.SumOfSquares<double>(explained);
                return ((target == 0 ? 1 : YearLength) * _referenceValue + shift, variance);
            }
        }

        internal StructuralFuture GetFuture(StructuralShares setting, int horizon)
        {
            var variances = setting.GetVariances(1);
            var length = _owner._length;
            var fading = new Fading(setting.Damping, length + horizon);
            var solution = Solve(variances, fading);
            var means = new double[horizon];
            var explained = new double[horizon][];
            var uncertain = new double[horizon][];
            var responses = new double[horizon][];
            var factor = new double[horizon][];
            for (var month = 0; month < horizon; month++)
            {
                var row = length + month;
                var response = responses[month] = new double[row + 1];
                for (var change = 1; change <= row; change++)
                {
                    response[change] = fading.Response(change, _reference, row);
                }

                var covariance = new double[_count];
                for (var i = 0; i < _count; i++)
                {
                    var slopes = 0.0;
                    for (var change = 1; change < _to[i]; change++)
                    {
                        slopes += response[change] * fading.Response(change, _from[i], _to[i]);
                    }

                    covariance[i] = variances.Slope * slopes
                        + variances.Level * Math.Max(0, _to[i] - Math.Max(_from[i], _reference))
                        + variances.Season * Shared(_reference, row, _from[i], _to[i])
                        + (!_neighbors ? variances.Measurement : i == _count - 1 ? -variances.Measurement : 0);
                }

                var loading = new double[_starts.Length];
                if (_owner._hasSlope)
                {
                    loading[0] = fading.Response(0, _reference, row);
                }

                for (var effect = 0; effect < _owner._season - 1; effect++)
                {
                    loading[(_owner._hasSlope ? 1 : 0) + effect] = Starting(_reference, row, effect);
                }

                (means[month], explained[month], uncertain[month]) = solution.Project(covariance, loading);
                means[month] += _referenceValue;

                // Factor the covariance one month at a time, so that a longer horizon leaves the earlier months as they were.
                var line = factor[month] = new double[month + 1];
                for (var other = 0; other <= month; other++)
                {
                    var value = variances.Slope * TensorPrimitives.Dot<double>(response.AsSpan(0, responses[other].Length), responses[other])
                        + variances.Level * (length + other - _reference)
                        + variances.Season * Shared(_reference, row, _reference, length + other)
                        + (other == month ? 2 : 1) * variances.Measurement
                        + TensorPrimitives.Dot<double>(uncertain[month], uncertain[other])
                        - TensorPrimitives.Dot<double>(explained[month], explained[other])
                        - TensorPrimitives.Dot<double>(line.AsSpan(0, other), factor[other].AsSpan(0, other));

                    // Every month adds an error of its own, so a pivot is zero only through rounding.
                    line[other] = other == month ? Math.Sqrt(Math.Max(0, value))
                        : factor[other][other] == 0 ? 0 : value / factor[other][other];
                }
            }

            return new StructuralFuture(means, factor);
        }

        private Solution Solve(StructuralVariances variances, Fading fading)
        {
            var factor = CholeskyFactorization.Create<double>(
                new ReadOnlyTensorSpan<double>(CreateCovariance(variances, fading), [_count, _count]));
            var starts = _starts;
            if (_owner._hasSlope)
            {
                starts = [.. _starts];
                starts[0] = new double[_count];
                for (var i = 0; i < _count; i++)
                {
                    starts[0][i] = fading.Response(0, _from[i], _to[i]);
                }
            }

            // Remove the covariance from the starting values and factor what is left. Forming their normal equations instead would
            // double the digits lost when two of them have nearly the same effect, as after a long gap.
            var size = starts.Length;
            var whitened = new double[_count * size];
            var column = new double[_count];
            var lengths = new double[size];
            for (var start = 0; start < size; start++)
            {
                factor.SolveLower(starts[start], column);
                lengths[start] = TensorPrimitives.Norm<double>(column);
                for (var i = 0; i < _count; i++)
                {
                    whitened[i * size + start] = column[i];
                }
            }

            var orthogonal = QrFactorization.Create<double>(new ReadOnlyTensorSpan<double>(whitened, [_count, size]));
            var triangle = orthogonal.CopyR();
            var logDeterminant = factor.LogDeterminant();
            for (var start = 0; start < size; start++)
            {
                var pivot = Math.Abs(triangle[start * size + start]);
                if (!(pivot > SmallestShare * lengths[start]))
                {
                    throw new ArithmeticException(
                        "The history says too little about the starting slope to separate it from the season.");
                }

                logDeterminant += 2 * Math.Log(pivot);
            }

            // Subtract the fitted starting values and fit the rest again, so that no large sums of squares cancel.
            var residuals = (double[])_differences.Clone();
            var coefficients = new double[size];
            for (var pass = 0; pass < 2; pass++)
            {
                Rotate(residuals);
                var step = column[..size];
                SolveTriangle(triangle, step, transpose: false);
                for (var start = 0; start < size; start++)
                {
                    coefficients[start] += step[start];
                    TensorPrimitives.MultiplyAdd(starts[start], -step[start], residuals, residuals);
                }
            }

            // The first entries belong to the starting values. The squares of the others are what those leave.
            Rotate(residuals);
            return new Solution(factor, orthogonal, triangle, coefficients, column[size..], logDeterminant);

            void Rotate(double[] vector)
            {
                factor.SolveLower(vector, column);
                orthogonal.ApplyQ(column, column, transpose: true);
            }
        }

        private double[] CreateCovariance(StructuralVariances variances, Fading fading)
        {
            var matrix = new double[_count * _count];
            TensorPrimitives.Multiply(_season, variances.Season, matrix);
            if (_neighbors)
            {
                AddNeighbors(matrix, variances, fading);
            }
            else
            {
                AddFirst(matrix, variances, fading);
            }

            for (var i = 0; i < _count; i++)
            {
                for (var j = 0; j < i; j++)
                {
                    matrix[j * _count + i] = matrix[i * _count + j];
                }
            }

            return matrix;
        }

        private void AddNeighbors(double[] matrix, StructuralVariances variances, Fading fading)
        {
            // The changes of the slope before a contrast reach every later one in the same proportions, so each column needs
            // one sum. Every term is positive.
            var decay = fading.Share[1] * fading.Share[1];
            var before = 0.0;
            var row = 0;
            for (var j = 0; j < _count; j++)
            {
                for (; row < _from[j]; row++)
                {
                    before = before * decay + 1;
                }

                var gap = _to[j] - _from[j];
                var own = fading.Sum[gap] * fading.Sum[gap] * before;
                var carried = fading.Share[gap] * fading.Sum[gap] * before;
                for (var k = 1; k < gap; k++)
                {
                    own += fading.Sum[k] * fading.Sum[k];
                    carried += fading.Share[k] * fading.Sum[k];
                }

                matrix[j * _count + j] += variances.Slope * own + variances.Level * gap + 2 * variances.Measurement;
                for (var i = j + 1; i < _count; i++)
                {
                    matrix[i * _count + j] += variances.Slope * carried
                        * (fading.Share[_from[i] - _to[j]] * fading.Sum[_to[i] - _from[i]]);
                }

                if (j + 1 < _count)
                {
                    // Neighboring contrasts share the error of the reading between them.
                    matrix[(j + 1) * _count + j] -= variances.Measurement;
                }
            }
        }

        private void AddFirst(double[] matrix, StructuralVariances variances, Fading fading)
        {
            // Along one lag, each later pair of rows adds one product to the sum of the pair before it.
            var length = _owner._length;
            var shared = new double[length * length];
            for (var lag = 0; lag < length; lag++)
            {
                var sum = 0.0;
                for (var row = 1; row + lag < length; row++)
                {
                    sum += fading.Sum[row - 1] * fading.Sum[row - 1 + lag];
                    shared[(row + lag) * length + row] = sum;
                }
            }

            for (var i = 0; i < _count; i++)
            {
                for (var j = 0; j <= i; j++)
                {
                    matrix[i * _count + j] += variances.Slope * shared[_to[i] * length + _to[j]]
                        + variances.Level * _to[j] + (i == j ? 2 : 1) * variances.Measurement;
                }
            }
        }

        // The covariance of a target with each contrast, its variance and the effect of the starting slope.
        private (double[] Covariance, double Variance, double SlopeStart) CreateTarget(int target,
            StructuralVariances variances, Fading fading)
        {
            var months = target == 0 ? 1 : YearLength;
            var length = _owner._length;
            var end = length + months;
            var slope = new double[end];
            var level = new double[end];
            var variance = variances.Season * _targetSeasonVariance[target]
                + variances.Measurement * (months + (double)months * months);
            for (var change = 0; change < end; change++)
            {
                for (var row = length; row < end; row++)
                {
                    slope[change] += fading.Response(change, _reference, row);
                    level[change] += change > _reference && change <= row ? 1 : 0;
                }

                if (change > 0)
                {
                    variance += variances.Slope * (slope[change] * slope[change])
                        + variances.Level * (level[change] * level[change]);
                }
            }

            var covariance = new double[_count];
            for (var i = 0; i < _count; i++)
            {
                var slopes = 0.0;
                var levels = 0.0;
                for (var change = 1; change < _to[i]; change++)
                {
                    slopes += slope[change] * fading.Response(change, _from[i], _to[i]);
                }

                for (var change = _from[i] + 1; change <= _to[i]; change++)
                {
                    levels += level[change];
                }

                covariance[i] = variances.Slope * slopes + variances.Level * levels
                    + variances.Season * _targetSeason[target][i];
                if (!_neighbors)
                {
                    covariance[i] += months * variances.Measurement;
                }
                else if (i == _count - 1)
                {
                    covariance[i] -= months * variances.Measurement;
                }
            }

            return (covariance, variance, slope[0]);
        }
    }
}
