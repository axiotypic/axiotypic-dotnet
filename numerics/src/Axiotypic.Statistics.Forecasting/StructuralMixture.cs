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
/// <param name="Variances">The mean of each variance.</param>
/// <param name="SlopeNearLimit">The weight in the top tenth of the range of the slope.</param>
/// <param name="SeasonNearLimit">The weight in the top tenth of the range of the season.</param>
/// <param name="Month">The forecast of the next month.</param>
/// <param name="Year">The forecast of the total of the next twelve months.</param>
internal sealed record StructuralRound(int Count, double EffectiveCount, double LargestWeight, StructuralShares Setting,
    StructuralVariances Variances, double SlopeNearLimit, double SeasonNearLimit, LevelInterval Month, LevelInterval Year)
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
    private readonly StructuralShares[] _settings;
    private readonly double[] _weights;
    private readonly double[] _squares;
    private readonly double[] _cumulative;
    private readonly StudentTDistribution _student;

    internal StructuralMixture(StructuralShares[] settings, StructuralEvidence[] evidence, double[] logWeights,
        int degreesOfFreedom)
    {
        _settings = settings;
        _squares = Array.ConvertAll(evidence, e => e.Squares);
        _student = new StudentTDistribution(degreesOfFreedom);
        DegreesOfFreedom = degreesOfFreedom;
        var largest = logWeights.Max();
        if (!double.IsFinite(largest))
        {
            throw new ArithmeticException("No setting has a likelihood that fits in a double.");
        }

        _weights = Array.ConvertAll(logWeights, weight => Math.Exp(weight - largest));
        var mass = History.Sum(_weights);
        _cumulative = new double[_weights.Length];
        var total = 0.0;
        var variances = default(StructuralVariances);
        double squares = 0, gain = 0, slope = 0, season = 0, damping = 0, slopeNear = 0, seasonNear = 0;
        for (var i = 0; i < _weights.Length; i++)
        {
            var weight = _weights[i] /= mass;
            var setting = settings[i];
            total += weight;
            _cumulative[i] = total;
            squares += weight * weight;

            // The mean of the scale given the setting. A forecast divides by the degrees of freedom instead.
            var part = setting.GetVariances(weight * evidence[i].Squares / (degreesOfFreedom - 2));
            variances = new StructuralVariances(variances.Level + part.Level, variances.Slope + part.Slope,
                variances.Season + part.Season, variances.Measurement + part.Measurement);
            gain += weight * setting.Gain;
            slope += weight * setting.Slope;
            season += weight * setting.Season;
            damping += weight * (setting.Damping - 1);
            slopeNear += setting.Slope > 0.9 * StructuralSettingRange.LargestSlope ? weight : 0;
            seasonNear += setting.Season > 0.9 * StructuralSettingRange.LargestSeason ? weight : 0;
        }

        Summary = new StructuralRound(settings.Length, 1 / squares, 1 / mass,
            new StructuralShares(gain, slope, season, 1 + damping), variances, slopeNear, seasonNear,
            GetInterval(Array.ConvertAll(evidence, e => e.Month), GetScales(evidence, e => e.MonthVariance)),
            GetInterval(Array.ConvertAll(evidence, e => e.Year), GetScales(evidence, e => e.YearVariance)));
    }

    internal int DegreesOfFreedom { get; }
    internal StructuralRound Summary { get; }
    internal ReadOnlySpan<StructuralShares> Settings => _settings;
    internal ReadOnlySpan<double> Weights => _weights;

    /// <summary>Gets the weighted sum of squares of a setting. Its scale is this over a chi-squared value.</summary>
    internal double GetSquares(int index) => _squares[index];

    /// <summary>Chooses a setting with its weight as the probability.</summary>
    /// <param name="probability">A uniform value from zero to below one.</param>
    internal int Choose(double probability)
    {
        // Take the first setting whose total is larger. That skips settings without weight. The totals can end just off one.
        var target = probability * _cumulative[^1];
        var index = Array.BinarySearch(_cumulative, target);
        index = index < 0 ? ~index : index + 1;
        while (index < _cumulative.Length - 1 && _cumulative[index] <= target)
        {
            index++;
        }

        return index;
    }

    // Given a setting, a forecast has a Student distribution around its mean, because the scale is unknown.
    private double[] GetScales(StructuralEvidence[] evidence, Func<StructuralEvidence, double> variance) =>
        Array.ConvertAll(evidence, e => Math.Sqrt(e.Squares / DegreesOfFreedom * variance(e)));

    private LevelInterval GetInterval(double[] centers, double[] scales)
    {
        // More than 95% of each distribution is on the near side of its own 99th percentile.
        var reach = _student.Quantile(0.99);
        var lower = double.PositiveInfinity;
        var upper = double.NegativeInfinity;
        var mean = 0.0;
        for (var i = 0; i < centers.Length; i++)
        {
            lower = Math.Min(lower, centers[i] - reach * scales[i]);
            upper = Math.Max(upper, centers[i] + reach * scales[i]);
            mean += _weights[i] * centers[i];
        }

        return new LevelInterval(mean, End(0.05), End(0.95));

        double End(double probability)
        {
            var result = RootFinding.Brent(value => Probability(value) - probability, lower, upper, s_options);
            return result.Converged
                ? result.X
                : throw new InvalidOperationException("The end of a range did not converge.");
        }

        double Probability(double value)
        {
            var sum = 0.0;
            for (var i = 0; i < centers.Length; i++)
            {
                sum += _weights[i] * _student.CumulativeProbability((value - centers[i]) / scales[i]);
            }

            return sum;
        }
    }
}
