// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Independent counts with no known upper limit and log probabilities supplied by the caller.</summary>
/// <example>
/// On some days nobody works, so the count is zero. On other days the count has a Poisson distribution. A zero can
/// come from either kind of day, so the formula adds the two probabilities.
/// <code language="csharp">
/// using System.Linq;
/// using Axiotypic.Numerics.RandomNumbers;
/// using Axiotypic.Statistics.Bayesian;
/// using Axiotypic.Statistics.Distributions;
/// using Axiotypic.Statistics.Modeling;
/// using static Axiotypic.Statistics.Bayesian.Functions;
/// var model = new Model();
/// var idle = model.Parameter("idle", new Beta(2, 6));
/// var rate = model.Parameter("rate", new Exponential(1));
/// var finished = new CustomCountDistribution("Zero-inflated Poisson", [idle, rate],
///     (counts, p) =&gt;
///     {
///         double[] isZero = [.. counts.Counts.ToArray().Select(count =&gt; count == 0 ? 1.0 : 0.0)];
///         var noWork = Log(p[0]) + Log(Expr.Constant(isZero)); // The log of zero rules out a positive count.
///         var work = Log(1 - p[0]) + new Poisson(p[1]).LogProbabilities(counts);
///         return LogAddExp(noWork, work);
///     },
///     draw: (p, rng) =&gt; rng.NextDouble() &lt; p[0] ? 0 : new PoissonDistribution(p[1]).Sample(rng),
///     mean: (1 - idle) * rate);
/// model.Observe("finished", finished, Response.Poisson([0, 0, 1, 0, 2, 0, 3, 0, 1, 0]));
/// </code>
/// <code language="fsharp">
/// open System
/// open Axiotypic.Numerics.RandomNumbers
/// open Axiotypic.Statistics.Bayesian
/// open Axiotypic.Statistics.Distributions
/// open Axiotypic.Statistics.Modeling
/// open type Axiotypic.Statistics.Bayesian.Functions
///
/// let model = Model()
/// let idle = model.Parameter("idle", Beta(2., 6.))
/// let rate = model.Parameter("rate", Exponential(1.))
/// let finished =
///     CustomCountDistribution(
///         "Zero-inflated Poisson", [| idle; rate |],
///         (fun counts p -&gt;
///             let isZero = counts.Counts.ToArray() |&gt; Array.map (fun n -&gt; if n = 0 then 1. else 0.)
///             let noWork = Log p[0] + Log(Expr.Constant isZero)
///             let work = Log(1. - p[0]) + Poisson(p[1]).LogProbabilities(counts)
///             LogAddExp(noWork, work)),
///         draw = (fun p rng -&gt; if rng.NextDouble() &lt; p[0] then 0 else PoissonDistribution(p[1]).Sample rng),
///         mean = (1. - idle) * rate)
/// let counts = Response.Poisson(ReadOnlySpan [| 0; 0; 1; 0; 2; 0; 3; 0; 1; 0 |])
/// model.Observe("finished", finished, counts)
/// </code>
/// </example>
/// <remarks>
/// Use this distribution wherever a <see cref="CountDistribution"/> is accepted. Unlike the formula of a
/// <see cref="CustomDistribution"/>, this one receives all the observed counts. It can treat a count of zero
/// separately, and it can call <see cref="CountDistribution.LogProbabilities(PoissonResponse)"/> on another distribution.
/// <para>
/// Fitting and scoring need only the formula. Simulation needs a draw function and expected responses need a mean. A
/// missing part raises <see cref="InvalidOperationException"/> on that request.
/// </para>
/// <para>
/// A draw reads only the inputs. A formula that used anything else would fit one model and simulate another. A
/// parameter that no input depends on is therefore refused. This check cannot find every mismatch. For example, it
/// accepts a formula that uses another element of a vector that an input reads, or that disagrees with the draw function.
/// </para>
/// <para>
/// Every row needs an exact count. A row of <see cref="CountRange"/> with different limits is refused, because its
/// probability is a sum that needs the formula at each count in the range.
/// </para>
/// </remarks>
public sealed class CustomCountDistribution : CountDistribution
{
    private readonly Func<PoissonResponse, IReadOnlyList<Expr>, Expr> _logProbabilities;
    private readonly CountDrawFunction? _draw;
    private readonly HashSet<Expr> _sources;

