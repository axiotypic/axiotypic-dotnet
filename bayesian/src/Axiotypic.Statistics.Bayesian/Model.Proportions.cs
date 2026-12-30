// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;

namespace Axiotypic.Statistics.Bayesian;

public sealed partial class Model
{
    /// <summary>Declares one set of proportions that sum to one, with a Dirichlet prior.</summary>
    /// <param name="name">The name of the vector in the draws.</param>
    /// <param name="prior">One positive scalar shape per category, in order.</param>
    /// <param name="dimension">The categories. If omitted, the vector uses positions in shape order.</param>
    /// <returns>One proportion per category. Use <see cref="Functions.Log"/> to keep the logarithms even where
    /// proportions round to zero.</returns>
    /// <remarks>
    /// The sampler uses one fewer coordinate than there are categories. Each is the log odds of taking that
    /// category's share of the remaining total. With two categories the first proportion has a beta prior.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The prior is null.</exception>
    /// <exception cref="ArgumentException">
    /// The name is blank or in use, an input is not a scalar from this model, or the dimension has the wrong length.
    /// </exception>
    public Expr Proportions(string name, Dirichlet prior, Dimension? dimension = null)
    {
        ArgumentNullException.ThrowIfNull(prior);
        dimension ??= new Dimension("category", prior.Count);
        if (dimension.Length != prior.Count)
        {
            throw new ArgumentException("Supply one category per shape.", nameof(dimension));
        }

        var splits = prior.Splits(_owner, nameof(prior));
        var coordinates = Declare(name, dimension, new Support(ParameterTransform.StickBreaking));
        var values = StickBreaking.Values(coordinates, dimension);
        // The product of the K proportions is the determinant for the K-1 log odds. Keep it in the
        // sampling target, but remove it from the density on the declared proportions for LogPrior.
        var target = Functions.Sum(Beta.LogOddsTerms(coordinates, splits.Inputs[0], splits.Inputs[1]));
        AddPrior(target);
        // Subtracting rounded sums would give unequal weights to draws from a uniform prior.
        var density = prior.IsUniform ? Expr.Constant(GammaFunctions.LogGamma(prior.Count))
            : target - Functions.Sum(Functions.Log(values));
        _priors.Add(new(density, splits));
        return values;
    }
}

internal static class StickBreaking
{
    internal static Expr Values(Expr coordinates, Dimension dimension)
    {
        var logs = new Expr(Operation.LogProportions, dimension.Length, coordinates);
        return new Expr(Operation.Exp, dimension.Length, logs, dimension: dimension);
    }

    // Add log(1 - v) directly from the log odds. Subtracting a rounded v from one could lose every later share.
    internal static void LogProportions(ReadOnlySpan<double> logits, Span<double> result)
    {
        var remaining = new CompensatedSum();
        for (var j = 0; j < logits.Length; j++)
        {
            var x = logits[j];
            var correction = VectorFunctions.LogOnePlus(Math.Exp(-Math.Abs(x)));
            result[j] = remaining.Value + (Math.Min(x, 0) - correction);
            remaining.Add(Math.Min(-x, 0) - correction);
        }

        result[^1] = remaining.Value;
    }

    internal static void AccumulateDerivatives(ReadOnlySpan<double> logits, ReadOnlySpan<double> upstream, Span<double> target)
    {
        // Logit j affects its own log share by 1 - v[j] and every later log share by -v[j].
        var later = new CompensatedSum(upstream[^1]);
        for (var j = logits.Length - 1; j >= 0; j--)
        {
            var tail = Math.Exp(-Math.Abs(logits[j]));
            var slope = logits[j] < 0 ? upstream[j] - later.Value * tail : upstream[j] * tail - later.Value;
            target[j] += slope / (1 + tail);
            later.Add(upstream[j]);
        }
    }
}
