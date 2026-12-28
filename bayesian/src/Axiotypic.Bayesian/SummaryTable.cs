// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Globalization;
using Axiotypic.Content;
using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>One summary per quantity, in the order requested.</summary>
/// <remarks>Indexing and enumeration give the unrounded values. Only the table from <see cref="ToContent"/> rounds them.</remarks>
public sealed class SummaryTable : IReadOnlyList<ElementSummary>, IContentSource
{
    private readonly ElementSummary[] _rows;

    internal SummaryTable(IEnumerable<ElementSummary> rows, SummaryOptions options)
    {
        _rows = rows.ToArray();
        Options = options;
    }

    /// <summary>Gets the interval used for all the rows.</summary>
    public SummaryOptions Options { get; }

    /// <inheritdoc/>
    public int Count => _rows.Length;

    /// <inheritdoc/>
    public ElementSummary this[int index] => _rows[index];

    /// <inheritdoc/>
    public IEnumerator<ElementSummary> GetEnumerator() => ((IEnumerable<ElementSummary>)_rows).GetEnumerator();

    IEnumerator IEnumerable.GetEnumerator() => GetEnumerator();

    /// <summary>Copies the names and all the unrounded statistics into a new data frame.</summary>
    /// <remarks>
    /// Column names are the property names of <see cref="ElementSummary"/> with a lowercase first letter.
    /// Unavailable statistics are NaN. Changes to the frame do not affect the table.
    /// </remarks>
    public DataFrame ToDataFrame() =>
    [
        Series.Create(Array.ConvertAll(_rows, row => row.Name), name: "name"),
        Column("mean", row => row.Mean),
        Column("standardDeviation", row => row.StandardDeviation),
        Column("lower", row => row.Lower),
        Column("upper", row => row.Upper),
        Column("monteCarloStandardError", row => row.MonteCarloStandardError),
        Column("effectiveSampleSize", row => row.EffectiveSampleSize),
        Column("rHat", row => row.RHat),
        Column("bulkEffectiveSampleSize", row => row.BulkEffectiveSampleSize),
        Column("tailEffectiveSampleSize", row => row.TailEffectiveSampleSize),
        Column("rankNormalizedRHat", row => row.RankNormalizedRHat),
    ];

    private Series<double> Column(string name, Converter<ElementSummary, double> value) =>
        Series.Create(Array.ConvertAll(_rows, value), name: name);

    /// <summary>Describes the rows as a table, with a dash for each unavailable statistic.</summary>
    /// <param name="options">The culture for the numbers.</param>
    /// <returns>A table with every row. Its title names the interval.</returns>
    /// <remarks>
    /// The error is the Monte Carlo standard error of the mean. The effective sample sizes are for the bulk and
    /// the tails. R-hat is rank normalized. The error sets the last digit of the mean, and each other column has its own
    /// number of digits, so <see cref="ContentOptions.MaxDigits"/> has no effect. Neither has
    /// <see cref="ContentOptions.MaxRows"/>. Use the rows or <see cref="ToDataFrame"/> for calculations.
    /// </remarks>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var numbers = ContentNumbers.Format(options);
        var central = Options.Interval == SummaryInterval.Central;
        var tail = (1 - Options.Level) / 2;
        string[] statistics = ["mean", "sd", central ? Percent(tail, numbers) : "lower",
            central ? Percent(1 - tail, numbers) : "upper", "mcse", "ess bulk", "ess tail", "rhat"];
        var rows = Array.ConvertAll(_rows, row => FormatRow(row, numbers));
        return RichContent.Create(new TableBlock(
            [new TableHeading("name"), .. statistics.Select(name => new TableHeading(name, CellAlignment.End))],
            rows.Select(row => row.Select(RichText.FromString)))
        {
            Title = Percent(Options.Level, numbers) + (central ? " central interval" : " shortest interval"),
            Notes = ContentNumbers.NeedNote(rows) ? [ContentNumbers.UnavailableNote] : [],
        });
    }

    /// <summary>Writes the table from <see cref="ToContent"/> as plain text in the invariant culture.</summary>
    /// <returns>The text. Each line ends with <c>\n</c>.</returns>
    public override string ToString() => TextContentWriter.Render(this);

    private static string Percent(double probability, NumberFormatInfo numbers)
    {
        // Drop the rounding noise in (1 - level) / 2, but don't label a partial interval as 100%.
        var percent = 100 * probability;
        var digits = percent.ToString("G12", numbers);
        return (digits == "100" && probability < 1 ? percent.ToString("R", numbers) : digits) + "%";
    }

    private static string[] FormatRow(ElementSummary row, NumberFormatInfo numbers)
    {
        var error = row.MonteCarloStandardError;
        return
        [
            row.Name,
            Mean(row.Mean, error, numbers),
            ContentNumbers.Show(row.StandardDeviation, "G4", numbers),
            ContentNumbers.Show(row.Lower, "G4", numbers),
            ContentNumbers.Show(row.Upper, "G4", numbers),
            ContentNumbers.Show(error, "G2", numbers),
            ContentNumbers.Show(row.BulkEffectiveSampleSize, "F0", numbers),
            ContentNumbers.Show(row.TailEffectiveSampleSize, "F0", numbers),
            ContentNumbers.Show(row.RankNormalizedRHat, "F3", numbers),
        ];
    }

    private static string Mean(double mean, double error, NumberFormatInfo numbers)
    {
        if (!double.IsFinite(error) || error <= 0 || !double.IsFinite(mean))
        {
            return ContentNumbers.Show(mean, "G6", numbers);
        }

        // Match the last decimal of the mean to the first significant digit of its error.
        var places = -(int)Math.Floor(Math.Log10(error));
        if (places is >= 0 and <= 6 && Math.Abs(mean) < 1e9)
        {
            return ContentNumbers.Show(mean, "F" + places.ToString(CultureInfo.InvariantCulture), numbers);
        }

        // Use significant digits for scales that would need many zeros in fixed-point notation.
        var digits = mean == 0 ? 1 : Math.Clamp(1 + places + (int)Math.Floor(Math.Log10(Math.Abs(mean))), 1, 17);
        return ContentNumbers.Show(mean, "G" + digits.ToString(CultureInfo.InvariantCulture), numbers);
    }
}
