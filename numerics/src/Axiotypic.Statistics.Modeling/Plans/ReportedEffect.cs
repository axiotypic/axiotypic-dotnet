// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Modeling.Plans;

/// <summary>The estimate that a method gave for one estimand, with its interval. It never changes.</summary>
/// <remarks>
/// Supply the estimate and both endpoints on the scale and in the direction of the planned
/// comparison. For a log odds ratio, zero means equal odds. Exponentiating a point value
/// and both endpoints expresses them in odds ratio units, where one means equal odds.
/// <see cref="Create"/> records the supplied numbers without fitting a model or calculating
/// an interval.
/// </remarks>
public sealed class ReportedEffect
{
    private ReportedEffect(string estimandId, EstimateKind kind, double estimate, double level, double lower, double upper, MethodValues details)
    {
        EstimandId = estimandId;
        Kind = kind;
        Estimate = estimate;
        Level = level;
        Lower = lower;
        Upper = upper;
        Details = details;
    }

    /// <summary>Gets the name of the estimand in the plan, which also gives the scale and the direction.</summary>
    public string EstimandId { get; }

    /// <summary>Gets what the estimate and the interval mean.</summary>
    public EstimateKind Kind { get; }

    /// <summary>Gets the estimate.</summary>
    public double Estimate { get; }

    /// <summary>Gets the level of the interval, such as 0.95.</summary>
    public double Level { get; }

    /// <summary>Gets the lower end of the interval.</summary>
    public double Lower { get; }

    /// <summary>Gets the upper end of the interval.</summary>
    public double Upper { get; }

    /// <summary>Gets other values that the method reports for this estimand, such as a standard error.</summary>
    public MethodValues Details { get; }

    /// <summary>Describes an estimate and its interval.</summary>
    /// <param name="estimandId">The name of the estimand in the plan.</param>
    /// <param name="kind">What the estimate and the interval mean.</param>
    /// <param name="estimate">The estimate, on the scale of the estimand.</param>
    /// <param name="level">The level of the interval, between 0 and 1.</param>
    /// <param name="lower">The lower end of the interval.</param>
    /// <param name="upper">The upper end of the interval.</param>
    /// <param name="details">Other values, such as a standard error, or null for none. Use different names for the standard
    /// error of an estimate, the standard deviation of a posterior and the error of a simulation.</param>
    /// <exception cref="ArgumentException">The name is blank or is not valid text, or the lower end is above the upper end.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The kind is unknown, a number is not finite, or the level is not between 0
    /// and 1.</exception>
    public static ReportedEffect Create(string estimandId, EstimateKind kind, double estimate, double level, double lower, double upper,
        MethodValues? details = null)
    {
        PlanText.Require(estimandId, nameof(estimandId));
        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "The kind is unknown.");
        }

        RequireFinite(estimate, nameof(estimate));
        RequireFinite(lower, nameof(lower));
        RequireFinite(upper, nameof(upper));
        StudentTInference.ValidateLevel(level);

        return lower <= upper
            ? new ReportedEffect(estimandId, kind, estimate, level, lower, upper, details ?? MethodValues.Empty)
            : throw new ArgumentException("The lower end is above the upper end.", nameof(lower));
    }

    private static void RequireFinite(double value, string name)
    {
        if (!double.IsFinite(value))
        {
            throw new ArgumentOutOfRangeException(name, value, "The number must be finite.");
        }
    }
}
