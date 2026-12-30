// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics;

/// <summary>The average of a value over simulated studies, with an interval for its random error.</summary>
/// <remarks>
/// A simulation runs a limited number of studies, so its average differs a little from the average of the plan itself. The
/// interval from <see cref="Lower"/> to <see cref="Upper"/> says by how much it could differ.
/// </remarks>
public readonly record struct SimulatedMean
{
    internal SimulatedMean(ReadOnlySpan<double> values, int missing, double level)
    {
        StudentTInference.ValidateLevel(level);
        (Missing, Studies, Level) = (missing, values.Length + missing, level);
        (Value, StandardError, Lower, Upper) = (double.NaN, double.NaN, double.NaN, double.NaN);
        if (missing > 0 || values.IsEmpty)
        {
            return;
        }

        Value = Stats.Mean(values);
        if (values.Length > 1)
        {
            StandardError = Stats.StandardDeviation(values) / Math.Sqrt(values.Length);
            (Lower, Upper) = StudentTInference.GetConfidenceInterval(level, Value, StandardError, values.Length - 1,
                AlternativeHypothesis.TwoSided);
        }
    }

    /// <summary>Gets the average. It is NaN if any study is missing, or if there are no studies to average.</summary>
    /// <remarks>
    /// A missing study could have had any value, so an average has no lowest and highest value as a rate does. If you average
    /// the other studies from <see cref="StudySimulationReport{TResult}.Outcomes"/>, report how many are missing.
    /// </remarks>
    public double Value { get; }

    /// <summary>Gets the standard error of the average, which says how much it varies from one simulation to another.</summary>
    public double StandardError { get; }

    /// <summary>Gets the lower end of the interval.</summary>
    /// <remarks>
    /// This is the interval of Student's t distribution. It needs at least two studies. With only a few of them it is rough,
    /// unless the values follow a normal distribution.
    /// </remarks>
    public double Lower { get; }

    /// <summary>Gets the upper end of the interval.</summary>
    /// <remarks><inheritdoc cref="Lower" path="/remarks"/></remarks>
    public double Upper { get; }

    /// <summary>Gets the confidence level of the interval.</summary>
    public double Level { get; }

    /// <summary>Gets the number of studies that the average is about, with the missing ones.</summary>
    public int Studies { get; }

    /// <summary>Gets the number of studies without a result, because they failed or the run was canceled.</summary>
    public int Missing { get; }
}
