// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Statistics.Bayesian.Sampling;

// Neal's funnel, equation 29 in https://jmlr.org/papers/v27/25-1452.html
// omega ~ N(0, 3^2). In centered coordinates, x_i | omega ~ N(0, exp(omega)).
// In noncentered coordinates, z_i ~ N(0, 1) and x_i = z_i exp(omega/2).
internal sealed class Funnel(bool centered) : ILogDensity
{
    private long _evaluations;
    public long Evaluations => Interlocked.Read(ref _evaluations);
    public int CoordinateCount => 10;

    public double Evaluate(ReadOnlySpan<double> position, Span<double> gradient)
    {
        Interlocked.Increment(ref _evaluations);
        var omega = position[0];
        var precision = centered ? Math.Exp(-omega) : 1;
        double squared = 0;
        for (var j = 1; j < position.Length; j++)
        {
            squared += position[j] * position[j];
            gradient[j] = -position[j] * precision;
        }

        var quadratic = squared * precision;
        var d = position.Length - 1;
        gradient[0] = -omega / 9 + (centered ? 0.5 * (quadratic - d) : 0);
        var logDensity = -omega * omega / 18 - 0.5 * (quadratic + (centered ? d * omega : 0));
        if (!double.IsFinite(logDensity))
        {
            gradient.Fill(double.NaN);
            return double.NegativeInfinity;
        }

        return logDensity;
    }

    // Use separate targets so these checks do not contribute to the evaluation counts.
    internal static void CheckCoordinates()
    {
        var centered = new Funnel(true);
        var noncentered = new Funnel(false);
        double[] z = [0, 1, -1, 0.5, -0.5, 2, -2, 0.25, -0.25, 0];
        foreach (var omega in new[] { -6.0, 0, 6.0 })
        {
            z[0] = omega;
            var x = Array.ConvertAll(z, value => value * Math.Exp(omega / 2));
            x[0] = omega;
            var logJacobian = (x.Length - 1) * omega / 2;
            var difference = centered.CheckGradient(x) + logJacobian - noncentered.CheckGradient(z);
            if (!(Math.Abs(difference) < 1e-12))
            {
                throw new InvalidOperationException($"The two log densities disagree at omega = {omega}.");
            }
        }
    }

    private double CheckGradient(double[] point)
    {
        const double Step = 1e-5;
        var gradient = new double[point.Length];
        var scratch = new double[point.Length];
        var logDensity = Evaluate(point, gradient);
        for (var i = 0; i < point.Length; i++)
        {
            var original = point[i];
            point[i] = original + Step;
            var upper = Evaluate(point, scratch);
            point[i] = original - Step;
            var lower = Evaluate(point, scratch);
            point[i] = original;
            var difference = (upper - lower) / (2 * Step);
            if (!(Math.Abs(gradient[i] - difference) < 1e-7))
            {
                throw new InvalidOperationException($"Gradient mismatch at omega = {point[0]}, coordinate {i}.");
            }
        }

        return logDensity;
    }
}
