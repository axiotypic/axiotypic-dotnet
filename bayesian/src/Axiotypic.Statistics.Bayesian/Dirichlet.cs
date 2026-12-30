// Licensed to Indelvi under one or more agreements.
// Indelvi licenses this file to you under the MIT license.

namespace Axiotypic.Statistics.Bayesian;

/// <summary>A prior for two or more proportions that sum to one.</summary>
/// <remarks>
/// The mean of each proportion is its shape divided by the sum of the shapes. Multiplying all the shapes by
/// the same number greater than one concentrates the proportions around those means. Unit shapes give a
/// uniform density over all allocations of the total.
/// </remarks>
public sealed class Dirichlet
{
    private readonly (string Name, Expr Value)[] _shapes;

    /// <summary>Copies the positive shapes in category order. A shape can depend on earlier parameters.</summary>
    /// <exception cref="ArgumentNullException">The array or an expression is null.</exception>
    /// <exception cref="ArgumentException">There are fewer than two shapes.</exception>
    /// <exception cref="ArgumentOutOfRangeException">A number is nonfinite or a constant shape is not positive.</exception>
    public Dirichlet(params DistributionInput[] shapes)
    {
        ArgumentNullException.ThrowIfNull(shapes);
        if (shapes.Length < 2)
        {
            throw new ArgumentException("Supply at least two category shapes.", nameof(shapes));
        }

        _shapes = new (string, Expr)[shapes.Length];
        for (var j = 0; j < shapes.Length; j++)
        {
            var shape = shapes[j].AsExpression(nameof(shapes));
            DistributionInputs.CheckPositive(shape, nameof(shapes));
            _shapes[j] = ($"shapes[{j}]", shape);
        }
    }

    internal int Count => _shapes.Length;

    internal bool IsUniform => _shapes.All(shape => shape.Value.Operation == Operation.Constant
        && shape.Value.Data!.All(value => value == 1));

    internal Beta Splits(object owner, string parameter)
    {
        DistributionInputs.Validate(owner, 1, null, parameter, _shapes);

        // The fraction of what remains has shapes a[j] and sum(a[j+1..]). Work from the right so a large
        // first shape cannot round away the rest. See the Dirichlet construction in Stan's reference manual,
        // https://mc-stan.org/docs/2_36/reference-manual/transforms.html#unit-simplex.
        var first = new Expr[Count - 1];
        var later = new Expr[first.Length];
        var rest = _shapes[^1].Value;
        for (var j = first.Length - 1; j >= 0; j--)
        {
            first[j] = _shapes[j].Value;
            later[j] = rest;
            if (j > 0)
            {
                rest += first[j];
            }
        }

        return new Beta(Functions.Concat(first), Functions.Concat(later));
    }
}
