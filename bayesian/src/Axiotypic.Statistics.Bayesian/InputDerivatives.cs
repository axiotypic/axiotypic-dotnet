// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Receives the derivative of the log density with respect to each input of a function that a model calls.</summary>
/// <remarks>
/// For example, <c>derivatives[1][3] += x</c> adds x to the derivative for the fourth value of the second input. A
/// derivative for an input that depends on no parameter has no effect, so you can leave it out.
/// </remarks>
public readonly ref struct InputDerivatives
{
    private readonly Span<double> _values;
    private readonly ReadOnlySpan<int> _starts;

    internal InputDerivatives(Span<double> values, ReadOnlySpan<int> starts)
    {
        _values = values;
        _starts = starts;
    }

    /// <summary>Gets the number of inputs.</summary>
    public int Count => Math.Max(0, _starts.Length - 1);

    /// <summary>Gets the derivatives for one input, with one element for each of its values.</summary>
    /// <param name="index">The position of the input in the list. The first is at 0.</param>
    /// <exception cref="ArgumentOutOfRangeException">There is no input at this position.</exception>
    public Span<double> this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
            return _values[_starts[index].._starts[index + 1]];
        }
    }
}
