// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Globalization;
using Axiotypic.Content;

namespace Axiotypic.Causal;

/// <summary>An interval around an estimate, with its kind, its level if known, and its limits.</summary>
/// <remarks>
/// Name the arguments of the factories, because the level and both limits are numbers. The limits can be equal. They
/// can also be outside the scale of the estimate, because a normal approximation can extend beyond it.
/// </remarks>
/// <example>
/// <code language="csharp">
/// var interval = UncertaintyInterval.Confidence(level: 0.95, lower: 0.08, upper: 0.22);
/// </code>
/// <code language="fsharp">
/// let interval = UncertaintyInterval.Confidence(level = 0.95, lower = 0.08, upper = 0.22)
/// </code>
/// </example>
public sealed record UncertaintyInterval
{
    internal UncertaintyInterval(EffectInterval kind, double? level, double lower, double upper)
    {
        // A missing level is valid here. NaN is not.
        if (level is { } known && !(known > 0 && known < 1))
        {
            throw new ArgumentOutOfRangeException(nameof(level), level, "Give a level strictly between zero and one.");
        }

        CheckLimit(lower, nameof(lower));
        CheckLimit(upper, nameof(upper));
        if (lower > upper)
        {
            throw new ArgumentException("The upper limit must not be below the lower limit.", nameof(upper));
        }

        Kind = kind;
        Level = level;
        Lower = lower;
        Upper = upper;

        static void CheckLimit(double limit, string name)
        {
            if (!double.IsFinite(limit))
            {
                throw new ArgumentException("Supply finite limits for a confidence or credible interval.", name);
            }
        }
    }

    /// <summary>Creates a frequentist confidence interval with a known level.</summary>
    /// <param name="level">The level as a fraction, such as 0.95 for a 95% interval.</param>
    /// <param name="lower">The lower limit.</param>
    /// <param name="upper">The upper limit, which can equal the lower one.</param>
    /// <exception cref="ArgumentOutOfRangeException">The level is not strictly between zero and one.</exception>
    /// <exception cref="ArgumentException">A limit is not finite, or the upper limit is below the lower one.</exception>
    public static UncertaintyInterval Confidence(double level, double lower, double upper) =>
        new(EffectInterval.Confidence, level, lower, upper);

    /// <summary>Creates a posterior credible interval with a known level.</summary>
    /// <param name="level">The posterior probability as a fraction, such as 0.95 for a 95% interval.</param>
    /// <param name="lower">The lower limit.</param>
    /// <param name="upper">The upper limit, which can equal the lower one.</param>
    /// <exception cref="ArgumentOutOfRangeException">The level is not strictly between zero and one.</exception>
    /// <exception cref="ArgumentException">A limit is not finite, or the upper limit is below the lower one.</exception>
    public static UncertaintyInterval Credible(double level, double lower, double upper) =>
        new(EffectInterval.Credible, level, lower, upper);

    /// <summary>Creates an interval whose source did not record its level.</summary>
    /// <param name="kind">Confidence or credible.</param>
    /// <param name="lower">The lower limit.</param>
    /// <param name="upper">The upper limit, which can equal the lower one.</param>
    /// <exception cref="ArgumentOutOfRangeException">The kind is <see cref="EffectInterval.None"/> or unknown.</exception>
    /// <exception cref="ArgumentException">A limit is not finite, or the upper limit is below the lower one.</exception>
    public static UncertaintyInterval WithUnknownLevel(EffectInterval kind, double lower, double upper) =>
        kind is EffectInterval.Confidence or EffectInterval.Credible
            ? new(kind, null, lower, upper)
            : throw new ArgumentOutOfRangeException(nameof(kind), kind, "Choose a confidence or credible interval.");

    /// <summary>Gets whether this is a confidence or a credible interval. It is never <see cref="EffectInterval.None"/>.</summary>
    public EffectInterval Kind { get; }

    /// <summary>Gets the level as a fraction, such as 0.95, or null if it is unknown.</summary>
    public double? Level { get; }

    /// <summary>Gets the lower limit.</summary>
    public double Lower { get; }

    /// <summary>Gets the upper limit.</summary>
    public double Upper { get; }

    /// <summary>Writes the kind with any known level, such as "95% confidence interval". The options format the number.</summary>
    internal RichText Describe(ContentOptions options)
    {
        string kind = Kind == EffectInterval.Confidence ? "confidence interval" : "credible interval";
        if (Level is not { } level)
        {
            return kind;
        }

        // G15 hides noise such as 0.07 * 100 = 7.000000000000001. Near 100%, keep every digit to avoid rounding up.
        double percent = level * 100;
        bool roundsUp = percent.ToString("G15", CultureInfo.InvariantCulture) == "100";
        return (roundsUp ? options.Text($"{percent:R}") : options.Text($"{percent:G15}")) + "% " + kind;
    }
}
