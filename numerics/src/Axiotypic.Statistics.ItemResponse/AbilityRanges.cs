// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Numerics.Integration;

namespace Axiotypic.Statistics.ItemResponse;

/// <summary>Five ranges of ability, with weights that add up a function of ability over each of them.</summary>
/// <remarks>
/// The nodes are up to 0.15 apart, and an end of a range can lie anywhere between two of them. Counting only the nodes inside
/// would be wrong by up to one node at each end. The curves of people's abilities are smooth enough for the nodes to settle
/// what lies between them (Shannon's sampling theorem). The area below a point is then a sum over all the nodes, where the
/// weight of a node is the area of <c>sin(πu) / (πu)</c> below the distance from the node to that point in steps. With
/// nodes 0.3 apart this would be wrong by about 2e-6 of the people.
/// </remarks>
internal sealed class AbilityRanges
{
    private static readonly double[] s_bounds = [double.NegativeInfinity, -1.5, -0.5, 0.5, 1.5, double.PositiveInfinity];
    private static readonly GaussLegendreRule s_rule = GaussLegendreRule.Create(16);

    private readonly double[][] _weights = new double[Count][];

    internal AbilityRanges(FittedAnswers answers)
    {
        var abilities = answers.Likelihood.Abilities;
        var below = new double[abilities.Length];
        for (var range = 0; range < Count; range++)
        {
            var next = new double[abilities.Length];
            if (range == Count - 1)
            {
                Array.Fill(next, 1);
            }
            else
            {
                FillWeightsBelow((answers.ToGrid(s_bounds[range + 1]) - abilities[0]) / answers.Likelihood.Spacing, next);
            }

            _weights[range] = [.. next.Zip(below, (upper, lower) => upper - lower)];
            below = next;
        }
    }

    internal static int Count => s_bounds.Length - 1;

    internal static (double Lower, double Upper) GetBounds(int range) => (s_bounds[range], s_bounds[range + 1]);

    /// <summary>Writes a range in the invariant culture.</summary>
    internal static string Describe(double lower, double upper) =>
        double.IsInfinity(lower) ? string.Create(CultureInfo.InvariantCulture, $"below {upper:0.#}")
        : double.IsInfinity(upper) ? string.Create(CultureInfo.InvariantCulture, $"above {lower:0.#}")
        : string.Create(CultureInfo.InvariantCulture, $"{lower:0.#} to {upper:0.#}");

    /// <summary>Gets a weight for each node.</summary>
    internal ReadOnlySpan<double> GetWeights(int range) => _weights[range];

    /// <summary>Works out the weight of each node for the area below a point.</summary>
    /// <param name="point">The point, in steps from the first node.</param>
    /// <param name="weights">Receives the weights.</param>
    private static void FillWeightsBelow(double point, double[] weights)
    {
        // Start at the node next to the point, or at the last one on that side, and go one step at a time in both directions.
        var start = (int)Math.Clamp(Math.Round(point), 0, weights.Length - 1);
        weights[start] = 0.5 + GetArea(0, point - start);
        for (var node = start + 1; node < weights.Length; node++)
        {
            weights[node] = weights[node - 1] - GetArea(point - node, point - node + 1);
        }

        for (var node = start - 1; node >= 0; node--)
        {
            weights[node] = weights[node + 1] + GetArea(point - node - 1, point - node);
        }
    }

    /// <summary>Gets the area of sin(πu) / (πu) between two points at most one apart.</summary>
    private static double GetArea(double from, double to)
    {
        var (center, half) = ((from + to) / 2, (to - from) / 2);
        var sum = 0.0;
        for (var i = 0; i < s_rule.Nodes.Length; i++)
        {
            var angle = Math.PI * (center + half * s_rule.Nodes[i]);
            sum += s_rule.Weights[i] * (Math.Abs(angle) < 1e-8 ? 1 : Math.Sin(angle) / angle);
        }

        return half * sum;
    }
}
