// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

// Checks the standard deviations of a Laplace fit against the likelihood without the approximation. The model has one or two
// deviations u and v for each row, each with a standard normal distribution. The linear predictor of a row is
//
//     offset + x'b + a u + c v,
//
// where a and c are the products of its local columns and the factor of their covariance. The check finds the best coefficients b
// for the fitted factor. Then it makes one standard deviation smaller, keeps the correlation, finds the best coefficients again,
// and compares the two likelihoods. Both use the best size of the other standard deviation, to a step of the same size. For a fixed
// factor the log likelihood is concave in b, because it is the log of an integral of a log-concave function (Prékopa 1973). So
// Newton's method finds the only peak.
//
// The inner deviation u belongs to the grouping with the most levels. Given the outer deviations v, each group has an integral of
// its own over u. There are three cases for v.
//
// - The rows have no second deviation.
// - Each inner group has only one v, as for a slope or for groups inside other groups. Then each v has an integral of its own too.
// - The groupings cross, so an inner group links several v, and their integral does not split. The Laplace approximation replaces
//   this integral only. It is better there than for the whole model, because each v usually has more rows than each u. But its
//   error can still decide the answer. So the check makes the comparison in two ways, which choose b differently. One takes the b of
//   the highest joint density of the data and v, and the other the b of the highest likelihood. There is an answer only if both
//   agree. The first usually finds too large a value but gives more false warnings. The second has part of the error of the fit, so
//   it misses many.
internal sealed class LaplaceCheck
{
    // An estimate is too large if a value this many times smaller is more likely.
    private const double Ratio = 1.25;

    // The log likelihood of the smaller value must be higher by more than this. With two deviations, the other one moves only in
    // steps, so a small difference means nothing.
    private const double SmallestGain = 1e-6;
    private const double SmallestGainOfTwo = 1e-3;

    // The most steps of this factor that the other standard deviation of a row can move.
    private const int MostSteps = 20;

    // The integrals use the trapezoidal rule. For an analytic integrand, its error falls exponentially with the inverse of the step.
    // The first limit is a part of a standard deviation, which is enough for a normal density. The logistic and exponential
    // functions need the two other limits, on the change of the linear predictor in a step. The rule adds terms on each side of the
    // peak until the log of one is far below the peak, by the drop. The integrand is log-concave, so the rest is negligible. The
    // last value allows for the error of the log of each integral. If a model needs integrals inside integrals, the coarse rule
    // decides unless its error could change the answer.
    private static readonly Rule s_fine = new(Step: 0.8, LogitStep: 1, LogStep: 0.4, Drop: 25, Error: 1e-9);
    private static readonly Rule s_coarse = new(Step: 1.4, LogitStep: 1.75, LogStep: 0.7, Drop: 14, Error: 1e-3);

    // The work is the number of terms times the rows of each, with an allowance for the coefficients. The check does not evaluate a
    // likelihood that needs more than the larger of the first two limits, or crossed groupings with too many coefficients and outer
    // deviations.
    private const double MostWork = 1e7;
    private const double MostWorkPerRow = 2000;
    private const int MostUnknowns = 1000;

    // The accuracy of the likelihood that a crossed model maximizes.
    private const double ProfileError = 1e-5;

    // The log determinant for a crossed model changes in proportion to the distance from the peak, and the density only to its square.
    // So this limit is the square of the accuracy. The other value allows for the error of the integrals at one point, which changes
    // a little with the start of the search for their peaks.
    private const double PeakError = ProfileError * ProfileError;
    private const double PeakRounding = 1e-4;

    private readonly RegressionSpec _spec;
    private readonly int _n;
    private readonly int _p;
    private readonly double[] _columns;
    private readonly double[] _factors;
    private readonly (double[] Values, int[] Levels, int Count)[] _deviations;

    // The position of the inner and the outer deviation in _deviations. The outer one is -1 if there is none.
    private readonly int _inner;
    private readonly int _outer = -1;
    private readonly double[] _innerLoadings;
    private readonly double[] _outerLoadings;

    // The rows of each inner group, and the outer levels that they have. For each row, the position of its level in that list.
    private readonly int[][] _groups;
    private readonly int[][] _touched;
    private readonly int[] _positions;

    // The inner groups of each outer level, or null if the groupings cross.
    private readonly int[][]? _units;

    private readonly double[] _peaks;
    private readonly double[] _outerPeaks;
    private readonly double[] _eta;
    private readonly double[] _linear;
    private readonly double[] _gradient;
    private readonly double[] _information;
    private Rule _rule = s_fine;

    // The derivatives of one inner group, and the buffers for them. The columns are those of b and then the outer levels.
    private readonly double[] _mean;
    private readonly double[] _curvature;
    private readonly double[] _nodeScores;
    private readonly double[] _rowScores;
    private readonly double[] _rowInformation;
    private readonly double[] _atPeak;

    // For crossed groupings, C is the inverse of the negative second derivatives with respect to v. If it is not null, a pass also
    // sets the derivatives of a trace, which are twice those of minus half the log determinant.
    private double[]? _inverse;
    private readonly double[] _traces;
    private readonly double[] _groupTraces;
    private readonly double[] _products;
    private double _traceSum;

