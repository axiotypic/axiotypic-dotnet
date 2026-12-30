// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.Integration;

/// <summary>Immutable Gauss–Hermite nodes and weights for averages over a standard normal distribution.</summary>
/// <remarks>
/// The sum of <c>Weights[i] * f(Nodes[i])</c> approximates the mean of f(Z), where Z is standard normal. The weights add
/// up to 1. An order n rule is exact for polynomials through degree 2n − 1 in real arithmetic. For the integral of
/// exp(−x²) f(x) over the real line, divide the nodes by √2 and multiply the weights by √π. The nodes come from Newton's
/// method on the three-term recurrence, as in
/// <see href="https://doi.org/10.1093/imanum/drv002">Townsend, Trogdon and Olver (2015), section 2</see>.
/// </remarks>
public sealed class GaussHermiteRule
{
    private static readonly GaussHermiteRule?[] s_rules = new GaussHermiteRule[256];
    private readonly double[] _nodes;
    private readonly double[] _weights;

    private GaussHermiteRule(int order)
    {
        _nodes = new double[order];
        _weights = new double[order];
        var root = 0.0;
        for (var j = order / 2; j < order; j++)
        {
            // Reflect the roots and weights to preserve exact symmetry. An odd order has a root at zero.
            if (j > order / 2 || order % 2 == 0)
            {
                root = NextRoot(order, root, first: j == order / 2);
            }

            var (_, previous) = Evaluate(order, root);
            _nodes[j] = root;
            _nodes[order - 1 - j] = -root;
            _weights[j] = _weights[order - 1 - j] = 1 / (order * previous * previous);
        }
    }

    /// <summary>Gets the nodes in increasing order.</summary>
    public ReadOnlySpan<double> Nodes => _nodes;

    /// <summary>Gets the positive weights corresponding to <see cref="Nodes"/>.</summary>
    public ReadOnlySpan<double> Weights => _weights;

    /// <summary>Gets a cached rule with the specified number of nodes, from 1 through 256.</summary>
    /// <exception cref="ArgumentOutOfRangeException"><paramref name="order"/> is less than 1 or more than 256.</exception>
    public static GaussHermiteRule Create(int order)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(order, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(order, s_rules.Length);
        ref var slot = ref s_rules[order - 1];
        if (Volatile.Read(ref slot) is { } existing)
        {
            return existing;
        }

        var rule = new GaussHermiteRule(order);
        return Interlocked.CompareExchange(ref slot, rule, null) ?? rule;
    }

    // Finds the first root above a given one, or above zero for an even order.
    //
    // The nodes are the roots of y(x) = h(x) exp(-x²/4), where h is the Hermite polynomial. It satisfies
    // y'' = -k² y with k² = n + 1/2 - x²/4 (https://dlmf.nist.gov/18.8). As k falls with x, the next root is more than
    // half a wave, pi / k, above the last one. For an even order, y is flat at zero, so a quarter of a wave is enough.
    // Newton's method starts there. It converges cubically, because y'' is zero at a root.
    private static double NextRoot(int order, double root, bool first)
    {
        var x = root + (first ? 0.5 : 1) * Math.PI / Math.Sqrt(order + 0.5 - 0.25 * root * root);
        for (var i = 0; i < 32; i++)
        {
            var (value, previous) = Evaluate(order, x);
            var step = value / (Math.Sqrt(order) * previous - 0.5 * x * value);
            x -= step;
            if (Math.Abs(step) <= 1e-6)
            {
                return x;
            }
        }

        throw new ArithmeticException("Gauss–Hermite node iteration did not converge.");
    }

    // The Hermite polynomials of degree n and n - 1, scaled so that the mean square of each over the normal is 1.
    private static (double Value, double Previous) Evaluate(int order, double x)
    {
        var previous = 1.0;
        var current = x;
        for (var k = 2; k <= order; k++)
        {
            var next = Math.FusedMultiplyAdd(x, current, -Math.Sqrt(k - 1) * previous) / Math.Sqrt(k);
            previous = current;
            current = next;
        }

        return (current, previous);
    }
}