    /// <summary>Defines a distribution from the log probability of each observed count.</summary>
    /// <param name="name">
    /// The distribution name for scores and errors. If an observed response has this distribution, a saved fit also holds
    /// the name. Do not change it later, because a reloaded fit then does not match the model.
    /// </param>
    /// <param name="inputs">
    /// Expressions such as a rate, each shared or one per row. The constructor copies the array.
    /// </param>
    /// <param name="logProbabilities">
    /// Receives the observed counts, with none missing, and the inputs in order. Return one log probability per count,
    /// including all constants. <see cref="PoissonResponse"/> is the type for all counts without an upper limit. It does
    /// not imply a Poisson distribution. Each call to <see cref="Model.Observe(string, CountDistribution, PoissonResponse)"/>
    /// or <see cref="CountDistribution.LogProbabilities(PoissonResponse)"/> calls the formula once. A refit calls it once
    /// for its training rows and once for its held-out rows, and refits on several workers may call it concurrently. The
    /// caller is responsible for normalization and valid input domains. Any calculation that reads a log probability above
    /// zero by more than 1e-6, which allows for rounding, throws <see cref="ArithmeticException"/>.
    /// </param>
    /// <param name="draw">
    /// Optional generator retained for repeated calls. Use only its inputs and random stream. Concurrent predictions
    /// may call it concurrently. Exceptions from either function propagate to the caller.
    /// </param>
    /// <param name="mean">
    /// Optional expected count, as a scalar or one value per row, calculated from the same parameters as the inputs.
    /// </param>
    /// <exception cref="ArgumentException">
    /// The name is blank, a required argument is missing or the mean uses a parameter that no input depends on.
    /// </exception>
    public CustomCountDistribution(string name, Expr[] inputs,
        Func<PoissonResponse, IReadOnlyList<Expr>, Expr> logProbabilities, CountDrawFunction? draw = null, Expr? mean = null)
        : base(CustomDistribution.Copy(inputs), CustomDistribution.Named(inputs, mean))
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(logProbabilities);
        Name = name;
        Mean = mean;
        _logProbabilities = logProbabilities;
        _draw = draw;
        _sources = Sources(Inputs);
        if (mean is not null)
        {
            CheckSources(mean, "mean", nameof(mean));
        }
    }

    internal override string Name { get; }
    internal override Expr? Mean { get; }
    internal override bool CanDraw => _draw is not null;
    internal override bool ChecksMean => false;
    internal override string InputName => "input";

    internal override Expr LogTerms(PoissonResponse counts, int[]? upper = null, string? parameter = null)
    {
        if (upper is not null)
        {
            var row = counts.Counts.CommonPrefixLength(upper);
            throw new ArgumentException(
                $"'{Name}' needs an exact count in each row. Row {row} is a range from {counts.Counts[row]} to {upper[row]}.",
                nameof(counts));
        }

        var terms = _logProbabilities(counts, Array.AsReadOnly(Inputs))
            ?? throw new ArgumentException($"The log probabilities of '{Name}' are null.", parameter);
        if (terms.Length != counts.Count)
        {
            throw new ArgumentException($"The formula of '{Name}' must return one log probability per count. " +
                $"It returned {terms.Length} for {counts.Count} rows.", parameter);
        }

        CheckSources(terms, "formula", parameter);
        return terms;
    }

    internal override Expr CheckedTerms(string name, PoissonResponse counts, int[]? upper, string? parameter) =>
        LogProbabilityCheck.Apply(name, LogTerms(counts, upper, parameter), parameter);

    internal override bool Accepts(ReadOnlySpan<double> inputs) => true;

    internal override int Draw(ReadOnlySpan<double> inputs, IRandomSource rng)
    {
        var count = _draw!(inputs, rng);
        return count >= 0 ? count
            : throw new ArithmeticException($"The draw from '{Name}' is {count}. A count must be zero or more.");
    }

    private void CheckSources(Expr value, string part, string? parameter)
    {
        if (!Sources([value]).IsSubsetOf(_sources))
        {
            throw new ArgumentException($"The {part} of '{Name}' uses a parameter that no input depends on. " +
                "A draw reads only the inputs, so add the parameter to them.", parameter);
        }
    }

    // A model holds each parameter, fitted value and new group effect in one node, so the reference identifies it.
    private static HashSet<Expr> Sources(Expr[] values) => CompiledModel.Order(Array.ConvertAll(values, value => value.Unnamed))
        .Where(node => node.Operation is Operation.Parameter or Operation.Fitted or Operation.PredictiveNormal)
        .ToHashSet<Expr>(ReferenceEqualityComparer.Instance);
}
