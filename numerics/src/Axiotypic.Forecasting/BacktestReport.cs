// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;

namespace Axiotypic.Forecasting;

/// <summary>The result of a test on past data: a method beside two simple forecasts.</summary>
public sealed class BacktestReport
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

    /// <summary>Writes the report as plain text in the current culture.</summary>
    public override string ToString() => ToString(CultureInfo.CurrentCulture);

    /// <summary>Writes the report as plain text. The layout can change between versions.</summary>
    /// <param name="provider">The culture for the numbers, or <see langword="null"/> for the current one.</param>
    public string ToString(IFormatProvider? provider)
    {
        BacktestResult[] results = [Method, LastValue, LastSeason];
        var held = string.Create(provider, $"Held by {Level * 100:0.##}% range");
        var text = new StringBuilder();
        text.Append(provider, $"Test on past data: {Origins} starting point{(Origins == 1 ? "" : "s")}, ")
            .Append(provider, $"{Horizon} period{(Horizon == 1 ? "" : "s")} ahead, season of {Season}.\n\n");

        AppendTable(
            text,
            ["Single periods", "Error", "Scaled error", held],
            results.Select(r => Row(r.Name, r.Overall)));
        AppendTable(
            text,
            [string.Create(provider, $"Total of {Horizon}"), "Error", "Scaled error", held],
            results.Select(r => Row(r.Name, r.Total)));
        AppendTable(
            text,
            ["Error by periods ahead", .. results.Select(r => r.Name), $"{held} ({Method.Name})"],
            Enumerable.Range(0, Horizon).Select(i => (string[])
            [
                (i + 1).ToString(provider),
                .. results.Select(r => Number(r.Periods[i].MeanAbsoluteError)),
                Share(Method.Periods[i].Coverage),
            ]));

        var unknownPeriods = Method.Overall.Predictions.Count - Method.Overall.Count;
        if (unknownPeriods > 0)
        {
            text.Append(provider, $"Not scored, because an outcome is missing: {unknownPeriods} of ")
                .Append(provider, $"{Method.Overall.Predictions.Count} single periods and ")
                .Append(provider, $"{Method.Total.Predictions.Count - Method.Total.Count} of {Origins} totals.\n");
        }

        text.Append("Comparing the errors in the first two tables:\n");
        text.Append(Verdict("single periods", r => r.Overall)).Append('\n');
        text.Append(Verdict("the total", r => r.Total)).Append('\n');
        if (Method.Overall.ScaledCount < Method.Overall.Count)
        {
            text.Append(
                provider,
                $"The scaled error leaves out {Method.Overall.Count - Method.Overall.ScaledCount} of ")
                .Append(provider, $"{Method.Overall.Count} forecasts, because the mean change in their history ")
                .Append("is zero or could not be calculated.\n");
        }

        AppendCoverageCount(Method.Name, "single periods", Method.Overall);
        // Even a simple forecast can lose a comparison if both the total and a range end overflow.
        foreach (var result in results)
        {
            AppendCoverageCount(result.Name, "totals", result.Total);
        }

        text.Append(
            provider,
            $"At most {SeparateOrigins} of the starting points forecast{(SeparateOrigins == 1 ? "s" : "")} separate periods. ")
            .Append("Chance can decide a small difference, so this does not show which method will do better next time.\n");

        return text.ToString();

        void AppendCoverageCount(string name, string subject, BacktestScore score)
        {
            if (score.CoverageCount > 0 && score.CoverageCount < score.Count)
            {
                text.Append(provider, $"The share held for {name} uses {score.CoverageCount} of {score.Count} ")
                    .Append(provider, $"{subject}, because the others have no range or are too large to compare.\n");
            }
        }

        string[] Row(string name, BacktestScore score) =>
            [name, Number(score.MeanAbsoluteError), Number(score.MeanAbsoluteScaledError), Share(score.Coverage)];

        // G4 alone writes 12,346 as 1.235E+04, which is hard to compare with a budget.
        string Number(double value) =>
            double.IsNaN(value) ? "-" : value.ToString(value is >= 9999.5 and < 1e15 ? "N0" : "G4", provider);

        string Share(double value) =>
            double.IsNaN(value) ? "-" : string.Create(provider, $"{value * 100:0}%");
    }

    private static void AppendTable(StringBuilder text, string[] header, IEnumerable<string[]> rows)
    {
        string[][] lines = [header, .. rows];
        var widths = header.Select((_, column) => lines.Max(line => line[column].Length)).ToArray();
        foreach (var line in lines)
        {
            text.Append(line[0].PadRight(widths[0]));
            for (var column = 1; column < line.Length; column++)
            {
                text.Append("  ").Append(line[column].PadLeft(widths[column]));
            }

            text.Append('\n');
        }

        text.Append('\n');
    }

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
