// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Content;
using Axiotypic.Statistics.Distributions;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Evidence against an even spread of predictive percentiles and the observations that contribute most.</summary>
/// <remarks>
/// <para>
/// A predictive percentile measures where an observation falls in its prediction.
/// For calibrated, independent continuous predictions on new data, about 10% of the
/// observations should fall below their predicted 10th percentiles. An excess near
/// both extremes suggests that predictive intervals may be too narrow.
/// </para>
/// The test is approximate. Values that move together can cause false alarms. A posterior check reuses the training
/// data. Even a leave-one-out check can be unreliable when <see cref="ParetoWarnings"/> is nonempty.
/// See <see href="https://arxiv.org/abs/2603.02928">Tesso and Vehtari (2026)</see>, section 4, for the test.
/// </remarks>
public sealed class CalibrationReport : IContentSource
{
    private const int DisplayCount = 3;
    private readonly bool _reusesData;

    internal CalibrationReport(double[] corrected, double level, Predicate<int> hasNoTrials,
        IReadOnlyList<LooPitValue>? loo = null, bool reusesData = false)
    {
        _reusesData = reusesData;
        IsLeaveOneOut = loo is not null;
        Level = level;

        // The PIT of a row without trials is a random number, whatever the model is. It would hide an uneven spread.
        var rows = Enumerable.Range(0, corrected.Length).ToLookup(i => hasNoTrials(i));
        int[] kept = [.. rows[false]];
        OmittedPositions = Array.AsReadOnly(rows[true].Select(PositionOf).ToArray());
        corrected = Array.ConvertAll(kept, i => corrected[i]);
        var test = UniformityTest.PitValues(corrected);
        PValue = test.PValue;
        Direction = RejectsUniformity ? Describe(corrected, level) : CalibrationDirection.Unclear;
        ParetoWarnings = loo is null ? [] : Array.AsReadOnly(loo.Where(row => row.HasWarning && !row.HasNoTrials).ToArray());

        var contributions = test.Contributions.ToArray();
        LeadingObservations = Array.AsReadOnly(Enumerable.Range(0, corrected.Length)
            .Where(i => contributions[i] > 0)
            .OrderByDescending(i => contributions[i])
            .Take(DisplayCount)
            .Select(i => new PitContribution(PositionOf(kept[i]), corrected[i], contributions[i]))
            .ToArray());

        int PositionOf(int i) => loo?[i].Unit ?? i;
    }

    /// <summary>Gets whether the predictions leave out the observation being checked.</summary>
    public bool IsLeaveOneOut { get; }

    /// <summary>Gets the approximate p-value from <see cref="UniformityTest.PitValues(ReadOnlySpan{double})"/>, at most 0.5.</summary>
    public double PValue { get; }

    /// <summary>Gets the significance level chosen for the check.</summary>
    public double Level { get; }

    /// <summary>Gets whether the p-value is below the level. A larger value does not prove calibration.</summary>
    public bool RejectsUniformity => PValue < Level;

    /// <summary>Gets the pattern suggested by the outer quarters of the PIT values, if clear.</summary>
    public CalibrationDirection Direction { get; }

    /// <summary>Gets up to three positive contributions, largest first. Ties keep input order.</summary>
    public IReadOnlyList<PitContribution> LeadingObservations { get; }

    /// <summary>Gets all original LOO rows that have trials and a Pareto k warning, even if they contribute little to the test.</summary>
    public IReadOnlyList<LooPitValue> ParetoWarnings { get; }

    /// <summary>Gets the positions of the observations that the check leaves out because they have no trials.</summary>
    /// <remarks>
    /// These are positions as in <see cref="PitContribution.Position"/>, in input order. Such a count can only be 0, so its
    /// percentile is a random number that says nothing about the model.
    /// </remarks>
    public IReadOnlyList<int> OmittedPositions { get; }

    internal static void RequireMeasurements(ReadOnlySpan<double> observations)
    {
        // NaN denotes a missing measurement in a multivariate response. Comparing every draw with it
        // would give a percentile of zero, and dropping it would shift the positions in the report.
        if (!Numerics.VectorKernels.AllFinite(observations))
        {
            throw new InvalidOperationException("PIT values require observations with no missing measurements.");
        }
    }

    internal static void CheckLevel(double level)
    {
        if (level is not (> 0 and < 0.5))
        {
            throw new ArgumentOutOfRangeException(nameof(level), "Choose a level between 0 and 0.5, the largest possible p-value.");
        }
    }

    // Count the observation itself among the draws, at a uniform position in its tie block.
    internal static double Correct(double share, int draws, double uniform) => (draws * share + uniform) / (draws + 1.0);

