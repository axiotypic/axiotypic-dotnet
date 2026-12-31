// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Forecasting;

/// <summary>An average over many settings of a changing level, with the figures that show whether to trust it.</summary>
/// <remarks>The variances are means over the settings, so they can differ from those at the mean gain.</remarks>
public sealed class LevelAverage
{
    internal LevelAverage(LocalLevelRound round)
    {
        SettingCount = round.Count;
        EffectiveCount = round.EffectiveCount;
        LargestWeight = round.LargestWeight;
        Gain = round.Gain;
        LevelVariance = round.LevelVariance;
        MeasurementVariance = round.MeasurementVariance;
        Level = round.Month.Mean;
    }

    /// <summary>Gets the number of settings.</summary>
    public int SettingCount { get; }

    /// <summary>
    /// Gets the effective number of settings, one divided by the sum of the squared weights.
    /// It equals the number of settings when they all have equal weight.
    /// </summary>
    public double EffectiveCount { get; }

    /// <summary>Gets the largest share of the total weight that one setting has.</summary>
    public double LargestWeight { get; }

    /// <summary>
    /// Gets the mean gain, from 0 to 1. For each setting the gain is the share of each surprise the level keeps after
    /// many readings without gaps.
    /// </summary>
    public double Gain { get; }

    /// <summary>Gets the mean variance of the change in the level each period.</summary>
    public double LevelVariance { get; }

    /// <summary>Gets the mean variance of the error in each reading.</summary>
    public double MeasurementVariance { get; }

    /// <summary>Gets the mean of the level at the last row of the history.</summary>
    public double Level { get; }
}
