// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Modeling;

namespace Axiotypic.Bayesian;

/// <summary>A distribution of independent counts, such as <see cref="BinomialLikelihood"/>.</summary>
/// <remarks>
/// It describes data and predictions. It cannot be the prior of a parameter, because the sampler needs a density that
/// changes smoothly.
/// </remarks>
public abstract class CountDistribution
{
    // Only this library derives from the type for now, so the members below can still change.
    private protected CountDistribution()
    {
    }

    /// <summary>Gets the name that a log likelihood reports.</summary>
    internal abstract string Name { get; }

    /// <summary>Checks counts and repeats a single one, so that there is a count for each value of the inputs.</summary>
    private protected static BinomialResponse CountsFor(BinomialResponse counts, params ReadOnlySpan<Expr> inputs)
    {
        ArgumentNullException.ThrowIfNull(counts);
        CheckComplete(counts);
        var rows = DistributionInputs.Rows(counts.Count, nameof(counts), inputs);
        if (rows == counts.Count)
        {
            return counts;
        }

        var successes = new int[rows];
        Array.Fill(successes, counts.Successes[0]);
        return Response.Binomial(successes, counts.Trials[0]);
    }

    internal static void CheckComplete(BinomialResponse counts)
    {
        for (var i = 0; i < counts.Count; i++)
        {
            if (counts.MissingSuccesses[i] || counts.MissingTrials[i])
            {
                throw new ArgumentException($"Missing count at row {i}.", nameof(counts));
            }
        }
    }
}
