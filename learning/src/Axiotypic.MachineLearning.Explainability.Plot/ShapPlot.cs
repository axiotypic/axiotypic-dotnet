// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using Axiotypic.MachineLearning.Modeling;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Explainability.Plot;

/// <summary>Draws Shapley contributions for one prediction or compares them across rows.</summary>
/// <remarks>
/// <para>
/// A query is a row whose prediction you want to explain. The starting value is the mean score over
/// the reference rows for that comparison. Each input receives a share of the difference between
/// the prediction and that mean. Its Shapley value is the change in mean score when the input takes
/// its query value, averaged over the possible orders of replacing the inputs.
/// </para>
/// <para>
/// Use <see cref="FromDense"/> for a <see cref="ShapResult"/> or <see cref="FromFormula"/> for a
/// <see cref="FormulaShapResult"/>. The plot keeps the result without retaining or calling the fitted model.
/// Use <see cref="Waterfall"/> for one query and <see cref="Distribution"/> to compare all queries.
/// </para>
/// <para>
/// For probabilities, the charts multiply both levels and contributions by 100. A probability of 0.70
/// appears as 70% and a contribution of 0.05 adds five percentage points. Other scales keep their
/// original values. For example, a change in log odds stays in log odds.
/// </para>
/// </remarks>
public sealed class ShapPlot
{
    private readonly string[] _names;
    private readonly Func<int, ReadOnlySpan<double>> _values;
    private readonly Func<int, double> _baseValue;
    private readonly Func<int, double> _prediction;
    private readonly int _rows;
    private readonly bool _probability;
    private double Scale => _probability ? 100 : 1;
    private readonly string _title;
    private readonly string _units;

