// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;

namespace Axiotypic.Statistics.Forecasting;

/// <summary>The result of a test on past data: a method beside two simple forecasts.</summary>
public sealed class BacktestReport : IContentSource
{
    internal BacktestReport(
        int horizon,
        int origins,
        int season,
        double level,
        BacktestResult method,
        BacktestResult lastValue,
        BacktestResult lastSeason)
    {
        Horizon = horizon;
        Origins = origins;
        Season = season;
        Level = level;
        Method = method;
        LastValue = lastValue;
        LastSeason = lastSeason;
    }

    /// <summary>Gets the number of periods forecast from each starting point.</summary>
    public int Horizon { get; }

    /// <summary>Gets the number of starting points.</summary>
    public int Origins { get; }

    /// <summary>
    /// Gets how many of the starting points can be chosen so that no two forecast the same period. With 24 starting
    /// points and 12 periods ahead, it is 2.
    /// </summary>
    /// <remarks>
    /// This is a better guide than <see cref="Origins"/> to how much the test can show. Even these forecasts are not
    /// fully independent, because the later ones learn from the outcomes of the earlier ones.
    /// </remarks>
    public int SeparateOrigins => ((Origins - 1) / Horizon) + 1;

    /// <summary>Gets the number of periods in a season.</summary>
    public int Season { get; }

    /// <summary>Gets the probability that each range should hold the outcome.</summary>
    public double Level { get; }

    /// <summary>Gets the scores of the method under test.</summary>
    public BacktestResult Method { get; }

    /// <summary>Gets the scores of repeating the last value.</summary>
    public BacktestResult LastValue { get; }

    /// <summary>Gets the scores of repeating the last season.</summary>
    public BacktestResult LastSeason { get; }

    /// <summary>
    /// Gets whether <see cref="BacktestScore.MeanAbsoluteError"/> of <see cref="BacktestResult.Overall"/> is smaller for
    /// the method than for both simple forecasts. A tie does not count.
    /// </summary>
    /// <remarks>
    /// This only compares the errors of one test. It does not show that the difference is more than chance, or that the
    /// method will do better next time. If the method is itself one of the two simple forecasts, it ties with itself, so
    /// this is <see langword="false"/>.
    /// </remarks>
    public bool BeatsSimpleForecasts => Beats(r => r.Overall);

    /// <summary>
    /// Gets whether <see cref="BacktestScore.MeanAbsoluteError"/> of <see cref="BacktestResult.Total"/> is smaller for
    /// the method than for both simple forecasts. A tie does not count, and neither does a test in which no total is known.
    /// </summary>
    /// <inheritdoc cref="BeatsSimpleForecasts" path="/remarks"/>
    public bool BeatsSimpleForecastsOnTotal => Beats(r => r.Total);

    /// <summary>Writes the report as plain text in the invariant culture. The layout can change between versions.</summary>
    public override string ToString() => TextContentWriter.Render(this);

    /// <summary>Writes the report as plain text. The layout can change between versions.</summary>
    /// <param name="provider">
    /// The culture for the numbers, or <see langword="null"/> for the current one. If it has no format for numbers, they use
    /// the invariant culture.
    /// </param>
    public string ToString(IFormatProvider? provider) =>
        TextContentWriter.Render(this, new ContentOptions { FormatProvider = provider ?? CultureInfo.CurrentCulture });

    /// <summary>
    /// Describes the report as three tables, a comparison of the errors in words, and a callout for each caution.
    /// </summary>
    /// <param name="options">
    /// The culture for the numbers. The report has its own rule for digits, and its last table has a row for every period
    /// ahead, so <see cref="ContentOptions.MaxDigits"/> and <see cref="ContentOptions.MaxRows"/> change nothing.
    /// </param>
    /// <returns>The description, with no headings.</returns>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        BacktestResult[] results = [Method, LastValue, LastSeason];
        var held = options.Text($"Held by {Level * 100:0.##########}% range");
        var blocks = new List<Block>
        {
            new ParagraphBlock(options.Text(
                $"Test on past data: {Origins} starting point{(Origins == 1 ? "" : "s")}, "
                + $"{Horizon} period{(Horizon == 1 ? "" : "s")} ahead, season of {Season}.")),
            Table(["Single periods", "Error", "Scaled error", held], results.Select(r => Row(r.Name, r.Overall))),
            Table(
                [options.Text($"Total of {Horizon}"), "Error", "Scaled error", held],
                results.Select(r => Row(r.Name, r.Total))),
            Table(
                ["Error by periods ahead", .. results.Select(r => (RichText)r.Name), held + $" ({Method.Name})"],
                Enumerable.Range(0, Horizon).Select(i => (RichText[])
                [
                    options.Text($"{i + 1}"),
                    .. results.Select(r => Number(r.Periods[i].MeanAbsoluteError)),
                    Share(Method.Periods[i].Coverage),
                ]),
                firstColumn: CellAlignment.End),
        };

