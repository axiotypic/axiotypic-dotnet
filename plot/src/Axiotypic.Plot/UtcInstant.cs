// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;

namespace Axiotypic.Plot;

/// <summary>Reads UTC ticks without resolving wall times in the host's time zone.</summary>
internal static class UtcInstant
{
    public static bool Supports<T>() => typeof(T) == typeof(DateTimeOffset) || typeof(T) == typeof(DateTime) || typeof(T) == typeof(DateTime64);

    public static long? TryTicks<T>(T value) => value switch
    {
        DateTimeOffset instant => instant.UtcTicks,
        DateTime { Kind: DateTimeKind.Utc } time => time.Ticks,
        DateTime64 milliseconds => milliseconds.UtcDateTime.Ticks,
        _ => null,
    };

    public static long Ticks<T>(T value, string parameter) =>
        TryTicks(value) ?? throw new ArgumentException("Use a DateTimeOffset, UTC DateTime or DateTime64.", parameter);

    public static string Describe(ExactNumber value) =>
        ToDateTime(value).ToString("O", CultureInfo.InvariantCulture);

    public static DateTime ToDateTime(ExactNumber value) => new((long)value.RoundToInteger(), DateTimeKind.Utc);
}

internal sealed partial class ScalePreparation
{
    private void AddInstants<T>(string layer, Column<T> column, ImmutableArray<RowRun> runs, Func<int, int?> sourceRow)
        where T : notnull
    {
        AddName(column.Name);
        if (!UtcInstant.Supports<T>() || column.Categories is not null)
        {
            Report(PlotDiagnosticCode.AxisTypeMismatch,
                "A UTC axis takes instants without categories. Use DateTimeOffset, UTC DateTime or DateTime64.", layer);
            return;
        }

        long first = long.MaxValue, last = long.MinValue;
        foreach (var run in runs)
        {
            for (var row = run.Start; row < run.Start + run.Length; row++)
            {
                cancellation.Check();
                if (UtcInstant.TryTicks(column.Values[row]) is not { } ticks)
                {
                    Report(PlotDiagnosticCode.InvalidData,
                        "A DateTime on a UTC axis must have kind Utc. Resolve local and unspecified times before plotting.",
                        layer, sourceRow(row));
                    continue;
                }

                first = Math.Min(first, ticks);
                last = Math.Max(last, ticks);
            }
        }

        if (first <= last)
        {
            Include(ExactNumber.FromInteger(first));
            Include(ExactNumber.FromInteger(last));
        }
    }
}
