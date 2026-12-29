// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>Tracks a changing level and averages over its settings. <see cref="Forecasters.LocalLevel()"/> creates it.</summary>
public sealed class AveragedLevelForecaster : Forecaster
{
    private readonly int _maxSettings;

    internal AveragedLevelForecaster(int maxSettings = 4096)
        : base("Local level (averaged)")
    {
        _maxSettings = maxSettings;
    }

    /// <inheritdoc cref="Forecaster.Fit{T}(IReadOnlySeries{T})"/>
    /// <returns>The fitted model. Check <see cref="AveragedLevelModel.IsStable"/>.</returns>
    /// <exception cref="InvalidOperationException">Every known value is the same, so the history gives no scale.</exception>
    public new AveragedLevelModel Fit<T>(IReadOnlySeries<T> history)
        where T : struct, INumberBase<T> => (AveragedLevelModel)base.Fit(history);

    /// <inheritdoc cref="Forecaster.Fit(ReadOnlySpan{double})"/>
    /// <returns>The fitted model. Check <see cref="AveragedLevelModel.IsStable"/>.</returns>
    /// <exception cref="InvalidOperationException">Every known value is the same, so the history gives no scale.</exception>
    /// <exception cref="OverflowException">A variance does not fit in a <see cref="double"/>.</exception>
    public new AveragedLevelModel Fit(ReadOnlySpan<double> history) => (AveragedLevelModel)base.Fit(history);

    /// <inheritdoc/>
    protected override ForecastModel FitCore(ReadOnlySpan<double> history) =>
        new AveragedLevelModel(LocalLevelWeighting.Fit(history, maxDraws: _maxSettings));
}
