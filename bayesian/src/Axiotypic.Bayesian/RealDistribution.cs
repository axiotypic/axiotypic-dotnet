// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>A distribution of independent real values, such as <see cref="Normal"/> or <see cref="Beta"/>.</summary>
/// <remarks>
/// A model uses the same distribution as a prior, for data and for predictions. Pass it to
/// <see cref="Model.Parameter(string, RealDistribution, Dimension?)"/>,
/// <see cref="Model.Observe(string, RealDistribution, ReadOnlySpan{double})"/> or
/// <see cref="Model.Outcome(string, RealDistribution, int)"/>. Each input of a distribution is one value for all
/// elements, or one value for each element. An input can depend on parameters that are already declared.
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
        : this(Array.ConvertAll(inputs, input => input.Value), inputs)
    {
    }

    // Validate the caller's inputs separately, before arithmetic combines their element names.
    private protected RealDistribution(Expr[] inputs, params (string Name, Expr Value)[] named)
    {
        _named = named;
        Inputs = inputs;
    }

    /// <summary>Gets the expressions that the distribution depends on, in the order that <see cref="Draw"/> reads.</summary>
    internal Expr[] Inputs { get; }

    /// <summary>Gets the name that a log likelihood reports.</summary>
    internal abstract string Name { get; }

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

    /// <summary>Gets which observed values <see cref="Contains"/> accepts, to complete "The value must be".</summary>
    internal abstract string Range { get; }

    /// <summary>Returns whether a finite observed value has a finite log density, whatever the inputs are.</summary>
    internal abstract bool Contains(double value);

    /// <summary>Returns the log density of each observed value, with every constant.</summary>
    /// <param name="observed">A constant with values that <see cref="Contains"/> accepts.</param>
    internal abstract Expr ObservedTerms(Expr observed);

    /// <summary>Returns whether a value can be drawn with these finite inputs.</summary>
    internal abstract bool Accepts(ReadOnlySpan<double> inputs);

    /// <summary>Draws one unconstrained coordinate, which can stay finite where the value itself rounds to a limit.</summary>
    internal abstract double Draw(ReadOnlySpan<double> inputs, IRandomSource rng);

    internal void Validate(object owner, int count, string parameter, Dimension? dimension = null) =>
        DistributionInputs.Validate(owner, count, dimension, parameter, _named);

    internal void CheckObserved(double[] values, string parameter)
    {
        var index = Array.FindIndex(values, value => !Contains(value));
        if (index >= 0)
        {
            throw new ArgumentException($"The value at index {index} must be {Range} for a {Name} distribution.", parameter);
        }
    }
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
