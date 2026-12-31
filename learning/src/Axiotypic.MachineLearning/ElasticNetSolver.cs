// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Numerics.Tensors;

namespace Axiotypic.MachineLearning;

// Coordinate descent (Friedman, Hastie and Tibshirani, https://doi.org/10.18637/jss.v033.i01) finds which slopes are zero
// and the signs of the others. For fixed signs the loss is quadratic, and conjugate gradients minimize it until a slope
// reaches zero. Coordinate descent alone would need many thousands of passes for columns that nearly depend on each other.
//
// The best intercept is ȳ − Σ mⱼwⱼ for column means mⱼ. ElasticNetDesign gives columns zⱼ and targets t with mean 0 and
// norm 1. In terms of the slopes vⱼ = wⱼ sⱼ / ‖y − ȳ‖, where sⱼ is the norm of column j without its mean, the loss is a
// multiple of
//
//   P(v) = ½‖t − Zv‖² + Σ (αⱼ|vⱼ| + ½βⱼvⱼ²), with αⱼ = λρ / (sⱼ‖y − ȳ‖) and βⱼ = λ(1 − ρ) / sⱼ².
//
// Error bound. P is at least ½‖Z(v − v*)‖² above its smallest value P(v*), because P less ½‖Z(v − v*)‖² is convex and v*
// minimizes it too. Any point of the dual problem gives a lower limit D ≤ P(v*), so ‖Z(v − v*)‖² ≤ 2(P(v) − D). The
// predictions for the training rows differ by Z(v − v*), in units of ‖y − ȳ‖. Let r = t − Zv and gⱼ = zⱼᵀr. Two dual
// points are easy to find:
//
// 1. The residual r. Then P(v) − D = Σ [αⱼ|vⱼ| + ½βⱼvⱼ² − gⱼvⱼ + max(0, |gⱼ| − αⱼ)² / (2βⱼ)]. This needs βⱼ > 0 and is of no
//    use if βⱼ is tiny.
// 2. The residual of the lasso problem that has a row √βⱼ for each column, times the factor f ≤ 1 that makes it feasible.
//    With hⱼ = gⱼ − βⱼvⱼ, P(v) − D = ½(1 − f)²(‖r‖² + Σ βⱼvⱼ²) + Σ (αⱼ|vⱼ| − f hⱼvⱼ).
//
// Every term of either sum is zero or positive, so little is lost to cancellation. The solver takes the smaller one.
//
// Rounding. If columns are almost equal, large slopes can offset each other, and computing t − Zv then has a larger rounding
// error than r itself. But both sums allow any vector r. Let e = t − Zv − r. The first sum then has the extra term ½‖e‖². In
// the second, (1 − f)√(‖r‖² + Σ βⱼvⱼ²) grows by at most ‖e‖. In both cases ‖Z(v − v*)‖ is at most ‖e‖ plus the bound for
// e = 0. So the solver keeps the r that its steps update, for which each gⱼ is accurate, and adds ‖e‖ to the bound.
internal sealed class ElasticNetSolver
{
    // How many passes of coordinate descent to make before conjugate gradients, and again once a slope reaches zero. One pass
    // can set many slopes to zero, but a step of conjugate gradients stops at the first.
    private const int Passes = 5;

    private readonly ElasticNetDesign _design;
    private readonly ElasticNetRegressor _settings;
    private readonly CancellationToken _cancellationToken;

    // αⱼ and βⱼ.
    private readonly double[] _absolute;
    private readonly double[] _squared;
    private readonly double[] _slopes;
    private readonly double[] _gradient;

    // The columns that can have a slope, and then the ones that the current passes update.
    private readonly int[] _candidates;
    private readonly int[] _working;
    private readonly double[] _direction;
    private int _iterations;

    // The bound at which to check a fit against the data. A check can raise the bound, so once one has failed, this is the
    // tolerance less what that check added.
    private double _enough;

