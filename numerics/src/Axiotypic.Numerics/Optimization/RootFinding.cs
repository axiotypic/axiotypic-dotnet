// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Optimization;

/// <summary>Finds a zero of a continuous real function on a closed interval.</summary>
public static class RootFinding
{
    /// <summary>
    /// Finds a root by Brent–Dekker iteration, combining safeguarded secant and inverse quadratic
    /// interpolation steps with bisection.
    /// </summary>
    /// <param name="function">A continuous function with finite values throughout the interval.</param>
    /// <param name="lowerBound">The finite lower bound, evaluated first.</param>
    /// <param name="upperBound">The finite upper bound, strictly greater than the lower bound.</param>
    /// <param name="options">Position tolerances and work limits, or <see langword="null"/> for defaults.</param>
    /// <returns>
    /// The endpoint with the smaller absolute residual, or the offending sample if a value is non-finite.
    /// Check <see cref="ScalarSolverResult.Status"/> before using the result.
    /// </returns>
    /// <remarks>
    /// An exact zero ends the search immediately and collapses the bracket. Otherwise the endpoint
    /// values must have opposite signs, or the search reports <see cref="SolverStatus.InvalidBracket"/>.
    /// Convergence requires a bracket no wider than <c>AbsoluteTolerance + RelativeTolerance * abs(X)</c>
    /// or adjacent representable endpoints. This is a position test and assumes continuity.
    /// Each interior evaluation counts as one iteration. Exceptions from the function propagate.
    /// <para>
    /// <see cref="Brent"/> follows <see href="https://doi.org/10.1093/comjnl/14.4.422">Brent (1971)</see>.
    /// <see cref="Bisection"/> halves the bracket as in
    /// <see href="https://maths-people.anu.edu.au/~brent/pub/pub011.html">Brent (1973), section 4.3</see>.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentNullException">The function is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The interval or options are invalid.</exception>
    public static ScalarSolverResult Brent(
        Func<double, double> function, double lowerBound, double upperBound, ScalarSolverOptions? options = null)
    {
        options = ScalarSolverOptions.Validate(function, lowerBound, upperBound, options);
        return Solve(function, lowerBound, upperBound, options, interpolate: true);
    }

    /// <summary>Finds a root by bisecting the bracket at every iteration.</summary>
    /// <inheritdoc cref="Brent"/>
    public static ScalarSolverResult Bisection(
        Func<double, double> function, double lowerBound, double upperBound, ScalarSolverOptions? options = null)
    {
        options = ScalarSolverOptions.Validate(function, lowerBound, upperBound, options);
        return Solve(function, lowerBound, upperBound, options, interpolate: false);
    }

