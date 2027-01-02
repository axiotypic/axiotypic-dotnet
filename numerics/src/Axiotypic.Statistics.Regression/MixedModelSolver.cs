// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Numerics;
using Axiotypic.Numerics.LinearAlgebra;
using Axiotypic.Numerics.Optimization;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Regression;

// Penalized least squares with spherical random coordinates, following Bates et al. (2015),
// Fitting Linear Mixed-Effects Models Using lme4, doi:10.18637/jss.v067.i01.
// For counts integrate out only the random coordinates, by Laplace approximation or adaptive quadrature.
internal sealed partial class MixedModelSolver
{
    private const double ModeToleranceSquared = 1e-20;

    // TryRescale puts a factor at 1 / (20 * tolerance). At 0.2 or less, that is farther from zero than the tolerance.
    internal const double MaxTolerance = 0.2;

    // Where the search sees only derivatives within the tolerance, a hidden one can be about that divided by the smallest
    // diagonal of the factor. This allows for a diagonal of 0.01, so only a nearly singular covariance can exceed it.
    private const double HiddenTolerance = 100;

    // The imbalance of the projected columns bounds an error in the derivatives with respect to a relative change of a factor.
    // Refinement leaves some for two groupings with very large effects. Limit it to a small part of the 0.1 at which TryRescale
    // stops, because the search can otherwise end far from the peak.
    private const double LargestImbalance = 0.01;

    // With fewer degrees of freedom left for the residuals, their variance within the groups is too uncertain to judge a fit by.
    private const int FewDegrees = 10;

    // With many rows, the variance of the residuals often exceeds the one within the groups by chance, but rarely by this factor.
    private const double ClearExcess = 1.05;

    // Group effects of this size, in units of the residuals, are practically free to take any value. With a much larger size, the
    // system of the group effects can be too close to singular to factor.
    private const double FreeEffects = 1e6;

    // Climb from some points only if their log likelihood is at most this much below the first peak.
    private const double NearbyLikelihood = 10;

    // A climb takes about 40 evaluations of the likelihood. So evaluate it once at many points, and climb only from the best few.
    private const int SpreadClimbs = 10;

    // A difference in the log likelihood that is negligible for inference.
    private const double LikelihoodTolerance = 0.01;

    // The largest tolerance of a search within a bracket. If such a search stops well before its peak, the next one can still
    // leave the bracket.
    private const double BracketTolerance = 1e-6;

    // The search learns the curvature of the likelihood from its last steps. Most searches need only 10 of them. But four correlated
    // columns have 10 parameters and five have 15, and a few of their searches are then slow. So remember 20 steps after this many
    // iterations. With 20 from the start, other searches took another way, and some then ended at a lower peak.
    private const int LongSearch = 300;
    private const int FewSteps = 10;
    private const int ManySteps = 20;

    private readonly RegressionSpec _spec;
    private readonly FitCancellation _cancellation;
    private readonly MixedModelMethod _method;
    private readonly bool _counts;
    private readonly int _order;
    private readonly GroupQuadrature? _quadrature;
    private readonly MixedDesign _design;
    private readonly PopulationColumns _population;
    private readonly int _n;
    private readonly int _p;
    private readonly int _d;
    private readonly double[] _u;
    private readonly double[] _origin;
    private readonly CoefficientVector? _start;
    private readonly double _length;
    private readonly double[] _response;
    private readonly double[] _weights;
    private readonly double[] _eta;
    private readonly double[] _score;
    private readonly double[] _third;
    private readonly double[] _rowSolutions;
    private double[] _rotated;
    private double _dispersion = 1;
    // The factored system of the last evaluation.
    private MixedSystem? _system;

    // Where a climb ended, and the work that it took. The value is that of the objective, so a smaller one is better.
    private sealed record Peak(bool Found, double Value, double Dispersion, double GradientNorm, double[] Point, double[] Units, int Iterations,
        int Rescalings, int InteriorRestarts, int IntegratedSearches);

    // A starting point, and the bounds around a peak of the likelihood along a ladder.
    private sealed record Bracket(double[] Start, double[] Lower, double[] Upper);

    // Pass coefficients of a Gaussian model to fit only what their means and the offsets leave of the response. Very large offsets
    // need this. A double does not have room for the digits of the response next to them, or for those of a coefficient.
    internal MixedModelSolver(RegressionSpec spec, MixedModelMethod method, int order,
        MixedModelFactorization factorization, FitCancellation cancellation = default, CoefficientVector? start = null)
    {
        _cancellation = cancellation;
        _start = start;
        _spec = spec;
        _method = method;
        _counts = method is MixedModelMethod.Laplace or MixedModelMethod.AdaptiveQuadrature;
        _order = order;
        _design = new(spec, factorization, orthonormal: true);
        cancellation.Check();
        _n = spec.Design.RowCount;
        _p = spec.Design.ColumnCount;
        _d = _design.Dimension;
        _population = new(spec.Design, _d, response: !_counts);
        cancellation.Check();
        _u = new double[_d];
        _origin = new double[_p];
        _rotated = _origin;
        _response = [];
        _weights = new double[_n];
        _eta = new double[_n];
        _score = new double[_n];
        _third = new double[_n];
        // The gradient for counts reads each row's solution twice. Keep only its active entries, not all _d of them.
        _rowSolutions = _counts
            ? new double[checked(_n * _design.GroupCoordinates(0).Length)] : [];
        // One node gives Laplace exactly. Keep its corrected score from FindMode instead of recomputing it at the rounded mode.
        _quadrature = order > 1 ? new(spec.Response, _design, order) : null;
        Array.Fill(_weights, 1);
        if (spec.Response is GaussianResponse response)
        {
            // Take the least-squares fit out of the response once. A mean far from zero would otherwise
            // leave its rounding error in the residuals of every evaluation.
            _response = new double[_n];
            for (var i = 0; i < _n; i++)
            {
                _response[i] = Remainder(response, i);
            }

            _length = PinnedPrimitives.Norm<double>(_response);
            for (var j = 0; j < _p; j++)
            {
                _origin[j] = PinnedPrimitives.Dot(_population[j], _response);
                PinnedPrimitives.MultiplyAdd(_population[j], -_origin[j], _response, _response);
            }
        }
    }

