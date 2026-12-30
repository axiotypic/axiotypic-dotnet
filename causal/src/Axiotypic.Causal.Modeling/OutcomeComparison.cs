// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Causal.Modeling;

/// <summary>Two prediction designs over the same training rows, ordered for a treated minus control contrast.</summary>
public sealed class OutcomeComparison
{
    private readonly int[] _treatmentColumns;

    internal OutcomeComparison(OutcomePlan plan, SeriesValue treated, SeriesValue control,
        DesignMatrix treatedRows, DesignMatrix controlRows)
    {
        Plan = plan;
        Treated = treated;
        Control = control;
        TreatedRows = treatedRows;
        ControlRows = controlRows;
        var treatment = plan.Report.Question!.Treatment;
        string name = treatment.Id;
        TreatedLabel = $"{name} = {Label(treated)}";
        ControlLabel = $"{name} = {Label(control)}";

        // Only interactions make the difference of the design rows vary across the target population.
        var source = plan.Report.Mapping.First(s => s.Role == SourceRole.Predictor && s.Variable == treatment);
        _treatmentColumns = [.. source.Terms.SelectMany(term => term.ColumnIndices)];
        ContrastRowCount = source.Terms.Any(term => term.Kind == TermKind.Interaction) ? treatedRows.RowCount : 1;
        if (plan.Specification.Response is GaussianResponse)
        {
            MeanDifferenceContrast = AverageDifference();
        }
    }

    internal ReadOnlySpan<int> TreatmentColumns => _treatmentColumns;

    internal int ContrastRowCount { get; }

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
    /// Gets the paired linear contrast for the Gaussian mean difference, or null for a Bernoulli response.
    /// A difference of probabilities depends on the fitted coefficients and has no fixed linear contrast.
    /// </summary>
    public Contrast? MeanDifferenceContrast { get; }

    /// <summary>
    /// Returns the control mean, treated mean and average paired difference at fixed coefficients.
    /// The means are probabilities for a Bernoulli response and in outcome units for a Gaussian response.
    /// Each training row contributes equally. The rows have no uncertainty intervals.
    /// </summary>
    /// <exception cref="ArgumentNullException">The coefficients are null.</exception>
    /// <exception cref="ArgumentException">The coefficients belong to another schema.</exception>
    /// <exception cref="OverflowException">A linear predictor overflowed.</exception>
    public IReadOnlyList<EffectRow> Predict(CoefficientVector coefficients)
    {
        ArgumentNullException.ThrowIfNull(coefficients);
        if (MeanDifferenceContrast is not { } contrast)
        {
            return PredictLogistic(coefficients, out _, out _);
        }

        var specification = Plan.Specification;
        var treated = specification.PredictMean(TreatedRows, coefficients);
        var control = specification.PredictMean(ControlRows, coefficients);
        return [
            new(EffectMeasure.ControlMean, Mean(control), TreatedLabel, ControlLabel, Plan.Target),
            new(EffectMeasure.TreatedMean, Mean(treated), TreatedLabel, ControlLabel, Plan.Target),
            new(EffectMeasure.MeanDifference, contrast.Evaluate(coefficients)[0], TreatedLabel, ControlLabel, Plan.Target)
        ];
    }

    internal IReadOnlyList<EffectRow> PredictLogistic(CoefficientVector coefficients,
        out double[] treatedSlopes, out double[] controlSlopes)
    {
        var specification = Plan.Specification;
        treatedSlopes = specification.LinearPredictor(TreatedRows, coefficients);
        controlSlopes = specification.LinearPredictor(ControlRows, coefficients);
        double commonChange = ContrastRowCount == 1 ? LogitChange(0) : 0;
        int count = treatedSlopes.Length;
        var treated = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        var control = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        var difference = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
        for (int i = 0; i < count; i++)
        {
            double a = treatedSlopes[i];
            double b = controlSlopes[i];
            var (p, q) = Tails(a);
            var (r, s) = Tails(b);
            treated.Add(p);
            control.Add(r);

            // Opposite extreme design values can overflow when subtracted before multiplication.
            double change = ContrastRowCount == 1 ? commonChange : LogitChange(i);
            double delta = double.IsFinite(change) ? change : a - b;
            // p - r = ps - qr and ps / qr = exp(a - b). Use their sum and tanh to avoid
            // subtracting nearly equal probabilities, even when both have rounded to one.
            difference.Add((p * s + q * r) * Math.Tanh(delta / 2));
            treatedSlopes[i] = p * q;
            controlSlopes[i] = r * s;
        }

        return [
            new(EffectMeasure.ControlProbability, control.GetSum() / count, TreatedLabel, ControlLabel, Plan.Target),
            new(EffectMeasure.TreatedProbability, treated.GetSum() / count, TreatedLabel, ControlLabel, Plan.Target),
            new(EffectMeasure.ProbabilityDifference, difference.GetSum() / count, TreatedLabel, ControlLabel, Plan.Target)
        ];

        double LogitChange(int row)
        {
            // A shared intercept or baseline predictor can hide the change in the rounded logits.
            var sum = new FloatingPointSummation<double>(SummationCompensation.KahanBabushkaNeumaier);
            foreach (int column in _treatmentColumns)
            {
                sum.Add((TreatedRows[row, column] - ControlRows[row, column]) * coefficients[column]);
            }

            return sum.GetSum();
        }

        static (double Success, double Failure) Tails(double logit)
        {
            double tail = Math.Exp(-Math.Abs(logit));
            double small = tail / (1 + tail);
            double large = 1 / (1 + tail);
            return logit < 0 ? (small, large) : (large, small);
        }
    }

    private Contrast AverageDifference()
    {
        // Subtract designs before applying coefficients so a large shared intercept cancels exactly.
        var weights = new double[TreatedRows.ColumnCount];
        var paired = new double[ContrastRowCount];
        foreach (int column in _treatmentColumns)
        {
            for (int row = 0; row < paired.Length; row++)
            {
                paired[row] = TreatedRows[row, column] - ControlRows[row, column];
            }

            weights[column] = Mean(paired);
        }

        return Contrast.Linear(TreatedRows.Schema, weights);
    }

    // Retain small contributions between opposite terms. Stats.Mean rescales if the sum overflows.
    private static double Mean(ReadOnlySpan<double> values)
    {
        double sum = Stats.SumChecked(values, SummationCompensation.KahanBabushkaNeumaier);
        return double.IsFinite(sum) ? sum / values.Length : Stats.Mean(values);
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
