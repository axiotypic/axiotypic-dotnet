// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>A forecasting method, before it has seen any data.</summary>
/// <remarks>
/// To write a method, derive from this class and from <see cref="ForecastModel"/>. A method should not change when it is
/// fitted, so that one instance can be fitted to many series.
/// </remarks>
public abstract class Forecaster
{
    /// <summary>Records the name of the method.</summary>
    /// <exception cref="ArgumentException">The name is empty or white space.</exception>
    protected Forecaster(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        Name = name;
    }

    /// <summary>Gets the name that a report gives the method.</summary>
    public string Name { get; }

    /// <summary>Fits the method to the past values of a series.</summary>
    /// <typeparam name="T">The type of the values. Each is converted to <see cref="double"/>, which can round it.</typeparam>
    /// <param name="history">The past values in order of time, with one row for each period. NaN or NA marks a missing
    /// value.</param>
    /// <remarks>
    /// This counts rows and does not look at dates. <see cref="Resampler"/> leaves out empty periods by default, and a
    /// season of 12 rows can then be more than a year. Set <see cref="ResamplingOptions.EmptyPeriodHandling"/> to give every
    /// period a row.
    /// </remarks>
    /// <exception cref="ArgumentException">The history holds an infinite value, or too few values for the
    /// method.</exception>
    /// <exception cref="OverflowException">A value is too large for a <see cref="double"/>.</exception>
    /// <exception cref="InvalidOperationException">A custom method returned no model, or the method cannot fit the
    /// supplied data. See the requirements of each method in <see cref="Forecasters"/>.</exception>
    public ForecastModel Fit<T>(IReadOnlySeries<T> history)
        where T : struct, INumberBase<T>
    {
        return FitChecked(History.Read(history, nameof(history)));
    }

    /// <summary>Fits the method to past values, where NaN marks a missing one.</summary>
    /// <inheritdoc cref="Fit{T}(IReadOnlySeries{T})"/>
    public ForecastModel Fit(ReadOnlySpan<double> history)
    {
        History.ThrowIfInfinite(history, nameof(history));

        return FitChecked(history);
    }

    private ForecastModel FitChecked(ReadOnlySpan<double> history) =>
        FitCore(history) ?? throw new InvalidOperationException("The method returned no fitted model.");

    /// <summary>Fits the method to past values, which are finite or NaN.</summary>
    /// <param name="history">The past values in order of time. Copy what the model needs, because the values can change
    /// after this returns. The span can be empty.</param>
    /// <exception cref="ArgumentException">The history is too short for the method.</exception>
    protected abstract ForecastModel FitCore(ReadOnlySpan<double> history);
}
