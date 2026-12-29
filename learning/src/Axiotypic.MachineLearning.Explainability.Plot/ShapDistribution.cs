// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using Axiotypic.Plot;

namespace Axiotypic.MachineLearning.Explainability.Plot;

/// <summary>A dot plot of signed contributions across queries, with one row per input.</summary>
/// <remarks>
/// Each point is one input's contribution to one prediction. Points left of zero lower the score and
/// points right of zero raise it. Points at the same position overlap. Read <see cref="ShapSeries.Values"/>
/// to recover every value in query order. The spread describes differences across the supplied queries.
/// It does not measure uncertainty about any one prediction.
/// </remarks>
public sealed class ShapDistribution : ShapChart
{
    internal ShapDistribution(string title, string units, ImmutableArray<ShapSeries> inputs)
        : base(Draw(inputs, units, out var labels, out var axis),
            string.Create(CultureInfo.InvariantCulture, $"{title}   ·   Queries: {inputs[0].Values.Length}"), axis, labels)
    {
        Inputs = inputs;
    }

    /// <summary>Series in display order, largest mean absolute contribution first.</summary>
    /// <remarks>
    /// The number beside each input name is its mean absolute contribution. Ties keep input order.
    /// Use <see cref="ShapSeries.Input"/> to find the corresponding input in the original result.
    /// </remarks>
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
