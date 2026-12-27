// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

using System.Runtime.CompilerServices;
using Axiotypic.Modeling;
using Axiotypic.Numerics;

namespace Axiotypic.Bayesian;

/// <summary>
/// Known totals that are divided among categories in shares that vary between rows with a Dirichlet distribution.
/// </summary>
/// <remarks>
/// For a total n and shapes α₁, α₂, … with the sum A, the mean count of category j is n αⱼ / A. The variance is that of a
/// multinomial count with the same mean times (A + n) / (A + 1). To set the mean shares m₁, m₂, … and the concentration
/// A, pass m₁ A, m₂ A, … as the shapes. With two categories the first count has a <see cref="BetaBinomial"/>
/// distribution.
/// </remarks>
public sealed class DirichletMultinomial : CategoryDistribution
{
    /// <summary>
    /// Specifies one positive shape for each category. Each is common to all rows or has one value per row.
    /// </summary>
    /// <param name="shapes">
    /// Two or more shapes, in the order of the categories. Raising one raises the expected share of its category.
    /// </param>
    /// <exception cref="ArgumentNullException">The array or an input is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">
    /// A number is not finite or a constant shape is not positive. The error names the shape by its position, such as
    /// <c>shapes[2]</c>.
    /// </exception>
    /// <exception cref="ArgumentException">There are fewer than two shapes.</exception>
    public DirichletMultinomial(params DistributionInput[] shapes) : base(Named(shapes))
    {
    }

    /// <summary>Specifies the shapes with a list of expressions, such as one that a program builds.</summary>
    /// <remarks>F# does not convert arithmetic to a <see cref="DistributionInput"/>, but a list can hold it.</remarks>
    /// <inheritdoc cref="DirichletMultinomial(DistributionInput[])"/>
    [OverloadResolutionPriority(-1)]
    public DirichletMultinomial(IReadOnlyList<Expr> shapes) : base(Named(Convert(shapes)))
    {
    }

    internal override string Name => "DirichletMultinomial";
    internal override int CategoryCount => Inputs.Length;
    internal override string InputName => "shape";

    // Given the counts before it, each count is beta-binomial. Its trials are what remains of the total, and its second
    // shape is the sum of the shapes after it. The product of these probabilities is exact, and it keeps the accuracy of
    // BetaBinomial for very large and very small shapes. Nothing remains to divide after the last pair.
    internal override Expr LogTerms(CountTable counts)
    {
        var last = Inputs.Length - 1;
        var others = new Expr[last];
        others[^1] = Inputs[last];
        for (var j = last - 1; j > 0; j--)
        {
            others[j - 1] = others[j] + Inputs[j];
        }

        var remaining = counts.Totals.ToArray();
        Expr? terms = null;
        for (var j = 0; j < last; j++)
        {
            var column = counts.Column(j);
            var term = BetaBinomial.LogTerms(Inputs[j], others[j], column, remaining);
            terms = terms is null ? term : terms + term;
            for (var i = 0; i < remaining.Length; i++)
            {
                remaining[i] -= column[i];
            }
        }

        return terms!;
    }

    internal override bool Accepts(ReadOnlySpan<double> inputs)
    {
        var sum = 0.0;
        foreach (var shape in inputs)
        {
            if (!(shape > 0))
            {
                return false;
            }

            sum += shape;
        }

        return double.IsFinite(sum);
    }

    internal override void Expect(ReadOnlySpan<double> inputs, int total, Span<double> counts)
    {
        var sum = 0.0;
        for (var j = inputs.Length - 1; j >= 0; j--)
        {
            sum += inputs[j];
        }

        for (var j = 0; j < counts.Length; j++)
        {
            counts[j] = inputs[j] / sum * total;
        }
    }

    // The same order as the density. Two categories therefore use the random numbers of a BetaBinomial.
    internal override void Draw(ReadOnlySpan<double> inputs, int total, IRandomSource rng, Span<double> counts)
    {
        var others = 0.0;
        for (var j = inputs.Length - 1; j >= 0; j--)
        {
            // Holds the sum of the later shapes until the count replaces it.
            counts[j] = others;
            others += inputs[j];
        }

        for (var j = 0; j < counts.Length - 1; j++)
        {
            var count = BetaBinomial.Draw(inputs[j], counts[j], total, rng);
            counts[j] = count;
            total -= count;
        }

        counts[^1] = total;
    }

    private static DistributionInput[] Convert(IReadOnlyList<Expr> shapes)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        return [.. shapes.Select(DistributionInput.FromExpr)];
    }

    private static (string, Expr)[] Named(DistributionInput[] shapes)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        if (shapes.Length < 2)
        {
            throw new ArgumentException("Supply one shape for each of two or more categories. To use the elements of one " +
                "vector as the shapes, select each with Functions.Gather.", nameof(shapes));
        }

        var named = new (string, Expr)[shapes.Length];
        for (var j = 0; j < named.Length; j++)
        {
            var name = $"{nameof(shapes)}[{j}]";
            named[j] = shapes[j].Named(name);
            DistributionInputs.CheckPositive(named[j].Item2, name);
        }

        return named;
    }
}
