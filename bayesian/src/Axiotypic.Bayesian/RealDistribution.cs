// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>A distribution of independent real values, such as <see cref="Normal"/> or <see cref="Beta"/>.</summary>
/// <remarks>
/// To write one of your own, use <see cref="CustomDistribution"/>.
/// A model uses the same distribution as a prior, for data and for predictions. Pass it to
/// <see cref="Model.Parameter(string, RealDistribution, Dimension?)"/>,
/// <see cref="Model.Observe(string, RealDistribution, ReadOnlySpan{double})"/> or
/// <see cref="Model.Outcome(string, RealDistribution, int)"/>. Each input of a distribution is one value for all
/// elements, or one value for each element. An input can depend on parameters that are already declared.
/// </remarks>
public abstract class RealDistribution
{
    // Only this library derives from the type, so the members below can change. A caller uses CustomDistribution.
    private protected RealDistribution(params Expr[] inputs) => Inputs = inputs;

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
    /// <param name="observed">
    /// A constant with values that <see cref="Contains"/> accepts, or an expression whose values are not known yet.
    /// </param>
    internal abstract Expr ObservedTerms(Expr observed);

    /// <summary>Returns whether a value can be drawn with these finite inputs.</summary>
    internal abstract bool Accepts(ReadOnlySpan<double> inputs);

    /// <summary>Draws one unconstrained coordinate, which can stay finite where the value itself rounds to a limit.</summary>
    internal abstract double Draw(ReadOnlySpan<double> inputs, IRandomSource rng);

    private Expr FixedDensity(Expr data, string parameter)
    {
        CheckObserved(data.Data!, parameter);
        var rows = DistributionInputs.Rows(data.Length, parameter, Inputs);
        if (rows != data.Length)
        {
            var copies = new double[rows];
            Array.Fill(copies, data.Data![0]);
            data = Expr.Constant(copies);
        }

        return ObservedTerms(data);
    }

    /// <summary>Throws if the distribution cannot give draws or, without draws, a mean.</summary>
    /// <param name="draws">Whether random values are needed, and not the mean.</param>
    /// <param name="name">The name of the parameter or response, for the error.</param>
    internal virtual void Demand(bool draws, string name)
    {
    }

    /// <summary>Copies observed values and returns the log density of each one as an expression, with every constant.</summary>
    /// <remarks>
    /// Use this to build a density of your own, for example of values that can come from one of two distributions. These
    /// are the terms that <see cref="Model.Observe(string, RealDistribution, ReadOnlySpan{double})"/> adds up. This method
    /// adds nothing to a model. Pass a scalar result to <see cref="Model.AddLogDensity"/>.
    /// <para>
    /// An input of the distribution has one value for all observed values or one for each. A single observed value can
    /// also have an input with many values. The result then has the log density of that observed value for each of them.
    /// </para>
    /// </remarks>
    /// <param name="observed">
    /// One or more finite values that the distribution can give, with the same limits as in <c>Observe</c>.
    /// </param>
    /// <returns>One log density for each observed value, or for each value of the inputs if there is one observed value.</returns>
    /// <exception cref="ArgumentException">
    /// A value is not finite, the distribution cannot give it, or the number of values does not match the inputs.
    /// </exception>
    public Expr LogDensity(ReadOnlySpan<double> observed) =>
        FixedDensity(Expr.Constant(observed, nameof(observed)), nameof(observed));

    /// <summary>Converts observed values of any number type to doubles and returns the log density of each one.</summary>
    /// <remarks>The conversion can round, for example a large <see cref="long"/> or a <see cref="decimal"/>.</remarks>
    /// <inheritdoc cref="LogDensity(ReadOnlySpan{double})" path="/returns"/>
    /// <exception cref="ArgumentException">
    /// A value is missing, not finite or out of range for a double, the distribution cannot give it, or the number of
    /// values does not match the inputs.
    /// </exception>
    [OverloadResolutionPriority(-1)]
    public Expr LogDensity<T>(ReadOnlySpan<T> observed) where T : struct, INumberBase<T> =>
        LogDensity(NumericValues.ToDoubles(observed, nameof(observed)));

    /// <summary>Returns the log density of values that can depend on parameters, with every constant.</summary>
    /// <remarks>
    /// Use this inside the density function of a <see cref="CustomDistribution"/>, for example to mix two distributions.
    /// This is the density of the values themselves. If the values are a calculation from your parameters, add the change of
    /// variables yourself.
    /// <para>
    /// A fixed value that the distribution cannot give is an error here. Other values are not known yet. If one leaves the
    /// range or reaches its limit, such as a value of 0 or less for <see cref="HalfNormal"/>, the result is not a number. A
    /// fit then rejects the position. An update throws <see cref="ArithmeticException"/>.
    /// </para>
    /// </remarks>
    /// <param name="values">One value for each value of the inputs, or a single value for all of them.</param>
    /// <returns>One log density for each value, or for each value of the inputs if there is a single value.</returns>
    /// <exception cref="ArgumentException">
    /// The number of values does not match the inputs, or a fixed value is one that the distribution cannot give.
    /// </exception>
    public Expr LogDensity(Expr values)
    {
        ArgumentNullException.ThrowIfNull(values);
        if (values.Operation == Operation.Constant)
        {
            return FixedDensity(values, nameof(values));
        }

        var rows = DistributionInputs.Rows(values.Length, nameof(values), Inputs);
        if (rows != values.Length)
        {
            values = Functions.Gather(values, new int[rows]);
        }

        var terms = ObservedTerms(values);
        return Support.Guard(values) is { } guard ? terms + guard : terms;
    }

    internal virtual void Validate(object owner, int count, string parameter, Dimension? dimension = null) =>
        DistributionInputs.Validate(owner, count, dimension, parameter, Inputs);

    internal void CheckObserved(double[] values, string parameter)
    {
        var index = Array.FindIndex(values, value => !Contains(value));
        if (index >= 0)
        {
            throw new ArgumentException($"The value at index {index} must be {Range} for a {Name} distribution.", parameter);
        }
    }
}