    // Pass the iterations of an earlier search for the same fit, so that the limit and the result include them.
    internal FitResult<MixedModelFit> Fit(CoefficientVector initial, int maxIterations, double tolerance, FitRecord? record = null,
        bool curvature = false, int used = 0, bool useSeveralStarts = false)
    {
        if (record is not null)
        {
            record.Factorization = _design.Factorization;
        }

        tolerance = Math.Min(tolerance, MaxTolerance);
        var size = _design.ParameterCount + (_counts ? _p : 0);
        var point = new double[size];
        var lower = new double[size];
        var upper = new double[size];
        Array.Fill(lower, double.NegativeInfinity);
        Array.Fill(upper, double.PositiveInfinity);

        // Optimize q = s * theta, where s is the largest absolute value in the local column.
        // This makes steps, the initial factor diagonal (0.5), and projected gradients
        // independent of column units. The zero lower bounds are unchanged. The population
        // coefficients of a count model follow, in orthonormal coordinates of their design.
        var scales = new double[size];
        var parameters = new double[size];
        _design.Initialize(point, lower);
        for (var j = 0; j < _design.ParameterCount; j++)
        {
            scales[j] = _design.ColumnMagnitude(j);
        }

        var start = _population.Rotate(initial.AsReadOnlySpan());
        for (var j = _design.ParameterCount; j < size; j++)
        {
            var column = j - _design.ParameterCount;
            scales[j] = Math.Abs(TensorPrimitives.MaxMagnitude(_population[column]));
            point[j] = scales[j] * start[column];
        }

        // Keep likelihood evaluation in the units of the design.
        double Objective(ReadOnlySpan<double> scaled, Span<double> derivative)
        {
            _cancellation.Start(FitTrial.Objective);
            PinnedPrimitives.Divide<double>(scaled, scales, parameters);
            var value = Evaluate(parameters, derivative);
            PinnedPrimitives.Divide<double>(derivative, scales, derivative);
            return value;
        }

        var iterations = 0;
        var gradient = new double[size];
        LbfgsBResult Search(ObjectiveGradient objective, Bracket? bracket = null)
        {
            // A search without bounds follows the one in a bracket, so leave an iteration for it.
            var limit = bracket is null ? maxIterations : maxIterations - 1;
            var result = iterations < LongSearch ? Advance(Math.Min(limit, LongSearch), FewSteps) : Advance(limit, ManySteps);
            return result.Status == SolverStatus.IterationLimit && iterations < limit ? Advance(limit, ManySteps) : result;

            LbfgsBResult Advance(int end, int steps)
            {
                _cancellation.Check();
                var options = new LbfgsOptions
                {
                    MaxIterations = end - iterations,
                    GradientTolerance = bracket is null ? tolerance : Math.Min(tolerance, BracketTolerance),
                    HistorySize = steps,
                };
                var part = LbfgsB.Minimize(objective, point, bracket?.Lower ?? lower, bracket?.Upper ?? upper, options);
                iterations += part.Iterations;
                part.Point.Span.CopyTo(point);
                return part;
            }
        }

        var origin = point.ToArray();
        var units = scales.ToArray();

        // Climb from a point to a peak of the likelihood, first within the bracket if there is one. A search that stops short of a
        // peak continues in other units or from another point.
        Peak Climb(double[] start, Bracket? bracket = null)
        {
            iterations = used;
            origin.CopyTo(point, 0);
            start.CopyTo(point, 0);
            units.CopyTo(scales, 0);
            if (bracket is not null && maxIterations - iterations > 1)
            {
                Search(Objective, bracket);
            }

            var (rescalings, restarts, integrated) = (0, 0, 0);
            while (true)
            {
                var search = Search(Objective);
                var value = Objective(point, gradient);
                if (search.Status is SolverStatus.LineSearchFailed or SolverStatus.Stagnation && iterations < maxIterations)
                {
                    integrated++;
                    search = Search(Integrate(Objective, point.ToArray(), value, gradient.ToArray()));
                    value = Objective(point, gradient);
                }

                var dispersion = _dispersion;
                var found = search.Converged;
                if (found)
                {
                    var rescaled = TryRescale(point, scales, gradient, tolerance);
                    if (rescaled || TryInterior(value, point, scales, gradient, tolerance, Objective))
                    {
                        (rescalings, restarts) = rescaled ? (rescalings + 1, restarts) : (rescalings, restarts + 1);
                        // Leaving a saddle is a step too. The next search may take none, so count it to limit the repeats.
                        if (iterations < maxIterations && (rescaled || ++iterations < maxIterations))
                        {
                            continue;
                        }

                        found = false;
                    }
                }

                return new(found, value, dispersion, search.ProjectedGradientNorm, point.ToArray(), scales.ToArray(), iterations,
                    rescalings, restarts, integrated);
            }
        }

        var best = Climb(origin);
        if (useSeveralStarts || (best.Found && !_counts))
        {
            // A peak that is only a little higher does not replace the first one, but a failed climb must still be compared with it.
            var (peak, failed) = best.Found ? (best, (Peak?)null) : (null, best);
            var highest = peak;
            foreach (var next in _counts ? _design.Extremes().Select(start => Climb(start)) : ClimbAgain(best))
            {
                if (!next.Found)
                {
                    failed = failed is null || next.Value < failed.Value ? next : failed;
                    continue;
                }

                highest = highest is null || next.Value < highest.Value ? next : highest;
                if (peak is null || next.Value < peak.Value - LikelihoodTolerance)
                {
                    peak = next;
                }
            }

            // A climb that ends clearly above every peak shows that none of them is the answer, even if it finds no peak itself.
            best = peak is null || (failed is not null && failed.Value < highest!.Value - LikelihoodTolerance) ? failed! : peak;
        }

        // Search a Gaussian likelihood for a higher peak. After most climbs, this takes only a few evaluations.
        IEnumerable<Peak> ClimbAgain(Peak first)
        {
            var excess = useSeveralStarts ? double.PositiveInfinity : Excess(first.Dispersion);
            if (excess > 1)
            {
                foreach (var next in ClimbWidely(first, excess > ClearExcess))
                {
                    yield return next;
                }
            }

            // A single size has a ladder of its own, which already covers it.
            if (useSeveralStarts && _design.ParameterCount > 1)
            {
                (double[] Start, double Value)[] points = [.. _design.Spread().Select(start => _design.ChooseSigns(start, ValueAt))];
                foreach (var (start, _) in points.Where(next => double.IsFinite(next.Value)).OrderBy(next => next.Value).Take(SpreadClimbs))
                {
                    yield return Climb(start);
                }
            }

            if (!first.Found)
            {
                yield break;
            }

            // At a lower peak, one group effect can also hold variation that belongs to another. The residuals do not show this.
            double[] effects = [.. Enumerable.Range(0, _design.ParameterCount).Select(j => first.Point[j] / first.Units[j] * units[j])];
            foreach (var start in _design.Alone(effects).Where(start => IsNear(start, first)))
            {
                yield return Climb(start);
            }
        }

        // The points of a ladder have no correlations, and equal or small effects. The likelihood along it may not show a peak with a
        // strong correlation or with different sizes. So also climb from fixed points of both kinds. The climbs from correlated points
        // take long with many rows, so make them only if the variance of the residuals is clearly too large.
        IEnumerable<Peak> ClimbWidely(Peak first, bool correlated) =>
            ClimbLadders().Concat((correlated ? _design.Correlated(ValueAt) : []).Select(start => Climb(start)))
                .Concat(_design.Unequal().Where(start => !first.Found || IsNear(start, first)).Select(start => Climb(start)));

        bool IsNear(double[] start, Peak peak) => ValueAt(start) < peak.Value + NearbyLikelihood;

        double ValueAt(double[] start)
        {
            units.CopyTo(scales, 0);
            return At(start).Value;
        }

        // A climb never ends at a lower likelihood than it starts from. But its steps can be long, so it can cross a low point to a
        // peak that is only a little higher than its start. If it leaves the bracket, climb again and begin within the bounds. Do not
        // use them the first time. With several terms, the way to the highest peak can lead out of the bracket.
        IEnumerable<Peak> ClimbLadders()
        {
            foreach (var bracket in Brackets())
            {
                var peak = Climb(bracket.Start);
                yield return peak;
                if (Leaves(peak, bracket))
                {
                    yield return Climb(bracket.Start, bracket);
                }
            }
        }

        bool Leaves(Peak peak, Bracket bracket)
        {
            for (var j = 0; j < _design.ParameterCount; j++)
            {
                var end = peak.Point[j] / peak.Units[j] * units[j];
                if (end < bracket.Lower[j] || end > bracket.Upper[j])
                {
                    return true;
                }
            }

            return false;
        }

        // Find the peaks along each ladder. There is one next to each rung with a higher likelihood than the rungs beside it. There
        // is also one between two rungs if the likelihood rises from each towards the other.
        IEnumerable<Bracket> Brackets()
        {
            // The lowest rung is the same point in every ladder. Evaluate it once, and climb from it at most once.
            (double Value, double[] Gradient)? lowest = null;
            var climbed = false;
            foreach (var ladder in _design.Ladders())
            {
                units.CopyTo(scales, 0);
                int[] moving = [.. Enumerable.Range(0, _design.ParameterCount).Where(j => ladder[0][j] != ladder[^1][j])];
                var values = new double[ladder.Length];
                var slopes = new double[ladder.Length];
                for (var k = 0; k < ladder.Length; k++)
                {
                    var (value, derivative) = k == 0 ? lowest ??= At(ladder[0]) : At(ladder[k]);
                    values[k] = value;
                    slopes[k] = moving.Sum(j => derivative[j]);
                }

                for (var k = 0; k < ladder.Length; k++)
                {
                    if (IsPeak(values, k))
                    {
                        if (k > 0 || !climbed)
                        {
                            climbed |= k == 0;
                            yield return Between(ladder, moving, k, k - 1, k + 1);
                        }
                    }
                    else if (k + 1 < ladder.Length && slopes[k] < 0 && slopes[k + 1] > 0 && !IsPeak(values, k + 1))
                    {
                        yield return Between(ladder, moving, values[k] < values[k + 1] ? k : k + 1, k, k + 1);
                    }
                }
            }
        }

        static bool IsPeak(double[] values, int k) =>
            (k == 0 || values[k] < values[k - 1]) && (k == values.Length - 1 || values[k] <= values[k + 1]);

        (double Value, double[] Gradient) At(double[] rung)
        {
            var derivative = new double[size];
            return (Objective(rung, derivative), derivative);
        }

        // Beyond either end of a ladder, only the usual bounds apply.
        Bracket Between(double[][] ladder, int[] moving, int start, int below, int above)
        {
            var (floor, ceiling) = (lower.ToArray(), upper.ToArray());
            foreach (var j in moving)
            {
                floor[j] = below >= 0 ? ladder[below][j] : lower[j];
                ceiling[j] = above < ladder.Length ? ladder[above][j] : upper[j];
            }

            return new(ladder[start], floor, ceiling);
        }

        // At a lower peak, the residuals hold variation that belongs to the groups. Their variance is then larger than within the
        // groups. Return the ratio of the two, or infinity if the variance within the groups cannot tell.
        double Excess(double dispersion)
        {
            var degrees = _n - _p - _d;
            if (degrees < FewDegrees)
            {
                return double.PositiveInfinity;
            }

            units.CopyTo(scales, 0);
            var value = Objective(_design.Uncorrelated(FreeEffects), gradient);
            var squares = _dispersion * (_method == MixedModelMethod.RestrictedMaximumLikelihood ? _n - _p : _n);
            return double.IsFinite(value) ? dispersion / (squares / degrees) : double.PositiveInfinity;
        }

        best.Point.CopyTo(point, 0);
        best.Units.CopyTo(scales, 0);
        if (record is not null)
        {
            record.Rescalings += best.Rescalings;
            record.InteriorRestarts += best.InteriorRestarts;
            record.IntegratedSearches += best.IntegratedSearches;
        }

        (iterations, var value, var norm) = (best.Iterations, best.Value, best.GradientNorm);
        if (best.Found && double.IsFinite(Objective(point, gradient)) && _system is { } system)
        {
            try
            {
                _cancellation.Check();
                var root = PopulationRoot(system);
                _cancellation.Check();
                var covariance = PopulationCovariance(root);
                PinnedPrimitives.Multiply<double>(gradient, scales, gradient);
                var beta = Coefficients();
                if ((_start is not null && !ResolvesResponse(beta, _dispersion)) || !ResolvesCoefficients(covariance, gradient))
                {
                    return new NotConverged(iterations) { ProjectedGradientNorm = norm };
                }

                if (!_counts)
                {
                    if (_population.GetImbalance(_design) > LargestImbalance)
                    {
                        return new NotConverged(iterations) { ProjectedGradientNorm = norm };
                    }

                    UpdateModes(system, beta);
                }

                var effects = _design.Effects(parameters, _u, _dispersion, system);
                var factors = _design.RestoreFactors(parameters);
                PopulationMeans? means = null;
                if (_start is not null)
                {
                    means = SplitMeans(_start.AsReadOnlySpan(), beta.ToArray());
                    PinnedPrimitives.Add<double>(beta, _start.AsReadOnlySpan(), beta);
                }

                var coefficients = _spec.Design.Schema.BindCoefficients(beta);
                var formula = MixedCovarianceMethod.KnownVariances;
                if (curvature && CurvatureRoot(parameters, root) is { } curved)
                {
                    (covariance, root, formula) = (PopulationCovariance(curved), curved, MixedCovarianceMethod.Curvature);
                }

                var estimates = new MixedEstimates(coefficients, covariance, root, _dispersion, -value, effects,
                    _design.Factorization, formula);
                return new MixedModelFit(_spec, _method, _order, iterations, norm, estimates, factors, means);
            }
            catch (NumericsArgumentException)
            {
                // Loss of rank in the final weighted system precludes covariance estimates.
            }
            catch (OverflowException)
            {
                // A finite objective does not guarantee representable estimates in the original units.
            }
        }

        return new NotConverged(iterations) { ProjectedGradientNorm = norm };
    }

