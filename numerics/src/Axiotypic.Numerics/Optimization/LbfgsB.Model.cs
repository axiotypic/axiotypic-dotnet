// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;

namespace Axiotypic.Numerics.Optimization;

public static partial class LbfgsB
{
    private ref partial struct Search
    {
        private readonly Span<double> Row(Span<double> matrix, int index) =>
            matrix.Slice(index * _lower.Length, _lower.Length);

        private void AddCorrection(ReadOnlySpan<double> point)
        {
            // Store directions separately from magnitudes. Squaring y directly can
            // erase the inverse-Hessian scale even for a well-conditioned problem.
            TensorPrimitives.Subtract(_trial, point, _direction);
            TensorPrimitives.Subtract<double>(_trialGradient, _gradient, _residual);
            for (var i = 0; i < point.Length; i++)
            {
                if (_lower[i] == _upper[i])
                {
                    // Derivatives in permanently fixed directions carry no curvature information.
                    _residual[i] = 0;
                }
            }

            var stepNorm = Lbfgs.Norm(_direction);
            var changeNorm = Lbfgs.Norm(_residual);
            if (!(stepNorm > 0 && changeNorm > 0 && double.IsFinite(stepNorm) && double.IsFinite(changeNorm)))
            {
                return;
            }

            TensorPrimitives.Divide(_direction, stepNorm, _direction);
            TensorPrimitives.Divide(_residual, changeNorm, _residual);
            var sy = TensorPrimitives.Dot<double>(_direction, _residual);
            var yy = TensorPrimitives.Dot<double>(_residual, _residual);
            // A feasible endpoint can be accepted without positive curvature.
            if (sy <= 1e-14 * Math.Sqrt(yy * TensorPrimitives.Dot<double>(_direction, _direction)))
            {
                return;
            }

            var gamma = stepNorm * (sy / yy) / changeNorm;
            if (!(gamma > 0 && double.IsFinite(gamma)))
            {
                return;
            }

            _direction.CopyTo(Row(_steps, _next));
            TensorPrimitives.Divide(_residual, Math.Sqrt(yy), Row(_changes, _next));
            _gamma[_next] = gamma;
            _next = (_next + 1) % _gamma.Length;
            _count = Math.Min(_count + 1, _gamma.Length);
        }

        private readonly bool BuildTarget(ReadOnlySpan<double> point)
        {
            var largest = 0.0;
            var coordinate = 0;
            for (var i = 0; i < point.Length; i++)
            {
                var g = _gradient[i];
                if ((g >= 0 && point[i] == _lower[i]) || (g <= 0 && point[i] == _upper[i]))
                {
                    g = 0;
                }

                _negativeGradient[i] = -g;
                if (Math.Abs(g) > largest)
                {
                    coordinate = i;
                    largest = Math.Abs(g);
                }
            }

            // Solve in units where the steepest descent ray has infinity norm one.
            // After a restart, choose a displacement large enough to move the point.
            var radius = Math.Max(1, Math.Abs(point[coordinate]));
            if (_count != 0)
            {
                var scale = _gamma[_next == 0 ? _gamma.Length - 1 : _next - 1];
                radius = scale * largest;
                if (!double.IsFinite(radius) || radius == 0 || !BuildHessian(scale))
                {
                    return false;
                }
            }

            TensorPrimitives.Divide(_negativeGradient, largest, _negativeGradient);
            var time = _count == 0 ? 1 : CauchyTime(point, radius);
            if (!double.IsFinite(time))
            {
                return false;
            }

            for (var i = 0; i < point.Length; i++)
            {
                var d = _negativeGradient[i];
                var bound = d < 0 ? _lower[i] : _upper[i];
                var hit = d != 0 && double.IsFinite(bound) && Breakpoint(point[i], bound, d, radius) <= time;
                _offset[i] = hit ? (bound - point[i]) / radius : time * d;
                _target[i] = hit ? bound : Math.Clamp(point[i] + radius * _offset[i], _lower[i], _upper[i]);
                if (_count == 0 && double.IsInfinity(_target[i]))
                {
                    // A scaled first step can overflow on an unbounded side. Keep a
                    // finite search segment so the line search can shorten the step.
                    _target[i] = Math.CopySign(double.MaxValue, _target[i]);
                }
            }

            if (_count > 0)
            {
                MinimizeSubspace(radius);
            }

            TensorPrimitives.Subtract(_target, point, _direction);
            return double.IsFinite(Lbfgs.Norm(_direction)) && !_target.SequenceEqual(point);
        }

        // For the most recent inverse scale gamma, form H = gamma * B, with B
        // the limited-memory Hessian approximation. H starts at I. Each pair
        // subtracts (Hs)(Hs)'/(s'Hs) and adds gamma * yy'/(s'y). Store just
        // those signed rank-one factors, rebuilding in chronological order.
        private readonly bool BuildHessian(double gamma)
        {
            var index = _count == _gamma.Length ? _next : 0;
            for (var i = 0; i < _count; i++)
            {
                var s = Row(_steps, index);
                var minus = Row(_basis, 2 * i);
                var plus = Row(_basis, 2 * i + 1);
                Apply(s, minus, 2 * i);
                var curvature = TensorPrimitives.Dot<double>(s, minus);
                var ratio = gamma / _gamma[index];
                if (!(curvature > 0 && double.IsFinite(curvature) && ratio > 0 && double.IsFinite(ratio)))
                {
                    return false;
                }

                TensorPrimitives.Divide(minus, Math.Sqrt(curvature), minus);
                TensorPrimitives.Multiply<double>(Row(_changes, index), Math.Sqrt(ratio), plus);
                index = (index + 1) % _gamma.Length;
            }

            return true;
        }

        private readonly void Apply(ReadOnlySpan<double> vector, Span<double> result, int rank)
        {
            vector.CopyTo(result);
            for (var i = 0; i < rank; i++)
            {
                var column = Row(_basis, i);
                var dot = TensorPrimitives.Dot<double>(vector, column);
                TensorPrimitives.MultiplyAdd<double>(column, (i & 1) == 0 ? -dot : dot, result, result);
            }
        }

        private static double Breakpoint(double x, double bound, double direction, double radius)
        {
            return StepToBound(x, radius, bound) / direction;
        }

        // On each piece of the projected gradient path the displacement is w + t*d.
        // The stopped coordinates of w are disjoint from the still moving d. For
        // each signed factor u, maintain u'd and u'w as coordinates reach bounds.
        private readonly double CauchyTime(ReadOnlySpan<double> point, double radius)
        {
            var d = _negativeGradient;
            for (var i = 0; i < point.Length; i++)
            {
                var bound = d[i] < 0 ? _lower[i] : _upper[i];
                _times[i] = d[i] == 0 || !double.IsFinite(bound)
                    ? double.PositiveInfinity
                    : Breakpoint(point[i], bound, d[i], radius);
                _order[i] = i;
            }

            _times.Sort(_order);
            var norm = 0.0;
            for (var i = point.Length - 1; i >= 0; i--)
            {
                // Suffix sums avoid cancellation when only small components remain.
                var component = d[_order[i]];
                norm += component * component;
                _tail[i] = norm;
            }

            for (var j = 0; j < 2 * _count; j++)
            {
                _moving[j] = TensorPrimitives.Dot<double>(Row(_basis, j), d);
                _stopped[j] = 0;
            }

            var time = 0.0;
            for (var i = 0; i < point.Length;)
            {
                var slope = -_tail[i];
                var curvature = _tail[i];
                for (var j = 0; j < 2 * _count; j++)
                {
                    var signed = (j & 1) == 0 ? -_moving[j] : _moving[j];
                    slope += signed * _stopped[j];
                    curvature += signed * _moving[j];
                }

                if (_tail[i] == 0 || slope + time * curvature >= 0)
                {
                    return time;
                }

                if (!(curvature > 0))
                {
                    return double.NaN;
                }

                var minimum = -slope / curvature;
                if (minimum <= _times[i])
                {
                    return minimum;
                }

                time = _times[i];
                // A tie is one bend in the path. Stop all the tied coordinates
                // before testing the slope on the next segment.
                do
                {
                    var index = _order[i++];
                    for (var j = 0; j < 2 * _count; j++)
                    {
                        var change = Row(_basis, j)[index] * d[index];
                        _moving[j] -= change;
                        _stopped[j] += change * time;
                    }
                }
                while (i < point.Length && _times[i] == time);
            }

            return time;
        }

        // Solve the reduced Newton equations with conjugate gradients. Restricting
        // I plus rank 2m to the free coordinates leaves at most 2m + 1 distinct
        // eigenvalues. Accumulate the solution separately to retain the Cauchy
        // point when a finite-precision solve fails.
        private readonly void MinimizeSubspace(double radius)
        {
            var rank = 2 * _count;
            Apply(_offset, _product, rank);
            var free = 0;
            for (var i = 0; i < _target.Length; i++)
            {
                var active = _target[i] == _lower[i] || _target[i] == _upper[i];
                _residual[i] = active ? 0 : _negativeGradient[i] - _product[i];
                if (!active)
                {
                    free++;
                }
            }

            _residual.CopyTo(_direction);
            _solution.Clear();
            var rr = TensorPrimitives.Dot<double>(_residual, _residual);
            var tolerance = rr * 1e-20;
            for (var k = 0; k < Math.Min(free, rank + 1) && rr > tolerance; k++)
            {
                Apply(_direction, _product, rank);
                var curvature = TensorPrimitives.Dot<double>(_direction, _product);
                if (!(curvature > 0 && double.IsFinite(curvature)))
                {
                    return;
                }

                var alpha = rr / curvature;
                TensorPrimitives.MultiplyAdd<double>(_direction, alpha, _solution, _solution);
                for (var i = 0; i < _target.Length; i++)
                {
                    if (_target[i] != _lower[i] && _target[i] != _upper[i])
                    {
                        _residual[i] -= alpha * _product[i];
                    }
                }

                var next = TensorPrimitives.Dot<double>(_residual, _residual);
                if (!double.IsFinite(next))
                {
                    return;
                }

                TensorPrimitives.MultiplyAdd<double>(_direction, next / rr, _residual, _direction);
                rr = next;
            }

            // Stop at the first bound along the reduced Newton direction.
            var fraction = 1.0;
            var hit = -1;
            for (var i = 0; i < _target.Length; i++)
            {
                var d = _solution[i];
                var bound = d < 0 ? _lower[i] : _upper[i];
                if (d != 0 && double.IsFinite(bound))
                {
                    var limit = Breakpoint(_target[i], bound, d, radius);
                    if (limit <= fraction)
                    {
                        fraction = limit;
                        hit = i;
                    }
                }
            }

            for (var i = 0; i < _target.Length; i++)
            {
                _target[i] = i == hit ? (_solution[i] < 0 ? _lower[i] : _upper[i])
                    : Math.Clamp(_target[i] + radius * (fraction * _solution[i]), _lower[i], _upper[i]);
            }
        }
    }
}
