// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>Extension methods over <see cref="IReadOnlySeries"/> and <see cref="ReadOnlySeries"/>.</summary>
public static class ReadOnlySeriesExtensions
{
    /// <summary>Checks whether the element type can store NA or NaN, so that a join can leave a gap in the column.</summary>
    /// <remarks>The answer depends on the type and not on the values. It is true for floating-point types, whose
    /// <see cref="IReadOnlySeries.IsNullable"/> is false. It is false for plain text: null text counts
    /// as missing, but a join never fills a gap with null. Use <see cref="FrameColumnExtensions.AllowMissing"/> to convert
    /// a column that cannot store a gap, and <see cref="ColumnProfile.MissingCount"/> to count the values that are missing.</remarks>
    /// <param name="series">The series to check.</param>
    /// <exception cref="ArgumentNullException"><paramref name="series"/> is <see langword="null"/>.</exception>
    /// <exception cref="ArgumentException">The element type of <paramref name="series"/> is not supported.</exception>
    public static bool CanStoreMissing(this IReadOnlySeries series)
    {
        ArgumentNullException.ThrowIfNull(series);
        return Series.OperationsFor(series).CanStoreMissing;
    }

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
