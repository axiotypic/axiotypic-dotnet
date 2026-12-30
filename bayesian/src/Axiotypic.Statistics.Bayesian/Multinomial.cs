// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Counts of mutually exclusive categories in a fixed number of independent trials per row.</summary>
/// <remarks>
/// Each row contributes one joint probability, including the number of ways to arrange its counts.
/// Use <see cref="DirichletMultinomial"/> when each row draws fresh proportions and you only need the counts.
/// </remarks>
public sealed class Multinomial
{
    /// <summary>Uses the same vector of probabilities for every row, in category order.</summary>
    /// <param name="probabilities">
    /// At least two probabilities between zero and one that sum to one within 1e-12. For
    /// <see cref="Model.Proportions"/>, the likelihood uses the logarithms before the probabilities round.
    /// </param>
    /// <exception cref="ArgumentNullException">The vector is null.</exception>
    /// <exception cref="ArgumentException">The vector is too short or a constant vector is invalid.</exception>
    public Multinomial(Expr probabilities)
    {
        ArgumentNullException.ThrowIfNull(probabilities);
        if (probabilities.Length < 2 || (probabilities.Operation == Operation.Constant && !Valid(probabilities.Data, false)))
        {
            throw new ArgumentException("Supply at least two probabilities that sum to one.", nameof(probabilities));
        }

        Probabilities = probabilities;
    }

    internal Expr Probabilities { get; }
    internal int Categories => Probabilities.Length;

    /// <summary>Returns one joint log probability per row, without adding evidence.</summary>
    /// <exception cref="ArgumentNullException">The counts are null.</exception>
    /// <exception cref="ArgumentException">The category counts and probabilities differ in length.</exception>
    public Expr LogProbabilities(MultinomialResponse counts) => LogProbabilities(counts, null, nameof(counts));

    internal void Validate(object? owner, string parameter)
    {
        if (owner is not null && Probabilities.Owner is not null && Probabilities.Owner != owner)
        {
            throw new ArgumentException("The probabilities refer to another model.", parameter);
        }
    }

    internal Expr LogProbabilities(MultinomialResponse counts, object? owner, string parameter)
    {
        ArgumentNullException.ThrowIfNull(counts);
        Validate(owner, parameter);
        if (counts.CategoryCount != Categories)
        {
            throw new ArgumentException("Supply one probability per category.", parameter);
        }

        // The multinomial coefficient factors into successive choices from the trials still available.
        var remaining = counts.Trials.ToArray();
        var selected = new int[counts.Count];
        var constants = new double[counts.Count];
        for (var j = 0; j < Categories - 1; j++)
        {
            for (var i = 0; i < counts.Count; i++)
            {
                selected[i] = counts.Counts[(i * Categories) + j];
            }

            var split = Response.Binomial(selected, remaining);
            for (var i = 0; i < counts.Count; i++)
            {
                constants[i] += split.LogCombinations(i);
                remaining[i] -= selected[i];
            }
        }

        var logs = Functions.KnownLogarithm(Probabilities);
        return new Expr(logs is null ? Operation.Multinomial : Operation.MultinomialOfLog, counts.Count,
            logs ?? Probabilities, data: constants, indices: counts.Counts.ToArray());
    }

    internal static bool Valid(ReadOnlySpan<double> values, bool logs)
    {
        var sum = new CompensatedSum();
        foreach (var value in values)
        {
            var p = logs ? Math.Exp(value) : value;
            if (p is not (>= 0 and <= 1))
            {
                return false;
            }

            sum.Add(p);
        }

        return Math.Abs(sum.Value - 1) <= 1e-12;
    }

    internal static void LogTerms(Expr node, ReadOnlySpan<double> values, Span<double> output)
    {
        var logs = node.Operation == Operation.MultinomialOfLog;
        if (!Valid(values, logs))
        {
            output.Fill(double.NaN);
            return;
        }

        for (var i = 0; i < output.Length; i++)
        {
            var total = node.Data![i];
            for (var j = 0; j < values.Length; j++)
            {
                var count = node.Indices![(i * values.Length) + j];
                if (count != 0)
                {
                    total += count * (logs ? values[j] : Math.Log(values[j]));
                }
            }

            output[i] = total;
        }
    }

    internal static void AccumulateDerivatives(Expr node, ReadOnlySpan<double> values, ReadOnlySpan<double> upstream,
        Span<double> target)
    {
        for (var i = 0; i < upstream.Length; i++)
        {
            for (var j = 0; j < values.Length; j++)
            {
                var weight = node.Indices![(i * values.Length) + j] * upstream[i];
                if (weight != 0)
                {
                    target[j] += node.Operation == Operation.MultinomialOfLog ? weight : weight / values[j];
                }
            }
        }
    }

    internal static bool TryGenerate(ReadOnlySpan<double> probabilities, ReadOnlySpan<int> trials, Span<double> values,
        IRandomSource? rng)
    {
        if (!Valid(probabilities, false))
        {
            return false;
        }

        for (var i = 0; i < trials.Length; i++)
        {
            var row = values.Slice(i * probabilities.Length, probabilities.Length);
            if (rng is null)
            {
                for (var j = 0; j < row.Length; j++)
                {
                    row[j] = trials[i] * probabilities[j];
                }

                continue;
            }

            // Sum from the right. Even if the first probability rounds to one, later ratios still exist.
            var total = 0.0;
            for (var j = row.Length - 1; j >= 0; j--)
            {
                total += probabilities[j];
                row[j] = total;
            }

            var left = trials[i];
            for (var j = 0; j < row.Length - 1; j++)
            {
                var count = left == 0 ? 0 : rng.NextBinomial(left, probabilities[j] / row[j]);
                left -= count;
                row[j] = count;
            }

            row[^1] = left;
        }

        return true;
    }
}
