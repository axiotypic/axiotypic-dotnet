// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.Optimization;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>The average over the settings of one round, and how evenly the weight is spread.</summary>
/// <param name="Count">The number of settings.</param>
/// <param name="EffectiveCount">The number of equal weights that would be as uneven.</param>
/// <param name="LargestWeight">The largest share of one setting.</param>
/// <param name="Setting">The mean of each part of the setting.</param>
/// <param name="SlopeNearLimit">The weight in the top tenth of the range of the slope.</param>
/// <param name="SeasonNearLimit">The weight in the top tenth of the range of the season.</param>
/// <param name="Month">The forecast of the next month.</param>
/// <param name="Year">The forecast of the total of the next twelve months.</param>
internal sealed record StructuralRound(int Count, double EffectiveCount, double LargestWeight, StructuralSetting Setting,
    double SlopeNearLimit, double SeasonNearLimit, LevelInterval Month, LevelInterval Year)
{
    /// <summary>Gets whether enough settings share the weight.</summary>
    internal bool HasEvenWeights =>
        EffectiveCount >= Math.Max(64, 0.1 * Count) && LargestWeight <= Math.Min(0.02, 10.0 / Count);

    /// <summary>Gets whether the weights are even enough and the range of the year stayed where it was.</summary>
    internal bool Passes(StructuralRound previous)
    {
        var limit = 0.005 * (Year.Upper - Year.Lower);
        return HasEvenWeights && Math.Abs(Year.Lower - previous.Year.Lower) <= limit
            && Math.Abs(Year.Upper - previous.Year.Upper) <= limit;
    }
}

/// <summary>Weighted settings, with the scale of each integrated exactly.</summary>
internal sealed class StructuralMixture
{
    private static readonly ScalarSolverOptions s_options = new() { AbsoluteTolerance = 1e-12, RelativeTolerance = 1e-12 };
    private readonly StructuralSetting[] _settings;
    private readonly double[] _weights;
    private readonly StudentTDistribution _student;

    internal StructuralMixture(StructuralSetting[] settings, StructuralEvidence[] evidence, double[] logWeights,
        int degreesOfFreedom)
    {
        _settings = settings;
        _student = new StudentTDistribution(degreesOfFreedom);
        DegreesOfFreedom = degreesOfFreedom;
        var largest = logWeights.Max();
        if (!double.IsFinite(largest))
        {
            throw new ArithmeticException("No setting has a likelihood that fits in a double.");
        }

        _weights = Array.ConvertAll(logWeights, weight => Math.Exp(weight - largest));
        var mass = History.Sum(_weights);
        double squares = 0, gain = 0, slope = 0, season = 0, damping = 0, slopeNear = 0, seasonNear = 0;
        for (var i = 0; i < _weights.Length; i++)
        {
            var weight = _weights[i] /= mass;
            var setting = settings[i];
            squares += weight * weight;
            gain += weight * setting.Gain;
            slope += weight * setting.Slope;
            season += weight * setting.Season;
            damping += weight * setting.Damping;
            slopeNear += setting.Slope > 0.9 * StructuralSettingRange.LargestSlope ? weight : 0;
            seasonNear += setting.Season > 0.9 * StructuralSettingRange.LargestSeason ? weight : 0;
        }

        Summary = new StructuralRound(settings.Length, 1 / squares, 1 / mass,
            new StructuralSetting(gain, slope, season, damping), slopeNear, seasonNear,
            GetInterval(Array.ConvertAll(evidence, e => e.Month), GetScales(evidence, e => e.MonthVariance)),
            GetInterval(Array.ConvertAll(evidence, e => e.Year), GetScales(evidence, e => e.YearVariance)));
    }

    internal int DegreesOfFreedom { get; }
    internal StructuralRound Summary { get; }
    internal ReadOnlySpan<StructuralSetting> Settings => _settings;
    internal ReadOnlySpan<double> Weights => _weights;

    // Given a setting, a forecast has a Student distribution around its mean, because the scale is unknown.
    private double[] GetScales(StructuralEvidence[] evidence, Func<StructuralEvidence, double> variance) =>
        Array.ConvertAll(evidence, e => Math.Sqrt(e.Squares / DegreesOfFreedom * variance(e)));

    private LevelInterval GetInterval(double[] centers, double[] scales)
    {
        var mean = 0.0;
        for (var i = 0; i < centers.Length; i++)
        {
            mean += _weights[i] * centers[i];
        }

        // More than 95% of each distribution is on the near side of its own 99th percentile.
        var reach = _student.Quantile(0.99);
        var lower = double.PositiveInfinity;
        var upper = double.NegativeInfinity;
        for (var i = 0; i < centers.Length; i++)
        {
            lower = Math.Min(lower, centers[i] - mean - reach * scales[i]);
            upper = Math.Max(upper, centers[i] - mean + reach * scales[i]);
        }

        // Measure from the mean in units of the whole width. A range can be far narrower than its distance from zero.
        var width = upper - lower;
        return new LevelInterval(mean, End(0.05), End(0.95));

        double End(double probability)
        {
            var result = RootFinding.Brent(value => Probability(value * width) - probability, lower / width, upper / width,
                s_options);
            return result.Converged
                ? mean + result.X * width
                : throw new InvalidOperationException("The end of a range did not converge.");
        }

        double Probability(double distance)
        {
            var sum = 0.0;
            for (var i = 0; i < centers.Length; i++)
            {
                sum += _weights[i] * _student.CumulativeProbability((distance - (centers[i] - mean)) / scales[i]);
            }

            return sum;
        }
    }
}