    // The population design has orthonormal columns, so the units and the location of a predictor do not matter.
    private LaplaceCheck(MixedModelFit fit, PopulationColumns population, bool startsWithSecond = false)
    {
        _spec = fit.Specification;
        (_n, _p) = (_spec.Response.Count, _spec.Design.ColumnCount);
        _columns = new double[_n * _p];
        for (var j = 0; j < _p; j++)
        {
            var column = population[j];
            for (var i = 0; i < _n; i++)
            {
                _columns[i * _p + j] = column[i];
            }
        }

        _factors = fit.Factors.ToArray();
        _deviations = [.. _spec.Varying.SelectMany(block =>
        {
            var codes = block.Groups.Codes.ToArray();
            var active = codes.Distinct().Order().Select((code, level) => (code, level)).ToDictionary(t => t.code, t => t.level);
            int[] levels = [.. codes.Select(code => active[code])];
            return Enumerable.Range(0, block.Design.ColumnCount).Select(j =>
                ((double[])[.. Enumerable.Range(0, _n).Select(i => block.Design[i, j])], levels, active.Count));
        })];

        // A deviation without any effect needs no integral.
        var (first, second) = Load(_factors);
        var hasFirst = first.AsSpan().ContainsAnyExcept(0.0);
        var hasSecond = second.AsSpan().ContainsAnyExcept(0.0);
        _inner = hasSecond && (!hasFirst || _deviations[1].Count > _deviations[0].Count
            || (startsWithSecond && _deviations[1].Count == _deviations[0].Count)) ? 1 : 0;
        if (hasFirst && hasSecond)
        {
            _outer = 1 - _inner;
        }

        (_innerLoadings, _outerLoadings) = (new double[_n], new double[_n]);
        _groups = Rows(_deviations[_inner].Levels);
        _positions = new int[_n];
        _touched = [.. _groups.Select(rows =>
        {
            if (_outer < 0)
            {
                return [];
            }

            int[] levels = [.. rows.Select(i => _deviations[_outer].Levels[i]).Distinct()];
            foreach (var i in rows)
            {
                _positions[i] = Array.IndexOf(levels, _deviations[_outer].Levels[i]);
            }

            return levels;
        })];
        var outerCount = _outer < 0 ? 0 : _deviations[_outer].Count;
        if (_outer >= 0 && _touched.All(levels => levels.Length == 1))
        {
            _units = Rows([.. _touched.Select(levels => levels[0])]);
        }

        IsCrossed = _outer >= 0 && _units is null;
        _peaks = new double[_groups.Length];
        _outerPeaks = new double[outerCount];
        Start(fit);
        (_eta, _linear) = (new double[_n], new double[_n]);
        var unknowns = _p + (IsCrossed ? outerCount : 0);
        _gradient = new double[unknowns];
        _information = new double[unknowns <= MostUnknowns ? unknowns * unknowns : 0];
        var width = _p + _touched.Max(levels => levels.Length);
        (_mean, _nodeScores) = (new double[width], new double[width]);
        (_traces, _groupTraces, _products) = (new double[unknowns], new double[width], new double[width]);
        _curvature = new double[unknowns <= MostUnknowns ? width * width : 0];
        var most = _groups.Max(rows => rows.Length);
        (_rowScores, _rowInformation, _atPeak) = (new double[most], new double[most], new double[most]);

        static int[][] Rows(int[] levels) =>
            [.. Enumerable.Range(0, levels.Length).GroupBy(i => levels[i]).OrderBy(rows => rows.Key).Select(rows => rows.ToArray())];
    }

    private bool IsCrossed { get; }

    // For crossed groupings, whether b is the one of the highest joint density.
    private bool _usesJointPeak;

    /// <summary>Whether a smaller standard deviation is more likely, for each deviation in the order of the blocks and their columns.
    /// Null if the model has more than two deviations in each row, or if the calculation fails or needs too much work.</summary>
    internal static bool?[]? PreferSmallerDeviations(MixedModelFit fit)
    {
        var count = fit.DeviationCount;
        if (count > 2)
        {
            return null;
        }

        if (!fit.Factors.ContainsAnyExcept(0.0))
        {
            return [.. Enumerable.Repeat<bool?>(false, count)];
        }

        var population = new PopulationColumns(fit.Specification.Design, dimension: 0);
        var check = new LaplaceCheck(fit, population);
        var found = check.Decide(fit, population, usesJointPeak: false);
        if (found is null || !check.IsCrossed)
        {
            return found;
        }

        Combine(check);
        if (check._deviations[0].Count == check._deviations[1].Count)
        {
            // Either grouping can be the inner one. The answer must not depend on the order of the blocks.
            var other = new LaplaceCheck(fit, population, startsWithSecond: true);
            Combine(other);
            Keep(other.Decide(fit, population, usesJointPeak: false)!);
        }

        return found;

        void Combine(LaplaceCheck one) => Keep(one.Decide(fit, population, usesJointPeak: true)!);

        void Keep(bool?[] others)
        {
            for (var d = 0; d < found.Length; d++)
            {
                found[d] = found[d] == others[d] ? found[d] : null;
            }
        }
    }

