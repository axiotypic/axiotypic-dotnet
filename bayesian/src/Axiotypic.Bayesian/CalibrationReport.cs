// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using System.Text;
using Axiotypic.Numerics.Distributions;
using Axiotypic.Numerics.Statistics;

namespace Axiotypic.Bayesian;

/// <summary>Evidence against an even spread of predictive percentiles and the observations that contribute most.</summary>
/// <remarks>
/// The test is approximate. Values that move together can cause false alarms. A posterior check reuses the training
/// data. Even a leave-one-out check can be unreliable when <see cref="ParetoWarnings"/> is nonempty.
/// </remarks>
public sealed class CalibrationReport
{
    private const int DisplayCount = 3;
    private readonly bool _reusesData;

    internal CalibrationReport(double[] corrected, double level, IReadOnlyList<LooPitValue>? loo = null, bool reusesData = false)
    {
        _reusesData = reusesData;
        IsLeaveOneOut = loo is not null;
        Level = level;
        var test = UniformityTest.PitValues(corrected);
        PValue = test.PValue;
        Direction = RejectsUniformity ? Describe(corrected, level) : CalibrationDirection.Unclear;
        ParetoWarnings = loo is null ? [] : Array.AsReadOnly(loo.Where(row => row.HasWarning).ToArray());

        var contributions = test.Contributions.ToArray();
        LeadingObservations = Array.AsReadOnly(Enumerable.Range(0, corrected.Length)
            .Where(i => contributions[i] > 0)
            .OrderByDescending(i => contributions[i])
            .Take(DisplayCount)
            .Select(i => new PitContribution(loo?[i].Unit ?? i, corrected[i], contributions[i]))
            .ToArray());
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

    /// <summary>Gets all original LOO rows with a Pareto k warning, even if they contribute little to the test.</summary>
    public IReadOnlyList<LooPitValue> ParetoWarnings { get; }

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

    /// <summary>Describes the evidence, leading positions and any reliability warnings in the invariant culture.</summary>
    public override string ToString()
    {
        var culture = CultureInfo.InvariantCulture;
        var text = new StringBuilder(IsLeaveOneOut ? "The leave-one-out PIT test " : "The predictive PIT test ");
        text.Append(RejectsUniformity ? "rejects" : "does not reject");
        text.Append(culture, $" an even spread (p = {PValue:G4}, level = {Level:G4}).");
        if (RejectsUniformity)
        {
            text.Append(Direction switch
            {
                CalibrationDirection.TooWide => " Predictions look too wide.",
                CalibrationDirection.TooNarrow => " Predictions look too narrow.",
                CalibrationDirection.TooHigh => " Predictions look too high.",
                CalibrationDirection.TooLow => " Predictions look too low.",
                _ => " The direction is unclear.",
            });
        }

        if (_reusesData)
        {
            text.Append(" This posterior check reuses the training data.");
        }

        foreach (var row in ParetoWarnings.Take(DisplayCount))
        {
            text.Append(culture, $" Pareto k warning at position {row.Unit} (k = {row.ParetoK:G4}).");
        }

        if (ParetoWarnings.Count > DisplayCount)
        {
            text.Append(culture, $" There are {ParetoWarnings.Count} Pareto k warnings in total.");
        }

        if (ParetoWarnings.Count > 0)
        {
            text.Append(" The leave-one-out percentiles may be unreliable.");
        }

        foreach (var row in LeadingObservations)
        {
            text.Append(culture, $" Position {row.Position} (PIT {row.Pit:G4}) contributes {row.Contribution:G4}.");
        }

        return text.ToString();
    }
}