    private ElasticNetSolver(ElasticNetDesign design, ElasticNetRegressor settings, CancellationToken cancellationToken)
    {
        _design = design;
        _settings = settings;
        _cancellationToken = cancellationToken;
        _enough = settings.Tolerance;
        var width = design.Scales.Length;
        _absolute = new double[width];
        _squared = new double[width];
        _slopes = new double[width];
        _gradient = new double[width];
        _working = new int[width];
        _direction = new double[width];
        var target = design.TargetScale;
        var count = 0;
        for (var j = 0; j < width; j++)
        {
            var scale = design.Scales[j];
            if (scale.Norm == 0)
            {
                continue;
            }

            _absolute[j] = Divide(settings.Penalty, settings.L1Ratio, scale.Norm, target.Norm, scale.Exponent + target.Exponent);
            _squared[j] = Divide(settings.Penalty, 1 - settings.L1Ratio, scale.Norm, scale.Norm, 2 * scale.Exponent);

            // With an infinite penalty, a slope could not change any prediction for a training row.
            if (double.IsFinite(_absolute[j]) && double.IsFinite(_squared[j]))
            {
                _working[count++] = j;
            }
        }

        _candidates = _working[..count];
    }

    internal static ElasticNetRegressionModel Fit(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets,
        ElasticNetRegressor settings, CancellationToken cancellationToken)
    {
        if (!targets.ContainsAnyExcept(targets[0]))
        {
            // The features have nothing to explain.
            var width = (int)features.Lengths[1];
            return new ElasticNetRegressionModel(new(targets[0], new double[width], new double[width]), settings, 0, 0);
        }

        var design = ElasticNetDesign.Create(features, targets, cancellationToken);
        return new ElasticNetSolver(design, settings, cancellationToken).Solve(features, targets);
    }

    // penalty × share / (first × second) × 2^exponent. An intermediate value cannot overflow or underflow.
    private static double Divide(double penalty, double share, double first, double second, int exponent)
    {
        var shift = Math.ILogB(penalty);
        return share == 0 ? 0 : Math.ScaleB(Math.ScaleB(penalty, -shift) * share / first / second, exponent + shift);
    }

    private ElasticNetRegressionModel Solve(in ReadOnlyTensorSpan<double> features, ReadOnlySpan<double> targets)
    {
        var bound = Bound(_candidates);
        var most = int.MaxValue;
        var care = 1;
        while (true)
        {
            if (bound <= _enough)
            {
                var before = bound;
                bound = _design.Check(features, targets, _slopes, _cancellationToken) + Bound(_candidates);
                if (bound <= _settings.Tolerance)
                {
                    return CreateModel(bound);
                }

                _enough = Math.Max(_settings.Tolerance / 2, _settings.Tolerance - (bound - before));
            }

            if (_iterations == _settings.MaxIterations)
            {
                throw new InvalidOperationException(string.Create(CultureInfo.InvariantCulture,
                    $"The elastic net fit did not reach its tolerance of {_settings.Tolerance:G3}. The error bound was {bound:G3} at iteration {_iterations}. Try a larger penalty, tolerance or iteration limit."));
            }

            var (count, entering) = SelectColumns(most);
            var stayed = Improve(count, entering, Math.Max(_settings.Tolerance / 2, bound / 10) / care);
            if (stayed > 0 || entering == 0)
            {
                care = 1;
                most = (int)Math.Min(2L * most, int.MaxValue);
            }
            else
            {
                // All the columns that entered have left again, so the next round could repeat this one. Let in fewer. A single
                // column cannot leave if the other slopes are accurate enough, because its first step takes P below the
                // smallest value without it.
                care = entering > 1 || care > int.MaxValue / 10 ? care : 10 * care;
                most = Math.Max(1, entering / 4);
            }

            bound = Bound(_candidates);
        }
    }

    // Puts the columns that have a slope first in the working columns, and then the ones whose gradient is large enough to give
    // them one. If there are more of those than `most`, takes the ones that are furthest above their limit.
    private (int Count, int Entering) SelectColumns(int most)
    {
        var count = 0;
        foreach (var j in _candidates)
        {
            if (_slopes[j] != 0)
            {
                _working[count++] = j;
            }
        }

        var entering = 0;
        foreach (var j in _candidates)
        {
            var excess = Math.Abs(_gradient[j]) - _absolute[j];
            if (_slopes[j] == 0 && excess > 0)
            {
                _working[count + entering] = j;
                _direction[entering++] = -excess;
            }
        }

        if (entering > most)
        {
            _direction.AsSpan(0, entering).Sort(_working.AsSpan(count, entering));
            entering = most;
        }

        return (count, entering);
    }