    // Returns null only if there are too many unknowns.
    private bool?[]? Decide(MixedModelFit fit, PopulationColumns population, bool usesJointPeak)
    {
        _usesJointPeak = usesJointPeak;
        var count = _deviations.Length;
        var result = new bool?[count];
        if (_gradient.Length > MostUnknowns)
        {
            return null;
        }

        var unknowns = new double[_gradient.Length];
        population.Rotate(fit.Coefficients.AsReadOnlySpan()).CopyTo(unknowns, 0);
        if (IsCrossed)
        {
            _outerPeaks.CopyTo(unknowns, _p);
        }

        var values = new Dictionary<(int, int), double?>();
        var isActive = Enumerable.Range(0, count).Select(d => Parameters(d).Any(t => _factors[t] != 0)).ToArray();

        // With very large deviations, the integrals need too much work. Then the check starts from smaller ones. If the likelihood
        // still increases below them, the estimate is too large. Otherwise there is no answer.
        _rule = _units is null ? s_fine : s_coarse;
        var start = 0;
        while (!CanStart(start))
        {
            if (++start > MostSteps)
            {
                Array.Fill(result, null);
                return result;
            }
        }

        for (var d = 0; d < count; d++)
        {
            result[d] = isActive[d] ? Compare(d) : false;
        }

        if (result.Contains(null) && start == 0 && _rule == s_coarse)
        {
            _rule = s_fine;
            values.Clear();
            for (var d = 0; d < count && CanStart(0); d++)
            {
                result[d] ??= Compare(d);
            }
        }

        return result;

        // The other deviation can then move up by a step.
        bool CanStart(int steps) => IsFeasible(Scale(-steps, -steps))
            && (count == 1 || (IsFeasible(Scale(1 - steps, -steps)) && IsFeasible(Scale(-steps, 1 - steps))));

        double[] Scale(int first, int second)
        {
            var factors = _factors.ToArray();
            for (var d = 0; d < count; d++)
            {
                foreach (var t in Parameters(d))
                {
                    factors[t] *= Math.Pow(Ratio, d == 0 ? first : second);
                }
            }

            return factors;
        }

        // Whether the smaller deviation is more likely, or null if the calculation does not decide it.
        bool? Compare(int deviation)
        {
            var error = _rule == s_coarse ? s_coarse.Error * _groups.Length : count == 1 ? SmallestGain : SmallestGainOfTwo;
            if (Evaluate(-start, -start) is not { } here || Profile(deviation, -start - 1) is not { } smaller)
            {
                return null;
            }

            // The best likelihood for the larger deviation is at least the one here.
            if (start == 0 && smaller - here < -error)
            {
                return false;
            }

            if (Profile(deviation, -start) is not { } best)
            {
                return null;
            }

            var difference = smaller - best;
            return difference > error ? true : start == 0 && (difference < -error || _rule == s_fine) ? false : null;
        }

        // The log likelihood for a deviation that is multiplied by this power of the factor. The other deviation also moves in
        // steps of the factor, to the first peak.
        double? Profile(int deviation, int power)
        {
            var best = At(-start);
            if (count == 2 && isActive[1 - deviation])
            {
                foreach (var direction in (ReadOnlySpan<int>)[-1, 1])
                {
                    for (var steps = 1; best is not null && steps <= MostSteps; steps++)
                    {
                        // Without an answer here, the peak is unknown.
                        var next = At(direction * steps - start);
                        if (next <= best)
                        {
                            break;
                        }

                        best = next;
                    }
                }
            }

            return best;

            double? At(int other) => deviation == 0 ? Evaluate(power, other) : Evaluate(other, power);
        }

        // The log likelihood for deviations that are multiplied by these powers of the factor.
        double? Evaluate(int first, int second)
        {
            if (!values.TryGetValue((first, second), out var found))
            {
                var factors = Scale(first, second);
                found = IsFeasible(factors) ? Maximize(unknowns, factors) : null;
                values.Add((first, second), found);
            }

            return found;
        }
    }

    // The entries of the factor in the row of a deviation. With a correlation, the second deviation has two.
    private int[] Parameters(int deviation) => deviation == 0 ? [0] : _factors.Length == 3 ? [1, 2] : [1];

    // Whether the work for these factors is within the limits. The integrand falls at least as fast as a normal density, so this is
    // the largest number of terms.
    private bool IsFeasible(double[] factors)
    {
        SetLoadings(factors);
        var work = 0.0;
        if (_units is null)
        {
            foreach (var rows in _groups)
            {
                work += Inner(rows);
            }
        }
        else
        {
            // All groups of an outer deviation share its terms, and the steepest row of them sets the step.
            foreach (var unit in _units)
            {
                work += Terms(_outerLoadings, unit.SelectMany(g => _groups[g])) * unit.Sum(g => Inner(_groups[g]));
            }
        }

        return work < Math.Max(MostWork, MostWorkPerRow * _n);

        double Inner(int[] rows)
        {
            var width = _p + (_outer < 0 ? 0 : _touched[Group(rows)].Length);
            return (rows.Length + width * width / 16.0) * Terms(_innerLoadings, rows);
        }

        int Group(int[] rows) => _deviations[_inner].Levels[rows[0]];

        double Terms(double[] loadings, IEnumerable<int> rows) => 3 + 2 * Math.Sqrt(2 * _rule.Drop)
            * Math.Max(1 / _rule.Step, rows.Max(i => Math.Abs(loadings[i])) / LongestChange);
    }

