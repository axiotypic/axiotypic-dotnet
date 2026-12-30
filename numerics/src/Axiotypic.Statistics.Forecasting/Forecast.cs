// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.InteropServices;
using Axiotypic.Content;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>A forecast of one or more periods and of their total.</summary>
public class Forecast : IContentSource
{
    /// <summary>Combines the forecasts of each period with a forecast of their total.</summary>
    /// <param name="periods">The forecast of each period, the nearest first. They are copied.</param>
    /// <param name="total">The forecast of the sum of the periods. Work out its range from how the errors of the periods
    /// move together. The sum of their ranges is not the range of the sum.</param>
    /// <exception cref="ArgumentException">There are no periods, or one of them is <see langword="null"/>.</exception>
    public Forecast(IEnumerable<ForecastValue> periods, ForecastValue total)
    {
        ArgumentNullException.ThrowIfNull(periods);
        ArgumentNullException.ThrowIfNull(total);
        ForecastValue[] copy = [.. periods];
        if (copy.Length == 0 || copy.Contains(null))
        {
            throw new ArgumentException("A forecast needs at least one period, and none can be null.", nameof(periods));
        }

        Periods = ImmutableCollectionsMarshal.AsImmutableArray(copy);
        Total = total;
    }

    /// <summary>Gets the number of periods in the forecast.</summary>
    public int Horizon => Periods.Count;

    /// <summary>Gets the forecast of each period. The first is one period ahead.</summary>
    public IReadOnlyList<ForecastValue> Periods { get; }

    /// <summary>Gets the forecast of the sum of all the periods.</summary>
    /// <remarks>
    /// Its range is not the sum of the ranges in <see cref="Periods"/>, which would be too wide unless the errors of the
    /// periods always moved together. If errors in one period tend to carry over to the next, as they do for
    /// <see cref="Forecasters.LastValue"/>, it is also wider than for errors that have nothing to do with each other.
    /// </remarks>
    public ForecastValue Total { get; }

    /// <summary>Gets the reasons to trust the forecast less. The printed forecast starts with them.</summary>
    /// <remarks>
    /// Only <see cref="Forecasters.Structural(Trend, int)"/> sets these. For any other method this is
    /// <see cref="ForecastWarnings.None"/>, which does not mean that its assumptions hold.
    /// </remarks>
    public ForecastWarnings Warnings { get; internal init; }

    /// <summary>
    /// Shows any <see cref="Warnings"/>, and then the forecast and its 90% prediction intervals, with the total in the last row.
    /// </summary>
    /// <remarks>
    /// Periods start at 1. <see cref="ContentOptions.MaxRows"/> limits the periods shown, leaving out periods from
    /// the middle and always keeping the total. Only the values shown are asked for an interval. A point forecast has
    /// empty limits. If a custom <see cref="ForecastValue"/> throws when asked for an interval, the table keeps the
    /// point and reports the failure without the exception message.
    /// </remarks>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        var shown = Math.Min(Horizon, options.MaxRows ?? Horizon);
        var last = shown / 2;
        var first = shown - last;
        var rows = new List<Row>(shown + 1);
        var failures = 0;
        for (var i = 0; i < shown; i++)
        {
            var index = i < first ? i : i + (Horizon - shown);
            AddRow(index + 1, Periods[index]);
        }

        AddRow(null, Total);

        List<ContentColumn<Row>> columns =
        [
            new("Period", row => row.Period is int period ? period : "Total"),
            new("Forecast", row => row.Point),
        ];
        List<RichText> notes = [];
        if (rows.Any(row => row.Lower.HasValue))
        {
            columns.Add(new("Lower", row => row.Lower));
            columns.Add(new("Upper", row => row.Upper));
            notes.Add("Lower and Upper are the limits of a 90% prediction interval.");
            notes.Add("Adding the period limits can give the wrong interval for the total.");
            if (rows.Any(row => !row.Lower.HasValue))
            {
                notes.Add("Blank limits mean that no interval is available for that forecast.");
            }
        }
        else
        {
            notes.Add("No prediction intervals are available for the forecasts shown.");
        }

        var table = new TableBlock(TableBlock.Create(options, rows, [.. columns]))
        {
            Notes = [.. notes],
            Omitted = shown < Horizon ? new OmittedRows(first, Horizon - shown) : null,
        };
        List<Block> blocks = [];
        if (Warnings.HasFlag(ForecastWarnings.AverageNotSettled))
        {
            blocks.Add(new CalloutBlock(CalloutKind.Warning,
                "The average over the settings did not settle. The ranges below can still move by more than usual."));
        }

        if (Warnings.HasFlag(ForecastWarnings.SlopeNearLimit))
        {
            blocks.Add(new CalloutBlock(CalloutKind.Warning,
                "The slope may change faster than this method allows, so the ranges can be too narrow."));
        }

        if (Warnings.HasFlag(ForecastWarnings.SeasonNearLimit))
        {
            blocks.Add(new CalloutBlock(CalloutKind.Warning,
                "The season may change faster than this method allows, so the ranges can be too narrow."));
        }

        blocks.Add(table);
        if (failures > 0)
        {
            blocks.Add(new CalloutBlock(CalloutKind.Warning,
                options.Text($"Could not calculate the 90% prediction interval for {failures} of {rows.Count} rows shown.")));
        }

        return RichContent.Create([.. blocks]);

        void AddRow(int? period, ForecastValue value)
        {
            (double Lower, double Upper)? limits = null;
            try
            {
                if (value.TryGetInterval(0.9, out var interval))
                {
                    limits = interval;
                }
            }
#pragma warning disable CA1031 // A caller's interval calculation can throw anything, even when printing in a debugger.
            catch (Exception)
#pragma warning restore CA1031
            {
                failures++;
            }

            rows.Add(new Row(period, value.Point, limits?.Lower, limits?.Upper));
        }
    }

    /// <summary>Writes the forecast as plain text in the invariant culture with the default display limits.</summary>
    public override string ToString() => TextContentWriter.Render(this);

    private readonly record struct Row(int? Period, double Point, double? Lower, double? Upper);
}