    // Rounding error in the likelihood can hide its last improvements, above all for crossed groups with
    // large effects. The gradient is more accurate. Take the change in value since the origin from it by the
    // trapezoid rule, which is exact for a quadratic. Stay where the log likelihood itself has fallen by no
    // more than 0.01, which covers its rounding error and is negligible for inference.
    private static ObjectiveGradient Integrate(ObjectiveGradient objective, double[] origin, double value, double[] slope)
    {
        var limit = value + 0.01;
        return (point, gradient) =>
        {
            if (!(objective(point, gradient) <= limit))
            {
                return double.PositiveInfinity;
            }

            var change = 0.0;
            for (var j = 0; j < origin.Length; j++)
            {
                change += 0.5 * (slope[j] + gradient[j]) * (point[j] - origin[j]);
            }

            return change;
        };
    }

    // The likelihood depends on relative changes of a large factor, so its gradient can fall below the
    // tolerance well before the maximum. A search also stops at any gradient once a factor is within the
    // tolerance of its zero bound. Continue while the derivative with respect to a relative change exceeds
    // 0.1, which can leave an error of 5% in a standard error from two groups and less from more. The new
    // units let the tolerance bound that derivative by 0.05 and put the factor farther than the tolerance
    // from zero. The next search therefore takes at least one step, and maxIterations limits the repeats.
    private bool TryRescale(double[] point, double[] scales, double[] gradient, double tolerance)
    {
        var units = new double[_design.ParameterCount];
        var early = false;
        for (var j = 0; j < units.Length; j++)
        {
            // A relative change of a column of L changes each entry by a multiple of the entries before it in its row, or of
            // itself. Effects that are nearly collinear have a small diagonal entry, so take the largest entry from this one on.
            var size = 0.0;
            for (var k = j; k <= _design.Diagonal(j); k++)
            {
                size = Math.Max(size, Math.Abs(point[k]) * (scales[j] / scales[k]));
            }

            var steep = size * Math.Abs(gradient[j]) > 0.1;
            var unit = 20 * tolerance * size;
            units[j] = steep ? unit : Math.Max(1, unit);
            early |= steep;
        }

        for (var j = 0; j < units.Length && early; j++)
        {
            point[j] /= units[j];
            scales[j] /= units[j];
        }

        return early;
    }

