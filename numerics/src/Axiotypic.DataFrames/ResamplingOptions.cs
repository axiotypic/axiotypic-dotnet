// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.DataFrames;

/// <summary>The calendar that <see cref="Resampler"/> uses, and the last day that the data covers.</summary>
public sealed record ResamplingOptions
{
    /// <summary>What to do with a period that has no observations. Defaults to leaving it out.</summary>
    /// <remarks>
    /// The other choices give every period a row, from the first observation to the last one or to the period that
    /// holds <see cref="DataThrough"/>, whichever is later. A lag of one row is then a lag of one period.
    /// </remarks>
    public EmptyPeriodHandling EmptyPeriodHandling { get; init; }

    /// <summary>The month that starts the year, from 1 to 12. Defaults to January.</summary>
    /// <remarks>
    /// This moves the start of <see cref="ResamplingFrequency.Yearly"/> and
    /// <see cref="ResamplingFrequency.Quarterly"/> periods, and does nothing at other frequencies. A period is
    /// identified by its first day. With 4, March 2024 belongs to the year that starts on 1 April 2023.
    /// </remarks>
    public int FirstMonthOfYear { get; init; } = 1;

    /// <summary>
    /// The last day that the data covers in full, or <see langword="null"/> if that is not known. It is a day in the
    /// calendar of the periods. For <see cref="DateTimeOffset"/> and <see cref="DateTime64"/> this is a UTC day.
    /// </summary>
    /// <remarks>
    /// With a value, the result has a <see cref="Resampler.CompleteSeriesName"/> series, which is
    /// <see langword="false"/> for each period that ends after this day. Without one, the result says nothing about
    /// completeness, because the date of the last observation does not settle it.
    /// </remarks>
    public DateOnly? DataThrough { get; init; }

    internal static void Validate(ResamplingOptions options)
    {
        if (!Enum.IsDefined(options.EmptyPeriodHandling))
        {
            throw new NotSupportedException($"Unsupported choice for empty periods: {options.EmptyPeriodHandling}");
        }

        if (options.FirstMonthOfYear is < 1 or > 12)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options), options.FirstMonthOfYear, "The first month of the year must be from 1 to 12.");
        }
    }
}