    private static CalibrationDirection Describe(ReadOnlySpan<double> values, double level)
    {
        var lower = 0;
        var upper = 0;
        foreach (var value in values)
        {
            if (value < 0.25)
            {
                lower++;
            }
            else if (value > 0.75)
            {
                upper++;
            }
        }

        // Use independent uniform draws as a reference for a description, not a second test of dependent LOO rows.
        // Require both quarters to depart, allowing for two directions in each quarter.
        var reference = new BinomialDistribution(values.Length, 0.25);
        int Compare(int count) => reference.CumulativeProbability(count) <= level / 4 ? -1
            : reference.UpperProbability(count - 1) <= level / 4 ? 1 : 0;

        return (Compare(lower), Compare(upper)) switch
        {
            (-1, -1) => CalibrationDirection.TooWide,
            (1, 1) => CalibrationDirection.TooNarrow,
            (1, -1) => CalibrationDirection.TooHigh,
            (-1, 1) => CalibrationDirection.TooLow,
            _ => CalibrationDirection.Unclear,
        };
    }

    /// <summary>Describes the verdict, the reasons for caution and the observations that contribute most.</summary>
    /// <param name="options">The culture, and the most Pareto k warnings to list.</param>
    /// <returns>
    /// A paragraph with the verdict. A note says if the check reuses the training data, and another how many
    /// observations it leaves out because they have no trials. If there are Pareto k warnings, a
    /// callout gives their number and a table lists them. Another table holds <see cref="LeadingObservations"/>.
    /// </returns>
    /// <remarks>
    /// The numbers have four significant digits, so <see cref="ContentOptions.MaxDigits"/> has no effect. If there are more
    /// Pareto k warnings than <see cref="ContentOptions.MaxRows"/>, the table lists the first ones and says how many it leaves
    /// out.
    /// </remarks>
    public RichContent ToContent(ContentOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        var test = IsLeaveOneOut ? "leave-one-out" : "predictive";
        var verdict = options.Text($"The {test} PIT test {(RejectsUniformity ? "rejects" : "does not reject")} an even spread ") +
            options.Text($"(p = {PValue:G4}, level = {Level:G4}).");
        if (RejectsUniformity)
        {
            verdict += Direction switch
            {
                CalibrationDirection.TooWide => " Predictions look too wide.",
                CalibrationDirection.TooNarrow => " Predictions look too narrow.",
                CalibrationDirection.TooHigh => " Predictions look too high.",
                CalibrationDirection.TooLow => " Predictions look too low.",
                _ => " The direction is unclear.",
            };
        }

        var content = RichContent.Create(new ParagraphBlock(verdict));
        if (_reusesData)
        {
            content = content.Add(new CalloutBlock(CalloutKind.Note, "This posterior check reuses the training data."));
        }

        if (OmittedPositions.Count is var omitted and > 0)
        {
            content = content.Add(new CalloutBlock(CalloutKind.Note, omitted == 1
                ? "This leaves out 1 observation that has no trials."
                : options.Text($"This leaves out {omitted} observations that have no trials.")));
        }

        if (ParetoWarnings.Count > 0)
        {
            content = content.Add(DescribeParetoWarnings(options));
        }

        return LeadingObservations.Count == 0 ? content : content.Add(new TableBlock(TableBlock.Create(options, LeadingObservations,
            new("Position", row => row.Position),
            new("PIT", row => row.Pit) { Format = "G4" },
            new("Contribution", row => row.Contribution) { Format = "G4" }))
        {
            Title = "Largest contributions to the test",
        });
    }

    private Block[] DescribeParetoWarnings(ContentOptions options)
    {
        var count = ParetoWarnings.Count;
        var shown = Math.Min(count, options.MaxRows ?? count);
        var table = TableBlock.Create(options, ParetoWarnings.Take(shown),
            new("Position", row => row.Unit),
            new("Pareto k", row => row.ParetoK) { Format = "G4" });
        return
        [
            new CalloutBlock(CalloutKind.Warning, options.Text($"{count} {(count == 1 ? "observation has" : "observations have")} ") +
                "a Pareto k warning. The leave-one-out percentiles may be unreliable."),
            new TableBlock(table)
            {
                Title = "Pareto k warnings",
                OmittedRows = shown < count ? new OmittedRows(shown, count - shown) : null,
            },
        ];
    }

    /// <summary>Writes the content from <see cref="ToContent"/> as plain text in the invariant culture.</summary>
    /// <returns>The text. Each line ends with <c>\n</c>.</returns>
    public override string ToString() => TextContentWriter.Render(this);
}
