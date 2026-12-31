// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Numerics.Optimization;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Forecasting;

internal readonly record struct LevelInterval(double Mean, double Lower, double Upper)
{
    internal bool CloseTo(LevelInterval previous)
    {
        var limit = 1e-4 * (Upper - Lower);
        return Math.Abs(Mean - previous.Mean) <= limit && Math.Abs(Lower - previous.Lower) <= limit &&
            Math.Abs(Upper - previous.Upper) <= limit;
    }
}

internal sealed record LocalLevelRound(int Count, double EffectiveCount, double LargestWeight, double Gain,
    double LevelVariance, double MeasurementVariance, LevelInterval Month, LevelInterval Year)
{
    internal bool Passes(LocalLevelRound previous)
    {
        var limit = 1e-3 * LevelVariance + 1e-3 * MeasurementVariance;
        return EffectiveCount >= Math.Max(64, 0.1 * Count) && LargestWeight <= Math.Min(0.02, 10.0 / Count) &&
            Math.Abs(Gain - previous.Gain) <= 1e-4 &&
            Math.Abs(LevelVariance - previous.LevelVariance) <= limit &&
            Math.Abs(MeasurementVariance - previous.MeasurementVariance) <= limit &&
            Month.CloseTo(previous.Month) && Year.CloseTo(previous.Year);
    }
}

internal readonly record struct LocalLevelDraw(double Gain, double LevelVariance, double MeasurementVariance,
    double Level, double Variance, double LevelCorrection = 0);

// The terminal variance is at unit innovation scale. The two predictive scales
// already include B/m and the covariance of all months in the total.
internal readonly record struct LevelComponent(double Gain, double Squares, double Level, double Variance,
    double MonthScale, double YearScale);

/// <summary>A discrete gain distribution with the conditional scale integrated exactly.</summary>
internal sealed class LocalLevelMixture
{
    private static readonly ScalarSolverOptions s_options = new() { AbsoluteTolerance = 1e-14, RelativeTolerance = 1e-14 };
    private readonly LevelComponent[] _components;
    private readonly double[] _weights;
    private readonly double[] _cumulative;
    private readonly StudentTDistribution _student;
    private readonly LocalLevelUnits _units;

    internal int DegreesOfFreedom { get; }
    internal LocalLevelRound Normalized { get; }
    internal LocalLevelRound Summary { get; }
    internal ReadOnlySpan<double> Weights => _weights;
    internal double Gain(int index) => _components[index].Gain;

    internal LocalLevelMixture(ReadOnlySpan<LevelComponent> components, ReadOnlySpan<double> logWeights,
        int degreesOfFreedom, LocalLevelUnits units)
    {
        if (components.IsEmpty || components.Length != logWeights.Length)
        {
            throw new ArgumentException("Supply one weight per component and at least one component.", nameof(logWeights));
        }

        ArgumentOutOfRangeException.ThrowIfLessThan(degreesOfFreedom, 3);
        _units = units;
        _components = components.ToArray();
        _student = new StudentTDistribution(degreesOfFreedom);
        DegreesOfFreedom = degreesOfFreedom;
        _weights = new double[components.Length];
        _cumulative = new double[components.Length];
        var largest = double.NegativeInfinity;
        foreach (var logWeight in logWeights)
        {
            largest = Math.Max(largest, logWeight);
        }

        if (!double.IsFinite(largest))
        {
            throw new ArgumentException("The weights must have finite, positive total mass.", nameof(logWeights));
        }

        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        for (var i = 0; i < _weights.Length; i++)
        {
            _weights[i] = Math.Exp(logWeights[i] - largest);
            sum.Add(_weights[i]);
            _cumulative[i] = sum.GetSum();
        }

        var mass = sum.GetSum();
        var squares = new ExactProductSum();
        var gain = new ExactProductSum();
        var level = new ExactProductSum();
        var change = new ExactProductSum();
        var noise = new ExactProductSum();
        for (var i = 0; i < _weights.Length; i++)
        {
            _cumulative[i] /= mass;
            var weight = _weights[i] / mass;
            _weights[i] = weight;
            var item = components[i];
            // E[s | a,y] = B/(m-2). Predictive Student scales use B/m instead.
            var scale = item.Squares / (degreesOfFreedom - 2);
            squares.AddProduct(weight, weight);
            gain.AddProduct(weight, item.Gain);
            level.AddProduct(weight, item.Level);
            change.AddProduct(weight, scale * item.Gain * item.Gain);
            noise.AddProduct(weight, scale * (1 - item.Gain));
        }

        var mean = level.GetSum();
        Normalized = new LocalLevelRound(components.Length, 1 / squares.GetSum(), 1 / mass, gain.GetSum(),
            change.GetSum(), noise.GetSum(), Interval(mean, annual: false), Interval(12 * mean, annual: true));
        Summary = units.Restore(Normalized);
    }