    // Lowers P by changing the slopes of the first `count` working columns and the `entering` ones after them. Stops when the
    // bound that would hold without the other columns is at most the target, or when the fit is good enough. Returns how many
    // of the entering ones have a slope.
    private int Improve(int count, int entering, double target)
    {
        while (true)
        {
            for (var pass = 0; pass < Passes && _iterations < _settings.MaxIterations; pass++)
            {
                Pass(_working.AsSpan(0, count + entering));
                if (Bound(_working.AsSpan(0, count + entering), _enough) <= _enough && IsGoodEnough())
                {
                    return KeepNonzero(count, entering).Entering;
                }
            }

            (count, entering) = KeepNonzero(count, entering);
            if (!ReachesZero(_working.AsSpan(0, count + entering), target))
            {
                return entering;
            }

            // Leave out the column that reached zero before the next passes. They could give it a tiny slope again, which would
            // stop the next step early too. So each round leaves fewer columns, and the loop ends.
            (count, entering) = KeepNonzero(count, entering);
            if (Bound(_working.AsSpan(0, count + entering), _enough) <= _enough && IsGoodEnough())
            {
                return entering;
            }
        }
    }

    // Whether Solve would check these slopes if this were the last iteration. If rounding limits the bound, more iterations can
    // raise it again. So each iteration asks this, or a larger iteration limit could make a fit fail. The bound for the working
    // columns alone is never larger and takes less time, so callers look at that first.
    private bool IsGoodEnough() => Bound(_candidates, _enough) <= _enough;

    // Leaves out the working columns whose slope is zero now. The next check of all the columns finds any that should not be.
    private (int Count, int Entering) KeepNonzero(int count, int entering)
    {
        var kept = 0;
        var stayed = 0;
        for (var k = 0; k < count + entering; k++)
        {
            if (_slopes[_working[k]] != 0)
            {
                _working[kept++] = _working[k];
                stayed += k < count ? 0 : 1;
            }
        }

        return (kept - stayed, stayed);
    }

    // Conjugate gradients on P for the current signs, which need nonzero slopes. Returns true once a slope reaches zero, and
    // false if the bound is low enough or there is nothing more to do.
    private bool ReachesZero(ReadOnlySpan<int> working, double target)
    {
        var direction = _direction.AsSpan(0, working.Length);
        var squares = 0.0;
        while (_iterations < _settings.MaxIterations)
        {
            var bound = Bound(working);
            if (bound <= target || (bound <= _enough && IsGoodEnough()))
            {
                return false;
            }

            _iterations++;
            var previous = squares;
            squares = 0;
            foreach (var j in working)
            {
                squares += Descent(j) * Descent(j);
            }

            var slope = 0.0;
            var curvature = 0.0;
            var limit = double.PositiveInfinity;
            for (var k = 0; k < working.Length; k++)
            {
                var j = working[k];
                var descent = Descent(j);
                direction[k] = previous == 0 ? descent : descent + squares / previous * direction[k];
                slope += descent * direction[k];
                curvature += _squared[j] * direction[k] * direction[k];

                // Without a penalty on absolute slopes, a slope can change its sign.
                if (_absolute[j] > 0 && direction[k] * _slopes[j] < 0)
                {
                    limit = Math.Min(limit, -_slopes[j] / direction[k]);
                }
            }

            // If the columns depend on each other, the curvature can be zero. P then falls until a slope reaches zero.
            curvature += _design.SetDirection(working, direction);
            var step = curvature > 0 ? Math.Min(slope / curvature, limit) : limit;
            if (!(step > 0 && double.IsFinite(step)))
            {
                return false;
            }

            for (var k = 0; k < working.Length; k++)
            {
                var j = working[k];
                var next = _slopes[j] + step * direction[k];
                var crosses = _absolute[j] > 0 && (next * _slopes[j] <= 0 || -_slopes[j] / direction[k] == step);
                _slopes[j] = crosses ? 0 : next;
            }

            _design.MoveAlongDirection(working, direction, step);
            if (step == limit)
            {
                return true;
            }
        }

        return false;
    }