        // These come before the tables, because they say how far to trust the figures.
        WarnOfForecasts(ForecastWarnings.SeasonNearLimit, "The season may change faster than the method allows");
        WarnOfForecasts(ForecastWarnings.SlopeNearLimit, "The slope may change faster than the method allows");
        WarnOfForecasts(ForecastWarnings.AverageNotSettled, "The average over the settings did not settle");

        var unknownPeriods = Method.Overall.Predictions.Count - Method.Overall.Count;
        if (unknownPeriods > 0)
        {
            Warn(options.Text(
                $"Not scored, because an outcome is missing: {unknownPeriods} of "
                + $"{Method.Overall.Predictions.Count} single periods and "
                + $"{Method.Total.Predictions.Count - Method.Total.Count} of {Origins} totals."));
        }

        blocks.Add(new ParagraphBlock("Comparing the errors in the first two tables:"));
        blocks.Add(new ListBlock(
            ListKind.Bulleted, Verdict("single periods", r => r.Overall), Verdict("the total", r => r.Total)));
        if (Method.Overall.ScaledCount < Method.Overall.Count)
        {
            Warn(options.Text(
                $"The scaled error leaves out {Method.Overall.Count - Method.Overall.ScaledCount} of {Method.Overall.Count} "
                + $"forecasts, because the mean change in their history is zero or could not be calculated."));
        }

        WarnOfCoverageCount(Method.Name, "single periods", Method.Overall);
        // Even a simple forecast can lose a comparison if both the total and a range end overflow.
        foreach (var result in results)
        {
            WarnOfCoverageCount(result.Name, "totals", result.Total);
        }

        // Every report has this caution. As a warning, it would hide the ones that only some reports have.
        blocks.Add(new CalloutBlock(CalloutKind.Note, options.Text(
            $"At most {SeparateOrigins} of the starting points forecast{(SeparateOrigins == 1 ? "s" : "")} separate periods. "
            + $"Chance can decide a small difference, so this does not show which method will do better next time.")));

        return RichContent.Create([.. blocks]);

        void Warn(RichText text) => blocks.Add(new CalloutBlock(CalloutKind.Warning, text));

        void WarnOfForecasts(ForecastWarnings warning, string text)
        {
            var count = Method.CountWarnings(warning);
            if (count > 0)
            {
                blocks.Insert(1, new CalloutBlock(CalloutKind.Warning,
                    options.Text($"{text} for {count} of the {Origins} forecasts of {Method.Name}.")));
            }
        }

        void WarnOfCoverageCount(string name, string subject, BacktestScore score)
        {
            if (score.CoverageCount > 0 && score.CoverageCount < score.Count)
            {
                Warn(options.Text(
                    $"The share held for {name} uses {score.CoverageCount} of {score.Count} "
                    + $"{subject}, because the others have no range or are too large to compare."));
            }
        }

        RichText[] Row(string name, BacktestScore score) =>
            [name, Number(score.MeanAbsoluteError), Number(score.MeanAbsoluteScaledError), Share(score.Coverage)];

        // G4 alone writes 12,346 as 1.235E+04, which is hard to compare with a budget.
        RichText Number(double value) =>
            double.IsNaN(value) ? "-"
            : value is >= 9999.5 and < 1e15 ? options.Text($"{value:N0}")
            : options.Text($"{value:G4}");

        RichText Share(double value) => double.IsNaN(value) ? "-" : options.Text($"{value * 100:0}%");
    }

    private static TableBlock Table(
        RichText[] headings, IEnumerable<RichText[]> rows, CellAlignment firstColumn = CellAlignment.Start) =>
        new(headings.Select((text, column) => new TableHeading(text, column == 0 ? firstColumn : CellAlignment.End)), rows);

    private bool Beats(Func<BacktestResult, BacktestScore> score) =>
        score(Method).MeanAbsoluteError < score(LastValue).MeanAbsoluteError
        && score(Method).MeanAbsoluteError < score(LastSeason).MeanAbsoluteError;

    private string Verdict(string subject, Func<BacktestResult, BacktestScore> score)
    {
        if (score(Method).Count == 0)
        {
            return $"For {subject}, no outcome is known, so there is nothing to compare.";
        }

        var error = score(Method).MeanAbsoluteError;
        var better = Names(simple => simple < error);
        var equal = Names(simple => simple == error && double.IsFinite(error));
        var unknown = Names(simple => simple == error && !double.IsFinite(error));
        string[] parts =
        [
            .. better.Length == 0 ? [] : new[] { $"did not beat {better}" },
            .. equal.Length == 0 ? [] : new[] { $"had the same error as {equal}" },
            .. unknown.Length == 0 ? [] : new[] { $"had an error too large to compare with {unknown}" },
        ];

        return parts.Length == 0
            ? $"For {subject}, {Method.Name} had a smaller error than both simple forecasts in this test."
            : $"For {subject}, {Method.Name} {string.Join(" and ", parts)}.";

        string Names(Func<double, bool> include) => string.Join(
            " or ", new[] { LastValue, LastSeason }.Where(r => include(score(r).MeanAbsoluteError)).Select(r => r.Name));
    }
}
