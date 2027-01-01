// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Numerics;
using System.Runtime.CompilerServices;
using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A continuous distribution such as <see cref="Normal"/> or <see cref="Beta"/>.</summary>
/// <remarks>
/// Given the inputs, the elements are independent. For example, several measurements can have independent
/// errors around the same unknown mean. Learning about the mean from one measurement helps predict the others.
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

    private protected RealDistribution(RealDistribution distribution)
    {
        ArgumentNullException.ThrowIfNull(distribution);
        Inputs = distribution.Inputs;
        _named = distribution._named;
    }

    // Validate the caller's inputs separately, before arithmetic combines their element names.
    private protected RealDistribution(Expr[] inputs, params (string Name, Expr Value)[] named)
    {
        _named = named;
        Inputs = inputs;
    }

    /// <summary>Copies the observations and returns one log density per value, including all constants.</summary>
    /// <remarks>
    /// This adds no evidence by itself. For independent rows, add their log densities with <see cref="Functions.Sum"/>.
    /// For a mixture of two distributions, add the log of each mixing probability to the corresponding log
    /// density. Combine the two terms with <see cref="Functions.LogAddExp"/> to get the log density of the
    /// mixture for each row. Use <see cref="Model.ObserveLogLikelihoods"/> to keep one contribution per row,
    /// or <see cref="Model.AddLogDensity"/> for a single total.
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

    /// <summary>Copies the reports and returns a log density for each exact value and a log probability for each range.</summary>
    /// <remarks>Use the same reporting limits when comparing models. This call adds no evidence on its own.</remarks>
    /// <exception cref="ArgumentException">The reports are empty, impossible or unsupported, or the inputs do not fit.</exception>
    public Expr LogLikelihoods(ReadOnlySpan<ValueRange> observed) =>
        Reports(observed, null, nameof(observed)).Terms;

    internal (Expr Terms, double[] Data, ValueRange[]? Ranges) Reports(ReadOnlySpan<ValueRange> observed,
        object? owner, string parameter)
    {
        ArgumentOutOfRangeException.ThrowIfZero(observed.Length, nameof(observed));
        Validate(owner, observed.Length, parameter);
        var data = new double[observed.Length];
        var exact = true;
        for (var i = 0; i < data.Length; i++)
        {
            var row = observed[i];
            data[i] = row.Lower;
            exact &= row.Lower == row.Upper;
        }

        if (exact)
        {
            return (ObservedTerms(Observations(data, owner, parameter)), data, null);
        }

        var ranges = observed.ToArray();
        return (RangeLikelihood.Terms(this, ranges, parameter), data, ranges);
    }

    /// <summary>Gets the expressions that the distribution depends on, in the order that <see cref="Draw"/> reads.</summary>
    internal Expr[] Inputs { get; }

    /// <summary>Gets the name that a log likelihood reports.</summary>
    internal abstract string Name { get; }

    /// <summary>Gets the possible values. The model chooses the unconstrained coordinate from them.</summary>
    internal abstract Support Support { get; }

    /// <summary>Gets the expected value, common to all elements or one for each, when supplied.</summary>
    internal abstract Expr? Mean { get; }

    /// <summary>Returns a sentence for an error that says why these inputs give no mean, or null if they give one.</summary>
    internal virtual string? WhyNoMean(ReadOnlySpan<double> inputs) => null;

    /// <summary>
    /// Returns the same distribution with location zero and scale one, and the location and the scale, or null if it has none.
    /// </summary>
    internal virtual (RealDistribution Standard, Expr Location, Expr Scale)? Standardize() => null;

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

    internal virtual void Validate(object? owner, int count, string parameter, Dimension? dimension = null) =>
        DistributionInputs.Validate(owner, count, dimension, parameter, _named);

    internal virtual bool ContainsAt(double value, int row) => Contains(value);
    internal virtual Support SupportAt(int row) => Support;
    internal virtual double DrawAt(ReadOnlySpan<double> inputs, IRandomSource rng, int row) => Draw(inputs, rng);

    internal Expr Observations(ReadOnlySpan<double> observed, object? owner, string parameter)
    {
        Validate(owner, observed.Length, parameter);
        var data = Expr.Constant(observed, nameof(observed));
        for (var i = 0; i < observed.Length; i++)
        {
            if (!ContainsAt(data.Data![i], i))
            {
                throw new ArgumentException($"The value at index {i} must be {Range} for a {Name} distribution.", nameof(observed));
            }
        }

        return data;
    }
}
