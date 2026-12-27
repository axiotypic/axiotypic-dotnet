// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Numerics.AutomaticDifferentiation;

/// <summary>Row-major slot derivatives. Borrow these until the next backward pass or workspace reuse.</summary>
public readonly ref struct Gradients<T>
{
    internal Gradients(ReadOnlySpan<T> inputs, ReadOnlySpan<T> parameters)
    {
        Inputs = inputs;
        Parameters = parameters;
    }

    /// <summary>Derivatives of the inputs. Each slot starts at its <see cref="Slot.Offset"/>.</summary>
    public ReadOnlySpan<T> Inputs { get; }

    /// <summary>Derivatives of the parameters. Each slot starts at its <see cref="Slot.Offset"/>.</summary>
    public ReadOnlySpan<T> Parameters { get; }
}
