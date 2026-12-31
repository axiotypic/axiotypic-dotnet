// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Forecasting;

/// <summary>The single setting of a changing level that makes the history most likely.</summary>
public sealed class LevelSetting
{
    internal LevelSetting(LocalLevelEstimate estimate)
    {
        Gain = estimate.Gain;
        LevelVariance = estimate.LevelVariance;
        MeasurementVariance = estimate.MeasurementVariance;
        LogLikelihood = estimate.Model.LogLikelihood;
        Model = estimate.Model;
    }

    /// <summary>
    /// Gets the gain, from 0 to 1. This is the share of each surprise the level keeps after many readings without gaps.
    /// </summary>
    public double Gain { get; }

    /// <summary>Gets the variance of the change in the level each period. Zero is a level that never changes.</summary>
    public double LevelVariance { get; }

    /// <summary>Gets the variance of the error in each reading. Zero is a random walk that is read exactly.</summary>
    public double MeasurementVariance { get; }

    /// <summary>Gets the log likelihood of the history, with an unknown starting level that has no prior scale.</summary>
    public double LogLikelihood { get; }

    /// <summary>Gets the model with this setting.</summary>
    /// <remarks>
    /// Its ranges treat the setting as known, so they can be too narrow, especially after a short history.
    /// </remarks>
    public ForecastModel Model { get; }
}
