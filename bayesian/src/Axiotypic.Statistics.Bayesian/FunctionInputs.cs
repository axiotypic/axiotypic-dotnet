// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>The current values of the inputs of a function that a model calls.</summary>
/// <remarks>For example, <c>inputs[0][0]</c> is the first value of the first input. The values last only for the call.</remarks>
public readonly ref struct FunctionInputs
{
    private readonly ReadOnlySpan<double> _values;
    private readonly ReadOnlySpan<int> _starts;

    // The starts have one more entry than there are inputs. The last is the length of all the values.
    internal FunctionInputs(ReadOnlySpan<double> values, ReadOnlySpan<int> starts)
    {
        _values = values;
        _starts = starts;
    }

    /// <summary>Gets the number of inputs.</summary>
    public int Count => Math.Max(0, _starts.Length - 1);

    /// <summary>Gets the values of one input. A single value is a span of length one.</summary>
    /// <param name="index">The position of the input in the list. The first is at 0.</param>
    /// <exception cref="ArgumentOutOfRangeException">There is no input at this position.</exception>
    public ReadOnlySpan<double> this[int index]
    {
        get
        {
            ArgumentOutOfRangeException.ThrowIfNegative(index);
            ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, Count);
            return _values[_starts[index].._starts[index + 1]];
        }
    }
}
