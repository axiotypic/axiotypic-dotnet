// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Bayesian;

/// <summary>A distribution of independent real values, such as <see cref="Normal"/> or <see cref="Beta"/>.</summary>
/// <remarks>
/// To supply your own density, use <see cref="CustomDistribution"/>.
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

    // CustomDistribution exposes expressions on the declared scale. Coordinate operations stay internal.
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

    /// <summary>Copies the observations and returns one log density per value, including all constants.</summary>
    /// <remarks>
    /// This adds no evidence. Combine the terms with <see cref="Functions.LogAddExp"/> or
    /// <see cref="Functions.LogSumExp"/> and pass the resulting scalar to <see cref="Model.AddLogDensity"/>.
    /// </remarks>
    /// <exception cref="ArgumentException">
    /// The observations are empty, nonfinite or outside the distribution's support, or the inputs do not fit the
    /// observations or each other.
    /// </exception>
    public Expr LogDensities(ReadOnlySpan<double> observed) =>
        ObservedTerms(Observations(observed, null, nameof(observed)));

    /// <summary>Converts observations to doubles and returns one log density per value without adding evidence.</summary>
    /// <remarks>The conversion can round, for example a large <see cref="long"/> or a <see cref="decimal"/>.</remarks>
    /// <exception cref="ArgumentException">
    /// A value is missing or out of range for a double, or <see cref="LogDensities(ReadOnlySpan{double})"/> rejects it.
    /// </exception>
    [OverloadResolutionPriority(-1)]
    public Expr LogDensities<T>(ReadOnlySpan<T> observed) where T : struct, INumberBase<T> =>
        LogDensities(NumericValues.ToDoubles(observed, nameof(observed)));

    /// <summary>Gets the expressions that the distribution depends on, in the order that <see cref="Draw"/> reads.</summary>
    internal Expr[] Inputs { get; }

    /// <summary>Gets the name that a log likelihood reports.</summary>
    internal abstract string Name { get; }

    /// <summary>Gets the possible values. The model chooses the unconstrained coordinate from them.</summary>
    internal abstract Support Support { get; }

    /// <summary>Gets the expected value, common to all elements or one for each, when supplied.</summary>
    internal abstract Expr? Mean { get; }

    internal virtual bool CanDraw => true;

    /// <summary>Gets what an error calls an input that <see cref="Accepts"/> refuses.</summary>
    internal abstract string InputName { get; }

    /// <summary>Returns the joint log density on the sampler's scale and on the declared scale.</summary>
    /// <param name="coordinates">The unconstrained coordinates.</param>
    /// <param name="values">The values that the coordinates stand for.</param>
    internal abstract (Expr Target, Expr Density) PriorTerms(Expr coordinates, Expr values);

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

    internal Expr Observations(ReadOnlySpan<double> observed, object? owner, string parameter)
    {
        DistributionInputs.Validate(owner, observed.Length, null, parameter, _named);
        var data = Expr.Constant(observed, nameof(observed));
        var index = Array.FindIndex(data.Data!, value => !Contains(value));
        if (index >= 0)
        {
            throw new ArgumentException($"The value at index {index} must be {Range} for a {Name} distribution.", nameof(observed));
        }

        return data;
    }
}

/// <summary>The values that a continuous distribution can give.</summary>
internal readonly record struct Support(ParameterTransform Transform, Interval? Bounds = null)
{
    internal static Support Real => new(ParameterTransform.Identity);
    internal static Support Positive => new(ParameterTransform.Log);
    internal static Support Unit => new(ParameterTransform.Logit);

    // The endpoints of a bounded prior have zero probability, even if rounding can produce one.
    internal bool IsPositive => Transform is ParameterTransform.Log or ParameterTransform.Logit || Bounds is { Lower: >= 0 };

    internal Expr Values(Expr coordinates) => Transform switch
    {
        ParameterTransform.Identity => coordinates,
        ParameterTransform.Log => Functions.Exp(coordinates),
        ParameterTransform.Logit => Functions.Logistic(coordinates),
        ParameterTransform.ScaledLogit => new Expr(Operation.ScaledLogistic, coordinates.Length, coordinates,
            data: [Bounds!.Value.Lower, Bounds.Value.Upper], dimension: coordinates.GroupDimension),
        _ => throw new InvalidOperationException("Unknown support."),
    };
}
