// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Forecasting;

/// <summary>The single setting of a level with a trend or a season that makes the history most likely.</summary>
public sealed class StructuralSetting
{
    internal StructuralSetting(StructuralEstimate estimate)
    {
        LevelVariance = estimate.Variances.Level;
        MeasurementVariance = estimate.Variances.Measurement;
        TrendVariance = estimate.Variances.Slope;
        SeasonVariance = estimate.Variances.Season;
        Damping = estimate.Setting.Damping;
        LogLikelihood = estimate.Model.LogLikelihood;
        Model = estimate.Model;
    }

    /// <summary>Gets the variance of the change in the level each period, beside the slope.</summary>
    public double LevelVariance { get; }

    /// <summary>Gets the variance of the error in each reading.</summary>
    public double MeasurementVariance { get; }

    /// <summary>Gets the variance of the change in the slope each period. Zero is a slope that changes only by its
    /// damping, or no trend.</summary>
    public double TrendVariance { get; }

    /// <summary>Gets the variance of the change in the season each period. Zero is a season that repeats exactly, or no
    /// season.</summary>
    public double SeasonVariance { get; }

    /// <summary>Gets the share of the slope that remains after each period. It is 1 unless the trend is damped.</summary>
    public double Damping { get; }

    /// <summary>Gets the log likelihood of the history, with unknown starting values that have no prior scale.</summary>
    public double LogLikelihood { get; }

    /// <summary>Gets the model with this setting.</summary>
    /// <remarks>
    /// Its ranges treat the setting as if it were known, so they are too narrow, most of all after a short history. If the
    /// slope or the season changes as fast as the method allows, its forecasts say so in <see cref="Forecast.Warnings"/>.
    /// </remarks>
    public ForecastModel Model { get; }
}
