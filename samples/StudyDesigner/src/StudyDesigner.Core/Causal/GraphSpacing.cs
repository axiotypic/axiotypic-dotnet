// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Collections.Immutable;
using Axiotypic.Drawing;

namespace StudyDesigner.Core.Causal;

/// <summary>Finds the room that an arranged graph needs, so that no two boxes touch and each arrow has space for its effect.</summary>
internal static class GraphSpacing
{
    // Five boxes fit across the usual window, and five fit down the lowest drawing. A graph with more needs a larger drawing.
    private const int UsualSteps = 4;

    // Between two boxes side by side, a person can take hold of the edge of each.
    private const double StepAcross = GraphDrawing.BoxWidth + (2 * GraphDrawing.Reach);

    // Between two boxes one above the other, the widest arrow has its effect beside it, and the effect covers no box.
    private const double StepDown = GraphDrawing.BoxHeight + 36;

    /// <summary>The room for the most variables that a graph can have, all in one row or all in one column.</summary>
    public static SizeD Largest { get; } = new(GetWidth((CausalGraph.MostVariables - 1) * StepAcross), GetHeight(CausalGraph.MostVariables));

    /// <summary>
    /// Finds the room for a graph. It spaces the layers evenly, and changes the places across only if the graph would need too much.
    /// </summary>
    /// <param name="places">The places, from 0 to 1. The variables of a layer have one height.</param>
    /// <returns>The new places, and the smallest drawing that has room for them. A length is 0 if every drawing is long enough.
    /// </returns>
    public static (ImmutableArray<PointD> Places, SizeD Room) Fit(IReadOnlyList<PointD> places)
    {
        int[][] layers = [.. Enumerable.Range(0, places.Count).GroupBy(i => places[i].Y).OrderBy(layer => layer.Key)
            .Select(layer => layer.OrderBy(i => places[i].X).ToArray())];

        // A name with line breaks makes a layer higher in the layout, but all boxes have one height.
        var down = new double[places.Count];
        for (var rank = 0; rank < layers.Length; rank++)
        {
            foreach (var i in layers[rank])
            {
                down[i] = layers.Length == 1 ? 0.5 : rank / (layers.Length - 1.0);
            }
        }

        var across = places.Select(place => place.X).ToArray();

        // The layout puts variables with short names close together. All boxes have one width, so a few short names among long ones
        // could make the drawing many times wider than its boxes need. Such a graph gets other places.
        var length = layers.SelectMany(layer => layer.Zip(layer.Skip(1), (left, right) => StepAcross / (across[right] - across[left])))
            .DefaultIfEmpty().Max();
        var longest = StepAcross * int.Max(UsualSteps, layers.Max(layer => layer.Length) - 1);
        if (length > longest)
        {
            length = longest;
            foreach (var layer in layers)
            {
                var separate = Separate([.. layer.Select(i => across[i] * length)], length);
                for (var i = 0; i < layer.Length; i++)
                {
                    across[layer[i]] = separate[i] / length;
                }
            }
        }

        var width = GetWidth(length);
        return ([.. across.Zip(down, (x, y) => new PointD(x, y))], new(width > GraphDrawing.SmallestWidth ? width : 0,
            layers.Length - 1 > UsualSteps ? GetHeight(layers.Length) : 0));
    }

    private static double GetWidth(double length) => GraphDrawing.BoxWidth + (2 * GraphDrawing.Margin) + length;

    private static double GetHeight(int layers) => GraphDrawing.BoxHeight + (2 * GraphDrawing.Margin) + ((layers - 1) * StepDown);

    // The places nearest to the wanted ones (least squares) that are a step apart. Without the steps before it, each place must be
    // no less than the one before. Where the wanted places are out of order, a group of them shares its mean.
    private static double[] Separate(double[] wanted, double length)
    {
        var groups = new Stack<(double Mean, int Count)>();
        for (var i = 0; i < wanted.Length; i++)
        {
            var group = (Mean: wanted[i] - (i * StepAcross), Count: 1);
            while (groups.TryPeek(out var before) && before.Mean > group.Mean)
            {
                groups.Pop();
                var count = before.Count + group.Count;
                group = (((before.Mean * before.Count) + (group.Mean * group.Count)) / count, count);
            }

            groups.Push(group);
        }

        var last = length - ((wanted.Length - 1) * StepAcross);
        return [.. groups.Reverse().SelectMany(group => Enumerable.Repeat(double.Clamp(group.Mean, 0, last), group.Count))
            .Select((place, i) => place + (i * StepAcross))];
    }
}
