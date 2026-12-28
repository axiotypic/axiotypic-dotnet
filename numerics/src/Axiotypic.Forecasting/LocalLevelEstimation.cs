// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Optimization;

namespace Axiotypic.Forecasting;

/// <summary>The maximum likelihood setting and the filter evaluated there.</summary>
internal sealed record LocalLevelEstimate(double Gain, double LevelVariance, double MeasurementVariance,
    LocalLevelModel Model, int Evaluations)
{
    internal bool AtBoundary => Gain is 0 or 1;
}

/// <summary>Estimates the two variances with an unknown starting level.</summary>
internal sealed class LocalLevelEstimation
{
    private readonly record struct Candidate(double Gain, double Scale, double LogLikelihood, double Score);

    private readonly Dictionary<double, Candidate> _samples = [];
    private readonly double[] _values;
    private readonly int _maxEvaluations;

    private LocalLevelEstimation(ReadOnlySpan<double> history, int exponent, int maxEvaluations)
    {
        _maxEvaluations = maxEvaluations;
        _values = new double[history.Length];
        // Scale before evaluating any residual squares. Retain the original
        // readings for the final fit so a translation never rounds them twice.
        for (var i = 0; i < history.Length; i++)
        {
            _values[i] = Math.ScaleB(history[i], -exponent);
        }
    }

    internal static LocalLevelEstimate Fit(ReadOnlySpan<double> history, int maxEvaluations = 1024)
    {
        History.ThrowIfInfinite(history, nameof(history));
        var count = 0;
        var minimum = double.PositiveInfinity;
        var maximum = double.NegativeInfinity;
        foreach (var value in history)
        {
            if (!double.IsNaN(value))
            {
                count++;
                minimum = Math.Min(minimum, value);
                maximum = Math.Max(maximum, value);
            }
        }

        if (count < 3)
        {
            throw new ArgumentException("Estimating both variances needs at least three observed values.", nameof(history));
        }

        if (minimum == maximum)
        {
            throw new InvalidOperationException("A constant history has no positive maximum likelihood scale.");
        }

        var exponent = Math.ILogB(Math.Max(Math.Abs(minimum), Math.Abs(maximum)));
        var search = new LocalLevelEstimation(history, exponent, maxEvaluations);
        var best = search.FindMaximum();
        var q = Restore(best.Scale * (best.Gain * best.Gain), exponent);
        var r = Restore(best.Scale * (1 - best.Gain), exponent);
        var model = new LocalLevelForecaster(q, r, initialLevel: null, initialVariance: 0).Filter(history);
        return new LocalLevelEstimate(best.Gain, q, r, model, search._samples.Count);
    }

    private static double Restore(double value, int exponent)
    {
        var variance = Math.ScaleB(value, 2 * exponent);
        if (!double.IsFinite(variance) || (value > 0 && variance == 0))
        {
            throw new OverflowException("The estimated variance is outside the range of a double.");
        }

        return variance;
    }

    private Candidate Evaluate(double gain)
    {
        if (_samples.TryGetValue(gain, out var cached))
        {
            return cached;
        }

        if (_samples.Count >= _maxEvaluations)
        {
            throw new InvalidOperationException("The variance search exhausted its evaluation budget.");
        }

        var profile = LocalLevelProfile.Evaluate(_values, gain);
        var sample = new Candidate(gain, profile.Scale, profile.LogLikelihood, profile.Score);
        if (!double.IsFinite(sample.LogLikelihood) || !double.IsFinite(sample.Score))
        {
            throw new ArithmeticException("The variance profile or its derivative is not finite.");
        }

        _samples.Add(gain, sample);
        return sample;
    }

    private Candidate FindMaximum()
    {
        var candidates = new List<Candidate>();
        var left = Evaluate(0);
        var right = Evaluate(1);
        if (left.Score <= 0)
        {
            candidates.Add(left);
        }

        if (right.Score >= 0)
        {
            candidates.Add(right);
        }

        // Compare modes from both scans. A score bracket is more informative
        // than a rounded likelihood near a flat maximum or a boundary.
        Scan(64, candidates);
        Scan(128, candidates);
        var best = candidates.MaxBy(x => x.LogLikelihood);
        var tolerance = 1e-13 * Math.Max(1, Math.Abs(best.LogLikelihood));
        foreach (var other in candidates)
        {
            if (best.LogLikelihood - other.LogLikelihood <= tolerance && Math.Abs(best.Gain - other.Gain) > 1e-10)
            {
                throw new InvalidOperationException("The data do not distinguish competing variance estimates.");
            }
        }

        foreach (var sample in _samples.Values)
        {
            if (sample.LogLikelihood > best.LogLikelihood + tolerance)
            {
                throw new InvalidOperationException("The variance search could not resolve the largest likelihood.");
            }
        }

        return best;
    }

    private void Scan(int intervals, List<Candidate> candidates)
    {
        var previous = Evaluate(0);
        for (var i = 1; i <= intervals; i++)
        {
            var sine = double.SinPi(0.5 * i / intervals);
            var current = Evaluate(sine * sine);
            if (previous.Score > 0 && current.Score <= 0)
            {
                var root = RootFinding.Brent(x => Evaluate(x).Score, previous.Gain, current.Gain);
                if (!root.Converged)
                {
                    throw new InvalidOperationException("The variance score search did not converge.");
                }

                candidates.Add(Evaluate(root.X));
            }

            previous = current;
        }
    }
}
