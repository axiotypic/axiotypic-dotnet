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
        if (plan.Specification.Response is GaussianResponse)
        {
            MeanDifferenceContrast = AverageDifference(treatedRows, controlRows);
        }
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
            new(EffectMeasure.ControlMean, Stats.Mean<double>(control), TreatedLabel, ControlLabel, Plan.Target),
            new(EffectMeasure.TreatedMean, Stats.Mean<double>(treated), TreatedLabel, ControlLabel, Plan.Target),
            new(EffectMeasure.MeanDifference, contrast.Evaluate(coefficients)[0], TreatedLabel, ControlLabel, Plan.Target)
        ];
    }

    internal IReadOnlyList<EffectRow> PredictLogistic(CoefficientVector coefficients,
        out double[] treatedSlopes, out double[] controlSlopes)
    {
        var specification = Plan.Specification;
        treatedSlopes = specification.LinearPredictor(TreatedRows, coefficients);
        controlSlopes = specification.LinearPredictor(ControlRows, coefficients);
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

            // p - r = ps - qr and ps / qr = exp(a - b). Use their sum and tanh to avoid
            // subtracting nearly equal probabilities, even when both have rounded to one.
            difference.Add((p * s + q * r) * Math.Tanh((a - b) / 2));
            treatedSlopes[i] = p * q;
            controlSlopes[i] = r * s;
        }

        return [
            new(EffectMeasure.ControlProbability, control.GetSum() / count, TreatedLabel, ControlLabel, Plan.Target),
            new(EffectMeasure.TreatedProbability, treated.GetSum() / count, TreatedLabel, ControlLabel, Plan.Target),
            new(EffectMeasure.ProbabilityDifference, difference.GetSum() / count, TreatedLabel, ControlLabel, Plan.Target)
        ];

        static (double Success, double Failure) Tails(double logit)
        {
            double tail = Math.Exp(-Math.Abs(logit));
            double small = tail / (1 + tail);
            double large = 1 / (1 + tail);
            return logit < 0 ? (small, large) : (large, small);
        }
    }

    private static Contrast AverageDifference(DesignMatrix treated, DesignMatrix control)
    {
        // Subtract designs before applying coefficients so a large shared intercept cancels exactly.
        var weights = new double[treated.ColumnCount];
        var paired = new double[treated.RowCount];
        for (int column = 0; column < weights.Length; column++)
        {
            for (int row = 0; row < paired.Length; row++)
            {
                paired[row] = treated[row, column] - control[row, column];
            }

            weights[column] = Stats.Mean<double>(paired);
        }

        return Contrast.Linear(treated.Schema, weights);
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
