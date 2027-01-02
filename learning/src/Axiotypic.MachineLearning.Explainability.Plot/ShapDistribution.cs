// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using System.Globalization;
using Axiotypic.Plot;

namespace Axiotypic.MachineLearning.Explainability.Plot;

/// <summary>A dot plot of signed contributions across queries, with one row per input.</summary>
/// <remarks>
/// Each point is one input's contribution to one prediction. Points left of zero lower the score and
/// points right of zero raise it. The vertical line marks zero. The chart uses the same horizontal
/// scale for every input, so equally long distances from zero represent equally large changes.
/// Points at the same position overlap. Read <see cref="ShapSeries.Values"/> to recover every value
/// in query order. For probabilities, the drawing shows percentage points and the series keep the
/// original contributions, so a value of 0.05 is drawn at 5. The spread describes differences across
/// the supplied queries. It does not measure uncertainty about any one prediction.
/// </remarks>
public sealed class ShapDistribution : ShapChart
{
    internal ShapDistribution(string title, string units, bool probability, ImmutableArray<ShapSeries> inputs)
        : base(Draw(inputs, probability, units, out var labels, out var axis),
            string.Create(CultureInfo.InvariantCulture, $"{title}   ·   Queries: {inputs[0].Values.Length}"), axis, labels)
    {
        Inputs = inputs;
    }

    /// <summary>Series in display order, largest mean absolute contribution first.</summary>
    /// <remarks>
    /// The number beside each input name is its mean absolute contribution. Ties keep input order.
    /// For example, <c>chart.Inputs[0].Values[1]</c> is the signed change for the second query
    /// and the highest ranked input. Its index in the original result is <c>chart.Inputs[0].Input</c>.
    /// </remarks>
    public ImmutableArray<ShapSeries> Inputs { get; }

    private static Panel Draw(ImmutableArray<ShapSeries> inputs, bool probability, string units,
        out string[] labels, out string axis)
    {
        var scale = DrawnScale(probability);
        axis = $"Signed contribution ({Label(units)})   ·   Labels show mean magnitude";
        labels = new string[inputs.Length];
        var rows = inputs[0].Values.Length;
        var x = new double[checked(inputs.Length * rows)];
        var y = new string[x.Length];
        var extent = 0d;
        for (var i = 0; i < inputs.Length; i++)
        {
            var input = inputs[i];
            var total = new CompensatedTotal();
            for (var row = 0; row < rows; row++)
            {
                var value = input.Values[row] * scale;
                x[i * rows + row] = value;
                extent = Math.Max(extent, Math.Abs(value));
                total.Add(Math.Abs(value));
            }

            // Average the drawn values. The mean on the original scale can round to zero when this one does not.
            labels[i] = $"{Label(input.Name)}   {Format(total.DivideBy(rows))}";
            Array.Fill(y, labels[i], i * rows, rows);
        }

        return Panel.Create(
            Mark.RuleX(0d).WithColor(new(105, 121, 138, 255)).WithLineWidth(1),
            Mark.Points(Column.Copy(x), Column.Copy(y)).WithColor(new(0, 96, 134, 255)).WithOpacity(0.65).WithKey("changes"))
            .WithX(SymmetricAxis(extent).WithTitle(axis));
    }

    // Keep zero in the middle, so that losses and gains have equal space. Plot cannot center automatic limits, so fix them
    // here with its default margin, a twentieth of the range at each end.
    private static Axis SymmetricAxis(double extent)
    {
        // Round once, so that 50 gives 55 and not 55.00000000000001. The smallest numbers can round back to themselves.
        var limit = Math.Max(Math.FusedMultiplyAdd(extent, 0.1, extent), Math.BitIncrement(extent));

        // Automatic limits can go beyond the largest double, and fixed ones cannot. Clear points then matter more than the center.
        return extent > 0 && double.IsFinite(limit) ? Axis.Linear(new Range<double>(-limit, limit)) : Axis.Linear();
    }
}