    private void SetLoadings(double[] factors)
    {
        var (first, second) = Load(factors);
        (_inner == 0 ? first : second).CopyTo(_innerLoadings, 0);
        (_inner == 0 ? second : first).CopyTo(_outerLoadings, 0);
    }

    // The loadings of each row on the two independent deviations.
    private (double[] First, double[] Second) Load(double[] factors)
    {
        var (first, second) = (new double[_n], new double[_n]);
        PinnedPrimitives.Multiply<double>(_deviations[0].Values, factors[0], first);
        if (_deviations.Length == 2)
        {
            if (factors.Length == 3)
            {
                PinnedPrimitives.MultiplyAdd<double>(_deviations[1].Values, factors[1], first, first);
            }

            PinnedPrimitives.Multiply<double>(_deviations[1].Values, factors[^1], second);
        }

        return (first, second);
    }

    // Starts each search for a peak at the mode of the fit. From another start, the mean of a Poisson row could overflow.
    private void Start(MixedModelFit fit)
    {
        var modes = fit.Varying.SelectMany(effects => Enumerable.Range(0, effects.Schema.ColumnCount).Select(j => (effects, j))).ToArray();
        var starts = new double[_deviations.Length][];
        for (var d = 0; d < starts.Length; d++)
        {
            var (effects, column) = modes[d];
            var levels = _deviations[d].Levels;
            var codes = effects.Block.Groups.Codes;
            starts[d] = new double[_deviations[d].Count];
            for (var i = 0; i < _n; i++)
            {
                var mode = effects.Modes[codes[i], column];
                if (d == 1 && _factors.Length == 3)
                {
                    mode -= _factors[1] * starts[0][levels[i]];
                }

                var factor = _factors[d == 0 ? 0 : ^1];
                starts[d][levels[i]] = factor == 0 ? 0 : mode / factor;
            }
        }

        starts[_inner].CopyTo(_peaks, 0);
        if (_outer >= 0)
        {
            starts[_outer].CopyTo(_outerPeaks, 0);
        }
    }

    // Moves the unknowns to the peak for these factors, and returns the log likelihood there, less a constant.
    private double? Maximize(double[] unknowns, double[] factors)
    {
        SetLoadings(factors);
        return !IsCrossed ? Climb(unknowns, 0, 1e-3)
            : !_usesJointPeak ? MaximizeProfile(unknowns)
            : Climb(unknowns, 0, PeakError) is { } joint && Factor(_p) is { } factor ? joint - HalfLogDeterminant(factor) : null;
    }

    // Moves the unknowns from this one on to their peak with Newton's method. Returns the value there, or null if it fails.
    private double? Climb(double[] unknowns, int first, double tolerance)
    {
        var count = unknowns.Length - first;
        var next = unknowns.ToArray();
        var value = Evaluate(unknowns);
        var rounding = Math.Max(_rule.Error * _groups.Length, IsCrossed ? PeakRounding : 0);
        for (var iteration = 0; iteration < 100 && double.IsFinite(value); iteration++)
        {
            if (Factor(first) is not { } factor)
            {
                return null;
            }

            var gradient = _gradient.AsSpan(first);
            var step = factor.Solve(gradient);
            var slope = PinnedPrimitives.Dot<double>(step, gradient);
            if (slope < tolerance)
            {
                // The peak is higher by about half of this.
                return value + 0.5 * slope;
            }

            var length = 1.0;
            while (true)
            {
                PinnedPrimitives.MultiplyAdd<double>(step, length, unknowns.AsSpan(first, count), next.AsSpan(first));
                var other = Evaluate(next);
                if (other >= value + 1e-4 * length * slope - rounding)
                {
                    value = other;
                    next.CopyTo(unknowns, 0);
                    break;
                }

                length /= 2;
                if (length < 1e-9)
                {
                    return null;
                }
            }
        }

        return null;
    }

    private static double HalfLogDeterminant(CholeskyFactorization factor) => Enumerable.Range(0, factor.Order).Sum(j => Math.Log(factor.GetLDiagonal(j)));

    // The factor of the negative second derivatives for the unknowns from this one on, or null if there is none.
    private CholeskyFactorization? Factor(int first)
    {
        var size = _gradient.Length;
        var count = size - first;
        var matrix = new double[count * count];
        for (var j = 0; j < count; j++)
        {
            _information.AsSpan((first + j) * size + first, count).CopyTo(matrix.AsSpan(j * count));
        }

        return !matrix.AsSpan().ContainsAnyExceptInRange(double.MinValue, double.MaxValue)
            && CholeskyFactorization.TryCreate(new ReadOnlyTensorSpan<double>(matrix, [count, count]), out var factor) ? factor : null;
    }

