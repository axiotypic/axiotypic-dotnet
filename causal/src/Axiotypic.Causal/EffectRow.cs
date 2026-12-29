// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

/// <summary>A numeric estimate with its interventions, target population and optional uncertainty limits.</summary>
public sealed class EffectRow
{
    /// <summary>Creates one row. Supply both finite limits in nondecreasing order for an interval.</summary>
    /// <exception cref="ArgumentOutOfRangeException">A measure or interval kind is unknown, or the estimate is outside its scale.</exception>
    /// <exception cref="ArgumentException">A label is null or blank, or the limits do not describe the specified interval.</exception>
    public EffectRow(EffectMeasure measure, double value, string treated, string control, string target,
        EffectInterval interval = EffectInterval.None, double? lower = null, double? upper = null)
    {
        if (!Enum.IsDefined(measure))
        {
            throw new ArgumentOutOfRangeException(nameof(measure));
        }

        if (!Enum.IsDefined(interval))
        {
            throw new ArgumentOutOfRangeException(nameof(interval));
        }

        bool outsideScale = measure switch
        {
            EffectMeasure.ControlProbability or EffectMeasure.TreatedProbability => value is < 0 or > 1,
            EffectMeasure.ProbabilityDifference => value is < -1 or > 1,
            _ => false
        };
        if (!double.IsFinite(value) || outsideScale)
        {
            throw new ArgumentOutOfRangeException(nameof(value));
        }

        ArgumentException.ThrowIfNullOrWhiteSpace(treated);
        ArgumentException.ThrowIfNullOrWhiteSpace(control);
        ArgumentException.ThrowIfNullOrWhiteSpace(target);
        // A normal approximation can extend beyond the probability scale.
        if (interval == EffectInterval.None ? lower.HasValue || upper.HasValue
            : lower is not double low || upper is not double high || !double.IsFinite(low) || !double.IsFinite(high) || low > high)
        {
            throw new ArgumentException("Supply ordered finite bounds only for a confidence or credible interval.", nameof(interval));
        }

        Measure = measure;
        Value = value;
        Treated = treated;
        Control = control;
        Target = target;
        Interval = interval;
        Lower = lower;
        Upper = upper;
    }

    /// <summary>Gets the quantity and its scale.</summary>
    public EffectMeasure Measure { get; }

    /// <summary>Gets the point estimate.</summary>
    public double Value { get; }

    /// <summary>Gets the label for the treated intervention.</summary>
    public string Treated { get; }

    /// <summary>Gets the label for the control intervention.</summary>
    public string Control { get; }

    /// <summary>Gets the population and weighting rule.</summary>
    public string Target { get; }

    /// <summary>Gets the kind of interval, if any.</summary>
    public EffectInterval Interval { get; }

    /// <summary>Gets the lower limit, or null for a point estimate alone.</summary>
    public double? Lower { get; }

    /// <summary>Gets the upper limit, or null for a point estimate alone.</summary>
    public double? Upper { get; }
}
