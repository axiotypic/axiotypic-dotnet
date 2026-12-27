// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections;
using System.Globalization;
using System.Text;
using Axiotypic.Modeling;
using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>One summary per quantity, in the order requested.</summary>
/// <remarks>Indexing and enumeration give the unrounded values. Only the printed table rounds them.</remarks>
public sealed class SummaryTable : IReadOnlyList<ElementSummary>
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

    /// <summary>Prints an aligned table with invariant numbers and a dash for each unavailable statistic.</summary>
    /// <remarks>
    /// The error is the Monte Carlo standard error of the mean. The effective sample sizes are for the bulk and
    /// the tails. R-hat is rank normalized. Use the rows or <see cref="ToDataFrame"/> for calculations.
    /// </remarks>
    public override string ToString()
    {
        var central = Options.Interval == SummaryInterval.Central;
        var tail = (1 - Options.Level) / 2;
        string[] header = ["name", "mean", "sd", central ? Percent(tail) : "lower", central ? Percent(1 - tail) : "upper",
            "mcse", "ess bulk", "ess tail", "rhat"];
        string[][] lines = [header, .. _rows.Select(FormatRow)];

        var text = new StringBuilder(Percent(Options.Level)).Append(central ? " central interval" : " shortest interval");
        if (lines.Any(line => line.AsSpan(1).Contains("-")))
        {
            text.Append("  (- means unavailable)");
        }

        TableText.Append(text.Append('\n'), lines);
        return text.ToString(0, text.Length - 1);
    }

    private static string Percent(double probability)
    {
        // Drop the rounding noise in (1 - level) / 2, but don't label a partial interval as 100%.
        var percent = 100 * probability;
        var digits = percent.ToString("G12", CultureInfo.InvariantCulture);
        return (digits == "100" && probability < 1 ? percent.ToString("R", CultureInfo.InvariantCulture) : digits) + "%";
    }

    private static string[] FormatRow(ElementSummary row)
    {
        var error = row.MonteCarloStandardError;
        return
        [
            PlanText.Escape(row.Name),
            Mean(row.Mean, error),
            Number(row.StandardDeviation, "G4"),
            Number(row.Lower, "G4"),
            Number(row.Upper, "G4"),
            Number(error, "G2"),
            Number(row.BulkEffectiveSampleSize, "F0"),
            Number(row.TailEffectiveSampleSize, "F0"),
            Number(row.RankNormalizedRHat, "F3"),
        ];
    }

    private static string Mean(double mean, double error)
    {
        if (!double.IsFinite(error) || error <= 0 || !double.IsFinite(mean))
        {
            return Number(mean, "G6");
        }

        // Match the last decimal of the mean to the first significant digit of its error.
        var places = -(int)Math.Floor(Math.Log10(error));
        if (places is >= 0 and <= 6 && Math.Abs(mean) < 1e9)
        {
            return Number(mean, "F" + places.ToString(CultureInfo.InvariantCulture));
        }

        // Use significant digits for scales that would need many zeros in fixed-point notation.
        var digits = mean == 0 ? 1 : Math.Clamp(1 + places + (int)Math.Floor(Math.Log10(Math.Abs(mean))), 1, 17);
        return Number(mean, "G" + digits.ToString(CultureInfo.InvariantCulture));
    }

    private static string Number(double value, string format) =>
        double.IsNaN(value) ? "-" : value.ToString(format, CultureInfo.InvariantCulture);
}