    // For crossed groupings, the Laplace approximation of the integral over v is the joint density at the best v for b, less half
    // the log determinant of its negative second derivatives. This finds the best b for that likelihood, by the BFGS method. See
    // section 6.1 of Nocedal and Wright (2006), Numerical Optimization, https://doi.org/10.1007/978-0-387-40065-5.
    private double? MaximizeProfile(double[] unknowns)
    {
        if (ProfileAt(unknowns) is not { } here || here.Metric is not { } inverse)
        {
            return null;
        }

        var step = new double[_p];
        for (var iteration = 0; iteration < 100; iteration++)
        {
            for (var j = 0; j < _p; j++)
            {
                step[j] = PinnedPrimitives.Dot<double>(inverse.AsSpan(j * _p, _p), here.Gradient);
            }

            var slope = PinnedPrimitives.Dot(step, here.Gradient);
            if (slope < ProfileError)
            {
                return here.Value;
            }

            var length = 1.0;
            var next = Move(length);
            while (next is null || next.Value < here.Value + 1e-4 * length * slope - ProfileError)
            {
                length /= 2;
                if (length < 1e-6)
                {
                    return null;
                }

                next = Move(length);
            }

            // Update the inverse of the second derivatives from the change of the gradient.
            var change = new double[_p];
            PinnedPrimitives.Subtract<double>(here.Gradient, next.Gradient, change);
            var curvature = length * PinnedPrimitives.Dot(step, change);
            if (curvature > 0.01 * length * length * slope)
            {
                var product = new double[_p];
                for (var j = 0; j < _p; j++)
                {
                    product[j] = PinnedPrimitives.Dot<double>(inverse.AsSpan(j * _p, _p), change);
                }

                var scale = 1 + PinnedPrimitives.Dot(product, change) / curvature;
                for (var j = 0; j < _p; j++)
                {
                    for (var k = 0; k < _p; k++)
                    {
                        inverse[j * _p + k] += length * (scale * length * step[j] * step[k] - product[j] * step[k] - step[j] * product[k]) / curvature;
                    }
                }
            }
            else
            {
                // The slope hardly fell, so the peak is much farther away.
                PinnedPrimitives.Multiply(inverse, 4, inverse);
            }

            next.Unknowns.CopyTo(unknowns, 0);
            here = next;
        }

        return null;

        // The best v moves with b.
        ProfilePoint? Move(double length)
        {
            var moved = unknowns.ToArray();
            for (var j = 0; j < _p; j++)
            {
                moved[j] += length * step[j];
                for (var k = _p; k < moved.Length; k++)
                {
                    moved[k] += length * step[j] * here.Moves[(k - _p) * _p + j];
                }
            }

            return ProfileAt(moved);
        }
    }

    // Moves v to its best value for b, and returns the likelihood and its derivatives with respect to b.
    private ProfilePoint? ProfileAt(double[] unknowns)
    {
        if (Climb(unknowns, _p, PeakError) is not { } joint || Factor(_p) is not { } factor)
        {
            return null;
        }

        var size = unknowns.Length;
        var count = size - _p;
        _inverse = factor.CopyInverse();
        Array.Clear(_traces);
        _ = Evaluate(unknowns);
        var inverse = _inverse;
        _inverse = null;

        var moves = new double[count * _p];
        var gradient = _gradient.AsSpan(0, _p).ToArray();
        var metric = new double[_p * _p];
        for (var j = 0; j < _p; j++)
        {
            var mixed = _information.AsSpan(j * size + _p, count);
            var trace = _traces[j];
            for (var k = 0; k < count; k++)
            {
                var move = -PinnedPrimitives.Dot<double>(inverse.AsSpan(k * count, count), mixed);
                moves[k * _p + j] = move;
                trace += move * _traces[_p + k];
            }

            gradient[j] += 0.5 * trace;
            for (var k = 0; k <= j; k++)
            {
                var entry = _information[k * size + j];
                for (var l = 0; l < count; l++)
                {
                    entry += _information[k * size + _p + l] * moves[l * _p + j];
                }

                metric[j * _p + k] = metric[k * _p + j] = entry;
            }
        }

        // Without the determinant, this is the matrix of the negative second derivatives with respect to b.
        var start = CholeskyFactorization.TryCreate(new ReadOnlyTensorSpan<double>(metric, [_p, _p]), out var found) ? found.CopyInverse() : null;
        var value = joint - HalfLogDeterminant(factor);
        return double.IsFinite(value) && !gradient.AsSpan().ContainsAnyExceptInRange(double.MinValue, double.MaxValue)
            ? new(unknowns, value, gradient, start, moves) : null;
    }