    // Expose forecast probabilities in observation units while solving for
    // endpoints before a large offset can round the entire interval away.
    internal double MonthProbability(double value) => Probability(_units.Center(value, 1), annual: false);
    internal double YearProbability(double value) => Probability(_units.Center(value, 12), annual: true);

    private double Probability(double value, bool annual)
    {
        var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        for (var i = 0; i < _components.Length; i++)
        {
            var item = _components[i];
            var distance = annual ? (value - 12 * item.Level) / item.YearScale : (value - item.Level) / item.MonthScale;
            sum.Add(_weights[i] * _student.CumulativeProbability(distance));
        }

        return Math.Min(1, sum.GetSum());
    }

    private LevelInterval Interval(double mean, bool annual)
    {
        // Every component has more than 95% of its mass below its own
        // 99th percentile. This brackets both mixture quantiles with slack.
        var tail = _student.Quantile(0.99);
        var lower = double.PositiveInfinity;
        var upper = double.NegativeInfinity;
        foreach (var item in _components)
        {
            var center = annual ? 12 * item.Level : item.Level;
            var margin = tail * (annual ? item.YearScale : item.MonthScale);
            lower = Math.Min(lower, center - margin);
            upper = Math.Max(upper, center + margin);
        }

        double Endpoint(double probability)
        {
            var result = RootFinding.Brent(x => Probability(x, annual) - probability, lower, upper, s_options);
            return result.Converged ? result.X : throw new InvalidOperationException("The mixture quantile did not converge.");
        }

        return new LevelInterval(mean, Endpoint(0.05), Endpoint(0.95));
    }

    // Supply independent uniform [0,1) and chi-square(m) variates once per
    // path. All months on that path share the resulting setting.
    internal LocalLevelDraw Draw(double probability, double chiSquare)
    {
        if (!(probability >= 0 && probability < 1))
        {
            throw new ArgumentOutOfRangeException(nameof(probability));
        }

        if (!(chiSquare > 0) || !double.IsFinite(chiSquare))
        {
            throw new ArgumentOutOfRangeException(nameof(chiSquare));
        }

        // Find the first strictly larger cumulative mass. This skips any
        // zero-weight components even at a stratum boundary or at zero.
        var lower = 0;
        var upper = _cumulative.Length - 1;
        while (lower < upper)
        {
            var middle = lower + (upper - lower) / 2;
            if (probability < _cumulative[middle])
            {
                upper = middle;
            }
            else
            {
                lower = middle + 1;
            }
        }

        var item = _components[lower];
        var exponent = Math.ILogB(chiSquare);
        var scale = item.Squares / Math.ScaleB(chiSquare, -exponent);
        // Keep the part of the level lost to a large common offset. It can change which way a simulated reading rounds.
        var offset = Math.ScaleB(item.Level, _units.Exponent);
        var level = _units.Origin + offset;
        if (!double.IsFinite(level))
        {
            throw new OverflowException("The simulated level is too large for a double.");
        }

        var correction = FloatingPointSummation<double>.RoundingError(_units.Origin, offset, level);
        return new LocalLevelDraw(item.Gain, _units.RestoreVariance(scale * item.Gain * item.Gain, exponent),
            _units.RestoreVariance(scale * (1 - item.Gain), exponent), level,
            _units.RestoreVariance(scale * item.Variance, exponent), correction);
    }
}
