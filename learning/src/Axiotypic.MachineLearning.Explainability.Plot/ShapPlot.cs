// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using Axiotypic.MachineLearning.Modeling;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.MachineLearning.Explainability.Plot;

/// <summary>Builds figures from calculated contributions without retaining or calling a fitted model.</summary>
/// <remarks>Probability levels are percentages. Their changes are percentage points. Other scales stay unchanged.</remarks>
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

    /// <summary>Uses one name per explained input, in result order. A group of columns has one name.</summary>
    /// <param name="result">Calculated contributions for one or more rows.</param>
    /// <param name="inputNames">Distinct, nonblank input names. The adapter copies them.</param>
    /// <param name="population">A name for the reference rows used in the calculation.</param>
    /// <param name="units">Optional response units, such as kilograms. Omit for probabilities.</param>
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

    /// <summary>Uses the formula's original input names and each query's own starting value.</summary>
    /// <param name="result">Calculated contributions for one or more rows.</param>
    /// <param name="population">A name for the reference rows used in the calculation.</param>
    /// <param name="units">Optional units, such as events per year or log odds. Omit for probabilities.</param>
    public static ShapPlot FromFormula(FormulaShapResult result, string population, string? units = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        var output = result.Output switch
        {
            PredictionScale.Mean => "Response mean",
            PredictionScale.Probability => "Probability of success",
            PredictionScale.ExpectedSuccesses => "Expected successes",
            PredictionScale.ExpectedCount => "Expected count",
            PredictionScale.Rate => "Rate per unit of exposure",
            _ => "Linear predictor",
        };
        return new(result.InputNames.ToArray(), result.GetValues, row => result.BaseValues[row], row => result.Predictions[row],
            result.Predictions.Length, population, result.ReferenceCount, output, units, result.Output == PredictionScale.Probability);
    }

    /// <summary>Orders the changes for a query by decreasing magnitude, breaking ties in input order.</summary>
    /// <param name="row">Zero-based query row.</param>
    /// <param name="maxInputs">Maximum number of steps, including a final sum of any remaining changes.</param>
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

    /// <summary>Plots all signed contributions, ranked by decreasing mean magnitude with ties in input order.</summary>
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
