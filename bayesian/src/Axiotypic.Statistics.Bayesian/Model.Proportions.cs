// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics;
using Axiotypic.Statistics.Modeling;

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

        return DeclareProportions(name, prior, dimension, null);
    }

    /// <summary>Declares one set of proportions per group, independent given the shapes.</summary>
    /// <param name="name">The name of the vector in the draws. Each group's categories appear together.</param>
    /// <param name="prior">One shape per category. Each shape is common to all groups or has one value per group.</param>
    /// <param name="groups">The fitted grouping. Groups without rows also receive draws.</param>
    /// <param name="dimension">The categories in shape order. Omit for numbered categories.</param>
    /// <returns>Proportions in group order. Use <see cref="Multinomial(GroupedProportions, GroupIndex)"/> to fit counts.</returns>
    /// <remarks>
    /// The categories cannot be the cells of another set of grouped proportions, or of a
    /// <see cref="ZeroSumTable(string, DistributionInput, Dimension, Dimension)"/>, if group keys name them. A file could
    /// hold the names of those cells but not their keys. To use only the names, create a <see cref="Dimension"/> from them.
    /// </remarks>
    /// <exception cref="ArgumentNullException">The prior or grouping is null.</exception>
    /// <exception cref="ArgumentException">
    /// The name is blank or in use, the shapes do not match the model or groups, the category dimension does not fit, or
    /// group keys name its cells.
    /// </exception>
    public GroupedProportions ProportionsBy(string name, Dirichlet prior, GroupIndex groups, Dimension? dimension = null)
    {
        ArgumentNullException.ThrowIfNull(prior);
        ArgumentNullException.ThrowIfNull(groups);
        dimension ??= new Dimension("category", prior.Count);
        if (dimension.Length != prior.Count)
        {
            throw new ArgumentException("Supply one category per shape.", nameof(dimension));
        }

        CheckNotCells(dimension, nameof(dimension));
        var groupDimension = Dimension.ForGroups(groups);
        var values = DeclareProportions(name, prior, Dimension.ForShares(groupDimension, dimension), groupDimension);
        return new GroupedProportions(values, groups, dimension);
    }

    private Expr DeclareProportions(string name, Dirichlet prior, Dimension dimension, Dimension? groups)
    {
        var splits = prior.Splits(_owner, nameof(prior), groups);
        var coordinates = Declare(name, dimension, new Support(ParameterTransform.StickBreaking), proportionGroups: groups?.Groups);
        var values = StickBreaking.Values(coordinates, dimension);
        // The product of the K proportions is the determinant for the K-1 log odds. Keep it in the
        // sampling target, but remove it from the density on the declared proportions for LogPrior.
        var target = Functions.Sum(Beta.LogOddsTerms(coordinates, splits.Inputs[0], splits.Inputs[1]));
        AddPrior(target);
        // Subtracting rounded sums would give unequal weights to draws from a uniform prior.
        var density = prior.IsUniform ? Expr.Constant((groups?.Length ?? 1) * GammaFunctions.LogGamma(prior.Count))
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
        var groups = result.Length - logits.Length;
        var width = result.Length / groups;
        for (var i = 0; i < groups; i++)
        {
            LogRow(logits.Slice(i * (width - 1), width - 1), result.Slice(i * width, width));
        }
    }

    // The inverse of LogProportions, for positive shares. Adding from the last share keeps the small ones after a large one.
    internal static void Coordinates(ReadOnlySpan<double> proportions, Span<double> logits)
    {
        var groups = proportions.Length - logits.Length;
        var width = proportions.Length / groups;
        for (var i = 0; i < groups; i++)
        {
            var row = proportions.Slice(i * width, width);
            var later = new CompensatedSum(row[^1]);
            for (var j = width - 2; j >= 0; j--)
            {
                logits[(i * (width - 1)) + j] = Math.Log(row[j]) - Math.Log(later.Value);
                later.Add(row[j]);
            }
        }
    }

    private static void LogRow(ReadOnlySpan<double> logits, Span<double> result)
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
        var groups = upstream.Length - logits.Length;
        var width = upstream.Length / groups;
        for (var i = 0; i < groups; i++)
        {
            var start = i * (width - 1);
            AccumulateRow(logits.Slice(start, width - 1), upstream.Slice(i * width, width), target.Slice(start, width - 1));
        }
    }

    private static void AccumulateRow(ReadOnlySpan<double> logits, ReadOnlySpan<double> upstream, Span<double> target)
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
