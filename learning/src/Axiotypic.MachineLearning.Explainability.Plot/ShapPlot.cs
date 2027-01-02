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
/// its query value, averaged over all possible orders of replacing the inputs. Sampling orders gives
/// an estimate of that average. The result describes how the fitted model scores these rows and
/// cannot establish cause and effect.
/// </para>
/// <para>
/// Use <see cref="FromDense"/> for a <see cref="ShapResult"/> or <see cref="FromFormula"/> for a
/// <see cref="FormulaShapResult"/>. The plot keeps the result without retaining or calling the fitted model.
/// Use <see cref="CreateWaterfall"/> to follow one prediction from the reference mean to the final score.
/// Use <see cref="CreateDistribution"/> to compare the size and direction of each input's contributions
/// across queries. A row of the distribution chart represents an input. A point represents a query.
/// </para>
/// <para>
/// The numbers on a chart, such as <see cref="ShapStep.Change"/>, keep the scale of the explanation.
/// Only the drawing converts probabilities. A prediction of 0.55 is drawn as 55%, and a contribution
/// of 0.05 as five percentage points. Other scales are drawn without conversion. For example, adding
/// <c>ln(2)</c> to log odds doubles the odds. The corresponding change in probability depends on the
/// starting odds. Choose the scale when computing the explanation.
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
    /// The title includes the reference label and reference row count. For a binary classifier it
    /// names the class whose probability or log odds you explained, even for queries assigned to
    /// the other class. Changing a label leaves the values unchanged. To change the comparison,
    /// compute a new explanation with different reference rows.
    /// <para>
    /// Name the inputs in the order of <see cref="ShapResult.GetValues"/>, before the chart sorts them.
    /// Use <see cref="ShapResult.GetColumns"/> to check which columns belong to an input. The units
    /// describe the score, even when the inputs have different units.
    /// </para>
    /// </remarks>
    /// <example>
    /// Predict weight from length (column 0) and category (columns 1 and 2). Group the two
    /// category indicators so they change together. This group comes first in <c>groups</c>,
    /// so it takes the first name. Length contributes more for this query, so the chart
    /// shows it first even though its input index is 1.
    /// <code language="csharp">
    /// using System;
    /// using System.Numerics.Tensors;
    /// using Axiotypic.MachineLearning;
    /// using Axiotypic.MachineLearning.Explainability;
    /// using Axiotypic.MachineLearning.Explainability.Plot;
    ///
    /// var training = Tensor.Create&lt;double&gt;([1, 1, 0, 1, 0, 1, 3, 1, 0, 3, 0, 1], [4, 3]);
    /// var query = Tensor.Create&lt;double&gt;([3, 0, 1], [1, 3]);
    /// var model = Regressors.Ridge(1).Fit(training, [2, 4, 6, 8]);
    /// var result = Shap.Exact(model, training, query, groups: [[1, 2], [0]]);
    /// var plots = ShapPlot.FromDense(result, ["Category", "Length"], "Training rows", units: "kg");
    /// foreach (var step in plots.CreateWaterfall(0).Steps)
    /// {
    ///     var input = step.Members[0].Input;
    ///     var columns = string.Join(", ", result.GetColumns(input).ToArray());
    ///     Console.WriteLine($"{step.Name} [{columns}] adds {step.Change:F2} kg");
    /// }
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
    /// The input names come from <see cref="FormulaShapResult.InputNames"/>. For example, a formula
    /// with age, group and their interaction gives two contributions. As age and group enter in each
    /// order, their interaction changes with them. It has no separate bar.
    /// <para>
    /// Each waterfall starts at that query's entry in <see cref="FormulaShapResult.BaseValues"/>.
    /// The reference predictions use the query's offset, exposure or trial count where applicable.
    /// Rates use one unit of exposure. Changing the labels leaves the scale and values unchanged.
    /// </para>
    /// </remarks>
    /// <example>
    /// Each training row records successes in eight trials. Without practice (0), there are
    /// 1 + 3 successes in 16 trials. With practice (1), there are 5 + 7. The model fits probabilities
    /// of 0.25 and 0.75, so the reference mean is 0.50. Both queries have practice. With four trials,
    /// the expected number of successes rises from 2 to 3. With twenty, it rises from 10 to 15.
    /// <code language="csharp">
    /// using System;
    /// using Axiotypic.DataFrames;
    /// using Axiotypic.MachineLearning.Explainability.Plot;
    /// using Axiotypic.MachineLearning.Modeling;
    /// using Axiotypic.Statistics;
    /// using Axiotypic.Statistics.Modeling;
    /// using Axiotypic.Statistics.Regression;
    ///
    /// ReadOnlyDataFrame training =
    /// [
    ///     ReadOnlySeries.Create([0d, 0, 1, 1], name: "practice"),
    ///     ReadOnlySeries.Create([1, 3, 5, 7], name: "hits"),
    /// ];
    /// var practice = Formula.Continuous&lt;double&gt;("practice", Center.Mean);
    /// var spec = Formula.Binomial("hits", 8).On(Formula.Intercept + practice).Bind(training);
    /// var fit = GeneralizedLinearModel.FitBinomial(spec).GetFitOrThrow();
    /// ReadOnlyDataFrame queries = [ReadOnlySeries.Create([1d, 1], name: "practice")];
    /// var result = FormulaShap.Exact(fit, training, queries, PredictionScale.ExpectedSuccesses,
    ///     trials: [4, 20]);
    /// var plots = ShapPlot.FromFormula(result, "Training rows");
    /// for (var row = 0; row &lt; 2; row++)
    /// {
    ///     var chart = plots.CreateWaterfall(row);
    ///     Console.WriteLine($"{chart.BaseValue:F1} + {chart.Steps[0].Change:F1} = {chart.Prediction:F1}");
    /// }
    /// </code>
    /// </example>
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
    /// The chart sorts by absolute contribution for this query. A change of −6 comes before +4.
    /// Ties keep input order. The order can differ for another query or for <see cref="CreateDistribution"/>.
    /// Each intermediate level adds another contribution to the running total. Because the contributions
    /// average changes across input orders, these levels can differ from predictions made by changing the
    /// inputs in display order. On a probability chart, a running total can even fall outside 0% to 100%.
    /// </para>
    /// <para>
    /// If four contributions are +8, -5, +2 and 0, a limit of two shows +8 followed by a single change of
    /// -3. The last step keeps all three remaining contributions in <see cref="ShapStep.Members"/>.
    /// This combines contributions after the explanation has been calculated. Grouping columns
    /// when calling <see cref="Shap.Exact"/> changes which inputs enter together. With interactions,
    /// the contribution of a group can differ from the sum of the separate contributions.
    /// </para>
    /// </remarks>
    /// <example>
    /// Fit <c>5 + 3x − 2y</c>. At (2, 2), both inputs are one unit above their reference means.
    /// The first raises the score by 3 kg and the second lowers it by 2 kg. A one-step chart
    /// shows the net change and still lets you inspect both contributions.
    /// <code language="csharp">
    /// using System;
    /// using System.Numerics.Tensors;
    /// using Axiotypic.MachineLearning;
    /// using Axiotypic.MachineLearning.Explainability;
    /// using Axiotypic.MachineLearning.Explainability.Plot;
    ///
    /// var training = Tensor.Create&lt;double&gt;([0, 0, 0, 2, 2, 0, 2, 2], [4, 2]);
    /// var queries = Tensor.Create&lt;double&gt;([2, 2, 1, 0], [2, 2]);
    /// var model = Regressors.OrdinaryLeastSquares().Fit(training, [5, 1, 11, 7]);
    /// var result = Shap.Linear(model, training, queries);
    /// var plots = ShapPlot.FromDense(result, ["x", "y"], "Training rows", units: "kg");
    /// var chart = plots.CreateWaterfall(0, maxInputs: 1);
    /// var step = chart.Steps[0];
    /// Console.WriteLine($"{step.Start:F1} + {step.Change:F1} = {step.End:F1} kg"); // 6.0 + 1.0 = 7.0 kg
    /// foreach (var part in step.Members)
    /// {
    ///     Console.WriteLine($"{part.Name} contributes {part.Value:F1} kg");
    /// }
    /// </code>
    /// </example>
    /// <exception cref="ArgumentOutOfRangeException">The row is out of range or the step limit is less than one.</exception>
    /// <exception cref="OverflowException">An intermediate level or a group total exceeds the range of a double.</exception>
    public ShapWaterfall CreateWaterfall(int row, int? maxInputs = null)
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
            changes[i] = new(i, _names[i], values[i]);
        }

        var ordered = changes.OrderByDescending(change => Math.Abs(change.Value)).ToImmutableArray();
        var count = Math.Min(ordered.Length, maxInputs ?? ordered.Length);
        var steps = ImmutableArray.CreateBuilder<ShapStep>(count);
        var baseline = _baseValue(row);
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

        return new(_title, _units, _probability, baseline, _prediction(row), steps.MoveToImmutable());
    }

    /// <summary>Compares the signed contribution of each input across all query rows.</summary>
    /// <returns>One series per input, with one point per query in each series.</returns>
    /// <remarks>
    /// The chart ranks inputs by mean absolute contribution, largest first. Each query counts
    /// once. Ties keep the original input order. The dots retain their signs and the values in
    /// <see cref="ShapSeries.Values"/> follow query order, even when several dots coincide.
    /// <para>
    /// For sampled explanations, the dots show estimates. To see how much one estimate might
    /// vary across repeated samples of input orders, call <see cref="ShapResult.GetStandardErrors"/>
    /// for that query. If the span is nonempty, read the standard error at <see cref="ShapSeries.Input"/>.
    /// It uses the same scale as <see cref="ShapSeries.Values"/>.
    /// </para>
    /// </remarks>
    /// <example>
    /// At (2, 2), x adds 3 kg and y subtracts 2 kg. At (1, 0), x adds nothing and y adds 2 kg.
    /// Across the two queries, y ranks first because its mean magnitude is 2 kg compared with
    /// 1.5 kg for x. The signed mean for y is zero.
    /// <code language="csharp">
    /// using System;
    /// using System.Numerics.Tensors;
    /// using Axiotypic.MachineLearning;
    /// using Axiotypic.MachineLearning.Explainability;
    /// using Axiotypic.MachineLearning.Explainability.Plot;
    ///
    /// var training = Tensor.Create&lt;double&gt;([0, 0, 0, 2, 2, 0, 2, 2], [4, 2]);
    /// var queries = Tensor.Create&lt;double&gt;([2, 2, 1, 0], [2, 2]);
    /// var model = Regressors.OrdinaryLeastSquares().Fit(training, [5, 1, 11, 7]);
    /// var result = Shap.Linear(model, training, queries);
    /// var plots = ShapPlot.FromDense(result, ["x", "y"], "Training rows", units: "kg");
    /// var top = plots.CreateDistribution().Inputs[0];
    /// Console.WriteLine($"{top.Name} is input {top.Input}"); // y is input 1
    /// Console.WriteLine(top.MeanAbsoluteContribution); // About 2
    /// Console.WriteLine(top.Values[0]); // About -2 for the first query
    /// Console.WriteLine(top.Values[1]); // About +2 for the second query
    /// </code>
    /// </example>
    /// <exception cref="InvalidOperationException">An intercept-only result has no inputs to rank.</exception>
    public ShapDistribution CreateDistribution()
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
                var value = _values(row)[i];
                values.Add(value);
                total.Add(Math.Abs(value));
            }

            inputs[i] = new(i, _names[i], total.DivideBy(_rows), values.MoveToImmutable());
        }

        return new(_title, _units, _probability, inputs.OrderByDescending(input => input.MeanAbsoluteContribution).ToImmutableArray());
    }
}
