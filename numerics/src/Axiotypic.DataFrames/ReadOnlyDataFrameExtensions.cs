// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using Axiotypic.Numerics;

namespace Axiotypic.DataFrames;

/// <summary>Extension methods over <see cref="ReadOnlyDataFrame"/>.</summary>
public static class ReadOnlyDataFrameExtensions
{
    /// <summary>
    /// Gets the series with the specified name from the data frame.
    /// </summary>
    /// <exception cref="ArgumentNullException">The frame or name is null.</exception>
    /// <exception cref="ArgumentException">The name is empty or white space.</exception>
    /// <exception cref="KeyNotFoundException">The frame has no series with that name.</exception>
    public static ReadOnlySeries GetRequiredNamedSeries(this ReadOnlyDataFrame dataFrame, string name)
    {
        ArgumentNullException.ThrowIfNull(dataFrame);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        return dataFrame[name] ?? throw new KeyNotFoundException(
            $"The series '{MessageText.Describe(name)}' was not found in the data frame.");
    }

    /// <summary>
    /// Gets the series with the specified name and ensures it has elements of type <typeparamref name="T"/>.
    /// </summary>
    /// <exception cref="ArgumentNullException">The frame or name is null.</exception>
    /// <exception cref="ArgumentException">The name is empty or white space.</exception>
    /// <exception cref="KeyNotFoundException">The frame has no series with that name.</exception>
    /// <exception cref="InvalidDataException">The series does not have elements of type <typeparamref name="T"/>.</exception>
    public static ReadOnlySeries<T> GetRequiredNamedSeriesWithElementType<T>(this ReadOnlyDataFrame dataFrame, string name)
        where T : IEquatable<T>
    {
        return dataFrame.GetRequiredNamedSeries(name).CastToSeriesWithElementType<T>();
    }

    /// <summary>
    /// Resamples the specified series in the data frame to a new frequency using the specified method.
    /// </summary>
    /// <typeparam name="T">The type of the values in the series to resample.</typeparam>
    /// <param name="dataFrame">The data frame containing the series to resample.</param>
    /// <param name="dateSeriesName">The name of the series containing the <see cref="DateTimeOffset"/> values, in chronological order.</param>
    /// <param name="valueSeriesName">The name of the series containing the values to resample.</param>
    /// <param name="frequency">The frequency to resample the series to.</param>
    /// <param name="method">The method to use for resampling the series.</param>
    /// <returns>A new <see cref="ReadOnlyDataFrame"/> containing the resampled series, with a <c>"period"</c> series of type <see cref="ReadOnlySeries{DateTimeOffset}"/> and a <c>"value"</c> series of type <see cref="ReadOnlySeries{T}"/> for the resampled values.</returns>
    /// <remarks>Dates are converted to UTC first. The periods returned have zero offset, and a calendar day
    /// is a UTC day, not a day in the offset of the input. An integer <typeparamref name="T"/> drops the
    /// fraction of a mean.</remarks>
    /// <exception cref="ArgumentException">A name is empty or white space, or the dates are out of order.</exception>
    /// <exception cref="KeyNotFoundException">The frame has no series with one of the names.</exception>
    /// <exception cref="InvalidDataException">
    /// The dates are not <see cref="DateTimeOffset"/> values, or the values are not of type <typeparamref name="T"/>.
    /// </exception>
    /// <exception cref="NotSupportedException">The frequency or method is unknown.</exception>
    /// <exception cref="OverflowException">A sum overflows.</exception>
    // RS0027 keeps a call from matching two overloads if a later release adds a parameter to one of them. The other
    // overload differs only in its required options, so no call matches both.
#pragma warning disable RS0027 // API with optional parameter(s) should have the most parameters amongst its public overloads
    public static ReadOnlyDataFrame Resample<T>(
#pragma warning restore RS0027
        this ReadOnlyDataFrame dataFrame,
        string dateSeriesName,
        string valueSeriesName,
        ResamplingFrequency frequency,
        ResamplingMethod method = ResamplingMethod.Mean)
        where T : struct, INumber<T>, IEquatable<T>
    {
        var dates = dataFrame.GetRequiredNamedSeriesWithElementType<DateTimeOffset>(dateSeriesName);
        var values = dataFrame.GetRequiredNamedSeriesWithElementType<T>(valueSeriesName);

        return Resampler.Resample(dates.AsReadOnlySpan(), values.AsReadOnlySpan(), frequency, method);
    }

    /// <summary>
    /// Resamples the specified series in the data frame to a new frequency using the specified method and calendar.
    /// </summary>
    /// <typeparam name="T">The type of the values in the series to resample.</typeparam>
    /// <param name="dataFrame">The data frame containing the series to resample.</param>
    /// <param name="dateSeriesName">The name of the series containing the <see cref="DateTimeOffset"/> values, in chronological order.</param>
    /// <param name="valueSeriesName">The name of the series containing the values to resample.</param>
    /// <param name="frequency">The frequency to resample the series to.</param>
    /// <param name="method">The method to use for resampling the series.</param>
    /// <param name="options">The start of the year, what to do with empty periods, and how far the data runs.</param>
    /// <returns>The frame that the overload without options gives, with a <see cref="Resampler.CompleteSeriesName"/> series
    /// of type <see cref="ReadOnlySeries{Boolean}"/> as well if <see cref="ResamplingOptions.DataThrough"/> has a
    /// value.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The first month of the year is outside 1 to 12.</exception>
    /// <exception cref="NotSupportedException">The frequency, method or choice for empty periods is unknown.</exception>
    /// <exception cref="OverflowException">A period has no observations, its value should be missing, and
    /// <typeparamref name="T"/> has no NaN or NA. Or a sum overflows.</exception>
    /// <inheritdoc cref="Resample{T}(ReadOnlyDataFrame, string, string, ResamplingFrequency, ResamplingMethod)"/>
    public static ReadOnlyDataFrame Resample<T>(
        this ReadOnlyDataFrame dataFrame,
        string dateSeriesName,
        string valueSeriesName,
        ResamplingFrequency frequency,
        ResamplingMethod method,
        ResamplingOptions options)
        where T : struct, INumber<T>, IEquatable<T>
    {
        var dates = dataFrame.GetRequiredNamedSeriesWithElementType<DateTimeOffset>(dateSeriesName);
        var values = dataFrame.GetRequiredNamedSeriesWithElementType<T>(valueSeriesName);

        return Resampler.Resample(dates.AsReadOnlySpan(), values.AsReadOnlySpan(), frequency, method, options);
    }
}