    private ShapPlot(string[] names, Func<int, ReadOnlySpan<double>> values,
        Func<int, double> baseValue, Func<int, double> prediction, int rows,
        string population, int referenceCount, string output, string? units, bool probability)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(population);
        if (units is not null)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(units);
            if (probability)
            {
                throw new ArgumentException("Probability changes use percentage points.", nameof(units));
            }
        }

        _names = names;
        _values = values;
        _baseValue = baseValue;
        _prediction = prediction;
        _rows = rows;
        _probability = probability;
        _title = string.Create(CultureInfo.InvariantCulture, $"{output}   ·   Reference: {population} (n = {referenceCount})");
        _units = probability ? "percentage points" : units ?? output;
    }

    /// <summary>Prepares charts from an explanation of a model that takes a matrix of features.</summary>
    /// <param name="result">The completed explanation, with one reference mean shared by all queries.</param>
    /// <param name="inputNames">One distinct, nonblank name per input in result order. A group of columns
    /// takes one name. The method copies the names and compares them using case-sensitive ordinal equality.</param>
    /// <param name="population">A nonblank label for the reference rows, such as "Training rows".</param>
    /// <param name="units">Optional axis label, such as "kg". Leave null for probabilities.</param>
    /// <returns>A plot that can draw either chart from the same explanation.</returns>
    /// <remarks>
    /// The title includes the reference label and row count. For a binary classifier it also identifies
    /// the positive class. Changing the labels leaves the comparison and numerical values unchanged.
    /// See <see cref="ShapResult.GetColumns"/> to check which columns belong to an input.
    /// </remarks>
    /// <example>
    /// Combine two contributions in one step, then inspect the original changes.
    /// <code>
    /// using System.Numerics.Tensors;
    /// using Axiotypic.MachineLearning;
    /// using Axiotypic.MachineLearning.Explainability;
    /// using Axiotypic.MachineLearning.Explainability.Plot;
    ///
    /// var training = Tensor.Create&lt;double&gt;([0, 0, 0, 2, 2, 0, 2, 2], [4, 2]);
    /// var queries = Tensor.Create&lt;double&gt;([2, 2, 0, 0], [2, 2]);
    /// var model = Regressors.OrdinaryLeastSquares().Fit(training, [5, 1, 11, 7]);
    /// var result = Shap.Linear(model, training, queries);
    /// var plots = ShapPlot.FromDense(result, ["x", "y"], "Training rows", units: "kg");
    /// var chart = plots.Waterfall(0, maxInputs: 1);
    /// var net = chart.Steps[0].Change; // +1 kg
    /// var first = chart.Steps[0].Members[0].Value; // +3 kg
    /// var second = chart.Steps[0].Members[1].Value; // -2 kg
    /// </code>
    /// </example>
    /// <exception cref="ArgumentNullException">The result, name list or population label is null.</exception>
    /// <exception cref="ArgumentException">The name count differs from <see cref="ShapResult.InputCount"/>,
    /// a name is blank, null or repeated, a label is blank, or units were supplied for probabilities.</exception>
    public static ShapPlot FromDense(ShapResult result, IReadOnlyList<string> inputNames, string population, string? units = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(inputNames);
        if (inputNames.Count != result.InputCount)
        {
            throw new ArgumentException("Supply one name per explained input.", nameof(inputNames));
        }

        var names = inputNames.ToArray();
        if (names.Any(string.IsNullOrWhiteSpace) || names.Distinct(StringComparer.Ordinal).Count() != names.Length)
        {
            throw new ArgumentException("Use distinct, nonblank input names.", nameof(inputNames));
        }

        var label = result.PositiveLabel?.ToString(CultureInfo.InvariantCulture);
        var output = result.Output switch
        {
            ShapOutput.Probability => $"Probability of class {label}",
            ShapOutput.LogOdds => $"Log odds of class {label}",
            _ => "Prediction",
        };
        return new(names, result.GetValues, _ => result.BaseValue, row => result.Predictions[row],
            result.Predictions.Length, population, result.ReferenceCount, output, units, result.Output == ShapOutput.Probability);
    }

    /// <summary>Prepares charts using the original inputs of a fitted regression formula.</summary>
    /// <param name="result">The completed explanation on the scale selected for the formula.</param>
    /// <param name="population">A nonblank label for the reference rows, such as "Training rows".</param>
    /// <param name="units">Optional axis label, such as "events per year". Leave null for probabilities.</param>
    /// <returns>A plot with the input names and query order from <paramref name="result"/>.</returns>
    /// <remarks>
    /// A formula with age, group and their interaction gives two contributions, one for age and one for
    /// group. Each waterfall uses that query's entry in <see cref="FormulaShapResult.BaseValues"/>.
    /// The starting value can depend on the query's trial count, exposure or offset. For example, a mean
    /// probability of 0.4 gives a starting value of 10 expected successes for a query with 25 trials.
    /// The population and units labels describe the supplied values without changing them.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The result or population label is null.</exception>
    /// <exception cref="ArgumentException">A label is blank or units were supplied for probabilities.</exception>
    public static ShapPlot FromFormula(FormulaShapResult result, string population, string? units = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        var output = result.Scale switch
        {
            PredictionScale.Mean => "Response mean",
            PredictionScale.Probability => "Probability of success",
            PredictionScale.ExpectedSuccesses => "Expected successes",
            PredictionScale.ExpectedCount => "Expected count",
            PredictionScale.Rate => "Rate per unit of exposure",
            _ => "Linear predictor",
        };
        return new(result.InputNames.ToArray(), result.GetValues, row => result.BaseValues[row], row => result.Predictions[row],
            result.Predictions.Length, population, result.ReferenceCount, output, units, result.Scale == PredictionScale.Probability);
    }

    /// <summary>Shows how the contributions for one query add to its reference mean to give its prediction.</summary>
    /// <param name="row">Zero-based index in the query rows of the explanation.</param>
    /// <param name="maxInputs">Maximum number of steps, including any combined final step.
    /// Supply a positive integer or leave null to show every input separately.</param>
    /// <returns>The reference mean, prediction and steps in display order.
    /// An intercept-only formula has no steps.</returns>
    /// <remarks>
    /// <para>
    /// The chart shows the largest absolute contributions first. Ties keep the original input order.
    /// Each intermediate level adds another contribution to the running total. Because the contributions
    /// average changes across input orders, these levels can differ from predictions made by changing the
    /// inputs in display order. On a probability chart, a running total can even fall outside 0% to 100%.
    /// </para>
    /// <para>
    /// If four contributions are +8, -5, +2 and 0, a limit of two shows +8 followed by a single change of
    /// -3. The last step keeps all three remaining contributions in <see cref="ShapStep.Members"/>.
    /// This limit only affects the display.
    /// </para>
    /// </remarks>
    /// <exception cref="ArgumentOutOfRangeException">The row is out of range or the step limit is less than one.</exception>
    /// <exception cref="OverflowException">An intermediate level or a group total exceeds the range of a double.</exception>
    public ShapWaterfall Waterfall(int row, int? maxInputs = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(row);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(row, _rows);
        if (maxInputs is <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxInputs), "Allow at least one step.");
        }

        var values = _values(row);
        var changes = new ShapContribution[values.Length];
        for (var i = 0; i < values.Length; i++)
        {
            changes[i] = new(i, _names[i], values[i] * Scale);
        }

        var ordered = changes.OrderByDescending(change => Math.Abs(change.Value)).ToImmutableArray();
        var count = Math.Min(ordered.Length, maxInputs ?? ordered.Length);
        var steps = ImmutableArray.CreateBuilder<ShapStep>(count);
        var baseline = _baseValue(row) * Scale;
        var start = baseline;
        var total = new CompensatedTotal();
        total.Add(start);
        for (var i = 0; i < count; i++)
        {
            var members = i == count - 1 ? ordered[i..] : [ordered[i]];
            var sum = new CompensatedTotal();
            // Add members directly to the running total as well as the step. Rounding a combined
            // step first can lose a small change that matters when large terms cancel.
            foreach (var member in members)
            {
                sum.Add(member.Value);
                total.Add(member.Value);
            }

            var change = sum.DivideBy(1);
            var end = total.DivideBy(1);
            if (!double.IsFinite(change) || !double.IsFinite(end))
            {
                throw new OverflowException("The waterfall exceeds the range of finite coordinates.");
            }

            var name = members.Length == 1 ? members[0].Name :
                string.Create(CultureInfo.InvariantCulture, $"Other {members.Length} inputs");
            steps.Add(new(name, start, change, end, members));
            start = end;
        }

        return new(_title, _units, _probability, baseline, _prediction(row) * Scale, steps.MoveToImmutable());
    }

    /// <summary>Compares the signed contribution of each input across all query rows.</summary>
    /// <returns>One series per input, with one point per query in each series.</returns>
    /// <remarks>
    /// Inputs with larger mean absolute contributions appear first. Ties keep the original input order.
    /// A contribution of +3 for one query and -3 for another places points on opposite sides of zero.
    /// Their signed mean is zero, but their mean magnitude is 3. Each query has equal weight.
    /// For sampled explanations the points show estimates. The chart omits the sampling standard errors.
    /// </remarks>
    /// <exception cref="InvalidOperationException">An intercept-only result has no inputs to rank.</exception>
    public ShapDistribution Distribution()
    {
        if (_names.Length == 0)
        {
            throw new InvalidOperationException("A distribution needs at least one explained input.");
        }

        var inputs = new ShapSeries[_names.Length];
        for (var i = 0; i < inputs.Length; i++)
        {
            var values = ImmutableArray.CreateBuilder<double>(_rows);
            var total = new CompensatedTotal();
            for (var row = 0; row < _rows; row++)
            {
                var value = _values(row)[i] * Scale;
                values.Add(value);
                total.Add(Math.Abs(value));
            }

            inputs[i] = new(i, _names[i], total.DivideBy(_rows), values.MoveToImmutable());
        }

        return new(_title, _units, inputs.OrderByDescending(input => input.MeanAbsoluteContribution).ToImmutableArray());
    }
}
