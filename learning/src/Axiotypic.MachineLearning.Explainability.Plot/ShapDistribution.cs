// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using Axiotypic.Plot;

namespace Axiotypic.MachineLearning.Explainability.Plot;

/// <summary>Signed changes for every query, with a common zero and one row per input.</summary>
public sealed class ShapDistribution : ShapChart
{
    internal ShapDistribution(string title, string units, ImmutableArray<ShapSeries> inputs)
        : base(Draw(inputs, units, out var labels, out var axis),
            string.Create(CultureInfo.InvariantCulture, $"{title}   ·   Queries: {inputs[0].Values.Length}"), axis, labels)
    {
        Inputs = inputs;
    }

    /// <summary>Series in order of decreasing mean absolute contribution.</summary>
    public ImmutableArray<ShapSeries> Inputs { get; }

    private static Panel Draw(ImmutableArray<ShapSeries> inputs, string units, out string[] labels, out string axis)
    {
        axis = $"Signed contribution ({Label(units)})   ·   Labels show mean magnitude";
        labels = new string[inputs.Length];
        var rows = inputs[0].Values.Length;
        var x = new double[checked(inputs.Length * rows)];
        var y = new string[x.Length];
        var extent = 0d;
        for (var i = 0; i < inputs.Length; i++)
        {
            var input = inputs[i];
            labels[i] = $"{Label(input.Name)}   {Format(input.MeanAbsoluteContribution)}";
            input.Values.CopyTo(x, i * rows);
            Array.Fill(y, labels[i], i * rows, rows);
            foreach (var value in input.Values)
            {
                extent = Math.Max(extent, Math.Abs(value));
            }
        }

        return Panel.Create(
            Mark.RuleX(0d).WithColor(new(105, 121, 138, 255)).WithLineWidth(1),
            Mark.Points(Column.Copy(x), Column.Copy(y)).WithColor(new(0, 96, 134, 255)).WithOpacity(0.65).WithKey("changes"))
            .WithX(Horizontal(-extent, extent, axis));
    }
}