    // A search in the factor L of a group covariance S = L L' can stop where another covariance gives a lower value of the
    // objective. Let G be its derivative with respect to S. At a minimum over all covariances, G has no negative eigenvalue
    // and G L = 0. The search sees only the entries of the derivative 2 G L on and below the diagonal, so check two cases:
    //
    // - If a column of L is zero, so is its derivative, whatever a change of S would do. If G has a negative eigenvalue, with
    //   eigenvector v, restart from S + t^2 v v'. This moves the variances and the covariances together, which matters where
    //   no variance alone gives a lower value.
    // - The entries of 2 G L above the diagonal can differ from zero, and so can one on it that the bound holds at zero.
    //   Then a rotation of the columns of L gives a lower value. A step along v can gain too little, because it also adds
    //   variance. Restart from the factor of (L - 2 t G L)(L - 2 t G L)', which does not raise the rank.
    private bool TryInterior(double value, double[] point, double[] scales, double[] gradient, double tolerance,
        ObjectiveGradient objective)
    {
        // Work in local predictor units. A search can change the units of the parameters.
        var units = new double[_design.ParameterCount];
        var factor = new double[units.Length];
        var singular = false;
        for (var j = 0; j < units.Length; j++)
        {
            units[j] = scales[j] / _design.ColumnMagnitude(j);
            factor[j] = point[j] / units[j];
            singular |= _design.Diagonal(j) == j && factor[j] < MixedDesign.SingularFactor;
        }

        var origin = point.ToArray();
        var nonsingular = factor.ToArray();
        if (singular)
        {
            // The gradient determines the derivative with respect to S only if L is nonsingular, so take it at S + d^2 I with
            // d = 1e-8. Rotations keep the relative precision of the small columns, so d can be negligible.
            foreach (var (first, order) in _design.FactorBlocks)
            {
                for (var k = 0; k < order; k++)
                {
                    var axis = new double[order];
                    axis[k] = 1e-8;
                    MixedDesign.AddOuterProduct(nonsingular.AsSpan(first), axis);
                }
            }

            PinnedPrimitives.Multiply<double>(nonsingular, units, point.AsSpan(0, units.Length));
            if (!double.IsFinite(objective(point, gradient)))
            {
                origin.CopyTo(point, 0);
                return false;
            }
        }

        var derivative = new double[units.Length];
        PinnedPrimitives.Multiply<double>(gradient.AsSpan(0, units.Length), units, derivative);
        foreach (var (first, order) in _design.FactorBlocks)
        {
            var slopes = MixedDesign.CovarianceDerivative(nonsingular.AsSpan(first), derivative.AsSpan(first), order);
            if (slopes.Length == 0)
            {
                continue;
            }

            if (singular)
            {
                // For a small t, the objective changes by t^2 times the eigenvalue. Start where that predicts a gain of one,
                // which suits any units and group sizes, and shrink the step to avoid passing a narrow minimum. A gain below
                // 1e-6 is negligible for inference.
                var (slope, direction) = MixedDesign.SmallestEigenvalue(slopes, order);
                for (var gain = 1.0; gain > 1e-7 && slope < 0; gain *= 0.01)
                {
                    var moved = factor.ToArray();
                    var step = Math.Sqrt(gain / -slope);
                    MixedDesign.AddOuterProduct(moved.AsSpan(first), [.. direction.Select(v => step * v)]);
                    if (Improves(moved, gain))
                    {
                        return true;
                    }
                }
            }

            // A factor of order 1 hides nothing.
            if (order == 1)
            {
                continue;
            }

            // Compare each row in the units of the search. Its last visible entry is the diagonal.
            var full = MixedDesign.FactorDerivative(slopes, factor.AsSpan(first), order);
            var steep = false;
            for (var (j, diagonal) = (0, first); j < order; j++, diagonal += j + 1)
            {
                var largest = Math.Abs(TensorPrimitives.MaxMagnitude<double>(full.AsSpan(j * order, order)));
                steep |= largest > HiddenTolerance * tolerance * units[diagonal];
            }

            if (!steep)
            {
                continue;
            }

            // For a small t, the objective falls by t times the sum of squares of 2 G L. Limit the change to the length of L.
            // Accept a gain below 1e-6 too, because the result would otherwise depend on the order of the columns, but stop
            // before rounding could decide.
            var squares = PinnedPrimitives.SumOfSquares<double>(full);
            var length = PinnedPrimitives.Norm<double>(factor.AsSpan(first, order * (order + 1) / 2));
            for (var gain = Math.Min(1, Math.Sqrt(squares) * length); gain > 1e-9; gain *= 0.1)
            {
                var moved = factor.ToArray();
                MixedDesign.Move(moved.AsSpan(first), full, -gain / squares, order);
                if (Improves(moved, gain))
                {
                    return true;
                }
            }
        }

        origin.CopyTo(point, 0);
        return false;

        bool Improves(double[] moved, double gain)
        {
            PinnedPrimitives.Multiply<double>(moved, units, point.AsSpan(0, units.Length));
            return objective(point, gradient) < value - 0.1 * gain;
        }
    }

