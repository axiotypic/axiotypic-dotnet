// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>Extension methods over <see cref="ReadOnlySeries"/>.</summary>
public static class ReadOnlySeriesExtensions
{
    /// <summary>
    /// Gets the series with elements typed to the specified <typeparamref name="T"/>.
    /// </summary>
    /// <param name="series">The series.</param>
    /// <typeparam name="T">The element type.</typeparam>
    /// <exception cref="ArgumentNullException"><paramref name="series"/> is <see langword="null"/>.</exception>
    /// <exception cref="InvalidDataException">The elements of <paramref name="series"/> are not of type
    /// <typeparamref name="T"/>.</exception>
    public static ReadOnlySeries<T> CastToSeriesWithElementType<T>(this ReadOnlySeries series)
        where T : IEquatable<T>
    {
        ArgumentNullException.ThrowIfNull(series);

        if (series is not ReadOnlySeries<T> typedData)
        {
            throw new InvalidDataException(
                $"Expected series to be of type `{typeof(ReadOnlySeries<T>)}` but was `{series.GetType()}`.");
        }

        return typedData;
    }
}
