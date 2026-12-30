// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Independent continuous values with a differentiable log density supplied by the caller.</summary>
/// <example>
/// Define a likelihood for positive waiting times. At rate b the density for a time t is b exp(−b t),
/// so its natural logarithm is ln(b) − b t. The formula uses the rate supplied through the input list.
/// This example supplies only what fitting requires. <see cref="Exponential"/> also supports simulation.
/// <code language="csharp">
/// using Axiotypic.Statistics.Bayesian;
/// var model = new Model();
/// var rate = model.Parameter("rate", new Gamma(2, 1));
/// var wait = new CustomDistribution("waitingTime", DistributionSupport.Positive, [rate],
///     (t, inputs) =&gt; Functions.Log(inputs[0]) - inputs[0] * t);
/// model.Observe("times", wait, [0.1, 0.4, 0.2]);
/// </code>
/// <code language="fsharp">
/// open System
/// open Axiotypic.Statistics.Bayesian
///
/// let model = Model()
/// let rate = model.Parameter("rate", Gamma(2., 1.))
/// let wait =
///     CustomDistribution(
///         "waitingTime", DistributionSupport.Positive, [| rate |],
///         fun t inputs -&gt; Functions.Log(inputs[0]) - inputs[0] * t)
/// model.Observe("times", wait, ReadOnlySpan [| 0.1; 0.4; 0.2 |])
/// </code>
/// </example>
/// <remarks>
/// Use this distribution wherever a <see cref="RealDistribution"/> is accepted. The model applies the formula
/// separately to each element. Each observed element is one unit for <see cref="Model.LogLikelihood(Posterior, string, CancellationToken)"/>.
/// <para>
/// Fitting and scoring need only the density. A prior needs a draw function for prior sampling and for new
/// parameters in an update. An observed or future outcome needs a draw function for simulation and a mean for
/// expected responses. A missing function or mean raises <see cref="InvalidOperationException"/> on that request.
/// </para>
/// </remarks>
public sealed class CustomDistribution : RealDistribution
{
    private readonly DistributionSupport _support;
    private readonly List<Expr> _formula;
    private readonly DrawFunction? _draw;

    /// <summary>Defines a distribution on its original scale, without a change of variables.</summary>
    /// <param name="name">
    /// The distribution name for scores and errors. If an observed response has this distribution, a saved fit also holds
    /// the name. Do not change it later, because a reloaded fit then does not match the model.
    /// </param>
    /// <param name="support">The possible values. The model supplies the transformation and its log Jacobian.</param>
    /// <param name="inputs">
    /// Expressions such as a location and scale, each shared or one per element. The constructor copies the array.
    /// </param>
    /// <param name="logDensity">
    /// Called once during construction with a symbolic scalar value and one symbolic scalar per input.
    /// Return the log density of that value including all constants. Use only the arguments, scalar constants and
    /// elementwise operations. The caller is responsible for normalization and valid input domains.
    /// </param>
    /// <param name="draw">
    /// Optional generator retained for repeated calls. Use only its inputs and random stream. Concurrent predictions
    /// may call it concurrently. Exceptions from either function propagate to the caller.
    /// </param>
    /// <param name="mean">Optional expected value as a scalar or one expression with a value for each element.</param>
    /// <exception cref="ArgumentException">
    /// The name is blank, a required argument is missing or the formula is not a scalar expression of its arguments.
    /// </exception>
    public CustomDistribution(string name, DistributionSupport support, Expr[] inputs,
        Func<Expr, IReadOnlyList<Expr>, Expr> logDensity, DrawFunction? draw = null, Expr? mean = null)
        : base(Copy(inputs), Named(inputs, mean))
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(support);
        ArgumentNullException.ThrowIfNull(logDensity);
        Name = name;
        _support = support;
        _draw = draw;
        Mean = mean;

        // Isolate the formula from any model. In particular a captured parameter would be missing at draw time.
        var owner = new object();
        var arguments = new Expr[Inputs.Length];
        for (var i = 0; i < arguments.Length; i++)
        {
            arguments[i] = new Expr(Operation.Parameter, 1, owner: owner, offset: i + 1);
        }

