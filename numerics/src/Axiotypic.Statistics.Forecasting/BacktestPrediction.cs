// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Forecasting;

/// <summary>One forecast from one starting point in the past, beside what happened.</summary>
public readonly record struct BacktestPrediction
{
    /// <summary>Gets the number of periods before the starting point, which are all that the method received.</summary>
    public int HistoryLength { get; internal init; }

    /// <summary>
    /// Gets how many periods ahead the forecast is. The first period after the history is one ahead. For a total, this is
    /// the number of periods in it.
    /// </summary>
    public int PeriodsAhead { get; internal init; }

    /// <summary>Gets the forecast as a single number.</summary>
    public double Point { get; internal init; }

    /// <summary>Gets the lower end of the range, or NaN if the method gave none.</summary>
    public double Lower { get; internal init; }

    /// <summary>Gets the upper end of the range, or NaN if the method gave none.</summary>
    public double Upper { get; internal init; }

    /// <summary>
    /// Gets what happened, or NaN if that is missing. A total that is too large for a <see cref="double"/> is infinite,
    /// and so is its error.
    /// </summary>
    public double Outcome { get; internal init; }

    /// <summary>
    /// Gets the mean size of the change from one period to the next in the history. It is the error of repeating the last
    /// value one period ahead, and it uses nothing after the starting point. NaN if the history has no two neighbors that
    /// are both known, and infinite if it is too large for a <see cref="double"/>.
    /// </summary>
    public double PastChange { get; internal init; }

    /// <summary>Gets the outcome less the forecast, or NaN if the outcome is missing.</summary>
    public double Error => Outcome - Point;

    /// <summary>
    /// Gets the size of the error divided by <see cref="PastChange"/>, or NaN if the outcome is missing or
    /// <see cref="PastChange"/> is zero, infinite or NaN.
    /// </summary>
    public double ScaledError
    {
        get
        {
            if (!(PastChange > 0.0 && double.IsFinite(PastChange)))
            {
                return double.NaN;
            }

            var error = Math.Abs(Error);

            // The error can be too large for a double where the ratio is not. Halving loses nothing in values this large.
            return double.IsInfinity(error) && double.IsFinite(Outcome)
                ? Math.Abs((0.5 * Outcome) - (0.5 * Point)) / PastChange * 2.0
                : error / PastChange;
        }
    }

    /// <summary>
    /// Gets whether the range held the outcome. An outcome at an end of the range counts. <see langword="null"/> if there
    /// is no range or no outcome, or if the outcome and an end of the range are both too large for a <see cref="double"/>
    /// on the same side. Nobody can then tell which is larger.
    /// </summary>
    public bool? IsHeld => double.IsNaN(Outcome) || double.IsNaN(Lower) || double.IsNaN(Upper)
        || (double.IsInfinity(Outcome) && (Outcome == Lower || Outcome == Upper))
        ? null
        : Lower <= Outcome && Outcome <= Upper;
}
