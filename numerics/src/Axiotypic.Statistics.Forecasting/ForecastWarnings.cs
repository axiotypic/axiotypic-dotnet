// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Forecasting;

/// <summary>Reasons to trust a forecast less. <see cref="Forecast.Warnings"/> can hold several.</summary>
[Flags]
public enum ForecastWarnings
{
    /// <summary>The method reported nothing.</summary>
    None = 0,

    /// <summary>
    /// The average over the settings did not settle. More settings could still move the ends of the ranges.
    /// </summary>
    AverageNotSettled = 1,

    /// <summary>
    /// The slope may change faster than the method allows, so the ranges can be too narrow.
    /// </summary>
    SlopeNearLimit = 2,

    /// <summary>
    /// The season may change faster than the method allows, so the ranges can be too narrow.
    /// </summary>
    SeasonNearLimit = 4,
}
