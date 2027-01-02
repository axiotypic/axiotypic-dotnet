// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.DataFrames;
using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Causal.Modeling;

/// <summary>Two prediction designs over the same training rows, ordered for a treated minus control contrast.</summary>
public sealed class OutcomeComparison
{
    private readonly int[] _treatmentColumns;

    internal OutcomeComparison(OutcomePlan plan, SeriesValue treated, SeriesValue control,
        DesignMatrix treatedRows, DesignMatrix controlRows, Contrast? meanDifferenceContrast)
    {
        Plan = plan;
        Treated = treated;
        Control = control;
        TreatedRows = treatedRows;
        ControlRows = controlRows;
        var treatment = plan.Report.Question!.Treatment;
        string name = treatment.Id;
        TreatedLabel = $"{name} = {TreatmentLabel.Format(treated)}";
        ControlLabel = $"{name} = {TreatmentLabel.Format(control)}";
        MeanDifferenceContrast = meanDifferenceContrast;
        if (meanDifferenceContrast is not null)
        {
            _treatmentColumns = [];
            return;
        }

        // Only interactions make the difference of the design rows vary across the target population.
        var source = plan.Report.Mapping.First(s => s.Role == SourceRole.Predictor && s.Variable == treatment);
        _treatmentColumns = [.. source.Terms.SelectMany(term => term.ColumnIndices)];
        ContrastRowCount = source.Terms.Any(term => term.Kind == TermKind.Interaction) ? treatedRows.RowCount : 1;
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
    /// <exception cref="OverflowException">A linear predictor or the Gaussian mean difference overflowed.</exception>
    public IReadOnlyList<EffectRow> Predict(CoefficientVector coefficients)
    {
        ArgumentNullException.ThrowIfNull(coefficients);
        if (MeanDifferenceContrast is not { } contrast)
        {
            return PredictLogistic(coefficients, default, [], []);
        }

        Plan.Specification.ValidatePrediction(TreatedRows, coefficients, null);
        var beta = coefficients.AsReadOnlySpan();
        double control = Mean(ControlRows, beta);
        double treated = Mean(TreatedRows, beta);
        double difference = Dot(contrast.RowSpan(0), beta);
        // If one result needs exact products, rounding the products in either of the others can
        // erase the same treatment effect. Recompute all three together.
        if (!double.IsFinite(control) || !double.IsFinite(treated) || !double.IsFinite(difference))
        {
            control = ExactMean(ControlRows, beta);
            treated = ExactMean(TreatedRows, beta);
            difference = ExactDot(contrast.RowSpan(0), beta);
        }

        return [
            new(EffectMeasure.ControlMean, control, TreatedLabel, ControlLabel, Plan.Target),
            new(EffectMeasure.TreatedMean, treated, TreatedLabel, ControlLabel, Plan.Target),
            new(EffectMeasure.MeanDifference, difference, TreatedLabel, ControlLabel, Plan.Target)
        ];
    }

    internal IReadOnlyList<EffectRow> PredictLogistic(CoefficientVector coefficients, PredictionCancellation cancellation,
        out Contrast gradient)
    {
        var sums = new NeumaierSum<double>[TreatedRows.ColumnCount];
        var rows = PredictLogistic(coefficients, cancellation, sums, []);
        var weights = new double[sums.Length];
        for (int column = 0; column < weights.Length; column++)
        {
            weights[column] = sums[column].GetSum() / TreatedRows.RowCount;
        }

        if (!weights.All(double.IsFinite))
        {
            // A subtotal overflowed. Each contribution is at most half of the largest double, so the mean is still finite.
            var exact = new ExactDouble.FiniteSum[weights.Length];
            _ = PredictLogistic(coefficients, cancellation, [], exact);
            for (int column = 0; column < weights.Length; column++)
            {
                weights[column] = exact[column].Scale(1, TreatedRows.RowCount);
            }
        }

        gradient = Contrast.Linear(TreatedRows.Schema, weights);
        return rows;
    }

    private IReadOnlyList<EffectRow> PredictLogistic(CoefficientVector coefficients, PredictionCancellation cancellation,
        NeumaierSum<double>[] gradient, ExactDouble.FiniteSum[] exactGradient)
    {
        Plan.Specification.ValidatePrediction(TreatedRows, coefficients, null);
        var beta = coefficients.AsReadOnlySpan();
        double commonChange = ContrastRowCount == 1 ? LogitChange(TreatedRows.RowSpan(0), ControlRows.RowSpan(0)) : 0;
        double? exactCommonChange = null;
        int count = TreatedRows.RowCount;
        var treated = new NeumaierSum<double>();
        var control = new NeumaierSum<double>();
        var difference = new NeumaierSum<double>();
        for (int i = 0; i < count; i++)
        {
            cancellation.CheckRow(PredictionStep.Difference, i);
            var first = TreatedRows.RowSpan(i);
            var second = ControlRows.RowSpan(i);
            double firstLogit = Dot(first, beta);
            double secondLogit = Dot(second, beta);
            double delta = ContrastRowCount == 1 ? commonChange : LogitChange(first, second);
            // The probabilities, their paired difference and its gradient need the same products.
            if (!double.IsFinite(firstLogit) || !double.IsFinite(secondLogit) || !double.IsFinite(delta))
            {
                firstLogit = ExactDot(first, beta);
                secondLogit = ExactDot(second, beta);
                delta = ContrastRowCount == 1
                    ? exactCommonChange ??= ExactLogitChange(first, second)
                    : ExactLogitChange(first, second);
            }

            var (p, q) = Tails(firstLogit);
            var (r, s) = Tails(secondLogit);
            treated.Add(p);
            control.Add(r);

            // p - r = ps - qr and ps / qr = exp(delta). Use their sum and tanh to avoid
            // subtracting nearly equal probabilities, even when both have rounded to one.
            double paired = (p * s + q * r) * Math.Tanh(delta / 2);
            difference.Add(paired);
            if (gradient.Length > 0 || exactGradient.Length > 0)
            {
                // p(1-p) - r(1-r) = (p-r)(1-p-r). Use the smaller tails for the second factor.
                double slopeChange = paired * (p >= r ? q - r : s - p);
                AddGradient(first, second, gradient, exactGradient, p * q, r * s, slopeChange);
            }
        }

        return [
            new(EffectMeasure.ControlProbability, control.GetSum() / count, TreatedLabel, ControlLabel, Plan.Target),
            new(EffectMeasure.TreatedProbability, treated.GetSum() / count, TreatedLabel, ControlLabel, Plan.Target),
            new(EffectMeasure.ProbabilityDifference, difference.GetSum() / count, TreatedLabel, ControlLabel, Plan.Target)
        ];

        double LogitChange(ReadOnlySpan<double> treated, ReadOnlySpan<double> control)
        {
            // A shared intercept or baseline predictor can hide the change in the rounded logits.
            var sum = new NeumaierSum<double>();
            foreach (int column in _treatmentColumns)
            {
                sum.Add((treated[column] - control[column]) * coefficients[column]);
            }

            return sum.GetSum();
        }

        double ExactLogitChange(ReadOnlySpan<double> treated, ReadOnlySpan<double> control)
        {
            // The design difference can overflow and subtracting rounded logits can lose the entire change.
            var exact = new ExactProductSum();
            foreach (int column in _treatmentColumns)
            {
                exact.AddProduct(treated[column], coefficients[column]);
                exact.AddProduct(-control[column], coefficients[column]);
            }

            return exact.GetSum();
        }

        static (double Success, double Failure) Tails(double logit)
        {
            double tail = Math.Exp(-Math.Abs(logit));
            double small = tail / (1 + tail);
            double large = 1 / (1 + tail);
            return logit < 0 ? (small, large) : (large, small);
        }
    }

    private static void AddGradient(ReadOnlySpan<double> treated, ReadOnlySpan<double> control,
        NeumaierSum<double>[] gradient, ExactDouble.FiniteSum[] exactGradient,
        double treatedSlope, double controlSlope, double slopeChange)
    {
        // For slopes a <= b and design values x, y, write ax - by as a(x-y) + (a-b)y.
        // Factoring out the smaller slope keeps both products small even in opposite tails.
        var larger = treatedSlope <= controlSlope ? control : treated;
        double smallerSlope = Math.Min(treatedSlope, controlSlope);
        for (int column = 0; column < treated.Length; column++)
        {
            double change = treated[column] - control[column];
            double contribution = double.IsFinite(change)
                ? smallerSlope * change + slopeChange * larger[column]
                : treatedSlope * treated[column] - controlSlope * control[column];
            if (exactGradient.Length > 0)
            {
                exactGradient[column].Add(contribution);
            }
            else
            {
                gradient[column].Add(contribution);
            }
        }
    }

    // Both the design and the contrast can have a small term between two large opposing terms.
    private static double Dot(ReadOnlySpan<double> row, ReadOnlySpan<double> beta)
    {
        var sum = new NeumaierSum<double>();
        for (int i = 0; i < row.Length; i++)
        {
            sum.Add(row[i] * beta[i]);
        }

        return sum.GetSum();
    }

    private static double ExactDot(ReadOnlySpan<double> row, ReadOnlySpan<double> beta)
    {
        double result = ExactDotProduct.Compute(row, beta).GetSum();
        return double.IsFinite(result) ? result
            : throw new OverflowException("The linear predictor or contrast exceeds the range of a double.");
    }

    private static double Mean(DesignMatrix rows, ReadOnlySpan<double> beta)
    {
        var sum = new NeumaierSum<double>();
        for (int i = 0; i < rows.RowCount; i++)
        {
            sum.Add(Dot(rows.RowSpan(i), beta));
        }

        return sum.GetSum() / rows.RowCount;
    }

    private static double ExactMean(DesignMatrix rows, ReadOnlySpan<double> beta)
    {
        // Rescaling a subtotal that overflowed can lose small terms between opposite predictions.
        var exact = new ExactDouble.FiniteSum();
        for (int i = 0; i < rows.RowCount; i++)
        {
            exact.Add(ExactDot(rows.RowSpan(i), beta));
        }

        return exact.Scale(1, rows.RowCount);
    }
}
