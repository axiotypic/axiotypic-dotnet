// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>Draws one value of a <see cref="CustomDistribution"/>.</summary>
/// <param name="inputs">The current value of each input for this element, in the order of the constructor.</param>
/// <param name="rng">The random numbers to use. It works only until the function returns.</param>
/// <returns>A value that the support allows. It is the value itself, not its logarithm or log odds.</returns>
public delegate double DrawFunction(ReadOnlySpan<double> inputs, IRandomSource rng);

/// <summary>Independent real values with a density that you write.</summary>
/// <remarks>
/// It works wherever a built-in distribution does: as a prior, as the spread of group effects if its values are
/// positive, for data, in simulated outcomes, in updates and in leave-one-out scores.
/// <para>
/// <b>The density.</b> The function gets the values as an expression and returns the natural logarithm of the density of
/// each one. Write the density of the value itself. The model adds the change of variables for a parameter. Include every
/// constant. A density without them gives the same fit, but wrong scores in a model comparison. A model calls the
/// function several times when you declare something, and never during a fit.
/// </para>
/// <para>
/// <b>The draws.</b> Without a draw function you can still fit a model. Prior draws, simulated outcomes and an update that
/// adds such a parameter throw <see cref="InvalidOperationException"/>. Two threads that use one model at the same time can
/// call the function at the same time, so it must not change anything outside itself. An exception from either function
/// reaches your code unchanged.
/// </para>
/// Use <see cref="CheckDensity"/> and <see cref="CheckDraws"/> in a test of your own.
/// </remarks>
public sealed partial class CustomDistribution : RealDistribution
{
    private readonly Func<Expr, Expr> _logDensity;
    private readonly DrawFunction? _draw;
    private readonly Expr? _mean;

    /// <summary>Specifies a distribution by its density.</summary>
    /// <param name="name">A name for errors and for <see cref="PointwiseLogLikelihood.Distribution"/>.</param>
    /// <param name="support">The values that the distribution can give.</param>
    /// <param name="inputs">
    /// Every expression that the density depends on, such as a location and a scale. Each has one value for all elements,
    /// or one for each element. Leave this empty if the density has only fixed numbers. The constructor copies the array.
    /// </param>
    /// <param name="logDensity">Returns the log density of each value, as a vector of the same length.</param>
    /// <param name="draw">Draws one value, or null if you have no way to draw.</param>
    /// <param name="mean">
    /// The mean, common to all elements or one for each. Without it, <c>Predict</c> throws
    /// <see cref="InvalidOperationException"/> for a model that uses this distribution for data or an outcome.
    /// </param>
    /// <exception cref="ArgumentException">
    /// The name is blank, an input is missing, or the mean depends on a parameter that is not
    /// among the inputs.
    /// </exception>
    public CustomDistribution(string name, Support support, Expr[] inputs, Func<Expr, Expr> logDensity,
        DrawFunction? draw = null, Expr? mean = null) : base(Copy(inputs))
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(support);
        ArgumentNullException.ThrowIfNull(logDensity);
        if (mean is not null && !DensityGraph.UsesOnly(mean, null, Inputs))
        {
            throw new ArgumentException("The mean depends on a parameter that is not among the inputs.", nameof(mean));
        }

        Name = name;
        Support = support;
        _logDensity = logDensity;
        _draw = draw;
        _mean = mean;
    }

    internal override string Name { get; }
    internal override Support Support { get; }
    internal override string Range => Support.Range;

    // Demand stops every use of this placeholder.
    internal override Expr Mean => _mean ?? 0;
    internal override string InputName => "input";

    internal override bool Contains(double value) => Support.Contains(value);

    // The caller's functions decide what a wrong input gives. It is normally NaN, which stops a fit and a draw.
    internal override bool Accepts(ReadOnlySpan<double> inputs) => true;

    internal override Expr ObservedTerms(Expr observed) => Terms(observed);

    internal override Expr LogDensity(Expr coordinates, Expr values)
    {
        var density = Functions.Sum(Terms(values));
        return Support.LogJacobian(coordinates) is { } change ? density + Functions.Sum(change) : density;
    }

    internal override void Demand(bool draws, string name)
    {
        if (draws && _draw is null)
        {
            throw new InvalidOperationException(
                $"The distribution '{Name}' of '{name}' has no way to draw. Give it a draw function.");
        }

        if (!draws && _mean is null)
        {
            throw new InvalidOperationException(
                $"The distribution '{Name}' of '{name}' has no mean. Give it one to predict, or use Simulate.");
        }
    }

    internal override double Draw(ReadOnlySpan<double> inputs, IRandomSource rng)
    {
        using var numbers = new BorrowedNumbers(rng);
        var value = _draw!(inputs, numbers);
        return double.IsFinite(value) && Contains(value) ? Support.Coordinate(value) : double.NaN;
    }

    // Calls the function on elements like those of the declaration, before the model changes.
    internal override void Validate(object owner, int count, string parameter, Dimension? dimension = null)
    {
        base.Validate(owner, count, parameter, dimension);
        if (_mean is not null)
        {
            DistributionInputs.Validate(owner, count, dimension, parameter, _mean);
        }

        var coordinates = new Expr(Operation.Parameter, count, owner: owner, dimension: dimension);
        Terms(Support.Values(coordinates), parameter);
    }

    // Two calls must agree. A function that depends on anything else that changes could otherwise give a density that
    // does not belong to the draws, or to the other elements.
    private Expr Terms(Expr values, string? parameter = null)
    {
        var terms = _logDensity(values);
        if (terms is null)
        {
            throw Invalid("returned null");
        }

        if (!DensityGraph.Same(terms, _logDensity(values)))
        {
            throw Invalid("returned different expressions for the same values. It must depend only on its argument, on the " +
                "inputs and on fixed numbers");
        }

        if (!DensityGraph.UsesOnly(terms, values, Inputs))
        {
            throw Invalid("uses a parameter that is not among the inputs. Add it to them");
        }

        if (terms.Length != values.Length)
        {
            throw Invalid($"returned {terms.Length} values for {values.Length} elements. Return one log density for each " +
                "element, and do not add them up");
        }

        if (values.Length > 1 && DensityGraph.MixesElements(terms, values))
        {
            throw Invalid("combines the values of different elements. The density of an element can depend only on its own " +
                "value, or each log likelihood would be wrong");
        }

        return terms;

        ArgumentException Invalid(string problem) => new($"The density function of '{Name}' {problem}.", parameter);
    }

    private static Expr[] Copy(Expr[] inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        return Array.Exists(inputs, input => input is null)
            ? throw new ArgumentException("An input is missing.", nameof(inputs))
            : [.. inputs];
    }

    /// <summary>Lends the random numbers of a chain to one call, so that a function cannot keep them for a later one.</summary>
    private sealed class BorrowedNumbers(IRandomSource source) : IRandomSource, IDisposable
    {
        private IRandomSource? _source = source;

        private IRandomSource Source => _source
            ?? throw new InvalidOperationException("Use the random numbers only during the call to the draw function.");

        public ulong NextUInt64() => Source.NextUInt64();

        public uint NextUInt32() => Source.NextUInt32();

        public void Dispose() => _source = null;
    }
}
