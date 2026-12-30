// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Forecasting;

/// <summary>
/// An average over many settings of a level with a trend or a season, with the figures that show whether to trust it.
/// </summary>
/// <remarks>Each variance and the damping is a mean over the settings.</remarks>
public sealed class StructuralAverage
{
    internal StructuralAverage(StructuralRound round)
    {
        SettingCount = round.Count;
        EffectiveCount = round.EffectiveCount;
        LargestWeight = round.LargestWeight;
        LevelVariance = round.Variances.Level;
        MeasurementVariance = round.Variances.Measurement;
        TrendVariance = round.Variances.Slope;
        SeasonVariance = round.Variances.Season;
        Damping = round.Setting.Damping;
    }

    /// <summary>Gets the number of settings.</summary>
    public int SettingCount { get; }

    /// <summary>
    /// Gets how many settings with equal weights would say as much: one divided by the sum of the squared weights.
    /// </summary>
    public double EffectiveCount { get; }

    /// <summary>Gets the largest share of the total weight that one setting has.</summary>
    public double LargestWeight { get; }

    /// <summary>Gets the mean variance of the change in the level each period, beside the slope.</summary>
    public double LevelVariance { get; }

    /// <summary>Gets the mean variance of the error in each reading.</summary>
    public double MeasurementVariance { get; }

    /// <summary>Gets the mean variance of the change in the slope each period, or 0 without a trend.</summary>
    public double TrendVariance { get; }

    /// <summary>Gets the mean variance of the change in the season each period, or 0 without a season.</summary>
    public double SeasonVariance { get; }

    /// <summary>Gets the mean share of the slope that remains after each period. It is 1 unless the trend is damped.</summary>
    public double Damping { get; }
}
