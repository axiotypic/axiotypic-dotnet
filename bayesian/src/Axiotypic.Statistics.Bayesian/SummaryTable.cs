// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Globalization;
using Axiotypic.Content;
using Axiotypic.DataFrames;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>One summary per quantity, in the order requested.</summary>
/// <remarks>Indexing and enumeration give the unrounded values. Only the table from <see cref="ToContent"/> rounds them.</remarks>
public sealed class SummaryTable : IReadOnlyList<ElementSummary>, IContentSource
{
    private const string OneChainNote = "With one chain, rank R-hat compares only its two halves.";
    private const string OneChainMark = "*";
    private const string OneChainMarkNote = OneChainMark + " means one chain, so rank R-hat compares only its two halves.";

    private readonly ElementSummary[] _rows;
    private readonly Predicate<int>? _hasOneChain;

    /// <param name="rows">The summaries.</param>
    /// <param name="options">The interval.</param>
    /// <param name="hasOneChain">
    /// Whether the draws of the row at a position have only one chain, or null if none do. A summary does not hold the number.
    /// </param>
    internal SummaryTable(IEnumerable<ElementSummary> rows, SummaryOptions options, Predicate<int>? hasOneChain = null)
    {
        _rows = rows.ToArray();
        Options = options;
        _hasOneChain = hasOneChain;
    }

    /// <summary>Gets the interval used for all the rows.</summary>
    public SummaryOptions Options { get; }

    /// <inheritdoc/>
    public int Count => _rows.Length;