    private double Evaluate(ReadOnlySpan<double> point, Span<double> gradient)
    {
        gradient.Clear();
        // Let go of the last system before this evaluation makes another.
        _system = null;
        _design.Update(point);
        try
        {
            return !_counts
                ? Gaussian(gradient)
                : Counts(point[_design.ParameterCount..], gradient);
        }
        catch (NumericsArgumentException)
        {
            // Reject a non-finite trial or a system that has lost positive definiteness.
            return double.PositiveInfinity;
        }
        catch (OverflowException)
        {
            return double.PositiveInfinity;
        }
    }

    private double Gaussian(Span<double> gradient)
    {
        var restricted = _method == MixedModelMethod.RestrictedMaximumLikelihood;
        var m = restricted ? _n - _p : _n;
        var system = _system = _design.Factor();
        _cancellation.Check();
        _population.Project(_design, system, response: _response);
        _cancellation.Check();
        var projected = _population.Projected(_p);
        projected[.._d].CopyTo(_u);
        var residual = projected[_d..];

        // A large balanced design can repeat the same contribution thousands
        // of times. Compensate the penalized residual sum of squares.
        var sum = 0.0;
        var rounding = 0.0;
        foreach (var value in projected)
        {
            var increment = value * value - rounding;
            var total = sum + increment;
            rounding = (total - sum) - increment;
            sum = total;
        }

        _dispersion = sum / m;
        if (!(_dispersion > 0) || !double.IsFinite(_dispersion))
        {
            return double.PositiveInfinity;
        }

        // At the penalized minimum, the derivative of the profiled sum of squares needs only the direct
        // residual term. REML adds the determinant of the projected population columns, whose derivative
        // takes their part out of the leverage of each row.
        var derivative = new double[_d];
        for (var i = 0; i < _n; i++)
        {
            _cancellation.CheckRow(i);
            _design.SolveRow(system, i, derivative);
            var active = _design.GroupCoordinates(i);
            foreach (var j in active)
            {
                derivative[j] -= residual[i] * _u[j] / _dispersion;
            }

            for (var k = 0; k < _p && restricted; k++)
            {
                var column = _population.Projected(k);
                foreach (var j in active)
                {
                    derivative[j] -= column[_d + i] * column[j];
                }
            }

            _design.AccumulateGradient(i, derivative, gradient);
        }

        return 0.5 * m * (1 + Math.Log(2 * Math.PI) + Math.Log(_dispersion)) + system.HalfLogDeterminant
            + (restricted ? _population.HalfLogDeterminant : 0);
    }