    private static ScalarSolverResult Solve(
        Func<double, double> function, double lower, double upper, ScalarSolverOptions options, bool interpolate)
    {
        var a = new Sample(lower, function(lower));
        if (!double.IsFinite(a.Value) || a.Value == 0)
        {
            return Finish(a, lower, upper, 0, 1);
        }

        if (options.MaxEvaluations == 1)
        {
            return new(a.X, a.Value, lower, upper, 0, 1, SolverStatus.EvaluationLimit);
        }

        var b = new Sample(upper, function(upper));
        if (!double.IsFinite(b.Value) || b.Value == 0)
        {
            return Finish(b, lower, upper, 0, 2);
        }

        // Keep b at the endpoint with the smaller residual. Comparing signs directly avoids
        // underflow when two nonzero function values have a product that rounds to zero.
        if (Math.Abs(a.Value) < Math.Abs(b.Value))
        {
            (a, b) = (b, a);
        }

        if ((a.Value < 0) == (b.Value < 0))
        {
            return new(b.X, b.Value, lower, upper, 0, 2, SolverStatus.InvalidBracket);
        }

        var iterations = 0;
        var evaluations = 2;
        var previous = a;
        var previousDistance = Math.Abs(b.X - a.X);
        var bisected = true;
        while (true)
        {
            var width = upper - lower;
            var tolerance = options.AbsoluteTolerance + options.RelativeTolerance * Math.Abs(b.X);
            // A bracket can span more than double.MaxValue, as can its tolerance.
            var narrow = double.IsFinite(width)
                ? width <= tolerance
                : upper / 2 - lower / 2 <=
                    options.AbsoluteTolerance / 2 + options.RelativeTolerance / 2 * Math.Abs(b.X);
            if (narrow || Math.BitIncrement(lower) == upper)
            {
                return new(b.X, b.Value, lower, upper, iterations, evaluations, SolverStatus.Converged);
            }

            if (iterations == options.MaxIterations || evaluations == options.MaxEvaluations)
            {
                var status = iterations == options.MaxIterations
                    ? SolverStatus.IterationLimit
                    : SolverStatus.EvaluationLimit;
                return new(b.X, b.Value, lower, upper, iterations, evaluations, status);
            }

            // Adding half the rounded width to the lower bound can lose the midpoint
            // when the endpoints nearly cancel. Halve first only if their sum overflows.
            var sum = lower + upper;
            var x = double.IsFinite(sum) ? sum / 2 : lower / 2 + upper / 2;

            // After interpolation, compare against the distance two steps back. After bisection
            // compare against the last step. Slow or unsafe proposals force a new bisection.
            var distance = Math.Abs(b.X - previous.X);
            var limit = bisected ? distance : previousDistance;
            bisected = true;
            if (interpolate && double.IsFinite(width) && limit > tolerance)
            {
                var step = Interpolate(a, b, previous);
                if (Math.Abs(step) < Math.Min(0.75 * width, limit / 2))
                {
                    if (Math.Abs(step) < tolerance / 2)
                    {
                        step = Math.CopySign(tolerance / 2, a.X - b.X);
                    }

                    var trial = b.X + step;
                    if (trial > lower && trial < upper)
                    {
                        x = trial;
                        bisected = false;
                    }
                }
            }

            var sample = new Sample(x, function(x));
            iterations++;
            evaluations++;
            if (!double.IsFinite(sample.Value) || sample.Value == 0)
            {
                return Finish(sample, lower, upper, iterations, evaluations);
            }

            previousDistance = distance;
            previous = b;
            if ((sample.Value < 0) == (a.Value < 0))
            {
                a = sample;
            }
            else
            {
                b = sample;
            }

            if (Math.Abs(a.Value) < Math.Abs(b.Value))
            {
                (a, b) = (b, a);
            }

            lower = Math.Min(a.X, b.X);
            upper = Math.Max(a.X, b.X);
        }
    }

    private static ScalarSolverResult Finish(Sample sample, double lower, double upper, int iterations, int evaluations)
    {
        return sample.Value == 0
            ? new(sample.X, sample.Value, sample.X, sample.X, iterations, evaluations, SolverStatus.Converged)
            : new(sample.X, sample.Value, lower, upper, iterations, evaluations, SolverStatus.NonFiniteValue);
    }

    private static double Interpolate(Sample a, Sample b, Sample c)
    {
        // Evaluate the inverse interpolant at zero relative to b. Scaling by a's residual
        // avoids overflow in the secant denominator for large residuals of opposite sign.
        var ratio = b.Value / a.Value;
        var secant = (b.X - a.X) * (ratio / (1 - ratio));
        if (!double.IsNormal(ratio))
        {
            // The ratio can underflow even when the step is representable. For a wide
            // interval with tiny ordinates, multiplying by the smaller ordinate first
            // also avoids overflowing the inverse slope.
            var slope = (b.X - a.X) / a.Value;
            secant = double.IsFinite(slope) ? slope * b.Value : (b.X - a.X) * b.Value / a.Value;
        }

        if (c.Value == a.Value || c.Value == b.Value)
        {
            return secant;
        }

        // Three distinct ordinates give a quadratic in the function value. The contribution
        // of b vanishes in these coordinates. The caller discards non-finite proposals.
        return secant * Weight(c.Value, a.Value)
            + (c.X - b.X) * Weight(b.Value, c.Value) * Weight(a.Value, c.Value);

        static double Weight(double value, double other)
        {
            var difference = value - other;
            return double.IsFinite(difference) ? value / difference : (value / 2) / (value / 2 - other / 2);
        }
    }

    private readonly record struct Sample(double X, double Value);
}
