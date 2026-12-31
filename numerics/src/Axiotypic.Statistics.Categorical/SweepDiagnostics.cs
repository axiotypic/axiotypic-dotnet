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
    /// <remarks>It can be NaN if the offsets are too far apart or a score product is too small to keep its rounding error.
    /// </remarks>
    public double MaximumScaledMarginError { get; }

    /// <summary>Gets the position in <see cref="MarginProblem.Margins"/> or the design column with the largest scaled error.
    /// </summary>
    public int WorstMargin { get; }

    /// <summary>Gets the position of that total within its margin.</summary>
    public int WorstCell { get; }

    /// <summary>Gets the smallest fitted count of a possible cell after the last sweep.</summary>
    public double SmallestFittedCount { get; }

    /// <summary>Gets a numerical bound on the change to any one count needed to remove the remaining margin errors.</summary>
    /// <remarks>
    /// For <see cref="Ipf"/>, the bound includes an allowance for lost digits when they could hide a forced zero.
    /// It is positive infinity if the check of dependent totals fails.
    /// The fit requires <see cref="SmallestFittedCount"/> to exceed this bound. In exact arithmetic, the corrected counts
    /// would then all be positive. This is the condition for a finite fit. Rounding can prevent the check from passing
    /// when the smallest count is below about 1e-13 of the largest total.
    /// The bound can be larger if the possible cells are not every combination of some levels.
    /// </remarks>
    public double LargestCorrection { get; }
}