    // Returns the log likelihood, less a constant. Sets the gradient and the negative of the second derivatives. For crossed
    // groupings, the unknowns include the outer deviations, and this is the log of the joint density.
    private double Evaluate(double[] unknowns)
    {
        for (var i = 0; i < _n; i++)
        {
            _eta[i] = _spec.OffsetAt(i) + PinnedPrimitives.Dot(_columns.AsSpan(i * _p, _p), unknowns.AsSpan(0, _p));
        }

        Array.Clear(_gradient);
        Array.Clear(_information);
        var size = _gradient.Length;
        var total = 0.0;
        if (_units is null)
        {
            var outer = unknowns.AsSpan(_p);
            for (var g = 0; g < _groups.Length && double.IsFinite(total); g++)
            {
                foreach (var i in _groups[g])
                {
                    _linear[i] = _eta[i] + (IsCrossed ? _outerLoadings[i] * outer[_deviations[_outer].Levels[i]] : 0);
                }

                total += Integrate(g, 0);
                var width = _p + _touched[g].Length;
                for (var j = 0; j < width; j++)
                {
                    var row = Unknown(g, j);
                    _gradient[row] += _mean[j];
                    for (var k = 0; k <= j; k++)
                    {
                        var column = Unknown(g, k);
                        _information[Math.Max(row, column) * size + Math.Min(row, column)] += _curvature[j * width + k];
                    }
                }
            }

            for (var j = 0; j < outer.Length; j++)
            {
                total -= 0.5 * outer[j] * outer[j];
                _gradient[_p + j] -= outer[j];
                _information[(_p + j) * (size + 1)] += 1;
            }
        }
        else
        {
            for (var level = 0; level < _units.Length && double.IsFinite(total); level++)
            {
                total += IntegrateOuter(level);
            }
        }

        for (var j = 0; j < size; j++)
        {
            for (var k = 0; k < j; k++)
            {
                _information[k * size + j] = _information[j * size + k];
            }
        }

        return total;
    }

    private int Unknown(int group, int column) => column < _p ? column : _p + _touched[group][column - _p];

    // Adds the derivatives for the groups of one outer deviation v, and returns the log of its integral.
    private double IntegrateOuter(int level)
    {
        var groups = _units![level];
        var v = _outerPeaks[level];
        var (low, high) = (double.NegativeInfinity, double.PositiveInfinity);
        double width;
        while (true)
        {
            // As in FindPeak, the slope falls by at least one for each unit of v.
            Move(groups, v);
            var slope = -v;
            var curvature = 1.0;
            foreach (var g in groups)
            {
                if (!double.IsFinite(Integrate(g, _p)))
                {
                    return double.NaN;
                }

                slope += _mean[_p];
                curvature += _curvature[_p * (_p + 2)];
            }

            (low, high) = slope > 0 ? (v, Math.Min(high, v + slope)) : (Math.Max(low, v + slope), v);
            width = 1 / Math.Sqrt(curvature);
            var next = v + slope / curvature;
            if (!(next > low && next < high))
            {
                next = low + (high - low) / 2;
            }

            if (!double.IsFinite(next))
            {
                return double.NaN;
            }

            if (Math.Abs(next - v) <= 0.3 * width || next == low || next == high)
            {
                break;
            }

            v = next;
        }

        _outerPeaks[level] = v;
        var steepest = 0.0;
        foreach (var g in groups)
        {
            steepest = Math.Max(steepest, _groups[g].Max(i => Math.Abs(_outerLoadings[i])));
        }

        var step = Math.Min(_rule.Step * width, LongestChange / steepest);
        var peaks = groups.Select(g => _peaks[g]).ToArray();
        var (mean, scores) = (new double[_p], new double[_p]);
        var (products, information, node) = (new double[_p * _p], new double[_p * _p], new double[_p * _p]);
        var (top, sum) = (0.0, 0.0);
        foreach (var side in (ReadOnlySpan<int>)[1, -1])
        {
            for (var m = 0; m < groups.Length; m++)
            {
                _peaks[groups[m]] = peaks[m];
            }

            for (var k = side == 1 ? 0 : 1; ; k++)
            {
                var at = v + side * k * step;
                Move(groups, at);
                Array.Clear(scores);
                Array.Clear(node);
                var log = -0.5 * at * at;
                foreach (var g in groups)
                {
                    log += Integrate(g, 0);
                    for (var j = 0; j < _p; j++)
                    {
                        scores[j] += _mean[j];
                        for (var l = 0; l <= j; l++)
                        {
                            node[j * _p + l] += _curvature[j * (_p + 1) + l];
                        }
                    }
                }

                if (double.IsNaN(log))
                {
                    return double.NaN;
                }

                top = side == 1 && k == 0 ? log : top;
                if (!(log - top > -_rule.Drop))
                {
                    break;
                }

                var weight = Math.Exp(log - top);
                sum += weight;
                for (var j = 0; j < _p; j++)
                {
                    mean[j] += weight * scores[j];
                    for (var l = 0; l <= j; l++)
                    {
                        products[j * _p + l] += weight * scores[j] * scores[l];
                        information[j * _p + l] += weight * node[j * _p + l];
                    }
                }
            }
        }

        for (var j = 0; j < _p; j++)
        {
            _gradient[j] += mean[j] / sum;
            for (var l = 0; l <= j; l++)
            {
                _information[j * _p + l] += (information[j * _p + l] - products[j * _p + l]) / sum + mean[j] / sum * (mean[l] / sum);
            }
        }

        for (var m = 0; m < groups.Length; m++)
        {
            _peaks[groups[m]] = peaks[m];
        }

        return top + Math.Log(sum * step / Math.Sqrt(2 * Math.PI));
    }

    private void Move(int[] groups, double v)
    {
        foreach (var g in groups)
        {
            foreach (var i in _groups[g])
            {
                _linear[i] = _eta[i] + _outerLoadings[i] * v;
            }
        }
    }

