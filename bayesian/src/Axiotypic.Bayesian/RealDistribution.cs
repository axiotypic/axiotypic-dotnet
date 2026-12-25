// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>A distribution of independent real values, such as <see cref="Normal"/> or <see cref="Beta"/>.</summary>
/// <remarks>
/// Pass one to <see cref="Model.Parameter(string, RealDistribution, Dimension?)"/> to declare a prior. Each input of a
/// distribution is one value for all elements, or one value for each element. An input can depend on parameters that are
/// already declared.
/// <para>
/// Elements pair by position. If two inputs have the same element names in different orders, or an input and the new
/// parameter do, the declaration throws <see cref="ArgumentException"/>. Group keys count as names. To change the order
/// of an input, use <see cref="Functions.Gather"/>.
/// </para>
/// </remarks>
public abstract class RealDistribution
{
    private readonly (string Name, Expr Value)[] _named;

    // Only this library derives from the type for now, so the members below can still change.
    private protected RealDistribution(params (string Name, Expr Value)[] inputs)
    {
        _named = inputs;
        Inputs = Array.ConvertAll(inputs, input => input.Value);
    }

    /// <summary>Gets the expressions that the distribution depends on, in the order that <see cref="Draw"/> reads.</summary>
    internal Expr[] Inputs { get; }

    /// <summary>Gets the possible values. The model chooses the unconstrained coordinate from them.</summary>
    internal abstract Support Support { get; }

    /// <summary>Gets the expected value, common to all elements or one for each.</summary>
    internal abstract Expr Mean { get; }

    /// <summary>Gets what an error calls an input that <see cref="Accepts"/> refuses.</summary>
    internal abstract string InputName { get; }

    /// <summary>Returns the log density of all coordinates together, including the change of variables.</summary>
    /// <param name="coordinates">The unconstrained coordinates.</param>
    /// <param name="values">The values that the coordinates stand for.</param>
    internal abstract Expr LogDensity(Expr coordinates, Expr values);

    /// <summary>Returns whether a value can be drawn with these finite inputs.</summary>
    internal abstract bool Accepts(ReadOnlySpan<double> inputs);

    /// <summary>Draws one unconstrained coordinate, which can stay finite where the value itself rounds to a limit.</summary>
    internal abstract double Draw(ReadOnlySpan<double> inputs, IRandomSource rng);

    internal void Validate(object owner, int count, string parameter, Dimension? dimension = null) =>
        DistributionInputs.Validate(owner, count, dimension, parameter, _named);
}

/// <summary>The values that a continuous distribution can give.</summary>
internal enum Support
{
    /// <summary>Any real number.</summary>
    Real,
    /// <summary>A positive number.</summary>
    Positive,
    /// <summary>A number between 0 and 1.</summary>
    Unit,
}
