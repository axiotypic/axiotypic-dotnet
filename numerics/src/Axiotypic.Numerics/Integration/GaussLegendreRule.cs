// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Integration;

/// <summary>Immutable Gauss–Legendre nodes and weights on [-1, 1].</summary>
/// <remarks>
/// An order n rule integrates polynomials through degree 2n − 1 exactly in real arithmetic. The nodes come from Newton's
/// method on the three-term recurrence, one of the methods that
/// <see href="https://doi.org/10.1137/120889873">Hale and Townsend (2013), section 2</see>, review.
/// </remarks>
public sealed class GaussLegendreRule
{
    private static readonly GaussLegendreRule?[] s_rules = new GaussLegendreRule[256];
    private readonly double[] _nodes;
    private readonly double[] _weights;

    private GaussLegendreRule(int order)
    {
        _nodes = new double[order];
        _weights = new double[order];
        for (var i = 0; i < (order + 1) / 2; i++)
        {
            var j = order - 1 - i;
            var root = i == j ? 0 : FindRoot(order, i);
            var (_, derivative) = Evaluate(order, root);
            var weight = 2 / ((1 - root) * (1 + root) * derivative * derivative);
            _nodes[i] = -root;
            _nodes[j] = root;
            _weights[i] = _weights[j] = weight;
        }
    }

    /// <summary>Gets the nodes in increasing order.</summary>
    public ReadOnlySpan<double> Nodes => _nodes;

    /// <summary>Gets the positive weights corresponding to <see cref="Nodes"/>.</summary>
    public ReadOnlySpan<double> Weights => _weights;

    /// <summary>Gets a cached rule with the specified number of nodes, from 1 through 256.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="order"/> is less than 1 or more than 256.</exception>
    public static GaussLegendreRule Create(int order)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(order, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(order, s_rules.Length);
        ref var slot = ref s_rules[order - 1];
        if (Volatile.Read(ref slot) is { } existing)
        {
            return existing;
        }

        var rule = new GaussLegendreRule(order);
        return Interlocked.CompareExchange(ref slot, rule, null) ?? rule;
    }

    // Start near each positive zero, then use Newton steps on the Legendre
    // recurrence. Reflect the roots and weights to preserve exact symmetry.
    private static double FindRoot(int order, int index)
    {
        var x = Math.Cos(Math.PI * (index + 0.75) / (order + 0.5));
        for (var i = 0; i < 32; i++)
        {
            var (value, derivative) = Evaluate(order, x);
            var step = value / derivative;
            x -= step;
            if (Math.Abs(step) <= DoubleConstants.MachineEpsilon)
            {
                return x;
            }
        }

        throw new ArithmeticException("Gauss–Legendre node iteration did not converge.");
    }

    private static (double Value, double Derivative) Evaluate(int order, double x)
    {
        var previous = 1.0;
        var current = x;
        for (var k = 2; k <= order; k++)
        {
            var next = Math.FusedMultiplyAdd((2 * k - 1) * x, current, -(k - 1) * previous) / k;
            previous = current;
            current = next;
        }

        var derivative = order * Math.FusedMultiplyAdd(-x, current, previous) / ((1 - x) * (1 + x));
        return (current, derivative);
    }
}
