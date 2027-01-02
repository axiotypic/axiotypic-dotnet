// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using Axiotypic.DataFrames;
using Axiotypic.Drawing;
using Axiotypic.Plot;

namespace Axiotypic.MachineLearning.Explainability.Plot;

/// <summary>A chart that adds signed contributions to a reference mean to explain one prediction.</summary>
/// <remarks>
/// Read from top to bottom. A bar to the right increases the running total and a bar to the left
/// decreases it. A zero change keeps its label but has no bar. The final marker shows the prediction
/// from the explanation, which can differ slightly from the running total because of rounding.
/// <para>
/// The properties keep the scale of the explanation. For probabilities, the drawing shows levels as
/// percentages and changes in percentage points. From a mean of 0.50, a change of 0.05 gives a
/// prediction of 0.55. The labels read 50.00%, +5.00 and 55.00%.
/// </para>
/// <para>
/// For example, suppose age adds 10 points when it enters first and 20 when it enters second.
/// With two inputs its contribution is the average, 15 points. From a reference mean of 40% its
/// bar would end at 55% if drawn first. Replacing age alone gives a mean of 50%.
/// </para>
/// </remarks>
public sealed class ShapWaterfall : ShapChart
{
    internal ShapWaterfall(string title, string units, bool probability, double baseValue, double prediction,
        ImmutableArray<ShapStep> steps)
        : base(Draw(baseValue, prediction, steps, probability, units, out var labels, out var axis), title, axis, labels)
    {
        BaseValue = baseValue;
        Prediction = prediction;
        Steps = steps;
    }

    /// <summary>Mean score for the reference rows in this query's comparison, on the scale of the explanation.</summary>
    /// <remarks>On the probability scale, a mean of 0.40 is drawn as 40%. This is the
    /// mean of the predictions on the reference rows, which can differ from the prediction made
    /// at the mean of the features.</remarks>
    public double BaseValue { get; }

    /// <summary>The query's predicted score on the scale of the explanation. A probability of 0.55 is drawn as 55%.</summary>
    public double Prediction { get; }

    /// <summary>Steps between the reference and prediction markers, on the scale of the explanation.</summary>
    /// <remarks>
    /// The first step starts at <see cref="BaseValue"/>. Each later step starts at the previous step's
    /// end. A final step can include several inputs. Inspect <see cref="ShapStep.Members"/>
    /// to see their individual changes. For an intercept-only formula the array is empty.
    /// </remarks>
    public ImmutableArray<ShapStep> Steps { get; }

    private static Panel Draw(double baseValue, double prediction, ImmutableArray<ShapStep> steps,
        bool probability, string units, out string[] labels, out string axis)
    {
        var scale = DrawnScale(probability);
        var suffix = probability ? "%" : "";
        axis = probability ? $"Probability (%)   ·   Changes in {units}" : Label(units);
        labels = new string[steps.Length + 2];
        labels[0] = $"Reference mean   {Format(baseValue * scale)}{suffix}";
        labels[^1] = $"Prediction   {Format(prediction * scale)}{suffix}";
        var levels = new double[labels.Length];
        levels[0] = baseValue * scale;
        levels[^1] = prediction * scale;

        for (var i = 0; i < steps.Length; i++)
        {
            var step = steps[i];
            // The step number also distinguishes an input named "Prediction" or "Other 2 inputs".
            labels[i + 1] = string.Create(CultureInfo.InvariantCulture,
                $"{i + 1}. {Label(step.Name)}   {Format(step.Change * scale, signed: true)}");
            levels[i + 1] = step.End * scale;
        }

        List<Layer> layers = [];
        AddBars(layers, steps, scale, labels, true, new(0, 117, 113, 255));
        AddBars(layers, steps, scale, labels, false, new(184, 68, 28, 255));
        layers.Add(Connectors(levels, labels));
        layers.Add(Mark.Points(Column.Copy(levels), Categories(labels, labels)).WithColor(new(29, 51, 71, 255)).WithKey("levels"));
        return Panel.Create([.. layers]).WithX(LevelAxis(levels).WithTitle(axis));
    }

    private static Axis LevelAxis(double[] levels)
    {
        var level = levels[0];
        if (levels.Any(value => value != level))
        {
            return Axis.Linear();
        }

        // Plot would leave a tenth of the level at each side. Show at least one unit of the axis, however small the level is.
        var margin = Math.Max(1, Math.Abs(level) * 0.05);
        var (left, right) = (level - margin, level + margin);

        // Automatic limits can go beyond the largest double, and fixed ones cannot.
        return double.IsFinite(left) && double.IsFinite(right) ? Axis.Linear(new Range<double>(left, right)) : Axis.Linear();
    }

    private static Layer Connectors(double[] levels, string[] labels)
    {
        // A gap between successive pairs keeps the joins off the horizontal bars.
        var x = new double[checked(3 * (levels.Length - 1) - 1)];
        var y = new string[x.Length];
        var present = new bool[x.Length];
        for (var i = 0; i < levels.Length - 1; i++)
        {
            var j = 3 * i;
            x[j] = levels[i];
            x[j + 1] = i == levels.Length - 2 ? levels[^1] : levels[i];
            y[j] = labels[i];
            y[j + 1] = labels[i + 1];
            present[j] = present[j + 1] = true;
            if (j > 0)
            {
                y[j - 1] = labels[i];
            }
        }

        return Mark.Line(Column.Copy(x, present), Categories(y, labels))
            .WithColor(new(117, 133, 149, 255)).WithLineWidth(1).WithDashes(LineDashes.Dotted).WithKey("path");
    }

    // Every layer on the axis needs the same categories, including rows without a bar of this sign.
    private static Column<string> Categories(string[] values, string[] labels) =>
        Column.FromSeries(ReadOnlySeries.Create(values).WithCategories(ReadOnlyCategorySet.Create(labels)));

    private static void AddBars(List<Layer> layers, ImmutableArray<ShapStep> steps, double scale, string[] labels,
        bool positive, Rgba32 color)
    {
        var indices = Enumerable.Range(0, steps.Length)
            .Where(i => positive ? steps[i].Change > 0 : steps[i].Change < 0).ToArray();
        if (indices.Length > 0)
        {
            var positions = indices.Select(i => labels[i + 1]).ToArray();
            var lower = indices.Select(i => Math.Min(steps[i].Start, steps[i].End) * scale).ToArray();
            var upper = indices.Select(i => Math.Max(steps[i].Start, steps[i].End) * scale).ToArray();
            layers.Add(Mark.RangeX(Categories(positions, labels), Column.Copy(lower), Column.Copy(upper), caps: false)
                .WithColor(color).WithLineWidth(8).WithDashes(LineDashes.Solid).WithKey(positive ? "increases" : "decreases"));
        }
    }
}
