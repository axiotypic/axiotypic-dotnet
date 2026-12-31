// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

// A calculation from the caller, whose operand joins the inputs. The model cannot see which value depends on which input,
// so the rows cannot be divided among blocks.
internal sealed class CustomFunctionNode
{
    private readonly int[] _starts;
    private readonly int _spaceLength;
    private readonly ValueFunction _values;
    private readonly DerivativeFunction _derivatives;

    internal CustomFunctionNode(string name, Expr[] inputs, int spaceLength, ValueFunction values,
        DerivativeFunction derivatives)
    {
        Name = name;
        Inputs = inputs;
        _spaceLength = spaceLength;
        _values = values;
        _derivatives = derivatives;
        _starts = new int[inputs.Length + 1];
        for (var i = 0; i < inputs.Length; i++)
        {
            _starts[i + 1] = checked(_starts[i] + inputs[i].Length);
        }

        WorkspaceLength = Math.Max(spaceLength, _starts[^1]);
    }

    internal string Name { get; }
    internal Expr[] Inputs { get; }

    /// <summary>Returns the same calculation for a copy of the graph, where each input has a copy of the same length.</summary>
    internal CustomFunctionNode WithInputs(Converter<Expr, Expr> copy) =>
        new(Name, Array.ConvertAll(Inputs, copy), _spaceLength, _values, _derivatives);

    /// <summary>Gets where each input starts among the joined values, and then their number.</summary>
    internal ReadOnlySpan<int> Starts => _starts;

    /// <summary>
    /// Gets the scratch space among the values, where the caller's functions work, and among the derivatives, which
    /// collects those of the inputs.
    /// </summary>
    internal int WorkspaceLength { get; }

    internal void Forward(ReadOnlySpan<double> inputs, Span<double> work, Span<double> result)
    {
        // A solver can run forever on a value that is not finite. The result rejects the position without a call.
        if (!Numerics.VectorKernels.AllFinite(inputs))
        {
            result.Fill(double.NaN);
            return;
        }

        // The space can hold values from another position or another chain. They must not reach the result.
        var space = work[.._spaceLength];
        space.Clear();
        result.Clear();
        _values(new FunctionInputs(inputs, _starts), result, space);
    }

    // The scratch must hold zeros. Collect the derivatives there, so that a function that sets a derivative instead of
    // adding to it cannot erase what other expressions added to the target.
    internal void Reverse(ReadOnlySpan<double> inputs, Span<double> work, ReadOnlySpan<double> result,
        ReadOnlySpan<double> upstream, Span<double> scratch, Span<double> target)
    {
        var own = scratch[..inputs.Length];
        _derivatives(new FunctionInputs(inputs, _starts), result, upstream, new InputDerivatives(own, _starts),
            work[.._spaceLength]);
        VectorKernels.Accumulate(target, own);
    }

    /// <summary>Returns whether every derivative that the reverse pass left in the scratch is finite.</summary>
    /// <param name="scratch">The scratch of the reverse pass.</param>
    /// <param name="active">Whether each input depends on a parameter. The model never uses the other derivatives.</param>
    internal bool HasFiniteDerivatives(ReadOnlySpan<double> scratch, ReadOnlySpan<bool> active)
    {
        for (var i = 0; i < active.Length; i++)
        {
            if (active[i] && !Numerics.VectorKernels.AllFinite(scratch[_starts[i].._starts[i + 1]]))
            {
                return false;
            }
        }

        return true;
    }
}