    private double Counts(ReadOnlySpan<double> rotated, Span<double> gradient)
    {
        _rotated = rotated.ToArray();
        for (var i = 0; i < _n; i++)
        {
            _eta[i] = _spec.OffsetAt(i);
        }

        for (var j = 0; j < _p; j++)
        {
            PinnedPrimitives.MultiplyAdd(_population[j], rotated[j], _eta, _eta);
        }

        var system = _system = FindMode();
        if (system is null)
        {
            return double.PositiveInfinity;
        }

        var loss = 0.5 * SumOfSquares(_u) + system.HalfLogDeterminant;
        var correction = new double[_d];
        var solved = new double[_d];
        // Accumulate the row losses with compensation. Near a stationary point the
        // line search needs to distinguish improvements of only a few ulps.
        var rounding = 0.0;
        for (var i = 0; i < _n; i++)
        {
            _cancellation.CheckRow(i);
            var eta = _eta[i] + _design.Multiply(i, _u);
            var row = CountRow.Evaluate(_spec.Response, i, eta);
            var increment = -(row.LogKernel + CountRow.LogConstant(_spec.Response, i)) - rounding;
            var updated = loss + increment;
            rounding = (updated - loss) - increment;
            loss = updated;

            // For H = I + A' W A, d(log|H|/2)/d eta_i = W'_i (a_i' H^-1 a_i)/2.
            _design.SolveRow(system, i, solved);
            var slope = _spec.Response is PoissonResponse ? 1 : -Math.Tanh(0.5 * eta);
            _third[i] = 0.5 * _weights[i] * slope * _design.Multiply(i, solved);
            _design.AddRow(i, _third[i], correction);
            var active = _design.GroupCoordinates(i);
            for (var j = 0; j < active.Length; j++)
            {
                _rowSolutions[i * active.Length + j] = solved[active[j]];
            }
        }

        if (_quadrature is not null)
        {
            _cancellation.Check();
            loss += _quadrature.Correct(_eta, _u, _weights) - rounding;
            _cancellation.Check();
            _quadrature.CorrectDerivatives(_third, _rowSolutions, correction);
        }

        // Implicitly differentiate A' score = u. A single adjoint solve accounts for
        // the movement of the conditional mode in every covariance and fixed coordinate.
        _cancellation.Check();
        system.Solve(correction, correction);
        for (var i = 0; i < _n; i++)
        {
            _cancellation.CheckRow(i);
            // Quadrature averages the score over the nodes. The Laplace approximation takes it at the mode.
            var (score, shift) = _quadrature?.Scores[i] ?? (_score[i], 0);
            var e = -score + _third[i] - _weights[i] * _design.Multiply(i, correction);
            _third[i] = e;
            var active = _design.GroupCoordinates(i);
            for (var k = 0; k < active.Length; k++)
            {
                var j = active[k];
                solved[j] = e * _u[j] + _weights[i] * _rowSolutions[i * active.Length + k] + _score[i] * correction[j]
                    + shift;
            }

            _design.AccumulateGradient(i, solved, gradient);
        }

        for (var j = 0; j < _p; j++)
        {
            gradient[_design.ParameterCount + j] = PinnedPrimitives.Dot<double>(_third, _population[j]);
        }

        return loss;
    }