        var value = new Expr(Operation.Parameter, 1, owner: owner);
        var term = logDensity(value, Array.AsReadOnly(arguments))
            ?? throw new ArgumentException($"The log density of '{name}' returned null.", nameof(logDensity));
        _formula = CompiledModel.Order([term.Unnamed]);
        foreach (var node in _formula)
        {
            if (node.Length != 1 || (node.Owner is not null && node.Owner != owner) ||
                node.Operation is not (Operation.Parameter or Operation.Constant or Operation.Add or Operation.Subtract
                    or Operation.Multiply or Operation.Divide or Operation.Negate or Operation.Exp or Operation.Log
                    or Operation.Logistic or Operation.LogLogistic or Operation.LogGamma or Operation.LogAddExp
                    or Operation.Max or Operation.Min or Operation.Sqrt or Operation.Expm1 or Operation.Log1mExp
                    or Operation.Phi or Operation.LogPhi or Operation.InverseCloglog or Operation.LogInverseCloglog
                    or Operation.LogCloglogSurvival))
            {
                throw new ArgumentException($"Use only scalar constants and elementwise operations on the value and " +
                    $"inputs in the log density of '{name}'.", nameof(logDensity));
            }
        }
    }

    internal override string Name { get; }
    internal override Support Support => _support.Support;
    internal override string Range => _support.Range;
    internal override Expr? Mean { get; }
    internal override bool CanDraw => _draw is not null;
    internal override string InputName => "input";

    internal override bool Contains(double value) => _support.Contains(value);
    internal override bool Accepts(ReadOnlySpan<double> inputs) => true;

    internal override (Expr Target, Expr Density) PriorTerms(Expr coordinates, Expr values)
    {
        var density = Functions.Sum(ObservedTerms(values));
        var target = _support.LogJacobian(coordinates) is { } change ? density + Functions.Sum(change) : density;
        return (target, density);
    }

    internal override Expr ObservedTerms(Expr observed)
    {
        // Bind once per declaration. The resulting graph uses the usual vector operations and reverse pass,
        // including the stable logarithm of a transformed parameter. Preserve shared subexpressions.
        var bound = new Dictionary<Expr, Expr>(_formula.Count);
        foreach (var node in _formula)
        {
            bound[node] = node.Operation switch
            {
                Operation.Parameter => node.Offset == 0 ? observed : Inputs[node.Offset - 1],
                Operation.Constant => node,
                Operation.Log => Functions.Log(bound[node.Left!]),
                _ when node.Right is null => Expr.Unary(node.Operation, bound[node.Left!]),
                _ => Expr.Binary(node.Operation, bound[node.Left!], bound[node.Right]),
            };
        }

        var terms = bound[_formula[^1]];
        // A constant density, for example on a bounded interval, still contributes once per observation.
        return terms.Length == observed.Length ? terms : Functions.Gather(terms, new int[observed.Length]);
    }

    internal override double Draw(ReadOnlySpan<double> inputs, IRandomSource rng)
    {
        var value = _draw!(inputs, rng);
        var coordinate = double.IsFinite(value) && Contains(value) ? _support.Coordinate(value) : double.NaN;
        return double.IsFinite(coordinate) ? coordinate
            : throw new ArithmeticException($"The draw from '{Name}' must be finite and inside its support.");
    }

    internal static Expr[] Copy(Expr[] inputs)
    {
        ArgumentNullException.ThrowIfNull(inputs);
        if (Array.Exists(inputs, input => input is null))
        {
            throw new ArgumentException("Supply an expression for each input.", nameof(inputs));
        }

        return [.. inputs];
    }

    internal static (string, Expr)[] Named(Expr[] inputs, Expr? mean)
    {
        var named = new (string, Expr)[inputs.Length + (mean is null ? 0 : 1)];
        for (var i = 0; i < inputs.Length; i++)
        {
            named[i] = ($"inputs[{i}]", inputs[i]);
        }

        if (mean is not null)
        {
            named[^1] = (nameof(mean), mean);
        }

        return named;
    }
}