    private double LongestChange => _spec.Response is PoissonResponse ? _rule.LogStep : _rule.LogitStep;

    // Returns the log of the integral over the deviation of an inner group. Sets its derivatives and the negative of its second
    // derivatives with respect to the columns from this one on.
    private double Integrate(int group, int first)
    {
        var rows = _groups[group];
        var width = _p + _touched[group].Length;
        var (peak, deviation) = FindPeak(rows, _peaks[group]);
        if (!double.IsFinite(deviation))
        {
            return double.NaN;
        }

        _peaks[group] = peak;
        var steepest = 0.0;
        var top = -0.5 * peak * peak;
        for (var r = 0; r < rows.Length; r++)
        {
            var i = rows[r];
            steepest = Math.Max(steepest, Math.Abs(_innerLoadings[i]));

            // The value is relative to a model with a parameter for each row, and each term of the sum below is relative to the
            // peak. So large counts leave no large constant, which could hide the difference between two likelihoods.
            var center = _linear[i] + _innerLoadings[i] * peak;
            top -= 0.5 * CountRow.Evaluate(_spec.Response, i, center).Deviance;
            _atPeak[r] = Compare(_spec.Response, i, center).LogLikelihood;
        }

        var step = Math.Min(_rule.Step * deviation, LongestChange / steepest);

        var mean = _mean.AsSpan(0, width);
        var curvature = _curvature.AsSpan(0, width * width);
        var information = _rowInformation.AsSpan(0, rows.Length);
        mean.Clear();
        curvature.Clear();
        information.Clear();
        var sum = 0.0;
        for (var side = 1; side >= -1; side -= 2)
        {
            for (var k = side == 1 ? 0 : 1; ; k++)
            {
                var weight = Weigh(rows, peak, side * k * step);
                if (weight == 0)
                {
                    break;
                }

                sum += weight;
                AddNode(rows, first, weight, mean, curvature, information);
                if (_inverse is not null)
                {
                    AddTraces(group, weight, width);
                }
            }
        }

        for (var j = first; j < width; j++)
        {
            mean[j] /= sum;
            for (var k = first; k <= j; k++)
            {
                curvature[j * width + k] = mean[j] * mean[k] - curvature[j * width + k] / sum;
            }
        }

        for (var r = 0; r < rows.Length; r++)
        {
            AddInformation(rows[r], first, information[r] / sum, curvature, width);
        }

        if (_inverse is not null)
        {
            FinishTraces(group, sum, width);
        }

        return top + Math.Log(sum * step / Math.Sqrt(2 * Math.PI));
    }

    // Adds one node to the derivatives of the trace of C H, for a fixed C. H has the second derivatives of the log integral of a
    // group with respect to its v. If s has the scores for v, and J the derivatives of the scores, H is E[s s' + J] - E[s] E[s]'.
    // The mean is over the nodes.
    private void AddTraces(int group, double weight, int width)
    {
        var levels = _touched[group];
        var scores = _nodeScores.AsSpan(_p, levels.Length);
        var products = _products.AsSpan(0, levels.Length);
        Multiply(levels, scores, products);
        var trace = PinnedPrimitives.Dot<double>(scores, products);
        var rows = _groups[group];
        for (var r = 0; r < rows.Length; r++)
        {
            var i = rows[r];
            var (loading, position) = (_outerLoadings[i], _positions[i]);
            var information = Information(i, _rowScores[r]);
            var share = loading * loading * _inverse![levels[position] * (_outerPeaks.Length + 1)];
            trace -= information * share;

            // The derivative with respect to the linear predictor of the row. The information of a Poisson row is its mean.
            var skew = _spec.Response is BinomialResponse binomial
                ? information * (1 - 2 * (binomial.Successes[i] - _rowScores[r]) / binomial.Trials[i]) : information;
            var change = -weight * (2 * information * loading * products[position] + skew * share);
            PinnedPrimitives.MultiplyAdd<double>(_columns.AsSpan(i * _p, _p), change, _groupTraces.AsSpan(0, _p), _groupTraces.AsSpan(0, _p));
            _groupTraces[_p + position] += change * loading;
        }

        _traceSum += weight * trace;
        PinnedPrimitives.MultiplyAdd<double>(_nodeScores.AsSpan(0, width), weight * trace, _groupTraces.AsSpan(0, width), _groupTraces.AsSpan(0, width));
    }

    private void FinishTraces(int group, double sum, int width)
    {
        var levels = _touched[group];
        var products = _products.AsSpan(0, levels.Length);
        Multiply(levels, _mean.AsSpan(_p, levels.Length), products);
        for (var j = 0; j < width; j++)
        {
            var trace = (_groupTraces[j] - _traceSum * _mean[j]) / sum;
            for (var k = 0; k < levels.Length; k++)
            {
                trace += 2 * products[k] * _curvature[Math.Max(_p + k, j) * width + Math.Min(_p + k, j)];
            }

            _traces[Unknown(group, j)] += trace;
        }

        _groupTraces.AsSpan(0, width).Clear();
        _traceSum = 0;
    }

