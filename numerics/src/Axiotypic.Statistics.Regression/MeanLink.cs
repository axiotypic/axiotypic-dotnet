// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Regression;

/// <summary>The function that turns the mean of a response into the linear predictor of a <see cref="GlmSpec"/>.</summary>
/// <remarks>
/// <para>
/// The linear predictor is the sum of the column values times their coefficients, plus any offset. It can be any number,
/// but a probability or an expected count cannot, so a link maps one to the other. Compare links with ==, which compares
/// references.
/// </para>
/// <para>
/// <see cref="Identity"/> and <see cref="NegativeReciprocal"/> do not turn every linear predictor into a possible mean. For
/// example, gamma data have a positive mean, but the sum of the columns can be negative. The fit then takes only steps that
/// keep every fitted mean possible, and a prediction outside the range throws.
/// </para>
/// <para>
/// In a binomial model, <see cref="Logit"/>, <see cref="Probit"/> and <see cref="Cloglog"/> differ most for probabilities near
/// 0 and 1. The first two treat successes and failures alike. The last one does not, so exchanging the two outcomes gives
/// another model.
/// </para>
/// </remarks>
/// <example>
/// A probit model puts the probability of 0.975 at 1.96, the same quantile of the standard normal distribution.
/// <code language="csharp">
/// using Axiotypic.Statistics.Regression;
///
/// double predictor = MeanLink.Probit.GetPredictor(0.975);          // about 1.96
/// double probability = MeanLink.Probit.GetMean(predictor);         // 0.975
/// double density = MeanLink.Probit.GetMeanDerivative(predictor);   // about 0.0584
/// </code>
/// </example>
public sealed class MeanLink
{
    private readonly LinkKind _kind;
    private readonly Func<double, double>? _link;
    private readonly Func<double, double>? _mean;
    private readonly Func<double, double>? _derivative;

    private MeanLink(string name, LinkKind kind) => (Name, _kind) = (name, kind);

    private MeanLink(string name, Func<double, double> link, Func<double, double> mean, Func<double, double> derivative)
        : this(name, LinkKind.Custom) => (_link, _mean, _derivative) = (link, mean, derivative);

    private enum LinkKind { Identity, Logit, Log, Probit, Cloglog, NegativeReciprocal, Custom }

    /// <summary>Gets the link for which the mean is the linear predictor.</summary>
    public static MeanLink Identity { get; } = new("identity", LinkKind.Identity);

    /// <summary>Gets the link for which the log odds, <c>log(p / (1 - p))</c>, are the linear predictor.</summary>
    public static MeanLink Logit { get; } = new("logit", LinkKind.Logit);

    /// <summary>Gets the link for which the natural logarithm of the mean is the linear predictor.</summary>
    public static MeanLink Log { get; } = new("log", LinkKind.Log);

    /// <summary>Gets the link for which the standard normal quantile of the probability is the linear predictor.</summary>
    /// <remarks>
    /// It describes a hidden measurement with a normal error, for which a success means that the measurement exceeds a
    /// threshold. A coefficient is a change in standard deviations of that error.
    /// </remarks>
    public static MeanLink Probit { get; } = new("probit", LinkKind.Probit);

    /// <summary>Gets the complementary log-log link, <c>log(-log(1 - p))</c>.</summary>
    /// <remarks>
    /// Suppose that events happen at a rate and that a success means at least one event. Then the linear predictor is the log
    /// of the expected number of events, and a <see cref="Modeling.Offset.LogExposure(ReadOnlySpan{double})"/> gives the time
    /// for which each row was observed.
    /// </remarks>
    public static MeanLink Cloglog { get; } = new("cloglog", LinkKind.Cloglog);

    /// <summary>Gets the link <c>-1 / μ</c>, which is defined for a positive mean.</summary>
    /// <remarks>
    /// The linear predictor must be negative. A larger predictor gives a larger mean, unlike with <c>1 / μ</c>, which changes
    /// the sign of every coefficient.
    /// </remarks>
    public static MeanLink NegativeReciprocal { get; } = new("negative reciprocal", LinkKind.NegativeReciprocal);

