// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>
/// Tracks a level with a trend or a season and averages over its settings.
/// <see cref="Forecasters.Structural(Trend, int)"/> creates it.
/// </summary>
public sealed class AveragedStructuralForecaster : Forecaster
{
    private readonly Trend _trend;
    private readonly int _season;
    private readonly int _maxSettings;

    internal AveragedStructuralForecaster(Trend trend, int season, int maxSettings = 4096)
        : base(StructuralForecaster.GetName(trend, season) + ", averaged")
    {
        _trend = trend;
        _season = season;
        _maxSettings = maxSettings;
    }

    /// <inheritdoc cref="Forecaster.Fit{T}(IReadOnlySeries{T})"/>
    /// <returns>The fitted model. Check <see cref="AveragedStructuralModel.Warnings"/>.</returns>
    /// <exception cref="InvalidOperationException">The history follows its trend and season exactly, so it gives no
    /// scale.</exception>
    /// <exception cref="ArithmeticException">After a long gap, the history says too little about the slope to separate it
    /// from the season.</exception>
    public new AveragedStructuralModel Fit<T>(IReadOnlySeries<T> history)
        where T : struct, INumberBase<T> => (AveragedStructuralModel)base.Fit(history);

    /// <inheritdoc cref="Forecaster.Fit(ReadOnlySpan{double})"/>
    /// <returns>The fitted model. Check <see cref="AveragedStructuralModel.Warnings"/>.</returns>
    /// <exception cref="InvalidOperationException">The history follows its trend and season exactly, so it gives no
    /// scale.</exception>
    /// <exception cref="ArithmeticException">After a long gap, the history says too little about the slope to separate it
    /// from the season. An <see cref="OverflowException"/> means that a variance does not fit in a
    /// <see cref="double"/>.</exception>
    public new AveragedStructuralModel Fit(ReadOnlySpan<double> history) => (AveragedStructuralModel)base.Fit(history);

    /// <inheritdoc/>
    protected override ForecastModel FitCore(ReadOnlySpan<double> history) =>
        new AveragedStructuralModel(new StructuralEstimation(history, _trend, _season), _maxSettings);
}
