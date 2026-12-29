// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using Axiotypic.Numerics.RandomNumbers;
using Axiotypic.Statistics.Modeling;

namespace Axiotypic.Statistics.Bayesian;

/// <summary>Counts divided among categories whose probabilities vary between rows with a Dirichlet distribution.</summary>
/// <remarks>
/// For proportions p that sum to one and concentration k, pass one shape k p per category. With n trials the
/// expected count is n p. Smaller k gives more variation between rows. Two categories give a <see cref="BetaBinomial"/>
/// for the first count. Each row contributes one log probability, including all constants.
/// </remarks>
public sealed class DirichletMultinomial
{
    private readonly (string Name, Expr Value)[] _named;

    /// <summary>Copies one positive shape per category, in the order of the counts.</summary>
    /// <param name="shapes">At least two shapes. Each has one value for all rows or one per row.</param>
    /// <exception cref="ArgumentNullException">The array or one of the expressions is null.</exception>
    /// <exception cref="ArgumentException">There are fewer than two shapes.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A number is not finite or a constant shape is not positive.</exception>
    public DirichletMultinomial(params DistributionInput[] shapes)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        if (shapes.Length < 2)
        {
            throw new ArgumentException("Supply at least two category shapes.", nameof(shapes));
        }

        Inputs = new Expr[shapes.Length];
        _named = new (string, Expr)[shapes.Length];
        for (var j = 0; j < shapes.Length; j++)
        {
            var shape = shapes[j].AsExpression(nameof(shapes));
            DistributionInputs.CheckPositive(shape, nameof(shapes));
            Inputs[j] = shape;
            _named[j] = ($"shapes[{j}]", shape);
        }
    }

    /// <summary>Returns one joint log probability per row of category counts, including all constants, without adding evidence.</summary>
    /// <exception cref="ArgumentNullException">The counts are null.</exception>
    /// <exception cref="ArgumentException">The shapes do not fit the rows, the categories or each other.</exception>
    public Expr LogProbabilities(MultinomialResponse counts) => LogProbabilities(counts, null, nameof(counts));

    internal Expr[] Inputs { get; }

    internal void Validate(object owner, int count, string parameter) =>
        DistributionInputs.Validate(owner, count, null, parameter, _named);

    internal Expr LogProbabilities(MultinomialResponse counts, object? owner, string parameter)
    {
        ArgumentNullException.ThrowIfNull(counts);
        if (Inputs.Length != counts.CategoryCount)
        {
            throw new ArgumentException("Supply one shape per category.", parameter);
        }

        DistributionInputs.Validate(owner, counts.Count, null, parameter, _named);
        // Given the earlier counts, category j has a beta-binomial count out of the trials left.
        // Build from the right so even a small sum of later shapes survives beside a large first shape.
        var trials = new int[counts.Count];
        var successes = new int[counts.Count];
        for (var i = 0; i < trials.Length; i++)
        {
            trials[i] = counts.Counts[((i + 1) * Inputs.Length) - 1];
        }

        Expr? terms = null;
        var rest = Inputs[^1];
        for (var j = Inputs.Length - 2; j >= 0; j--)
        {
            for (var i = 0; i < trials.Length; i++)
            {
                successes[i] = counts.Counts[(i * Inputs.Length) + j];
                trials[i] += successes[i];
            }

            var split = BetaBinomial.LogTerms(Inputs[j], rest, successes, trials);
            terms = terms is null ? split : split + terms;
            if (j > 0)
            {
                rest += Inputs[j];
            }
        }

        return terms!;
    }

    internal static bool TryGenerate(ReadOnlySpan<double> shapes, int trials, Span<double> row, IRandomSource? rng)
    {
        // Save the shape of the remaining categories in each output slot until the draw replaces it.
        var total = 0.0;
        for (var j = shapes.Length - 1; j >= 0; j--)
        {
            if (shapes[j] <= 0)
            {
                return false;
            }

            row[j] = total;
            total += shapes[j];
        }

        if (!double.IsFinite(total))
        {
            return false;
        }

        if (rng is null)
        {
            for (var j = 0; j < row.Length; j++)
            {
                // Scaling first can recover a share too small for a double, unless the product overflows.
                var scaled = trials * shapes[j];
                row[j] = double.IsFinite(scaled) ? scaled / total : trials * (shapes[j] / total);
            }
        }
        else
        {
            for (var j = 0; j < row.Length - 1; j++)
            {
                var count = BetaBinomial.Draw(shapes[j], row[j], trials, rng);
                row[j] = count;
                trials -= count;
            }

            row[^1] = trials;
        }

        return true;
    }
}