    /// <summary>Creates a link from three functions, for use with <see cref="GlmSpec.Quasi"/>.</summary>
    /// <remarks>
    /// <para>
    /// The link must be continuous and strictly monotonic. <see cref="GlmSpec.Quasi"/> compares the three functions with each
    /// other at a few means from the data, and throws if they do not agree. It cannot check them everywhere.
    /// </para>
    /// <para>
    /// The functions must return the same value each time. The fit calls them for every row in every step. It gives them
    /// predictors without a possible mean too, and then <paramref name="mean"/> must return NaN or a number outside the range
    /// of the variance law. An exception stops the fit and reaches the caller. The functions stay in memory, so no file can
    /// hold a model that uses them.
    /// </para>
    /// </remarks>
    /// <param name="name">A name for messages.</param>
    /// <param name="link">Gets the linear predictor of a mean.</param>
    /// <param name="mean">Gets the mean of a linear predictor. It is the inverse of <paramref name="link"/>.</param>
    /// <param name="derivative">Gets the derivative of the mean by the linear predictor, at a linear predictor.</param>
    /// <exception cref="ArgumentException">The name is empty or only white space.</exception>
    /// <example>
    /// The square root link describes counts whose square roots are linear.
    /// <code language="csharp">
    /// using System;
    /// using Axiotypic.Statistics.Regression;
    ///
    /// var root = MeanLink.Custom("square root", Math.Sqrt, eta => eta > 0 ? eta * eta : double.NaN, eta => 2 * eta);
    /// double predictor = root.GetPredictor(9); // 3
    /// </code>
    /// </example>
    public static MeanLink Custom(string name, Func<double, double> link, Func<double, double> mean,
        Func<double, double> derivative)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentNullException.ThrowIfNull(link);
        ArgumentNullException.ThrowIfNull(mean);
        ArgumentNullException.ThrowIfNull(derivative);
        return new MeanLink(name, link, mean, derivative);
    }

    /// <summary>Gets the name used in messages.</summary>
    public string Name { get; }

    /// <summary>Whether <see cref="Custom"/> created this link.</summary>
    public bool IsCustom => _kind == LinkKind.Custom;

    /// <summary>Gets the linear predictor of a mean.</summary>
    /// <param name="mean">A mean inside the range of the link, without its limits. NaN gives NaN.</param>
    /// <exception cref="ArgumentOutOfRangeException">The mean has no finite linear predictor.</exception>
    public double GetPredictor(double mean)
    {
        if (double.IsNaN(mean))
        {
            return double.NaN;
        }

        var (lowest, highest) = MeanRange;
        var predictor = mean > lowest && mean < highest ? Transform(mean) : double.NaN;
        return double.IsFinite(predictor) ? predictor
            : throw new ArgumentOutOfRangeException(nameof(mean), mean, $"The {this} link has no finite predictor for this mean.");
    }

    /// <summary>Gets the mean of a linear predictor.</summary>
    /// <param name="predictor">A linear predictor, including any offset. NaN gives NaN.</param>
    /// <returns>The mean, which can round to a limit such as 0 or 1.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The linear predictor has no finite mean.</exception>
    public double GetMean(double predictor)
    {
        if (double.IsNaN(predictor))
        {
            return double.NaN;
        }

        var mean = double.IsFinite(predictor) ? EvaluateMean(predictor) : double.NaN;
        return double.IsFinite(mean) ? mean : throw new ArgumentOutOfRangeException(nameof(predictor), predictor,
            $"The {this} link has no finite mean for this predictor.");
    }

    /// <summary>Gets how fast the mean changes with the linear predictor.</summary>
    /// <param name="predictor">A linear predictor, including any offset. NaN gives NaN.</param>
    /// <exception cref="ArgumentOutOfRangeException">The linear predictor has no finite mean or derivative.</exception>
    public double GetMeanDerivative(double predictor)
    {
        if (double.IsNaN(predictor))
        {
            return double.NaN;
        }

        var point = double.IsFinite(predictor) ? Evaluate(predictor) : MeanPoint.None;
        return double.IsFinite(point.Mean) && double.IsFinite(point.Derivative) ? point.Derivative
            : throw new ArgumentOutOfRangeException(nameof(predictor), predictor,
                $"The {this} link has no finite mean or derivative for this predictor.");
    }

    /// <summary>Returns the name.</summary>
    public override string ToString() => Name;

    /// <summary>Whether each linear predictor has a mean, and a change of one has the same meaning for any unit of the response.</summary>
    /// <remarks>The predictor of another link has a unit, such as that of the response, so a step can only be small relative to it.</remarks>
    internal bool HasUnitFreePredictor => _kind is LinkKind.Logit or LinkKind.Log or LinkKind.Probit or LinkKind.Cloglog;

    /// <summary>Gets the limits of the means that this link can give.</summary>
    internal (double Lowest, double Highest) MeanRange => _kind switch
    {
        LinkKind.Logit or LinkKind.Probit or LinkKind.Cloglog => (0, 1),
        LinkKind.Log or LinkKind.NegativeReciprocal => (0, double.PositiveInfinity),
        _ => (double.NegativeInfinity, double.PositiveInfinity),
    };

    /// <summary>Gets the limits of the linear predictors whose means lie between two limits. Every built-in link is increasing.</summary>
    internal (double Lowest, double Highest) GetPredictorRange(double lowestMean, double highestMean)
    {
        if (IsCustom)
        {
            return (double.NegativeInfinity, double.PositiveInfinity);
        }

        var (lowest, highest) = MeanRange;
        return (lowestMean <= lowest ? double.NegativeInfinity : Transform(lowestMean),
            highestMean < highest ? Transform(highestMean) : _kind == LinkKind.NegativeReciprocal ? 0 : double.PositiveInfinity);
    }

    /// <summary>Evaluates a mean without calling a custom derivative.</summary>
    internal double EvaluateMean(double predictor) => IsCustom ? _mean!(predictor) : Evaluate(predictor).Mean;

    /// <summary>Gets the predictor of a mean inside <see cref="MeanRange"/>.</summary>
    internal double Transform(double mean) => _kind switch
    {
        LinkKind.Identity => mean,
        LinkKind.Log => Math.Log(mean),
        LinkKind.Probit => NormalFunctions.Quantile(mean),
        LinkKind.Cloglog => Math.Log(-GammaFunctions.LogOnePlus(-mean)),
        LinkKind.NegativeReciprocal => -1 / mean,
        LinkKind.Custom => _link!(mean),
        // Near one half the odds round to one. The difference 2p - 1 is exact there.
        _ => mean < 0.25 ? Math.Log(mean / (1 - mean)) : GammaFunctions.LogOnePlus((2 * mean - 1) / (1 - mean)),
    };

    /// <summary>Gets the mean of a linear predictor, with the quantities that a row of the solver needs.</summary>
    /// <returns>A mean of NaN if there is none.</returns>
    internal MeanPoint Evaluate(double predictor) => _kind switch
    {
        LinkKind.Logit => EvaluateLogit(predictor),
        LinkKind.Log => EvaluateLog(predictor),
        LinkKind.Probit => EvaluateProbit(predictor),
        LinkKind.Cloglog => EvaluateCloglog(predictor),
        LinkKind.Identity => MeanPoint.Create(predictor, 1),
        LinkKind.NegativeReciprocal => predictor < 0 ? EvaluateNegativeReciprocal(predictor) : MeanPoint.None,
        _ => MeanPoint.Create(_mean!(predictor), _derivative!(predictor)),
    };

    private static MeanPoint EvaluateLogit(double predictor)
    {
        var (p, q, logP, logQ) = CountRow.Probabilities(predictor);
        return new(p, p * q) { Rate = q, Complement = q, ComplementRate = p, Log = logP, LogComplement = logQ };
    }

    private static MeanPoint EvaluateLog(double predictor)
    {
        // Only a probability uses its complement, so the predictor is then negative.
        var mean = Math.Exp(predictor);
        var complement = predictor is > -1 and < 0 ? GammaFunctions.OneMinusExpNegative(-predictor) : 1 - mean;
        return new(mean, mean)
        {
            Rate = 1,
            Complement = complement,
            ComplementRate = mean / complement,
            Log = predictor,
            LogComplement = mean < 0.5 ? GammaFunctions.LogOnePlus(-mean) : Math.Log(complement),
        };
    }

    // The density over its tail is 1 / (√(2π) exp(y²/2) T(y)), which stays accurate where both of them round to zero.
    private static MeanPoint EvaluateProbit(double predictor)
    {
        var y = Math.Abs(predictor);
        var scaledTail = NormalFunctions.ScaledTail(y);
        var tail = NormalFunctions.Tail(y);
        var density = NormalFunctions.Density(y, 1);
        var rest = 1 - tail;
        var tailRate = 1 / (NormalFunctions.SqrtTwoPi * scaledTail);
        var restRate = density / rest;
        var logTail = -0.5 * y * y + Math.Log(scaledTail);
        var logRest = GammaFunctions.LogOnePlus(-tail);
        return predictor < 0
            ? new(tail, density) { Rate = tailRate, Complement = rest, ComplementRate = restRate, Log = logTail, LogComplement = logRest }
            : new(rest, density) { Rate = restRate, Complement = tail, ComplementRate = tailRate, Log = logRest, LogComplement = logTail };
    }

    private static MeanPoint EvaluateCloglog(double predictor)
    {
        // The chance of no event, exp(-t), can round to zero before the derivative t exp(-t) does.
        var events = Math.Exp(predictor);
        var complement = Math.Exp(-events);
        var mean = events < 1 ? GammaFunctions.OneMinusExpNegative(events) : 1 - complement;
        var derivative = double.IsNormal(complement) ? events * complement
            : double.IsFinite(events) ? GammaFunctions.ScaledExp(-events, events, 1) : 0;
        return new(mean, derivative)
        {
            // For a small t the mean is t - t²/2 + ..., so its rate is 1 - t/2 and its log is the predictor less t/2.
            Rate = events < 1e-8 ? 1 - 0.5 * events : mean == 1 ? derivative : events / GammaFunctions.ExpMinusOne(events),
            Complement = complement,
            ComplementRate = events,
            Log = events < 1e-8 ? predictor - 0.5 * events
                : events < 1 ? Math.Log(mean) : GammaFunctions.LogOnePlus(-complement),
            LogComplement = -events,
        };
    }

    private static MeanPoint EvaluateNegativeReciprocal(double predictor)
    {
        // Subtract before the division, so that a mean close to one keeps the digits of its complement.
        var mean = -1 / predictor;
        var complement = (predictor + 1) / predictor;
        return new(mean, mean * mean)
        {
            Rate = mean,
            Complement = complement,
            ComplementRate = mean * mean / complement,
            Log = Math.Log(mean),
            LogComplement = mean < 0.5 ? GammaFunctions.LogOnePlus(-mean) : Math.Log(complement),
        };
    }
}
