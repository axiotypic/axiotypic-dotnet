// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Categorical;

/// <summary>How far the fitted totals were from the given ones after each complete sweep.</summary>
/// <remarks>For <see cref="MatrixIpf"/>, each design column is a margin with a single total. Both the column and its
/// target are divided by the largest absolute entry of the column unless it is zero.</remarks>
public sealed class SweepDiagnostics
{
    private readonly double[] _scaledErrors;

    internal SweepDiagnostics(double[] scaledErrors, in MarginCheck last, double largestCorrection)
    {
        _scaledErrors = scaledErrors;
        MaximumMarginError = last.Absolute;
        MaximumScaledMarginError = last.Scaled;
        WorstMargin = last.Margin;
        WorstCell = last.Cell;
        SmallestFittedCount = last.Smallest;
        LargestCorrection = largestCorrection;
    }

    /// <summary>Gets the number of complete sweeps.</summary>
    public int Sweeps => _scaledErrors.Length;

    /// <summary>Gets the largest scaled margin error after each sweep, in order.</summary>
    /// <remarks>A matrix sweep records positive infinity if a fitted count overflows while its log remains finite.
    /// A later sweep can bring the count back into range.</remarks>
    public ReadOnlySpan<double> ScaledErrors => _scaledErrors;

    /// <summary>Gets the largest absolute difference between a fitted and a given total after the last sweep.</summary>
    public double MaximumMarginError { get; }

    /// <summary>Gets the largest absolute difference divided by the larger of one and the absolute target, after the last
    /// sweep.</summary>
    /// <remarks>It is NaN if the offsets are too far apart for the calculation.</remarks>
    public double MaximumScaledMarginError { get; }

    /// <summary>Gets the position in <see cref="MarginProblem.Margins"/> or the design column with the largest scaled error.
    /// </summary>
    public int WorstMargin { get; }

    /// <summary>Gets the position of that total within its margin.</summary>
    public int WorstCell { get; }

    /// <summary>Gets the smallest fitted count of a possible cell after the last sweep.</summary>
    public double SmallestFittedCount { get; }

    /// <summary>Gets a limit on how much any one count would have to change to remove the margin errors that are left.</summary>
    /// <remarks>
    /// A fit is accepted only if <see cref="SmallestFittedCount"/> is larger than this. Every count then stays positive after
    /// that change, so a table of positive numbers has the given totals. That is the condition for a finite fit. Otherwise the
    /// smallest count could be on its way to zero. Rounding alone can prevent this if the smallest count is below about 1e-13 of
    /// the largest total. The limit is larger if the possible cells are not every combination of some levels.
    /// </remarks>
    public double LargestCorrection { get; }
}