    // Multiplies a vector by the rows and columns of C for these levels.
    private void Multiply(int[] levels, ReadOnlySpan<double> vector, Span<double> result)
    {
        for (var j = 0; j < levels.Length; j++)
        {
            result[j] = 0;
            for (var k = 0; k < levels.Length; k++)
            {
                result[j] += _inverse![levels[j] * _outerPeaks.Length + levels[k]] * vector[k];
            }
        }
    }

    // Returns the integrand relative to the one at the peak, or zero if it is negligible. Sets the scores of the rows.
    private double Weigh(int[] rows, double peak, double offset)
    {
        var log = -offset * (peak + 0.5 * offset);
        for (var r = 0; r < rows.Length; r++)
        {
            var i = rows[r];
            var (score, logLikelihood) = Compare(_spec.Response, i, _linear[i] + _innerLoadings[i] * (peak + offset));
            log += logLikelihood - _atPeak[r];
            _rowScores[r] = score;
        }

        return log > -_rule.Drop ? Math.Exp(log) : 0;
    }

    // Adds the score of the group and its square, and the information of each row, at one node.
    private void AddNode(int[] rows, int first, double weight, Span<double> mean, Span<double> products, Span<double> information)
    {
        var width = mean.Length;
        var scores = _nodeScores.AsSpan(0, width);
        scores.Clear();
        for (var r = 0; r < rows.Length; r++)
        {
            var i = rows[r];
            var score = _rowScores[r];
            information[r] += weight * Information(i, score);
            if (first == 0)
            {
                PinnedPrimitives.MultiplyAdd<double>(_columns.AsSpan(i * _p, _p), score, scores[.._p], scores[.._p]);
            }

            if (width > _p)
            {
                scores[_p + _positions[i]] += score * _outerLoadings[i];
            }
        }

        for (var j = first; j < width; j++)
        {
            var product = weight * scores[j];
            mean[j] += product;
            for (var k = first; k <= j; k++)
            {
                products[j * width + k] += product * scores[k];
            }
        }
    }

    private void AddInformation(int row, int first, double information, Span<double> curvature, int width)
    {
        var x = _columns.AsSpan(row * _p, _p);
        for (var j = first; j < _p; j++)
        {
            for (var k = 0; k <= j; k++)
            {
                curvature[j * width + k] += information * x[j] * x[k];
            }
        }

        if (width > _p)
        {
            var j = _p + _positions[row];
            var product = information * _outerLoadings[row];
            curvature[j * (width + 1)] += product * _outerLoadings[row];
            for (var k = first; k < _p; k++)
            {
                curvature[j * width + k] += product * x[k];
            }
        }
    }

    // The information of a row about its linear predictor, from its score.
    private double Information(int i, double score)
    {
        if (_spec.Response is PoissonResponse poisson)
        {
            return poisson.Counts[i] - score;
        }

        var binomial = (BinomialResponse)_spec.Response;
        var mean = binomial.Successes[i] - score;
        return mean * (1 - mean / binomial.Trials[i]);
    }

    // The slope falls by at least one for each unit of u, so the peak is between a point and that point plus its slope.
    private (double Peak, double Width) FindPeak(int[] rows, double u)
    {
        var (low, high) = (double.NegativeInfinity, double.PositiveInfinity);
        while (true)
        {
            var slope = -u;
            var curvature = 1.0;
            foreach (var i in rows)
            {
                var loading = _innerLoadings[i];
                var score = Compare(_spec.Response, i, _linear[i] + loading * u).Score;
                slope += loading * score;
                curvature += loading * loading * Information(i, score);
            }

            (low, high) = slope > 0 ? (u, Math.Min(high, u + slope)) : (Math.Max(low, u + slope), u);
            if (double.IsInfinity(high - low) || double.IsNaN(slope))
            {
                // The mean of a Poisson row overflows at the start.
                return (u, double.NaN);
            }

            var width = 1 / Math.Sqrt(curvature);
            var next = u + slope / curvature;
            if (!(next > low && next < high))
            {
                next = low + (high - low) / 2;
            }

            // The peak only places the nodes, so it does not have to be exact.
            if (Math.Abs(next - u) <= 0.3 * width || next == low || next == high)
            {
                return (u, width);
            }

            u = next;
        }
    }

    // The score and the row log likelihood, less a constant. For Poisson counts the constant differs from that of
    // CountRow.LogKernel. Use this only to compare values of eta. It costs much less than CountRow.Evaluate.
    private static (double Score, double LogLikelihood) Compare(Response response, int index, double eta)
    {
        if (response is PoissonResponse poisson)
        {
            var count = poisson.Counts[index];
            var mean = Math.Exp(eta);
            return (count - mean, count * eta - mean);
        }

        var binomial = (BinomialResponse)response;
        var (p, q, logP, logQ) = CountRow.Probabilities(eta);
        var y = binomial.Successes[index];
        var failures = binomial.Trials[index] - y;
        return (y * q - failures * p, y * logP + failures * logQ);
    }

    // A likelihood with the best v for b, its derivatives with respect to b, and the derivatives of v. The metric is a first estimate
    // of the inverse of the second derivatives.
    private sealed record ProfilePoint(double[] Unknowns, double Value, double[] Gradient, double[]? Metric, double[] Moves);

    private sealed record Rule(double Step, double LogitStep, double LogStep, double Drop, double Error);
}
