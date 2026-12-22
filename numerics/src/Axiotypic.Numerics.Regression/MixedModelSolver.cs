// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics.Tensors;
using Axiotypic.Modelling;
using Axiotypic.Numerics.Optimization;

namespace Axiotypic.Numerics.Regression;

// Penalised least squares with spherical random coordinates, following Bates et al. (2015),
// Fitting Linear Mixed-Effects Models Using lme4, doi:10.18637/jss.v067.i01.
// For counts integrate out only the random coordinates by Laplace approximation.
internal sealed class MixedModelSolver
{
    private const double ModeToleranceSquared = 1e-20;
    private readonly RegressionSpec _spec;
    private readonly MixedModelMethod _method;
    private readonly MixedDesign _design;
    private readonly int _n;
    private readonly int _p;
    private readonly int _d;
    private readonly double[] _u;
    private readonly double[] _beta;
    private readonly double[] _residual;
    private readonly double[] _weights;
    private readonly double[] _eta;
    private readonly double[] _score;
    private readonly double[] _third;
    private double _dispersion = 1;

    internal MixedModelSolver(RegressionSpec spec, MixedModelMethod method)
    {
        _spec = spec;
        _method = method;
        _design = new(spec);
        _n = spec.Design.RowCount;
        _p = spec.Design.ColumnCount;
        _d = _design.Dimension;
        _u = new double[_d];
        _beta = new double[_p];
        _residual = new double[_n];
        _weights = new double[_n];
        _eta = new double[_n];
        _score = new double[_n];
        _third = new double[_n];
        Array.Fill(_weights, 1);
    }

    internal MixedModelFit Fit(CoefficientVector initial, int maxIterations, double tolerance)
    {
        var size = _design.ParameterCount + (_method == MixedModelMethod.Laplace ? _p : 0);
        var point = new double[size];
        var lower = new double[size];
        var upper = new double[size];
        Array.Fill(lower, double.NegativeInfinity);
        Array.Fill(upper, double.PositiveInfinity);
        _design.Initialise(point, lower);
        if (_method == MixedModelMethod.Laplace)
        {
            initial.AsReadOnlySpan().CopyTo(point.AsSpan(_design.ParameterCount));
        }

        var options = new LbfgsOptions { MaxIterations = maxIterations, GradientTolerance = tolerance };
        var search = LbfgsB.Minimize(Evaluate, point, lower, upper, options);
        var iterations = search.Iterations;
        var gradient = new double[size];

        // At a zero scale the derivative in factor coordinates can vanish even at a local maximum.
        // Probe each active bound and restart inside the box only on a genuine decrease.
        while (search.Converged && TryInterior(search, lower, point, gradient))
        {
            if (iterations >= maxIterations)
            {
                return new(_spec, _method, FitStatus.NotConverged, iterations, search.ProjectedGradientNorm);
            }

            options = options with { MaxIterations = maxIterations - iterations };
            search = LbfgsB.Minimize(Evaluate, point, lower, upper, options);
            iterations += search.Iterations;
        }

        var norm = search.ProjectedGradientNorm;
        if (search.Converged && double.IsFinite(Evaluate(search.Point.Span, gradient)))
        {
            try
            {
                var covariance = PopulationCovariance();
                var effects = _design.Effects(search.Point.Span, _u, _dispersion);
                var estimates = new MixedEstimates(_spec.Design.Schema.BindCoefficients(_beta), covariance,
                    _dispersion, -search.Value, effects);
                return new(_spec, _method, FitStatus.Success, iterations, norm, estimates);
            }
            catch (NumericsArgumentException)
            {
                // Loss of rank in the final weighted system precludes covariance estimates.
            }
            catch (OverflowException)
            {
                // A finite objective alone does not guarantee representable estimates.
            }
        }

        return new(_spec, _method, FitStatus.NotConverged, iterations, norm);
    }

