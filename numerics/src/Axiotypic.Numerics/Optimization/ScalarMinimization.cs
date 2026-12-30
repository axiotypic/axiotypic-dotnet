// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

/// <summary>Minimization of a real-valued function on a closed interval.</summary>
public static class ScalarMinimization
{
    /// <summary>Finds a minimum by Brent's method, combining parabolic interpolation and golden-section steps.</summary>
    /// <param name="function">A continuous unimodal function with finite values throughout the interval.</param>
    /// <param name="lowerBound">The finite lower bound, evaluated first.</param>
    /// <param name="upperBound">The finite upper bound, strictly greater than the lower bound.</param>
    /// <param name="options">Position tolerances and work limits, or <see langword="null"/> for defaults.</param>
    /// <remarks>
    /// Multiple local minima or ties on a flat region away from the minimum can cause the search
    /// to discard the global minimum. Initialization samples the endpoints in order, subject to
    /// the evaluation limit. Each iteration makes one call.
    /// The search stops when each side of the best point is within the requested position tolerance
    /// <c>AbsoluteTolerance + RelativeTolerance * abs(X)</c> or contains no other representable interior
    /// point. Function roundoff can limit the accuracy of the minimum's location even when the final
    /// interval is small. Exceptions from the function propagate.
    /// <para>
    /// The search follows the procedure <c>localmin</c> in
    /// <see href="https://maths-people.anu.edu.au/~brent/pub/pub011.html">Brent (1973), chapter 5</see>.
    /// </para>
    /// </remarks>
    /// <returns>
    /// The best sampled point on convergence or budget exhaustion. If a call returns a non-finite value,
    /// the result reports that point and <see cref="SolverStatus.NonFiniteValue"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">The function is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The bounds are non-finite or not strictly increasing, or the tolerances or budgets are invalid.
    /// </exception>
    public static ScalarSolverResult Brent(
        Func<double, double> function, double lowerBound, double upperBound, ScalarSolverOptions? options = null)
    {
        options = ScalarSolverOptions.Validate(function, lowerBound, upperBound, options);
        var x = (X: lowerBound, Value: function(lowerBound));
        if (!double.IsFinite(x.Value) || options.MaxEvaluations == 1)
        {
            var status = double.IsFinite(x.Value) ? SolverStatus.EvaluationLimit : SolverStatus.NonFiniteValue;
            return new(x.X, x.Value, lowerBound, upperBound, 0, 1, status);
        }

        var w = (X: upperBound, Value: function(upperBound));
        if (!double.IsFinite(w.Value))
        {
            return new(w.X, w.Value, lowerBound, upperBound, 0, 2, SolverStatus.NonFiniteValue);
        }

        if (w.Value < x.Value)
        {
            (x, w) = (w, x);
        }

        // x is the best point. Keep two other samples w and v to fit the parabola.
        var v = w;
        var previousStep = 0.0;
        var stepLimit = 0.0;
        var iterations = 0;
        var evaluations = 2;
        while (true)
        {
            var tolerance = options.AbsoluteTolerance + options.RelativeTolerance * Math.Abs(x.X);
            var minimumStep = 0.5 * tolerance;
            var left = x.X - lowerBound;
            var right = upperBound - x.X;
            if (!double.IsFinite(tolerance))
            {
                // Compare half-distances if both the tolerance and an interval width could overflow.
                tolerance = 0.5 * options.AbsoluteTolerance + 0.5 * options.RelativeTolerance * Math.Abs(x.X);
                minimumStep = tolerance;
                left = 0.5 * x.X - 0.5 * lowerBound;
                right = 0.5 * upperBound - 0.5 * x.X;
            }

            var searchLeft = left > tolerance && Math.BitDecrement(x.X) > lowerBound;
            var searchRight = right > tolerance && Math.BitIncrement(x.X) < upperBound;
            if (!searchLeft && !searchRight)
            {
                return new(x.X, x.Value, lowerBound, upperBound, iterations, evaluations, SolverStatus.Converged);
            }

            if (iterations == options.MaxIterations || evaluations == options.MaxEvaluations)
            {
                var status = iterations == options.MaxIterations ? SolverStatus.IterationLimit : SolverStatus.EvaluationLimit;
                return new(x.X, x.Value, lowerBound, upperBound, iterations, evaluations, status);
            }

            var towardRight = searchRight && (!searchLeft || right >= left);
            var step = w.X == v.X ? double.NaN : ParabolicStep(x, w, v);
            var trial = x.X + step;
            if (Math.Abs(step) < stepLimit && trial > lowerBound && trial < upperBound)
            {
                stepLimit = 0.5 * Math.Abs(previousStep);
                // Keep the next sample away from the best point and the ends of the bracket.
                if (Math.Abs(step) < minimumStep || trial - lowerBound < minimumStep || upperBound - trial < minimumStep)
                {
                    trial = towardRight ? x.X + minimumStep : x.X - minimumStep;
                }
            }
            else
            {
                const double GoldenSection = 0.38196601125010515;
                var bound = towardRight ? upperBound : lowerBound;
                var distance = bound - x.X;
                stepLimit = 0.5 * Math.Abs(distance);
                trial = double.IsFinite(distance)
                    ? x.X + Math.CopySign(Math.Max(GoldenSection * Math.Abs(distance), minimumStep), distance)
                    : (1 - GoldenSection) * x.X + GoldenSection * bound;
            }

            if (trial == x.X)
            {
                trial = towardRight ? Math.BitIncrement(x.X) : Math.BitDecrement(x.X);
            }

            previousStep = trial - x.X;
            var sample = (X: trial, Value: function(trial));
            iterations++;
            evaluations++;
            if (!double.IsFinite(sample.Value))
            {
                return new(trial, sample.Value, lowerBound, upperBound, iterations, evaluations, SolverStatus.NonFiniteValue);
            }

            // Discard the part of the interval beyond the worse of the two points.
            if (sample.Value < x.Value)
            {
                if (trial < x.X)
                {
                    upperBound = x.X;
                }
                else
                {
                    lowerBound = x.X;
                }

                (v, w, x) = (w, x, sample);
                continue;
            }

            if (trial < x.X)
            {
                lowerBound = trial;
            }
            else
            {
                upperBound = trial;
            }

            if (sample.Value <= w.Value)
            {
                (v, w) = (w, sample);
            }
            else if (sample.Value <= v.Value || w.X == v.X)
            {
                v = sample;
            }
        }
    }

    private static double ParabolicStep(
        (double X, double Value) x, (double X, double Value) w, (double X, double Value) v)
    {
        // Center the parabola at x and scale the offsets before squaring them. A singular fit or
        // non-finite difference fails the step acceptance test and gives a golden-section step.
        var scale = Math.Max(Math.Abs(w.X - x.X), Math.Abs(v.X - x.X));
        var a = (w.X - x.X) / scale;
        var b = (v.X - x.X) / scale;
        var p = b * (w.Value - x.Value);
        var q = a * (v.Value - x.Value);
        return 0.5 * scale * ((b * p - a * q) / (p - q));
    }
}
