// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Causal;

/// <summary>A numeric estimate with its interventions, target population and optional uncertainty limits.</summary>
public sealed class EffectRow
{
    /// <summary>Creates a point estimate without an interval.</summary>
    /// <param name="measure">The quantity and its scale.</param>
    /// <param name="value">The point estimate.</param>
    /// <param name="labels">The two interventions and the target.</param>
    /// <exception cref="ArgumentNullException">The labels are null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The measure is unknown, or the estimate is outside its scale.</exception>
    public EffectRow(EffectMeasure measure, double value, EffectLabels labels)
        : this(measure, value, labels, uncertainty: null)
    {
    }

    /// <summary>Creates an estimate with its interval, or a point estimate if the interval is null.</summary>
    /// <param name="measure">The quantity and its scale.</param>
    /// <param name="value">The point estimate.</param>
    /// <param name="labels">The two interventions and the target.</param>
    /// <param name="uncertainty">The kind, level and limits of the interval, or null for a point estimate alone.</param>
    /// <exception cref="ArgumentNullException">The labels are null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The measure is unknown, or the estimate is outside its scale.</exception>
    /// <example>
    /// <code language="csharp">
    /// var labels = new EffectLabels { Treated = "tutoring = 1", Control = "tutoring = 0", Target = "All students" };
    /// var row = new EffectRow(EffectMeasure.ProbabilityDifference, 0.15, labels,
    ///     UncertaintyInterval.Confidence(level: 0.95, lower: 0.08, upper: 0.22));
    /// </code>
    /// <code language="fsharp">
    /// let labels = EffectLabels(Treated = "tutoring = 1", Control = "tutoring = 0", Target = "All students")
    /// let interval = UncertaintyInterval.Confidence(level = 0.95, lower = 0.08, upper = 0.22)
    /// let row = EffectRow(EffectMeasure.ProbabilityDifference, 0.15, labels, interval)
    /// </code>
    /// </example>
    public EffectRow(EffectMeasure measure, double value, EffectLabels labels, UncertaintyInterval? uncertainty)
        : this(measure, value, (labels ?? throw new ArgumentNullException(nameof(labels))).Treated, labels.Control, labels.Target) =>
        Uncertainty = uncertainty;

    /// <summary>Creates one row. Supply both finite limits in nondecreasing order for an interval.</summary>
    /// <remarks>
    /// This constructor cannot record the level of an interval, so the level of <see cref="Uncertainty"/> is null. To record it,
    /// pass an <see cref="UncertaintyInterval"/> with <see cref="EffectLabels"/>.
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">A measure or interval kind is unknown, or the estimate is outside its scale.</exception>
    /// <exception cref="ArgumentException">A label is null or blank, or the limits do not describe the specified interval.
    /// The error names the limit that is missing, not finite or supplied without an interval. If the limits are in the wrong
    /// order, it names the upper one.</exception>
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
        if (interval != EffectInterval.None)
        {
            // NaN stands for a missing limit, so that one check refuses both and names the limit.
            Uncertainty = new(interval, null, lower ?? double.NaN, upper ?? double.NaN);
        }
        else if (lower.HasValue || upper.HasValue)
        {
            throw new ArgumentException("Supply limits only for a confidence or credible interval.",
                lower.HasValue ? nameof(lower) : nameof(upper));
        }

        Measure = measure;
        Value = value;
        Treated = treated;
        Control = control;
        Target = target;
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

    /// <summary>
    /// Gets the interval with its kind, level and limits, or null for a point estimate alone. The level is null if the
    /// source of the row did not supply it.
    /// </summary>
    public UncertaintyInterval? Uncertainty { get; }

    /// <summary>Gets the kind of interval, if any.</summary>
    public EffectInterval Interval => Uncertainty?.Kind ?? EffectInterval.None;

    /// <summary>Gets the lower limit, or null for a point estimate alone.</summary>
    public double? Lower => Uncertainty?.Lower;

    /// <summary>Gets the upper limit, or null for a point estimate alone.</summary>
    public double? Upper => Uncertainty?.Upper;
}