    private bool TryInterior(LbfgsBResult search, double[] lower, double[] point, double[] gradient)
    {
        search.Point.Span.CopyTo(point);
        for (var j = 0; j < _design.ParameterCount; j++)
        {
            if (lower[j] == 0 && point[j] == 0)
            {
                // Probe in local predictor units and shrink to avoid stepping past a
                // narrow minimum. At a zero factor the variance changes quadratically.
                var magnitude = _design.ColumnMagnitude(j);
                for (var step = 0.01; step >= 1e-8; step *= 0.1)
                {
                    point[j] = step / magnitude;
                    if (Evaluate(point, gradient) < search.Value - 1e-12 * (1 + Math.Abs(search.Value)))
                    {
                        return true;
                    }
                }

                point[j] = 0;
            }
        }

        return false;
    }

    private double Evaluate(ReadOnlySpan<double> point, Span<double> gradient)
    {
        gradient.Clear();
        _design.Update(point);
        try
        {
            return _spec.Response is GaussianResponse response
                ? Gaussian(response, gradient)
                : Laplace(point[_design.ParameterCount..], gradient);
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

    private double Gaussian(GaussianResponse response, Span<double> gradient)
    {
        var restricted = _method == MixedModelMethod.RestrictedMaximumLikelihood;
        var m = restricted ? _n - _p : _n;
        var system = _design.Factor(joint: true);
        var solution = new double[system.Order];
        for (var i = 0; i < _n; i++)
        {
            _residual[i] = response.Values[i] - OffsetAt(i);
            _design.AddRow(i, _residual[i], solution);
        }

        system.Solve(solution, solution);
        solution.AsSpan(0, _d).CopyTo(_u);
        solution.AsSpan(_d).CopyTo(_beta);
        var sum = TensorPrimitives.Dot<double>(_u, _u);
        for (var i = 0; i < _n; i++)
        {
            _residual[i] -= _design.Multiply(i, solution);
            sum += _residual[i] * _residual[i];
        }

        _dispersion = sum / m;
        if (!(_dispersion > 0) || !double.IsFinite(_dispersion))
        {
            return double.PositiveInfinity;
        }

        // REML retains the fixed columns in the determinant. At the penalised minimum,
        // the derivative of the profiled sum of squares needs only the direct residual term.
        var determinant = restricted ? system : _design.Factor(joint: false);
        var derivative = new double[determinant.Order];
        for (var i = 0; i < _n; i++)
        {
            SolveRow(determinant, i, derivative);
            for (var j = 0; j < _d; j++)
            {
                derivative[j] -= _residual[i] * _u[j] / _dispersion;
            }

            _design.AccumulateGradient(i, derivative, gradient);
        }

        return 0.5 * m * (1 + Math.Log(2 * Math.PI) + Math.Log(_dispersion)) + HalfLogDeterminant(determinant);
    }

    private double Laplace(ReadOnlySpan<double> beta, Span<double> gradient)
    {
        beta.CopyTo(_beta);
        for (var i = 0; i < _n; i++)
        {
            _eta[i] = OffsetAt(i) + TensorPrimitives.Dot(_spec.Design.RowSpan(i), beta);
        }

        var system = FindMode();
        if (system is null)
        {
            return double.PositiveInfinity;
        }

        var loss = 0.5 * TensorPrimitives.Dot<double>(_u, _u) + HalfLogDeterminant(system);
        var correction = new double[_d];
        var solved = new double[_d];
        for (var i = 0; i < _n; i++)
        {
            var eta = _eta[i] + _design.Multiply(i, _u);
            var row = CountRow.Evaluate(_spec.Response, i, eta);
            loss -= row.LogKernel + (_spec.Response is PoissonResponse events
                ? events.SaturatedLogLikelihood(i) : ((BinomialResponse)_spec.Response).LogCombinations(i));

            // For H = I + A' W A, d(log|H|/2)/d eta_i = W'_i (a_i' H^-1 a_i)/2.
            SolveRow(system, i, solved);
            var slope = _spec.Response is PoissonResponse ? 1 : -Math.Tanh(0.5 * eta);
            _third[i] = 0.5 * _weights[i] * slope * _design.Multiply(i, solved);
            _design.AddRow(i, _third[i], correction);
        }

        // Implicitly differentiate A' score = u. A single adjoint solve accounts for
        // the movement of the conditional mode in every covariance and fixed coordinate.
        system.Solve(correction, correction);
        for (var i = 0; i < _n; i++)
        {
            var e = -_score[i] + _third[i] - _weights[i] * _design.Multiply(i, correction);
            for (var j = 0; j < _p; j++)
            {
                gradient[_design.ParameterCount + j] += e * _spec.Design[i, j];
            }

            SolveRow(system, i, solved);
            for (var j = 0; j < _d; j++)
            {
                solved[j] = e * _u[j] + _weights[i] * solved[j] + _score[i] * correction[j];
            }

            _design.AccumulateGradient(i, solved, gradient);
        }

        return loss;
    }

    private CholeskyFactorization? FindMode()
    {
        // A fresh origin makes evaluations independent of the optimiser's trial order.
        Array.Clear(_u);
        var step = new double[_d];
        var trial = new double[_d];
        for (var iteration = 0; iteration < 60; iteration++)
        {
            var loss = ConditionalLoss(_u, update: true);
            if (!double.IsFinite(loss))
            {
                return null;
            }

            var system = _design.Factor(joint: false, _weights);
            TensorPrimitives.Negate<double>(_u, step);
            for (var i = 0; i < _n; i++)
            {
                _design.AddRow(i, _score[i], step);
            }

            system.Solve(step, trial);
            var decrement = TensorPrimitives.Dot<double>(step, trial);
            if (decrement <= ModeToleranceSquared || AtPredictorPrecision(trial))
            {
                // A large working weight can amplify the last rounding error in eta.
                // Apply the final Newton correction directly to the score so that the
                // outer gradient retains the conditional stationarity A' score = u.
                for (var i = 0; i < _n; i++)
                {
                    _score[i] -= _weights[i] * _design.Multiply(i, trial);
                }

                TensorPrimitives.Add<double>(_u, trial, _u);
                return system;
            }

            trial.CopyTo(step, 0);
            var scale = 1.0;
            while (true)
            {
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
        if (TensorPrimitives.Dot(step, step) > ModeToleranceSquared)
        {
            return false;
        }

        var precision = 2 * (Math.BitIncrement(1.0) - 1);
        for (var i = 0; i < _n; i++)
        {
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
        var deviance = TensorPrimitives.Dot<double>(u, u);
        for (var i = 0; i < _n; i++)
        {
            var row = CountRow.Evaluate(_spec.Response, i, _eta[i] + _design.Multiply(i, u));
            deviance += row.Deviance;
            if (update)
            {
                _score[i] = row.Score;
                _weights[i] = row.RootWeight * row.RootWeight;
            }
        }

        return 0.5 * deviance;
    }

    private double[] PopulationCovariance()
    {
        var system = _design.Factor(joint: true, _weights);
        var column = new double[system.Order];
        var covariance = new double[checked(_p * _p)];
        for (var j = 0; j < _p; j++)
        {
            Array.Clear(column);
            column[_d + j] = 1;
            system.Solve(column, column);
            for (var k = 0; k <= j; k++)
            {
                var value = column[_d + k] * _dispersion;
                if (!double.IsFinite(value))
                {
                    throw new OverflowException();
                }

                covariance[k * _p + j] = covariance[j * _p + k] = value;
            }
        }

        return covariance;
    }

    private double OffsetAt(int i) => _spec.Offset is { } offset ? offset.Values[i] : 0;

    private void SolveRow(CholeskyFactorization system, int i, double[] solved)
    {
        Array.Clear(solved);
        _design.AddRow(i, 1, solved);
        system.Solve(solved, solved);
    }

    private static double HalfLogDeterminant(CholeskyFactorization system)
    {
        var lower = system.GetL();
        var value = 0.0;
        for (var j = 0; j < system.Order; j++)
        {
            value += Math.Log(lower[j * system.Order + j]);
        }

        return value;
    }
}