    // Minus the derivative of P with respect to a slope, as long as that keeps its sign.
    private double Descent(int column) => _gradient[column] - Math.CopySign(_absolute[column], _slopes[column])
        - _squared[column] * _slopes[column];

    // Minimizes P over one slope at a time.
    private void Pass(ReadOnlySpan<int> working)
    {
        _iterations++;
        foreach (var j in working)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            var old = _slopes[j];
            var best = _design.Gradient(j) + old;
            var slope = Math.Abs(best) <= _absolute[j]
                ? 0 : (best - Math.CopySign(_absolute[j], best)) / (1 + _squared[j]);
            if (slope != old)
            {
                _slopes[j] = slope;
                _design.Move(j, slope - old);
            }
        }
    }

    // The bound on ‖Z(v − v*)‖ if only these columns could have slopes. It also keeps their gradients. If the bound is certain
    // to be above the limit, this can return infinity before it gets to all the columns.
    private double Bound(ReadOnlySpan<int> columns, double limit = double.PositiveInfinity)
    {
        var worst = 1.0;
        var squares = _design.ResidualSquares(_slopes);
        var direct = 0.0;
        foreach (var j in columns)
        {
            _cancellationToken.ThrowIfCancellationRequested();
            var (v, alpha, beta) = (_slopes[j], _absolute[j], _squared[j]);
            var g = _gradient[j] = _design.Gradient(j);
            squares += beta * v * v;
            var h = Math.Abs(g - beta * v);
            if (h > alpha)
            {
                worst = Math.Max(worst, h / alpha);
            }

            var excess = Math.Max(0, Math.Abs(g) - alpha);
            if (v == 0 || (excess > 0 && Math.Sign(v) == Math.Sign(g)))
            {
                // The same term, as a square.
                var difference = beta * Math.Abs(v) - excess;
                direct += difference == 0 ? 0 : difference * difference / (2 * beta);
            }
            else
            {
                direct += Math.Abs(v) * (alpha - Math.Sign(v) * g) + beta * v * v / 2
                    + (excess == 0 ? 0 : excess * excess / (2 * beta));
            }

            // Neither sum can become smaller.
            if (Math.Sqrt(2 * direct) > limit && (1 - 1 / worst) * Math.Sqrt(squares) > limit)
            {
                return double.PositiveInfinity;
            }
        }

        var factor = 1 / worst;
        var scaled = (1 - factor) * (1 - factor) * squares / 2;
        foreach (var j in columns)
        {
            var v = _slopes[j];
            if (v != 0)
            {
                scaled += Math.Abs(v) * Math.Max(0, _absolute[j] - factor * Math.Sign(v) * (_gradient[j] - _squared[j] * v));
            }
        }

        return Math.Sqrt(2 * Math.Min(direct, scaled));
    }

    private ElasticNetRegressionModel CreateModel(double bound)
    {
        var target = _design.TargetScale;
        var centers = new double[_slopes.Length];
        var shift = 0.0;
        for (var j = 0; j < _slopes.Length; j++)
        {
            var scale = _design.Scales[j];
            centers[j] = Math.ScaleB(scale.Mean, -scale.Exponent);
            if (_slopes[j] == 0)
            {
                continue;
            }

            // Below this, the slope moves every prediction for a training row by less than the rounding of the targets.
            const double Negligible = 1.0 / (1L << 52);
            var slope = _slopes[j] * target.Norm / scale.Norm;
            shift += slope * scale.Remainder;
            var original = Math.ScaleB(slope, scale.Exponent - target.Exponent);
            if (!double.IsFinite(original) || (!double.IsNormal(original) && Math.Abs(_slopes[j]) > Negligible))
            {
                throw new InvalidOperationException(
                    "A slope of the elastic net fit is outside the range of a double. Put the features and the targets on closer " +
                    "scales.");
            }

            _slopes[j] = original;
        }

        var center = Math.ScaleB(target.Mean, -target.Exponent);
        var remainder = Math.ScaleB(target.Remainder - shift, -target.Exponent);
        return new ElasticNetRegressionModel(new(center, centers, _slopes, remainder), _settings, _iterations, bound);
    }
}
