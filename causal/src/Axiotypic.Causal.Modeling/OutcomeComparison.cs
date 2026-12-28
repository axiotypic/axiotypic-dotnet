// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Modeling;
using Axiotypic.Numerics;

namespace Axiotypic.Causal.Modeling;

/// <summary>Two prediction designs over the same training rows, ordered for a treated minus control contrast.</summary>
public sealed class OutcomeComparison
{
    internal OutcomeComparison(OutcomePlan plan, SeriesValue treated, SeriesValue control,
        DesignMatrix treatedRows, DesignMatrix controlRows)
    {
        Plan = plan;
        Treated = treated;
        Control = control;
        TreatedRows = treatedRows;
        ControlRows = controlRows;
        string name = plan.Report.Question!.Treatment.Id;
        TreatedLabel = $"{name} = {Label(treated)}";
        ControlLabel = $"{name} = {Label(control)}";
    }

    /// <summary>Gets the checked plan and training population.</summary>
    public OutcomePlan Plan { get; }

    /// <summary>Gets the treatment level for the first term of the difference.</summary>
    public SeriesValue Treated { get; }

    /// <summary>Gets the treatment level to subtract.</summary>
    public SeriesValue Control { get; }

    /// <summary>Gets the treatment name and level used to label the treated intervention in effect rows.</summary>
    public string TreatedLabel { get; }

    /// <summary>Gets the treatment name and level used to label the control intervention in effect rows.</summary>
    public string ControlLabel { get; }

    /// <summary>Gets the training schema applied after setting every treatment value to <see cref="Treated"/>.</summary>
    public DesignMatrix TreatedRows { get; }

    /// <summary>Gets the training schema applied after setting every treatment value to <see cref="Control"/>.</summary>
    public DesignMatrix ControlRows { get; }

    /// <summary>
    /// Returns the control probability, treated probability and average paired difference at fixed coefficients.
    /// Each training row contributes equally. The rows have no uncertainty intervals.
    /// </summary>
    /// <exception cref="ArgumentNullException">The coefficients are null.</exception>
    /// <exception cref="ArgumentException">The coefficients belong to another schema.</exception>
    /// <exception cref="OverflowException">A linear predictor overflowed.</exception>
    public IReadOnlyList<EffectRow> Predict(CoefficientVector coefficients)
    {
        ArgumentNullException.ThrowIfNull(coefficients);
        var specification = Plan.Specification;
        var treated = specification.PredictMean(TreatedRows, coefficients);
        var control = specification.PredictMean(ControlRows, coefficients);
        double treatedMean = Average(treated);
        double controlMean = Average(control);
        // Reuse the prediction buffer. Small contrasts can disappear when other strata have opposite effects.
        for (int i = 0; i < treated.Length; i++)
        {
            treated[i] -= control[i];
        }

        return [
            new(EffectMeasure.ControlProbability, controlMean, TreatedLabel, ControlLabel, Plan.Target),
            new(EffectMeasure.TreatedProbability, treatedMean, TreatedLabel, ControlLabel, Plan.Target),
            new(EffectMeasure.ProbabilityDifference, Average(treated), TreatedLabel, ControlLabel, Plan.Target)
        ];

        static double Average(ReadOnlySpan<double> values) =>
            Stats.SumChecked(values, SummationCompensation.KahanBabushkaNeumaier) / values.Length;
    }

    // The default date and time formats omit fractional seconds and can label both interventions alike.
    private static string Label(SeriesValue value) => value.DataType switch
    {
        SeriesDataType.DateTime => value.ToDateTime().ToString("O", CultureInfo.InvariantCulture),
        SeriesDataType.DateTimeOffset => value.ToDateTimeOffset().ToString("O", CultureInfo.InvariantCulture),
        SeriesDataType.NaDateTime => value.ToNaDateTime().Value.ToString("O", CultureInfo.InvariantCulture),
        SeriesDataType.NaDateTimeOffset => value.ToNaDateTimeOffset().Value.ToString("O", CultureInfo.InvariantCulture),
        _ => value.ToString()
    };
}