    private MixedSystem? FindMode()
    {
        // A fresh origin makes evaluations independent of the optimizer's trial order.
        Array.Clear(_u);
        var step = new double[_d];
        var trial = new double[_d];
        for (var iteration = 0; iteration < 60; iteration++)
        {
            _cancellation.Check();
            var loss = ConditionalLoss(_u, update: true);
            if (!double.IsFinite(loss))
            {
                return null;
            }

            _cancellation.Check();
            var system = _design.Factor(_weights);
            PinnedPrimitives.Negate<double>(_u, step);
            for (var i = 0; i < _n; i++)
            {
                _cancellation.CheckRow(i);
                _design.AddRow(i, _score[i], step);
            }

            _cancellation.Check();
            system.Solve(step, trial);
            _cancellation.Check();
            var decrement = PinnedPrimitives.Dot<double>(step, trial);
            if (decrement <= ModeToleranceSquared || AtPredictorPrecision(trial))
            {
                // A large working weight can amplify the last rounding error in eta.
                // Apply the final Newton correction directly to the score so that the
                // outer gradient retains the conditional stationarity A' score = u.
                for (var i = 0; i < _n; i++)
                {
                    _cancellation.CheckRow(i);
                    _score[i] -= _weights[i] * _design.Multiply(i, trial);
                }

                PinnedPrimitives.Add<double>(_u, trial, _u);
                // The log determinant is first-order sensitive to the mode, even where
                // the conditional loss is stationary. Evaluate its curvature at the
                // corrected mode as well, keeping the accurate score correction above.
                var changed = false;
                for (var i = 0; i < _n; i++)
                {
                    _cancellation.CheckRow(i);
                    var row = CountRow.Evaluate(_spec.Response, i, _eta[i] + _design.Multiply(i, _u));
                    var weight = row.RootWeight * row.RootWeight;
                    changed |= weight != _weights[i];
                    _weights[i] = weight;
                }

                _cancellation.Check();
                return changed ? _design.Factor(_weights) : system;
            }

            trial.CopyTo(step, 0);
            var scale = 1.0;
            while (true)
            {
                _cancellation.Start(FitTrial.Mode);
                for (var j = 0; j < _d; j++)
                {
                    trial[j] = _u[j] + scale * step[j];
                }

                // At the last Newton step the decrease can be below rounding precision.
                if (ConditionalLoss(trial, update: false) <= loss - 1e-4 * scale * decrement + 1e-14 * (1 + loss))
                {
                    trial.CopyTo(_u, 0);
                    break;
                }

                scale *= 0.5;
                if (scale < 1e-12)
                {
                    return null;
                }
            }
        }

        return null;
    }

    private bool AtPredictorPrecision(ReadOnlySpan<double> step)
    {
        // Check the two parts of the Newton decrement separately. Keep the original
        // tolerance on the spherical coordinates and allow for rounding in each eta.
        if (PinnedPrimitives.Dot(step, step) > ModeToleranceSquared)
        {
            return false;
        }

        var precision = 2 * (Math.BitIncrement(1.0) - 1);
        for (var i = 0; i < _n; i++)
        {
            _cancellation.CheckRow(i);
            var eta = _eta[i] + _design.Multiply(i, _u);
            var change = _design.Multiply(i, step);
            if (Math.Abs(change) > precision * Math.Max(1, Math.Abs(eta)))
            {
                return false;
            }
        }

        return true;
    }