    /// <summary>Gets the summary at a zero-based position, in the order requested.</summary>
    /// <param name="index">The zero-based position of the summary.</param>
    /// <exception cref="ArgumentOutOfRangeException">
    /// The index is negative, or is not less than <see cref="Count"/>.
    /// </exception>
    public ElementSummary this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _rows.Length);
            return _rows[index];
        }
    }

    /// <inheritdoc/>
    public IEnumerator<ElementSummary> GetEnumerator() => ((IEnumerable<ElementSummary>)_rows).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Copies the names and all the unrounded statistics into a new data frame.</summary>
    /// <remarks>
    /// The columns <c>rHat</c> and <c>effectiveSampleSize</c> retain their original names for
    /// <see cref="ElementSummary.ClassicSplitRHat"/> and <see cref="ElementSummary.MeanEffectiveSampleSize"/>.
    /// The printed R-hat is <c>rankNormalizedRHat</c>. The other columns use the property names with a lowercase first letter.
    /// Unavailable statistics are NaN. The last three columns say how the limits were chosen, in every row. The level is
    /// a number. The kind and the quantile method are text that can be missing, such as <c>Central</c> and <c>Linear</c>,
    /// in columns of <see cref="NaValue{T}"/>. The quantile method of a shortest interval is missing, because none applies.
    /// Changes to the frame do not affect the table.
    /// </remarks>
    public DataFrame ToDataFrame() =>
    [
        Series.Create(Array.ConvertAll(_rows, row => row.Name), name: "name"),
        Column("mean", row => row.Mean),
        Column("standardDeviation", row => row.StandardDeviation),
        Column("lower", row => row.Lower),
        Column("upper", row => row.Upper),
        Column("monteCarloStandardError", row => row.MonteCarloStandardError),
        Column("effectiveSampleSize", row => row.MeanEffectiveSampleSize),
        Column("rHat", row => row.ClassicSplitRHat),
        Column("bulkEffectiveSampleSize", row => row.BulkEffectiveSampleSize),
        Column("tailEffectiveSampleSize", row => row.TailEffectiveSampleSize),
        Column("rankNormalizedRHat", row => row.RankNormalizedRHat),
        Column("intervalLevel", row => row.IntervalLevel ?? double.NaN),
        Text("intervalKind", row => row.IntervalKind?.ToString()),
        Text("quantileMethod", row => row.QuantileMethod?.ToString()),
    ];

    private Series<double> Column(string name, Converter<ElementSummary, double> value) =>
        Series.Create(Array.ConvertAll(_rows, value), name: name);

    // A frame treats a null string as a value and refuses to write one as JSON, so text that can be missing needs NaValue.
    private Series<NaValue<string>> Text(string name, Converter<ElementSummary, NaValue<string>> value) =>
        Series.Create(Array.ConvertAll(_rows, value), name: name);

    /// <summary>Describes the rows as a table, with a dash for each unavailable statistic.</summary>
    /// <param name="options">The culture for the numbers.</param>
    /// <returns>
    /// A table with every row. Its title names the interval. A note says how the limits of a central interval were estimated.
    /// </returns>
    /// <remarks>
    /// The error is the Monte Carlo standard error of the mean. The effective sample sizes are for the bulk and
    /// the tails. The last column is <see cref="ElementSummary.RankNormalizedRHat"/>, under the name that
    /// <see cref="SamplingCheck"/> gives it, rank R-hat. With one chain it compares only the two halves, and a note says so.
    /// If other rows have one from several chains, an asterisk marks each one from a single chain.
    /// The error sets the last digit of the mean, and the standard deviation can add digits to the limits of the
    /// interval. Each other column has its own number of digits, so <see cref="ContentOptions.MaxDigits"/> has no
    /// effect. Neither has <see cref="ContentOptions.MaxRows"/>. Use the rows or <see cref="ToDataFrame"/> for
    /// calculations.
    /// </remarks>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var central = Options.Interval == SummaryInterval.Central;
        var tail = (1 - Options.Level) / 2;
        RichText[] statistics = ["mean", "sd", central ? Percent(tail, options) : "lower",
            central ? Percent(1 - tail, options) : "upper", "mcse", "ess bulk", "ess tail", "rank R-hat"];

        // A table can have rows from several fits. Only a defined R-hat compares anything.
        var hasHalves = _rows.Select((row, index) => !double.IsNaN(row.RankNormalizedRHat) && _hasOneChain?.Invoke(index) == true).ToArray();
        var needsMarks = _rows.Zip(hasHalves).Any(row => !double.IsNaN(row.First.RankNormalizedRHat) && !row.Second);
        var rows = _rows.Select((row, index) => FormatRow(row, needsMarks && hasHalves[index], options)).ToArray();
        return RichContent.Create(new TableBlock(
            [new TableHeading("name"), .. statistics.Select(name => new TableHeading(name, CellAlignment.End))],
            rows)
        {
            Title = Percent(Options.Level, options) + (central ? " central interval" : " shortest interval"),
            Notes = [.. Notes()],
        });

        IEnumerable<RichText> Notes()
        {
            if (ContentNumbers.NeedNote(rows))
            {
                yield return ContentNumbers.UnavailableNote;
            }

            if (DescribeQuantiles() is { } quantiles)
            {
                yield return quantiles;
            }

            if (hasHalves.Contains(true))
            {
                yield return needsMarks ? OneChainMarkNote : OneChainNote;
            }
        }
    }

    /// <summary>
    /// Says how the limits were estimated from the draws, or gives null if no quantile method applies or the rows do not name
    /// one. If the rows use both methods, it gives the numbers of the rows that use InvertedCdf.
    /// </summary>
    internal string? DescribeQuantiles()
    {
        const string Linear = "Limits interpolate between sorted draws (Linear).";
        const string Inverted = "the first draw where the cumulative weight reaches the percentile (InvertedCdf).";
        int[] weighted = [.. Enumerable.Range(1, Count).Where(number => _rows[number - 1].QuantileMethod == QuantileMethod.InvertedCdf)];
        if (_rows.Any(row => row.QuantileMethod == QuantileMethod.Linear))
        {
            return weighted.Length == 0 ? Linear
                : $"{Linear} In {RowNumbers(weighted)}, counting from 1, each limit is instead {Inverted}";
        }

        return weighted.Length == 0 ? null : $"Each limit is {Inverted}";
    }

    // Writes 2, 4, 5, 6 as "rows 2 and 4 to 6". Names can repeat, so only a number identifies a row.
    private static string RowNumbers(int[] numbers)
    {
        var parts = new List<string>();
        for (var first = 0; first < numbers.Length;)
        {
            var last = first;
            while (last + 1 < numbers.Length && numbers[last + 1] == numbers[last] + 1)
            {
                last++;
            }

            // Two neighbors read better as separate numbers than as a range.
            if (last == first + 1)
            {
                last = first;
            }

            var start = numbers[first].ToString(CultureInfo.InvariantCulture);
            parts.Add(last == first ? start : string.Create(CultureInfo.InvariantCulture, $"{start} to {numbers[last]}"));
            first = last + 1;
        }

        return parts.Count == 1 ? (numbers.Length == 1 ? "row " : "rows ") + parts[0]
            : $"rows {string.Join(", ", parts.Take(parts.Count - 1))} and {parts[^1]}";
    }

    /// <summary>Writes the table from <see cref="ToContent"/> as plain text in the invariant culture.</summary>
    /// <returns>The text. Each line ends with <c>\n</c>.</returns>
    public override string ToString() => TextContentWriter.Render(this);

    /// <summary>Writes a probability as a percentage. A level between 0 and 1 is never 0% or 100%.</summary>
    internal static RichText Percent(double probability, ContentOptions options)
    {
        // Drop the rounding noise in (1 - level) / 2, but don't label a partial interval as 100%.
        var percent = 100 * probability;
        var hidesGap = probability < 1 && percent.ToString("G12", CultureInfo.InvariantCulture) == "100";
        return ContentNumbers.Show(percent, hidesGap ? "R" : "G12", options) + "%";
    }

    private static RichText[] FormatRow(ElementSummary row, bool hasMark, ContentOptions options)
    {
        var error = row.MonteCarloStandardError;
        var rHat = ContentNumbers.Show(row.RankNormalizedRHat, "F3", options);
        return
        [
            row.Name,
            Mean(row.Mean, error, options),
            ContentNumbers.Show(row.StandardDeviation, "G4", options),
            Limit(row.Lower, row.StandardDeviation, options),
            Limit(row.Upper, row.StandardDeviation, options),
            ContentNumbers.Show(error, "G2", options),
            ContentNumbers.Show(row.BulkEffectiveSampleSize, "F0", options),
            ContentNumbers.Show(row.TailEffectiveSampleSize, "F0", options),
            hasMark ? rHat + OneChainMark : rHat,
        ];
    }

    private static RichText Mean(double mean, double error, ContentOptions options)
    {
        if (!double.IsFinite(error) || error <= 0 || !double.IsFinite(mean))
        {
            return ContentNumbers.Show(mean, "G6", options);
        }

        // Match the last decimal of the mean to the first significant digit of its error.
        var places = -(int)Math.Floor(Math.Log10(error));
        if (places is >= 0 and <= 6 && Math.Abs(mean) < 1e9)
        {
            return ContentNumbers.Show(mean, "F" + places.ToString(CultureInfo.InvariantCulture), options);
        }

        // Use significant digits for scales that would need many zeros in fixed-point notation.
        var digits = mean == 0 ? 1 : Math.Clamp(1 + places + (int)Math.Floor(Math.Log10(Math.Abs(mean))), 1, 17);
        return ContentNumbers.Show(mean, "G" + digits.ToString(CultureInfo.InvariantCulture), options);
    }

    // Four digits, or more if four would hide a tenth of the standard deviation.
    private static RichText Limit(double value, double deviation, ContentOptions options)
    {
        var digits = 4;
        if (deviation > 0 && double.IsFinite(deviation) && double.IsFinite(value) && value != 0)
        {
            var places = (int)Math.Floor(Math.Log10(Math.Abs(value))) - (int)Math.Floor(Math.Log10(deviation));
            digits = Math.Clamp(2 + places, 4, 17);
        }

        return ContentNumbers.Show(value, "G" + digits.ToString(CultureInfo.InvariantCulture), options);
    }
}
