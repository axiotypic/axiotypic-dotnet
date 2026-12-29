// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using Axiotypic.DataFrames;
using Axiotypic.Drawing;
using Axiotypic.Plot;

namespace Axiotypic.MachineLearning.Explainability.Plot;

/// <summary>A single query's prediction and the steps from its reference mean.</summary>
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

    /// <summary>The starting value in the displayed units.</summary>
    public double BaseValue { get; }

    /// <summary>The prediction from the result in the displayed units.</summary>
    public double Prediction { get; }

    /// <summary>Unrounded steps in display order.</summary>
    public ImmutableArray<ShapStep> Steps { get; }

    private static Panel Draw(double baseValue, double prediction, ImmutableArray<ShapStep> steps,
        bool probability, string units, out string[] labels, out string axis)
    {
        var suffix = probability ? "%" : "";
        axis = probability ? $"Probability (%)   ·   Changes in {units}" : Label(units);
        labels = new string[steps.Length + 2];
        labels[0] = $"Reference mean   {Format(baseValue)}{suffix}";
        labels[^1] = $"Prediction   {Format(prediction)}{suffix}";
        var levels = new double[labels.Length];
        levels[0] = baseValue;
        levels[^1] = prediction;

        for (var i = 0; i < steps.Length; i++)
        {
            var step = steps[i];
            // The step number also distinguishes an input named "Prediction" or "Other 2 inputs".
            labels[i + 1] = string.Create(CultureInfo.InvariantCulture,
                $"{i + 1}. {Label(step.Name)}   {Format(step.Change, signed: true)}");
            levels[i + 1] = step.End;
        }

        List<Layer> layers = [];
        AddBars(layers, steps, labels, true, new(0, 117, 113, 255));
        AddBars(layers, steps, labels, false, new(184, 68, 28, 255));
        layers.Add(Connectors(levels, labels));
        layers.Add(Mark.Points(Column.Copy(levels), Categories(labels, labels)).WithColor(new(29, 51, 71, 255)).WithKey("levels"));
        return Panel.Create([.. layers]).WithX(Horizontal(levels.Min(), levels.Max(), axis));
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
            .WithColor(new(117, 133, 149, 255)).WithLineWidth(1).WithKey("path");
    }

    // Every layer on the axis needs the same categories, including rows without a bar of this sign.
    private static Column<string> Categories(string[] values, string[] labels) =>
        Column.FromSeries(ReadOnlySeries.Create(values).WithCategories(ReadOnlyCategorySet.Create(labels)));

    private static void AddBars(List<Layer> layers, ImmutableArray<ShapStep> steps, string[] labels, bool positive, Rgba32 color)
    {
        var indices = Enumerable.Range(0, steps.Length)
            .Where(i => positive ? steps[i].Change > 0 : steps[i].Change < 0).ToArray();
        if (indices.Length > 0)
        {
            var positions = indices.Select(i => labels[i + 1]).ToArray();
            var lower = indices.Select(i => Math.Min(steps[i].Start, steps[i].End)).ToArray();
            var upper = indices.Select(i => Math.Max(steps[i].Start, steps[i].End)).ToArray();
            layers.Add(Mark.RangeX(Categories(positions, labels), Column.Copy(lower), Column.Copy(upper), caps: false)
                .WithColor(color).WithLineWidth(8).WithKey(positive ? "increases" : "decreases"));
        }
    }
}