    private double ConditionalLoss(double[] u, bool update)
    {
        // Many rows can hold the same data. In a plain sum their rounding errors go the same way and add up, and a good
        // step can then look worse.
        var deviance = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        deviance.Add(SumOfSquares(u));
        for (var i = 0; i < _n; i++)
        {
            _cancellation.CheckRow(i);
            var row = CountRow.Evaluate(_spec.Response, i, _eta[i] + _design.Multiply(i, u));
            deviance.Add(row.Deviance);
            if (update)
            {
                _score[i] = row.Score;
                _weights[i] = row.RootWeight * row.RootWeight;
            }
        }

        return 0.5 * deviance.GetSum();
    }

    // Compensated for the same reason as the rows, because many groups can have the same effect.
    private static double SumOfSquares(double[] u)
    {
        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        foreach (var value in u)
        {
            sum.Add(value * value);
        }

        return sum.GetSum();
    }

    // The offsets and the means that the solver subtracted cancel, so round only their sum.
    private PopulationMeans SplitMeans(ReadOnlySpan<double> start, double[] rest)
    {
        var known = new double[_n];
        for (var i = 0; i < _n; i++)
        {
            known[i] = -LeastSquares.Difference(-_spec.OffsetAt(i), _spec.Design.RowSpan(i), start);
        }

        return new(known, rest);
    }

    // What the offset and the known means leave of a response.
    private double Remainder(GaussianResponse response, int i) => _start is null ? response.Values[i] - _spec.OffsetAt(i)
        : LeastSquares.Difference(response.Values[i], _spec.Design.RowSpan(i), _start.AsReadOnlySpan(), -_spec.OffsetAt(i));

    // The modes at the coefficients that the fit reports. Those of the search belong to coefficients with other rounding errors,
    // and large group effects multiply the difference until it exceeds the residuals.
    private void UpdateModes(MixedSystem system, ReadOnlySpan<double> coefficients)
    {
        var response = (GaussianResponse)_spec.Response;
        var rest = new double[_n];
        for (var i = 0; i < _n; i++)
        {
            rest[i] = Remainder(response, i) - PinnedPrimitives.Dot(_spec.Design.RowSpan(i), coefficients);
        }

        var projected = new double[_d + _n];
        _design.Project(system, rest, default, projected);
        projected.AsSpan(0, _d).CopyTo(_u);
    }

    private double[] Coefficients()
    {
        if (_counts)
        {
            return _population.Restore(_rotated);
        }

        var rotated = _population.ResponseCoefficients();
        PinnedPrimitives.Add<double>(rotated, _origin, rotated);
        return _population.Restore(rotated);
    }

    // A matrix B with B B' = s² (X'V^-1 X)^-1, for the residual variance s² and V at a residual variance of one.
    // The system is that of the last evaluation, whose weights are those of the final mode.
    private double[] PopulationRoot(MixedSystem system)
    {
        // A Gaussian evaluation has already projected the columns.
        if (_counts)
        {
            _population.Project(_design, system, _weights);
        }

        var root = _population.InverseRoot();
        PinnedPrimitives.Multiply<double>(root, Math.Sqrt(_dispersion), root);
        return root;
    }

    private double[] PopulationCovariance(double[] root)
    {
        var covariance = CoefficientFactor.GetCovariance(root, _p);
        return VectorKernels.AllFinite(covariance) ? covariance : throw new OverflowException();
    }

    // The projections round in proportion to the length of the response less what the solver subtracted. That can be far more than
    // the residuals, because the coefficients that it subtracts are rounded too. The factors of the design, and each coefficient
    // that the solver adds, also move the means in proportion to the length of its term. The terms are longer than their sum if
    // predictors nearly repeat each other.
    internal bool ResolvesResponse(ReadOnlySpan<double> coefficients, double dispersion) =>
        (_length + _population.GetTermLength(coefficients)) * RegressionFit.UnitRoundoff <=
        RegressionFit.LargestMovement * Math.Sqrt(dispersion);

    // Rounding changes the standard error of a coefficient in proportion to the root of its variance
    // inflation. The rank check bounds that for the design, but not for the final weights. Large group effects
    // inflate the variance too, but reach this limit only near 1e13 times the residuals. A loose tolerance can
    // also leave the coefficients far from the maximum, which the Newton decrement measures. Refuse both.
    private bool ResolvesCoefficients(ReadOnlySpan<double> covariance, ReadOnlySpan<double> gradient)
    {
        var precision = Math.BitIncrement(1.0) - 1;
        for (var j = 0; j < _p; j++)
        {
            var information = 0.0;
            for (var i = 0; i < _n; i++)
            {
                _cancellation.CheckRow(i);
                information += _weights[i] * _spec.Design[i, j] * _spec.Design[i, j];
            }

            if (Math.Sqrt(information) * Math.Sqrt(covariance[j * _p + j] / _dispersion) * precision > 0.03)
            {
                return false;
            }
        }

        return !_counts || _population.Decrement(gradient[_design.ParameterCount..]) <= 0.01;
    }
}
